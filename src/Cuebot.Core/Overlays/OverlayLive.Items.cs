using Cuebot.Core.Actions;

namespace Cuebot.Core.Overlays;

/// <summary>Only validated display values reach a browser. Seconds include a separate hold between the animations.</summary>
public sealed record OverlayItem(string Kind, string Content, string Color, double FontSize, bool Percent, double X, double Y,
    double Width, double Height, double Volume, double Start, bool Loop, string Enter, string Exit, double Seconds);

public sealed record PlayingItem(Guid Id, OverlayItem Item, double Elapsed, double Duration);

public sealed partial class OverlayLive
{
    private sealed class Ticket(Guid page, OverlayItem item)
    {
        public Guid Page => page;
        public Guid Id { get; } = Guid.NewGuid();
        public OverlayItem Item => item;
        public long? Start;
        public double Hold = item.Seconds;
        public double Duration => (item.Enter == "none" ? 0 : 1) + (Hold == 0 ? 12 : Hold) + (item.Exit == "none" ? 0 : 1);
        public ITimer? Timer;
        public TaskCompletionSource<string> Done { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private readonly List<Ticket> _items = [];

    public IReadOnlyList<PlayingItem> Playing(Guid page)
    {
        lock (_gate)
        {
            return [.. _items.Where(t => t.Page == page && t.Start.HasValue)
                .Select(t => new PlayingItem(t.Id, t.Item, Elapsed(t), t.Duration)).Where(t => t.Elapsed < t.Duration)];
        }
    }

    private double Elapsed(Ticket t) => _clock.GetElapsedTime(t.Start!.Value).TotalSeconds;

    internal (Guid Id, Task<string> Finished) Show(ParameterValues p, AssetStore assets)
    {
        var item = OverlayInputs.Item(p, assets);
        const string missing = "Choose an overlay that still exists.";
        if (!Guid.TryParse(p["overlay"], out var page)) throw new ArgumentException(missing);
        if (_store.Get(page) is null) throw new ArgumentException(missing).AsMiss(StepMiss.TargetNotFound);
        lock (_gate)
        {
            Limit();
            if (p["overlap"] == "Replace")
                foreach (var old in _items.Where(t => t.Page == page).ToArray()) Finish(old, "Replaced");
            if (_items.Count >= 32) throw new InvalidOperationException("Too many temporary items. Stop one or let it finish.");
            var ticket = new Ticket(page, item);
            if (p["overlap"] != "Queue" || !_items.Any(t => t.Page == page)) Start(ticket);
            _items.Add(ticket);
            Changed?.Invoke(page);
            return (ticket.Id, ticket.Done.Task);
        }
    }

    private void Start(Ticket ticket)
    {
        ticket.Start = _clock.GetTimestamp();
        ticket.Timer = _clock.CreateTimer(_ => Expire(ticket), null, TimeSpan.FromSeconds(ticket.Duration), Timeout.InfiniteTimeSpan);
    }

    // The first valid duration fixes the timeline for every page. Never trust a page to start work or extend it again.
    public void MediaLength(Guid page, Guid id, double seconds)
    {
        lock (_gate)
        {
            if (!double.IsFinite(seconds) || seconds <= 0 ||
                _items.Find(t => t.Id == id && t.Page == page) is not { Start: not null, Hold: 0 } item ||
                seconds <= item.Item.Start || Elapsed(item) >= item.Duration) return;
            item.Hold = Math.Min(600, seconds - item.Item.Start);
            item.Timer!.Change(TimeSpan.FromSeconds(Math.Max(0, item.Duration - Elapsed(item))), Timeout.InfiniteTimeSpan);
            Changed?.Invoke(page);
        }
    }

    private void Expire(Ticket item)
    {
        lock (_gate)
        {
            if (!_items.Contains(item)) return;
            // A callback from before metadata arrived can still be in flight.
            if (item.Duration - Elapsed(item) is > 0.001 and var left)
            {
                item.Timer!.Change(TimeSpan.FromSeconds(left), Timeout.InfiniteTimeSpan);
                return;
            }
            Finish(item, item.Hold == 0 ? "No media length" : "Finished");
            Advance(item.Page);
        }
    }

    private void Finish(Ticket item, string reason)
    {
        _items.Remove(item);
        item.Timer?.Dispose();
        item.Done.TrySetResult(reason);
    }

    private void Advance(Guid page)
    {
        if (!_items.Any(t => t.Page == page && t.Start.HasValue) && _items.Find(t => t.Page == page) is { } next)
            Start(next);
        Changed?.Invoke(page);
    }

    public void Stop(Guid page, Guid? id)
    {
        lock (_gate)
        {
            var matches = _items.Where(t => t.Page == page && (id is null || id == t.Id)).ToArray();
            if (matches.Length == 0) return;
            foreach (var item in matches) Finish(item, "Stopped");
            Advance(page);
        }
    }

    internal async Task<string> WaitAsync(Task<string> finished, double seconds, CancellationToken ct)
    {
        try { return await finished.WaitAsync(TimeSpan.FromSeconds(seconds), _clock, ct).ConfigureAwait(false); }
        catch (TimeoutException) { return "Wait timed out"; }
    }
}
