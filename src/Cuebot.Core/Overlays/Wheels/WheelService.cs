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

public sealed record WheelTicket(Guid Id, Task<WheelResult?> Completion, bool Refund = false);
public sealed record WheelResult(Guid Id, Guid WheelId, string Wheel, string Prize, decimal Chance, ViewerRef Actor)
{
    internal Dictionary<string, object?> Arguments() => new(StringComparer.OrdinalIgnoreCase)
    {
        ["wheel"] = Wheel, ["wheelId"] = WheelId.ToString("D"), ["spinId"] = Id.ToString("D"),
        ["prize"] = Prize, ["outcomeName"] = Prize, ["chance"] = Chance,
        ["user"] = Actor.UserName, ["userName"] = Actor.UserName, ["userId"] = Actor.UserId, ["platform"] = Actor.Platform,
    };
}

/// <summary>A prize that was won. It stays until its action has run, so a crash in between can be settled by the streamer.</summary>
public sealed record WheelCheck(WheelResult Result, Guid? Action, DateTimeOffset At);

public sealed record WheelStatus(string Name, Wheel Design, decimal[] Chances, bool Spinning, int Waiting, bool NeedsReset)
{
    /// <summary>Prizes Cuebot is not sure were given.</summary>
    public IReadOnlyList<WheelCheck> Checks { get; init; } = [];
}

/// <summary>One durable FIFO per library element. No page input can settle a spin or change its deadline.</summary>
public sealed partial class WheelService : IDisposable, IViewerDataStore
{
    public const int Limit = 25;
    public const string ResultEvent = "wheel.result";
    private const int MaxChecks = 50;
    private static readonly TimeSpan Hold = TimeSpan.FromMilliseconds(1800);
    private static readonly ViewerRef Anonymous = new("", "", "");
    private sealed record Request(Guid Id, ViewerRef Actor);
    private sealed record Spin(Request Request, int Winner, DateTimeOffset End, string? ActionHash, bool Landed = false);
    private sealed record State(string Name, Wheel Design, int[] Odds, Request[] Queue, Spin? Spin = null, bool Blocked = false,
        WheelCheck[]? Checks = null);
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, TaskCompletionSource<WheelResult?>> _waiting = [];
    private readonly Dictionary<Guid, ITimer> _timers = [];
    private readonly HashSet<Guid> _giving = [];   // the prize action runs now
    private readonly HashSet<Guid> _settled = [];   // given or ticked off, also when that could not be saved yet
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
        _elements.Changed += ElementChanged;
    }

    /// <summary>Somebody waits for a prize. What they paid for has not happened yet.</summary>
    public bool IsOpen
    {
        get { lock (_gate) return _file.Value.Values.Any(s => s.Queue.Length > 0 || s.Spin is { Landed: false }); }
    }

    public void Start()
    {
        lock (_gate)
            foreach (var (id, state) in _file.Value.ToArray())
            {
                if (state.Checks is { Length: > 0 } checks)
                    _log.Warn("Wheel", FormattableString.Invariant($"Cuebot closed before it was sure that {checks.Length} prize(s) of the wheel \"{state.Name}\" were given. ") +
                        "Open the wheel in the overlay designer to give them again or tick them off.");
                if (state.Spin is not null) Schedule(id, state);
                ElementChanged(id);
            }
    }

    private bool Exists(Guid id) => BuiltInWidgets.KindOf(_elements.Get(id)) == "wheel";

    // Nobody can see, reset or cancel a deleted wheel. The spin on screen still gives its prize, the others stop waiting.
    private void ElementChanged(Guid id)
    {
        lock (_gate)
        {
            if (_disposed || !_file.Value.TryGetValue(id, out var state) || Exists(id)) return;
            try
            {
                if (state.Spin is { Landed: false }) Store(id, state with { Queue = [] });
                else Remove(id);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Error("Wheel", "Could not clear a deleted wheel. Cuebot tries again at the next start.", ex);
                return;
            }
            foreach (var entry in state.Queue) Complete(entry.Id, null);
            if (state.Queue.Length > 0)
                _log.Warn("Wheel", FormattableString.Invariant($"The wheel \"{state.Name}\" was deleted, so its {state.Queue.Length} waiting spin(s) were cancelled."));
            foreach (var check in (state.Checks ?? []).Where(c => !_giving.Contains(c.Result.Id) && !_settled.Contains(c.Result.Id)))
                _log.Warn("Wheel", $"The wheel \"{state.Name}\" was deleted with a prize still to check: \"{check.Result.Prize}\", spin {check.Result.Id:D}.");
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
            ? stored with { Name = element!.Name, Design = wheel } : new(element!.Name, wheel, wheel.Base, [], Checks: stored?.Checks);
    }

    public WheelStatus Status(Guid id)
    {
        lock (_gate)
        {
            var s = Read(id);
            return new(s.Name, s.Design with { Prizes = [.. s.Design.Prizes] }, Current(s).Select(n => n / 100m).ToArray(), s.Spin is { Landed: false }, s.Queue.Length, s.Blocked)
            {
                Checks = (s.Checks ?? []).Where(c => !_giving.Contains(c.Result.Id) && !_settled.Contains(c.Result.Id)).ToArray(),
            };
        }
    }

    public void Save(Guid id, string name, Wheel design)
    {
        design.Validate();
        design = design with { Prizes = [.. design.Prizes] };
        if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 80 || Guid.TryParse(name, out _)) throw new InvalidOperationException("Name your wheel in 80 letters or fewer.");
        lock (_gate)
        {
            var old = Read(id);
            if (old is { Spin: not null } or { Queue.Length: > 0 }) throw new InvalidOperationException("Wait for the wheel to finish before saving.");
            if (_elements.All().Any(e => e.Id != id && BuiltInWidgets.KindOf(e) == "wheel" && e.Name.Equals(name.Trim(), StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Another wheel has that name.");
            if (!_elements.Update(id, e => (e.Name, e.Settings["wheel"]) = (name.Trim(), design.Settings())))
                throw new InvalidOperationException("This wheel is gone.");
            if (_elements.TrySave() is { } error) throw new IOException("Could not save the wheel.", error);
            Store(id, new(name.Trim(), design, design.Base, [], Checks: old.Checks));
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
            ticket = new(request.Id, source.Task, s.Design.Refund);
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
        if (state.Checks is { } checks) state = state with { Checks = checks.Where(c => !_settled.Contains(c.Result.Id)).TakeLast(MaxChecks).ToArray() };
        _file.ReplaceNow(new(_file.Value) { [id] = state });
        if (state.Spin is not null) Schedule(id, state);
        else if (_timers.Remove(id, out var timer)) timer.Dispose();
    }

    private void Remove(Guid id)
    {
        var rest = new Dictionary<Guid, State>(_file.Value);
        rest.Remove(id);
        _file.ReplaceNow(rest);
        if (_timers.Remove(id, out var timer)) timer.Dispose();
    }

    private static TimeSpan Phase(State s) => s.Spin!.Landed ? Hold : TimeSpan.FromSeconds(s.Design.Seconds);

    /// <summary>What is left of the spin, or of the pause after it. More than the whole of it when the clock was set back.</summary>
    private TimeSpan Left(State s) => s.Spin!.End + (s.Spin.Landed ? Hold : TimeSpan.Zero) - _clock.GetUtcNow();

    private void Schedule(Guid id, State state)
    {
        // Nobody waits longer than one full spin for a clock that was set back.
        var due = TimeSpan.FromTicks(Math.Min(Left(state).Ticks, Phase(state).Ticks));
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
            WheelCheck? won = null;
            lock (_gate)
            {
                if (_disposed || !_file.Value.TryGetValue(id, out state!) || state.Spin is null) return;
                spin = state.Spin;
                if (Left(state) is var left && left > TimeSpan.Zero && left <= Phase(state))
                {
                    // Timers can fire early, including a stale callback after a reset.
                    Schedule(id, state);
                    return;
                }
                if (spin.Landed && !Exists(id)) Remove(id);
                else if (spin.Landed)
                    Store(id, Begin(state with { Odds = Current(state), Spin = null }));
                else
                {
                    var prize = state.Design.Prizes[spin.Winner];
                    var result = new WheelResult(spin.Request.Id, id, state.Name, prize.Name, state.Odds[spin.Winner] / 100m, spin.Request.Actor);
                    won = new(result, prize.Action ?? state.Design.Fallback, _clock.GetUtcNow());
                    // Claim before dispatch. A crash after this write must never replay a possibly paid prize.
                    // The claim stays in the file until the prize action is over.
                    Store(id, state with
                    {
                        Spin = spin with { Landed = true, Request = spin.Request with { Actor = Anonymous } },
                        Blocked = state.Design.Next(state.Odds, spin.Winner) is null,
                        Checks = [.. state.Checks ?? [], won],
                    });
                    _giving.Add(result.Id);
                    Complete(spin.Request.Id, result);
                }
            }
            if (won is not null) _ = GiveAsync(won, spin.ActionHash, first: true);
            Notify(id);
        }
        catch (Exception ex)
        {
            _log.Error("Wheel", "Could not finish a spin. Check the result before awarding a prize.", ex);
            lock (_gate)
                if (!_disposed && _timers.TryGetValue(id, out var timer)) timer.Change(TimeSpan.FromSeconds(2), Timeout.InfiniteTimeSpan);
        }
    }

    /// <summary>Runs the prize action, and takes the claim out of the file when it went well.</summary>
    private async Task GiveAsync(WheelCheck won, string? hash, bool first)
    {
        var (id, given) = (won.Result.Id, false);
        try
        {
            var args = won.Result.Arguments();
            if (first) _bus.Publish(new BotEvent(ResultEvent, args) { ReservedAction = won.Action });
            if (won.Action is not { } key) given = true;
            else if (hash is { Length: > 0 } && Ready(key) is { } action && ActionDefinitionHash.Of(action) == hash)
                given = await _engine().RunAsync(action, args, source: "Wheel result").ConfigureAwait(false);
            else _log.Warn("Wheel", $"The action for the prize \"{won.Result.Prize}\" is off, locked, changed or missing. Open the wheel in the overlay designer to give it.");
        }
        catch (Exception ex)
        {
            _log.Error("Wheel", $"The action for the prize \"{won.Result.Prize}\" could not run. Open the wheel in the overlay designer to give it.", ex);
        }
        lock (_gate)
        {
            _giving.Remove(id);
            if (given) Settle(won.Result.WheelId, id);
        }
    }

    private ActionDefinition? Ready(Guid id) =>
        _engine().Actions.FirstOrDefault(a => a.Id == id) is { Enabled: true } action && _engine().WhyBlocked(action) is null ? action : null;

    private void Settle(Guid wheel, Guid spin)
    {
        _settled.Add(spin);
        if (_disposed || !_file.Value.TryGetValue(wheel, out var state)) return;
        try
        {
            Store(wheel, state);
            _settled.Remove(spin);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Wheel", "Could not save that a prize was given. Cuebot may ask about it after a restart.", ex);
        }
    }

    private WheelCheck Unsure(Guid wheel, Guid spin) =>
        !_giving.Contains(spin) && !_settled.Contains(spin) && _file.Value.GetValueOrDefault(wheel)?.Checks?.FirstOrDefault(c => c.Result.Id == spin) is { } check
            ? check : throw new InvalidOperationException("This prize is already settled.");

    /// <summary>The streamer checked: the viewer did not get this prize. Runs its action as it is now.</summary>
    public void GiveAgain(Guid wheel, Guid spin)
    {
        WheelCheck check;
        string hash;
        lock (_gate)
        {
            check = Unsure(wheel, spin);
            if (check.Action is not { } id || Ready(id) is not { } action)
                throw new InvalidOperationException("Turn on and approve the prize action first.");
            hash = ActionDefinitionHash.Of(action);
            _giving.Add(spin);
        }
        _ = GiveAsync(check, hash, first: false);
    }

    /// <summary>The streamer checked: nothing is left to do for this prize.</summary>
    public void TickOff(Guid wheel, Guid spin)
    {
        lock (_gate)
        {
            Unsure(wheel, spin);
            Settle(wheel, spin);
        }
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
                remaining = s.Spin is null ? 0 : Math.Min(s.Spin.Landed ? 0 : 1000 * s.Design.Seconds, (s.Spin.End - _clock.GetUtcNow()).TotalMilliseconds),
            }, JsonSerializerOptions.Web)!;
        }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _elements.Changed -= ElementChanged;
            foreach (var timer in _timers.Values) timer.Dispose();
            foreach (var t in _waiting.Values) t.TrySetCanceled();
            _file.Dispose();
        }
    }
}
