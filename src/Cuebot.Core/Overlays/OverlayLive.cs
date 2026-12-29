using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Overlays.Session;
using Cuebot.Core.Overlays.Widgets;

namespace Cuebot.Core.Overlays;

/// <summary>Profile-local state, shared by all pages. Only an explicit save writes to the design.</summary>
public sealed partial class OverlayLive : IDisposable
{
    private readonly object _gate = new();
    private readonly OverlayStore _store;
    private readonly WidgetLibrary _widgets;
    private readonly TimeProvider _clock;
    private readonly IDisposable _subscription;
    private readonly HashSet<string> _online = new(StringComparer.OrdinalIgnoreCase);
    private readonly Queue<long> _changes = [];
    private ITimer? _streamEnd;
    private bool _disposed;

    public OverlayLive(OverlayStore store, WidgetLibrary widgets, EventBus bus, TimeProvider? time = null)
    {
        _store = store;
        _widgets = widgets;
        _clock = time ?? TimeProvider.System;
        _subscription = bus.Subscribe(OnEvent);
        _store.Changed += DesignChanged;
    }

    public event Action<Guid>? Changed;

    private void Limit()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        var now = _clock.GetTimestamp();
        while (_changes.TryPeek(out var at) && _clock.GetElapsedTime(at, now).TotalSeconds >= 1) _changes.Dequeue();
        if (_changes.Count >= 24) throw new InvalidOperationException("Too many overlay changes. Leave a second between bursts.");
        _changes.Enqueue(now);
    }

    private void OnEvent(BotEvent e)
    {
        if (e.Type != ChatHub.ActivityEvent) return;
        var platform = e.Args.GetString("platform");
        lock (_gate)
        {
            if (_disposed) return;
            switch (e.Args.GetString("kind"))
            {
                case nameof(FeedKind.StreamOnline):
                    _online.Add(platform);
                    _streamEnd?.Dispose();
                    _streamEnd = null;
                    break;
                case nameof(FeedKind.StreamOffline):
                    _online.Remove(platform);
                    // A platform can drop for a minute mid-stream. That must not bring a hidden layer back on stream.
                    if (_online.Count == 0) _streamEnd ??= _clock.CreateTimer(_ => EndStream(), null, SessionDataStore.ResetDelay, Timeout.InfiniteTimeSpan);
                    break;
            }
        }
    }

    private void EndStream()
    {
        lock (_gate)
        {
            if (_streamEnd is null || _online.Count != 0) return;
            _streamEnd.Dispose();
            _streamEnd = null;
            Clear();
        }
    }

    private void DesignChanged(Guid id)
    {
        lock (_gate)
        {
            var design = _store.Get(id);
            foreach (var key in _edits.Keys.Where(k => k.Page == id).ToArray())
                if (design is null || !_edits[key].Matches(design, key.Layer)) _edits.Remove(key);
            if (design is null) Stop(id, null);
        }
    }

    private void Clear()
    {
        var pages = _edits.Keys.Select(k => k.Page).Concat(_items.Select(i => i.Page)).Distinct().ToArray();
        _edits.Clear();
        foreach (var item in _items.ToArray()) Finish(item, "Stopped");
        foreach (var id in pages) Changed?.Invoke(id);
    }

    public void Dispose()
    {
        _subscription.Dispose();
        _store.Changed -= DesignChanged;
        lock (_gate)
        {
            _disposed = true;
            _streamEnd?.Dispose();
            Clear();
        }
    }
}
