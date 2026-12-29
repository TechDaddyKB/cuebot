using System.Globalization;
using Cuebot.Core.Rewards;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>What Streamer.bot keeps about one reward; null is what it does not say.</summary>
public sealed class StreamerBotReward
{
    public string? Group { get; set; }
    public bool? PersistCounter { get; set; }
    public bool? PersistUserCounter { get; set; }
    public int? Counter { get; set; }

    /// <summary>User id → redemptions.</summary>
    public Dictionary<string, int> UserCounters { get; } = new(StringComparer.Ordinal);
}

/// <summary>
/// The reward counters, groups and "keep between streams" settings of a Streamer.bot folder, for the platforms that have rewards
/// (Twitch, Kick). It changes only what Cuebot keeps about a reward, never the reward on the platform.
/// </summary>
public static class StreamerBotRewards
{
    /// <summary>The count tables of a database ("rewardRedemptionCounts", "rewardRedemptionUserCounts") and the settings in <paramref name="known"/>.</summary>
    /// <param name="bad">Count records without a reward, a viewer or a usable number.</param>
    public static Dictionary<string, StreamerBotReward> Read(StreamerBotSource source, string database,
        IEnumerable<(string? Id, string? Group, bool? PersistCounter, bool? PersistUserCounter)> known, out int bad)
    {
        bad = 0;
        var rewards = new Dictionary<string, StreamerBotReward>(StringComparer.Ordinal);
        foreach (var (id, group, counter, userCounter) in known)
        {
            if (string.IsNullOrWhiteSpace(id)) continue;
            var reward = Of(id);
            (reward.Group, reward.PersistCounter, reward.PersistUserCounter) = (string.IsNullOrWhiteSpace(group) ? null : group.Trim(), counter, userCounter);
        }
        foreach (var row in source.Table(database, "rewardRedemptionCounts"))
            if (row.Text("_id") is { Length: > 0 } id && Count(row) is { } count) Of(id).Counter = count;
            else bad++;
        foreach (var row in source.Table(database, "rewardRedemptionUserCounts"))
            if (row.Text("rewardId") is { Length: > 0 } id && row.Text("userId") is { Length: > 0 } user && Count(row) is { } count) Of(id).UserCounters[user] = count;
            else bad++;
        return rewards;

        StreamerBotReward Of(string id) => rewards.TryGetValue(id, out var reward) ? reward : rewards[id] = new StreamerBotReward();
        static int? Count(SbRow row) => row.Number("count") is >= 0 and <= int.MaxValue and var n && row["count"] is not null ? (int)n : null;
    }

    /// <param name="locked">Runs its argument on Cuebot's states of the platform, under their lock.</param>
    /// <param name="save">Saves them now; returns why it failed, or null.</param>
    public static StreamerBotPartPlan Plan<T>(string platform, Dictionary<string, StreamerBotReward> rewards, int bad, IEnumerable<string> notes, IReadOnlyList<string> toDo,
        Action<Action<Dictionary<string, T>>> locked, Func<Exception?> save) where T : RewardState, new()
    {
        var clashes = 0;
        locked(states => clashes = rewards.Count(r => Merge(states.GetValueOrDefault(r.Key), r.Value, false).Clash));
        var parts = new List<string>();
        Say(rewards.Values.Count(r => r.Group is not null), "group");
        Say(rewards.Values.Count(r => r.Counter is not null), "count");
        Say(rewards.Values.Sum(r => r.UserCounters.Count), "count of a single viewer", "counts of single viewers");
        var all = new List<string>(notes);
        if (rewards.Values.Any(r => r is { PersistCounter: false, Counter: > 0 } || r is { PersistUserCounter: false, UserCounters.Count: > 0 }))
            all.Add("Counts that Streamer.bot does not keep between streams start at 0 again when you go live, as they did there.");
        if (bad > 0) all.Add(string.Create(CultureInfo.InvariantCulture, $"{bad:N0} reward {(bad == 1 ? "count is" : "counts are")} damaged and {(bad == 1 ? "stays" : "stay")} out."));
        return new StreamerBotPartPlan
        {
            Title = platform + " rewards",
            Text = string.Create(CultureInfo.InvariantCulture, $"{rewards.Count:N0} {(rewards.Count == 1 ? "reward" : "rewards")}: ")
                   + (parts.Count > 0 ? string.Join(", ", parts) + ", and which counts are kept between streams." : "which counts are kept between streams. There are no groups or counts."),
            Clashes = clashes,
            Notes = all,
            Write = write => Task.FromResult(Apply(platform, rewards, write.Replace, toDo, locked, save)),
        };

        void Say(int count, string one, string? many = null)
        {
            if (count > 0) parts.Add(string.Create(CultureInfo.InvariantCulture, $"{count:N0} {(count == 1 ? one : many ?? one + "s")}"));
        }
    }

    private static StreamerBotPartDone Apply<T>(string platform, Dictionary<string, StreamerBotReward> rewards, bool replace, IReadOnlyList<string> toDo,
        Action<Action<Dictionary<string, T>>> locked, Func<Exception?> save) where T : RewardState, new()
    {
        var before = new Dictionary<string, T?>(StringComparer.Ordinal);
        int kept = 0;
        locked(states =>
        {
            foreach (var (id, reward) in rewards)
            {
                var now = states.GetValueOrDefault(id);
                var (after, clash, changed) = Merge(now, reward, replace);
                if (clash && !replace) kept++;
                if (!changed) continue;
                before[id] = now;
                states[id] = after;
            }
        });
        try
        {
            if (before.Count > 0 && save() is { } error) throw new IOException($"Could not save the {platform} rewards.", error);
        }
        catch
        {
            PutBack();
            save();
            throw;
        }
        var lines = new List<string> { string.Create(CultureInfo.InvariantCulture, $"{platform} rewards: {before.Count:N0} updated in Cuebot, {rewards.Count - before.Count:N0} already as they should be.") };
        if (kept > 0) lines.Add(string.Create(CultureInfo.InvariantCulture, $"{platform} rewards: {kept:N0} had something else in Cuebot, and that was kept."));
        return new StreamerBotPartDone(lines, () =>
        {
            PutBack();
            return before.Count > 0 && save() is { } error ? throw new IOException($"Could not put the {platform} rewards back.", error) : Task.CompletedTask;
        }, toDo);

        void PutBack() => locked(states =>
        {
            foreach (var (id, old) in before)
                if (old is null) states.Remove(id);
                else states[id] = old;
        });
    }

    // Zero, no group and "do not keep" are what a reward nobody touched has, so filling them in is no clash. The state it is given stays as it is.
    private static (T After, bool Clash, bool Changed) Merge<T>(T? now, StreamerBotReward from, bool replace) where T : RewardState, new()
    {
        var after = new T
        {
            Group = now?.Group ?? "", PersistCounter = now?.PersistCounter ?? false, PersistUserCounter = now?.PersistUserCounter ?? false, Counter = now?.Counter ?? 0,
            UserCounters = now is null ? new(StringComparer.Ordinal) : new(now.UserCounters, StringComparer.Ordinal),
        };
        var unset = after is { Group.Length: 0, PersistCounter: false, PersistUserCounter: false };
        bool clash = false, changed = false;
        if (from.Group is { } group && Take(after.Group == group, after.Group.Length == 0)) after.Group = group;
        if (from.PersistCounter is { } keep && Take(after.PersistCounter == keep, unset)) after.PersistCounter = keep;
        if (from.PersistUserCounter is { } keepUsers && Take(after.PersistUserCounter == keepUsers, unset)) after.PersistUserCounter = keepUsers;
        if (from.Counter is { } count && Take(after.Counter == count, after.Counter == 0)) after.Counter = count;
        foreach (var (user, times) in from.UserCounters)
            if (Take(after.UserCounters.GetValueOrDefault(user) == times, after.UserCounters.GetValueOrDefault(user) == 0)) after.UserCounters[user] = times;
        return (after, clash, changed);

        bool Take(bool same, bool empty)
        {
            if (same) return false;
            clash |= !empty;
            var take = empty || replace;
            changed |= take;
            return take;
        }
    }
}
