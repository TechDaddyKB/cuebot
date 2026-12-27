namespace Cuebot.Core.Commands;

/// <summary>Local timers belong to a rule position. Group timers share a name, in any case, across commands.</summary>
internal readonly record struct CommandTimer(string Key, string? Person, TimeSpan Duration)
{
    public static CommandTimer For(Guid command, int index, CommandRequirement rule, string person)
    {
        var group = rule.Cooldown is CommandCooldown.Group or CommandCooldown.PersonInGroup;
        var individual = rule.Cooldown is CommandCooldown.Person or CommandCooldown.PersonInGroup;
        var key = group ? "group:" + rule.Name?.Trim().ToUpperInvariant() : $"rule:{command}:{ChatArgs.Invariant(index)}";
        return new(key, individual ? person : null, TimeSpan.FromSeconds(rule.Seconds));
    }

    public (string, string) Slot => (Key, Person is null ? "" : "user:" + Person);
}

public sealed partial class CooldownTracker
{
    // Keep checks, the points transaction and starting timers together, even with a simultaneous script edit.
    internal T Locked<T>(Func<T> action)
    {
        lock (_gate) return action();
    }

    internal TimeSpan Remaining(CommandTimer timer)
    {
        lock (_gate) return Remaining(timer.Slot, _time.GetUtcNow());
    }

    /// <summary>Caller holds the admission lock and has checked every timer. Undo only this admission's timers.</summary>
    internal Action StartChecked(IEnumerable<CommandTimer> timers)
    {
        var now = _time.GetUtcNow();
        var started = new Dictionary<(string, string), DateTimeOffset>();
        foreach (var timer in timers)
        {
            if (timer.Duration <= TimeSpan.Zero) continue;
            var end = now + timer.Duration;
            if (started.TryGetValue(timer.Slot, out var current) && current >= end) continue;
            started[timer.Slot] = _readyAt[timer.Slot] = end;
        }
        if (_readyAt.Count > PruneThreshold) Prune(now);
        return () =>
        {
            lock (_gate)
                foreach (var (slot, end) in started)
                    if (_readyAt.GetValueOrDefault(slot) == end) _readyAt.Remove(slot);
        };
    }
}
