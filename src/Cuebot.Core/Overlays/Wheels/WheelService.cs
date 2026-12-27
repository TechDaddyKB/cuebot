using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;

namespace Cuebot.Core.Overlays.Wheels;

public sealed record WheelTicket(Guid Id, Task<WheelResult?> Completion);
public sealed record WheelResult(Guid Id, Guid WheelId, string Wheel, string Prize, decimal Chance, ViewerRef Actor)
{
    internal Dictionary<string, object?> Arguments() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["wheel"] = Wheel, ["wheelId"] = WheelId.ToString("D"), ["spinId"] = Id.ToString("D"),
        ["prize"] = Prize, ["outcomeName"] = Prize, ["chance"] = Chance,
        ["user"] = Actor.UserName, ["userName"] = Actor.UserName, ["userId"] = Actor.UserId, ["platform"] = Actor.Platform,
    };
}

public sealed record WheelStatus(string Name, Wheel Design, decimal[] Chances, bool Spinning, int Waiting, bool NeedsReset);

/// <summary>One durable FIFO per library element. No page input can settle a spin or change its deadline.</summary>
public sealed partial class WheelService : IDisposable, IViewerDataStore
{
    public const int Limit = 25;
    public const string ResultEvent = "wheel.result";
    private const int HoldMs = 1800;
    private static readonly ViewerRef Anonymous = new("", "", "");
    private sealed record Request(Guid Id, ViewerRef Actor);
    private sealed record Spin(Request Request, int Winner, DateTimeOffset End, string? ActionHash, bool Landed = false);
    private sealed record State(string Name, Wheel Design, int[] Odds, Request[] Queue, Spin? Spin = null, bool Blocked = false);
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, TaskCompletionSource<WheelResult?>> _waiting = [];
    private readonly Dictionary<Guid, ITimer> _timers = [];
    private readonly JsonFile<Dictionary<Guid, State>> _file;
    private readonly ElementStore _elements;
    private readonly EventBus _bus;
    private readonly OverlayFeed _feed;
    private readonly AppLog _log;
    private readonly Func<ActionEngine> _engine;
    private readonly TimeProvider _clock;
    private readonly Func<int, int> _draw;
    private bool _disposed;

    public WheelService(AppPaths paths, AppLog log, ElementStore elements, EventBus bus, OverlayFeed feed,
        Func<ActionEngine> engine, TimeProvider? clock = null, Func<int, int>? draw = null)
    {
        (_log, _elements, _bus, _feed, _engine) = (log, elements, bus, feed, engine);
        _clock = clock ?? TimeProvider.System;
        _draw = draw ?? RandomNumberGenerator.GetInt32;
        _file = new(paths.File("wheel-spins.json"), log);
    }

    public void Start()
    {
        lock (_gate)
            foreach (var (id, state) in _file.Value)
                if (state.Spin is { } spin)
                {
                    if (spin.Landed) _log.Warn("Wheel", $"Spin {spin.Request.Id:D} landed before closing. Check the prize. It will not run again.");
                    Schedule(id, spin);
                }
    }

    internal Dictionary<string, string> Choices() => _elements.All().Where(e => BuiltInWidgets.KindOf(e) == "wheel")
        .ToDictionary(e => e.Id.ToString("D"), e => e.Name);

    public IEnumerable<string> Names() => _elements.All().Where(e => BuiltInWidgets.KindOf(e) == "wheel").Select(e => e.Name);

    public Guid Resolve(string target)
    {
        if (Guid.TryParse(target, out var id))
            return BuiltInWidgets.KindOf(_elements.Get(id)) == "wheel" ? id : throw new InvalidOperationException("This wheel is gone. Choose another wheel.");
        var matches = _elements.All().Where(e => BuiltInWidgets.KindOf(e) == "wheel" &&
            e.Name.Equals(target.Trim(), StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length != 1) throw new InvalidOperationException("Choose a wheel with a unique name.");
        return matches[0].Id;
    }

    private State Read(Guid id)
    {
        var stored = _file.Value.GetValueOrDefault(id);
        if (stored is { Spin: not null } or { Queue.Length: > 0 }) return stored;
        var element = _elements.Get(id);
        if (Wheel.From(element) is not { } wheel) throw new InvalidOperationException("Choose a wheel in the overlay designer.");
        wheel.Validate();
        return stored is not null && stored.Design.Prizes.SequenceEqual(wheel.Prizes)
            ? stored with { Name = element!.Name, Design = wheel } : new(element!.Name, wheel, wheel.Base, []);
    }

    public WheelStatus Status(Guid id)
    {
        lock (_gate)
        {
            var s = Read(id);
            return new(s.Name, s.Design with { Prizes = [.. s.Design.Prizes] }, Current(s).Select(n => n / 100m).ToArray(), s.Spin is { Landed: false }, s.Queue.Length, s.Blocked);
        }
    }

    public void Save(Guid id, string name, Wheel design)
    {
        design.Validate();
        design = design with { Prizes = [.. design.Prizes] };
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80 || Guid.TryParse(name, out _)) throw new InvalidOperationException("Name your wheel in 80 letters or fewer.");
        lock (_gate)
        {
            if (Read(id) is { Spin: not null } or { Queue.Length: > 0 }) throw new InvalidOperationException("Wait for the wheel to finish before saving.");
            if (_elements.All().Any(e => e.Id != id && BuiltInWidgets.KindOf(e) == "wheel" && e.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Another wheel has that name.");
            if (!_elements.Update(id, e => (e.Name, e.Settings["wheel"]) = (name.Trim(), design.Settings())))
                throw new InvalidOperationException("This wheel is gone.");
            if (_elements.TrySave() is { } error) throw new IOException("Could not save the wheel.", error);
            Store(id, new(name.Trim(), design, design.Base, []));
        }
        Notify(id);
    }

    public WheelTicket SpinWheel(Guid id, ViewerRef actor)
    {
        WheelTicket ticket;
        lock (_gate)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            var s = Read(id);
            if (s.Blocked) throw new InvalidOperationException("A chance went outside 0–100%. Reset the chances.");
            if (s.Queue.Length >= Limit) throw new InvalidOperationException("The wheel has 25 spins waiting. Try again later.");
            var request = new Request(Guid.NewGuid(), actor);
            s = Begin(s with { Queue = [.. s.Queue, request] });
            Store(id, s);
            var source = new TaskCompletionSource<WheelResult?>(TaskCreationOptions.RunContinuationsAsynchronously);
            _waiting.Add(request.Id, source);
            ticket = new(request.Id, source.Task);
        }
        Notify(id);
        return ticket;
    }

    private State Begin(State s)
    {
        if (s.Spin is not null || s.Blocked || s.Queue.Length == 0) return s;
        int winner = Wheel.Pick(s.Odds, _draw(10000));
        var action = ActionFor(s, winner);
        var hash = action is { Enabled: true } && _engine().WhyBlocked(action) is null ? ActionDefinitionHash.Of(action) : null;
        return s with { Queue = s.Queue[1..], Spin = new(s.Queue[0], winner, _clock.GetUtcNow().AddSeconds(s.Design.Seconds), hash) };
    }

    private ActionDefinition? ActionFor(State s, int winner) => (s.Design.Prizes[winner].Action ?? s.Design.Fallback) is { } id
        ? _engine().Actions.FirstOrDefault(a => a.Id == id) : null;

    // Keep the winning wedges visible until the next spin. An invalid adjustment puts the queue on hold.
    private static int[] Current(State s) => s.Spin is { Landed: true } spin ? s.Design.Next(s.Odds, spin.Winner) ?? s.Odds : s.Odds;

    public void ResetOdds(Guid id)
    {
        lock (_gate)
        {
            var s = Read(id);
            if (s.Spin is { Landed: false }) throw new InvalidOperationException("Wait for the wheel to stop before resetting it.");
            Store(id, Begin(s with { Odds = s.Design.Base, Blocked = false, Spin = null }));
        }
        Notify(id);
    }

    public int CancelPending(Guid id)
    {
        lock (_gate)
        {
            var s = Read(id);
            if (s.Queue.Length == 0) return 0;
            Store(id, s with { Queue = [] });
            foreach (var entry in s.Queue) Complete(entry.Id, null);
            return s.Queue.Length;
        }
    }

    private void Store(Guid id, State state)
    {
        _file.ReplaceNow(new(_file.Value) { [id] = state });
        if (state.Spin is { } spin) Schedule(id, spin);
        else if (_timers.Remove(id, out var timer)) timer.Dispose();
    }

    private void Schedule(Guid id, Spin spin)
    {
        var due = spin.End.AddMilliseconds(spin.Landed ? HoldMs : 0) - _clock.GetUtcNow();
        if (!_timers.TryGetValue(id, out var timer))
            _timers[id] = timer = _clock.CreateTimer(_ => Advance(id), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        timer.Change(TimeSpan.FromMilliseconds(Math.Max(0, Math.Ceiling(due.TotalMilliseconds))), Timeout.InfiniteTimeSpan);
    }

    private void Advance(Guid id)
    {
        try
        {
            State state;
            Spin spin;
            WheelResult? result = null;
            lock (_gate)
            {
                if (_disposed || !_file.Value.TryGetValue(id, out state!) || state.Spin is null) return;
                spin = state.Spin;
                if (_clock.GetUtcNow() < spin.End.AddMilliseconds(spin.Landed ? HoldMs : 0))
                {
                    // Timers can fire early, including a stale callback after a reset.
                    Schedule(id, spin);
                    return;
                }
                if (spin.Landed)
                    Store(id, Begin(state with { Odds = Current(state), Spin = null }));
                else
                {
                    var prize = state.Design.Prizes[spin.Winner];
                    result = new(spin.Request.Id, id, state.Name, prize.Name, state.Odds[spin.Winner] / 100m, spin.Request.Actor);
                    // Claim before dispatch. A crash after this write must never replay a possibly paid prize.
                    Store(id, state with
                    {
                        Spin = spin with { Landed = true, Request = spin.Request with { Actor = Anonymous } },
                        Blocked = state.Design.Next(state.Odds, spin.Winner) is null,
                    });
                    Complete(spin.Request.Id, result);
                }
            }
            if (result is not null) Dispatch(state, spin, result);
            Notify(id);
        }
        catch (Exception ex)
        {
            _log.Error("Wheel", "Could not finish a spin. Check the result before awarding a prize.", ex);
            lock (_gate)
                if (!_disposed && _timers.TryGetValue(id, out var timer)) timer.Change(TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);
        }
    }

    private void Dispatch(State s, Spin spin, WheelResult result)
    {
        var args = result.Arguments();
        var actionId = s.Design.Prizes[spin.Winner].Action ?? s.Design.Fallback;
        _bus.Publish(new BotEvent(ResultEvent, args) { ReservedAction = actionId });
        if (actionId is null) return;
        if (spin.ActionHash is { Length: > 0 } hash && ActionFor(s, spin.Winner) is { Enabled: true } action &&
            ActionDefinitionHash.Of(action) == hash && _engine().WhyBlocked(action) is null)
            _ = _engine().RunAsync(action, args, source: "Wheel result");
        else _log.Warn("Wheel", $"Prize action for spin {result.Id:D} is off, locked, changed or missing. Check the prize.");
    }

    private void Complete(Guid id, WheelResult? result)
    {
        if (_waiting.Remove(id, out var source)) source.TrySetResult(result);
    }

    private void Notify(Guid id) => _feed.Publish(new OverlayMessage("{}") { WheelChanged = id });

    public JsonNode Snapshot(Guid id)
    {
        lock (_gate)
        {
            var s = Read(id);
            return JsonSerializer.SerializeToNode(new
            {
                s.Design.AlwaysShow, s.Design.Tick, s.Design.Chime, s.Design.Seconds,
                prizes = s.Design.Prizes.Select((p, i) => new { p.Name, p.Color, chance = s.Odds[i] / 100m }),
                spin = s.Spin?.Request.Id, winner = s.Spin?.Winner,
                remaining = s.Spin is null ? 0 : (s.Spin.End - _clock.GetUtcNow()).TotalMilliseconds,
            }, JsonSerializerOptions.Web)!;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            foreach (var timer in _timers.Values) timer.Dispose();
            foreach (var t in _waiting.Values) t.TrySetCanceled();
            _file.Dispose();
        }
    }
}
