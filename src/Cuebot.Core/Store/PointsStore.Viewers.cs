using Cuebot.Core.Users;

namespace Cuebot.Core.Store;

/// <summary>What the store keeps about viewers: who bought something, and what they wrote with it.</summary>
public sealed partial class PointsStore
{
    string IViewerDataStore.Name => "store purchases";

    /// <summary>A purchase that still waits may be refunded, so it is worth keeping someone for; the history is not.</summary>
    IEnumerable<ViewerHolding> IViewerDataStore.Holdings(string platform)
    {
        lock (_gate)
            return Doc.Pending.Select(r => (r, Waits: true)).Concat(Doc.History.Select(r => (r, Waits: false)))
                .Where(x => IsOn(x.r, platform)).Select(x => new ViewerHolding(x.r.UserId, x.r.UserName, x.Waits, Written: x.r.Time)).ToArray();
    }

    /// <summary>The purchase stays (what and when); who bought it and what they wrote go.</summary>
    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        int count;
        lock (_gate)
        {
            var theirs = Doc.Pending.Concat(Doc.History).Where(r => (r.UserId.Length > 0 || r.UserName.Length > 0)
                && match(new ViewerRef(r.Platform, r.UserId, r.UserName))).ToList();
            count = theirs.Select(r => r.Platform + ":" + r.UserId).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            foreach (var r in theirs) (r.UserId, r.UserName, r.Input) = ("", "", "");
            foreach (var key in _lastByUser.Keys.Where(k => k.Split(':', 3) is [_, var p, var id] && match(new ViewerRef(p, id, ""))).ToArray()) _lastByUser.Remove(key);
            if (count > 0) Save();
        }
        if (count > 0) Changed?.Invoke();
        return count;
    }

    /// <summary>A refund for a waiting purchase goes to the linked account.</summary>
    void IViewerDataStore.MoveTo(IReadOnlyList<ViewerMove> moves)
    {
        lock (_gate)
        {
            var changed = false;
            var to = moves.ToDictionary(m => m.From.Key, m => m.To);
            var theirs = Doc.Pending.Where(r => to.ContainsKey(UserRecord.KeyOf(r.Platform, r.UserId, r.UserName))).ToList();
            foreach (var r in theirs)
            {
                changed = true;
                r.Input = "";
                var other = to[UserRecord.KeyOf(r.Platform, r.UserId, r.UserName)];
                (r.Platform, r.UserId, r.UserName) = (other.Platform, other.UserId, other.UserName);
            }
            if (changed) Save();
            if (_file?.TrySave() is { } error) throw new IOException("Could not save the new refund account.", error);
        }
    }

    void IViewerDataStore.Rename(string platform, IReadOnlyDictionary<string, ViewerName> names)
    {
        lock (_gate)
        {
            var changed = false;
            foreach (var r in Doc.Pending.Concat(Doc.History).Where(r => IsOn(r, platform)))
            {
                if (!names.TryGetValue(r.UserId, out var name)) continue;
                r.UserName = name.Replace(r.UserName);
                changed = true;
            }
            if (changed) Save();
        }
    }

    private static bool IsOn(StoreRedemption r, string platform) => string.Equals(r.Platform, platform, StringComparison.OrdinalIgnoreCase);
}
