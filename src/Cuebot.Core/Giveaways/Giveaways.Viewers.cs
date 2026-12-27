using Cuebot.Core.Users;

namespace Cuebot.Core.Giveaways;

/// <summary>What the current (or last) giveaway keeps about viewers.</summary>
public sealed partial class Giveaways
{
    string IViewerDataStore.Name => "giveaway";

    /// <summary>Tickets in a giveaway that still runs are worth keeping someone for.</summary>
    IEnumerable<ViewerHolding> IViewerDataStore.Holdings(string platform)
    {
        lock (_gate)
        {
            if (Doc.Current is not { } run) return [];
            var runs = run.Status is OpenStatus or ClosedStatus;
            return run.Entrants.Values.Concat(run.Winners).Where(e => string.Equals(e.Platform, platform, StringComparison.OrdinalIgnoreCase))
                .Select(e => new ViewerHolding(e.UserId, e.UserName, runs)).ToArray();
        }
    }

    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        int count;
        lock (_gate)
        {
            if (Doc.Current is not { } run) return 0;
            var keys = run.Entrants.Where(e => Matches(e.Value)).Select(e => e.Key).ToArray();
            foreach (var key in keys) run.Entrants.Remove(key);
            count = Math.Max(keys.Length, run.Winners.RemoveAll(Matches));
            if (count > 0) Save();
        }
        if (count > 0) Changed?.Invoke();
        return count;

        bool Matches(GiveawayEntrant e) => match(new ViewerRef(e.Platform, e.UserId, e.UserName));
    }

    /// <summary>Tickets, and with them a refund, go to the linked account.</summary>
    void IViewerDataStore.MoveTo(IReadOnlyList<ViewerMove> moves)
    {
        lock (_gate)
        {
            if (Doc.Current is not { Status: OpenStatus or ClosedStatus } run) return;
            var changed = false;
            var to = moves.ToDictionary(m => m.From.Key, m => m.To);
            foreach (var (key, e) in run.Entrants.ToArray())
            {
                if (!to.TryGetValue(UserRecord.KeyOf(e.Platform, e.UserId, e.UserName), out var other)) continue;
                run.Entrants.Remove(key);
                var otherKey = $"{other.Platform.ToLowerInvariant()}:{other.UserId}";
                if (run.Entrants.TryGetValue(otherKey, out var theirs)) theirs.Tickets += e.Tickets;
                else run.Entrants[otherKey] = new GiveawayEntrant
                {
                    Platform = other.Platform, UserId = other.UserId, UserName = other.UserName, Tickets = e.Tickets, Subscriber = e.Subscriber,
                };
                changed = true;
            }
            if (changed) Save();
            if (_file?.TrySave() is { } error) throw new IOException("Could not save the new refund account.", error);
        }
    }

    void IViewerDataStore.Rename(string platform, IReadOnlyDictionary<string, ViewerName> names)
    {
        lock (_gate)
        {
            if (Doc.Current is not { } run) return;
            var changed = false;
            foreach (var e in run.Entrants.Values.Concat(run.Winners).Where(e => string.Equals(e.Platform, platform, StringComparison.OrdinalIgnoreCase)))
            {
                if (!names.TryGetValue(e.UserId, out var name)) continue;
                e.UserName = name.Replace(e.UserName);
                changed = true;
            }
            if (changed) Save();
        }
    }
}
