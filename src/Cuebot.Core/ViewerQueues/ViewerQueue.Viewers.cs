using System.Text.Json.Nodes;
using Cuebot.Core.Users;

namespace Cuebot.Core.ViewerQueues;

/// <summary>What the queue keeps about viewers: forgetting, linked accounts, names and the copy a viewer can ask for.</summary>
public sealed partial class ViewerQueue
{
    string IViewerDataStore.Name => "viewer queue";

    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        int count;
        lock (_gate)
        {
            count = _data.Viewers.RemoveAll(v => match(v.Ref) || v.DisplayName.Length > 0 && match(new(v.Platform, v.UserId, v.DisplayName)));
            if (count == 0) return 0;
            Save();
            if (_file?.TrySave() is { } error) throw new IOException("Could not save the viewer queue.", error);
        }
        Tell();
        return count;
    }

    IEnumerable<ViewerHolding> IViewerDataStore.Holdings(string platform)
    {
        lock (_gate)
            return _data.Viewers.Where(v => Same(v.Platform, platform))
                .Select(v => new ViewerHolding(v.UserId, v.UserName, true, Written: v.JoinedAt) { OtherName = v.DisplayName }).ToArray();
    }

    /// <summary>The place goes to the linked account, unless that one has its own.</summary>
    void IViewerDataStore.MoveTo(IReadOnlyList<ViewerMove> moves)
    {
        lock (_gate)
        {
            var changed = false;
            foreach (var (from, to) in moves)
            {
                var at = _data.Viewers.FindIndex(v => v.Key == ViewerMove.Key(from.Platform, from.UserId));
                if (at < 0) continue;
                changed = true;
                var place = _data.Viewers[at];
                var target = QueuedViewer.Of(to.Platform, to.UserId, to.UserName);
                if (_data.Viewers.Exists(v => v.Key == target.Key))
                {
                    _data.Viewers.RemoveAt(at);
                    continue;
                }
                (target.Id, target.Roles, target.Input, target.Front, target.JoinedAt) = (place.Id, place.Roles, place.Input, place.Front, place.JoinedAt);
                _data.Viewers[at] = target;
            }
            if (!changed) return;
            Save();
            if (_file?.TrySave() is { } error) throw new IOException("Could not save the viewer queue.", error);
        }
        Tell();
    }

    void IViewerDataStore.Rename(string platform, IReadOnlyDictionary<string, ViewerName> names)
    {
        lock (_gate)
        {
            var changed = false;
            foreach (var v in _data.Viewers.Where(v => Same(v.Platform, platform)))
            {
                if (!names.TryGetValue(v.UserId, out var name)) continue;
                var (login, shown) = (name.Replace(v.UserName).TrimStart('@'), v.DisplayName.Length > 0 ? name.Replace(v.DisplayName) : "");
                if (login == v.UserName && shown == v.DisplayName) continue;
                (v.UserName, v.DisplayName, changed) = (login, shown, true);
            }
            if (!changed) return;
            Save();
        }
        Tell();
    }

    JsonNode? IViewerDataStore.Export(IReadOnlyList<ViewerRef> accounts)
    {
        lock (_gate)
        {
            var rows = _data.Viewers.Select((v, i) => (Viewer: v, Position: i + 1))
                .Where(r => accounts.Any(a => ViewerData.Same(r.Viewer.Ref, a.Platform, a.UserId, a.UserName)))
                .Select(r => (JsonNode)new JsonObject
                {
                    ["platform"] = r.Viewer.Platform, ["userId"] = r.Viewer.UserId, ["userName"] = r.Viewer.UserName, ["displayName"] = r.Viewer.DisplayName,
                    ["position"] = r.Position, ["roles"] = r.Viewer.Roles.ToString(), ["input"] = r.Viewer.Input ?? "", ["joined"] = r.Viewer.JoinedAt.ToString("O"),
                }).ToArray();
            return rows.Length == 0 ? null : new JsonArray(rows);
        }
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
