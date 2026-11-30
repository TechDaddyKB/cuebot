namespace Cuebot.Server.Overlays;

/// <summary>How many pages an overlay has open, and when one was last heard from (null: not since Cuebot started).</summary>
public readonly record struct OverlaySighting(int Open, DateTimeOffset? LastHeard);

/// <summary>
/// Which overlays have a page open. Pages say something every 25 seconds, so this needs no checks of its own. In memory,
/// thread-safe.
/// </summary>
public sealed class OverlayPresence(TimeProvider? time = null)
{
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly object _gate = new();
    private readonly Dictionary<Guid, OverlaySighting> _seen = [];

    public OverlaySighting Of(Guid overlayId)
    {
        lock (_gate) return _seen.GetValueOrDefault(overlayId);
    }

    internal void Opened(Guid id) => Set(id, +1);

    internal void Closed(Guid id) => Set(id, -1);

    internal void Heard(Guid id) => Set(id, 0);

    private void Set(Guid id, int change)
    {
        lock (_gate)
        {
            var old = _seen.GetValueOrDefault(id);
            _seen[id] = new OverlaySighting(Math.Max(0, old.Open + change), change < 0 ? old.LastHeard : _time.GetUtcNow());
        }
    }
}
