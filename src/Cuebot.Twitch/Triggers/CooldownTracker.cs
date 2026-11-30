namespace Cuebot.Twitch.Triggers;

/// <summary>Global and per-user cooldowns for command triggers, keyed by trigger id. Thread-safe.</summary>
internal sealed class CooldownTracker(TimeProvider time)
{
    private const int PruneThreshold = 1000;
    private readonly Dictionary<(Guid Trigger, string User), DateTimeOffset> _readyAt = [];
    private readonly object _gate = new();

    /// <summary>
    /// Returns false while either cooldown is running; otherwise starts both cooldowns and returns true.
    /// </summary>
    public bool TryStart(Guid triggerId, string userId, TimeSpan globalCooldown, TimeSpan userCooldown) =>
        TryStart(triggerId, userId, globalCooldown, userCooldown, commit: true, out _);

    /// <param name="commit">False only asks: no cooldown starts.</param>
    /// <param name="heldBack">Which cooldown is running and how long it has left; null when none is.</param>
    public bool TryStart(Guid triggerId, string userId, TimeSpan globalCooldown, TimeSpan userCooldown, bool commit, out string? heldBack)
    {
        var globalKey = (triggerId, "");
        var userKey = (triggerId, "user:" + userId);
        lock (_gate)
        {
            var now = time.GetUtcNow();
            heldBack = Left(globalKey, now) is { } global ? $"The global cooldown has {global} left."
                : Left(userKey, now) is { } user ? $"This viewer's cooldown has {user} left."
                : null;
            if (heldBack is not null) return false;
            if (!commit) return true;

            if (globalCooldown > TimeSpan.Zero) _readyAt[globalKey] = now + globalCooldown;
            if (userCooldown > TimeSpan.Zero) _readyAt[userKey] = now + userCooldown;
            if (_readyAt.Count > PruneThreshold) Prune(now);
            return true;
        }
    }

    private string? Left((Guid, string) key, DateTimeOffset now) =>
        _readyAt.TryGetValue(key, out var readyAt) && now < readyAt ? $"{Math.Ceiling((readyAt - now).TotalSeconds):0} s" : null;

    private void Prune(DateTimeOffset now)
    {
        foreach (var key in _readyAt.Where(p => p.Value <= now).Select(p => p.Key).ToArray()) _readyAt.Remove(key);
    }
}
