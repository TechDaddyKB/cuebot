using Cuebot.Core.Users;

namespace Cuebot.Core.Media;

/// <summary>What media requests keep about viewers: who asked for which video.</summary>
public sealed partial class MediaRequests
{
    string IViewerDataStore.Name => "media requests";

    private IEnumerable<MediaItem> AllItems => Doc.Queue.Concat(Doc.History).Concat(Doc.Current is { } current ? [current] : []);

    /// <summary>A waiting request that was paid for may be refunded, so it is worth keeping someone for.</summary>
    IEnumerable<ViewerHolding> IViewerDataStore.Holdings(string platform)
    {
        lock (_gate)
            return AllItems.Where(i => IsOn(i, platform)).Select(i => new ViewerHolding(i.UserId, i.UserName, i.Cost > 0 && Doc.Queue.Contains(i), Written: i.Time)).ToArray();
    }

    /// <summary>The videos stay; who asked for them goes.</summary>
    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        int count;
        lock (_gate)
        {
            var theirs = AllItems.Where(i => (i.UserId.Length > 0 || i.UserName.Length > 0) && match(new ViewerRef(i.Platform, i.UserId, i.UserName))).ToList();
            count = theirs.Select(i => i.Platform + ":" + i.UserId).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            foreach (var i in theirs) (i.UserId, i.UserName) = ("", "");
            if (count > 0) Save();
        }
        if (count > 0) Publish();
        return count;
    }

    /// <summary>A refund for a waiting request goes to the linked account.</summary>
    void IViewerDataStore.MoveTo(IReadOnlyList<ViewerMove> moves)
    {
        lock (_gate)
        {
            var changed = false;
            var to = moves.ToDictionary(m => m.From.Key, m => m.To);
            foreach (var i in Doc.Queue)
            {
                if (!to.TryGetValue(UserRecord.KeyOf(i.Platform, i.UserId, i.UserName), out var other)) continue;
                (i.Platform, i.UserId, i.UserName) = (other.Platform, other.UserId, other.UserName);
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
            var changed = false;
            foreach (var i in AllItems.Where(i => IsOn(i, platform)))
            {
                if (!names.TryGetValue(i.UserId, out var name)) continue;
                i.UserName = name.Replace(i.UserName);
                changed = true;
            }
            if (changed) Save();
        }
    }

    private static bool IsOn(MediaItem i, string platform) => string.Equals(i.Platform, platform, StringComparison.OrdinalIgnoreCase);
}
