using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Points;

/// <summary>What points keep about viewers besides the balances (those are user variables).</summary>
public sealed partial class PointsService
{
    string IViewerDataStore.Name => "points settings";

    /// <summary>A viewer's own multiplier, set by the streamer.</summary>
    IEnumerable<ViewerHolding> IViewerDataStore.Holdings(string platform)
    {
        var prefix = UserVariables.NormalizePlatform(platform) + ":";
        lock (_gate)
            return All(_settings).SelectMany(c => c.UserMultipliers.Keys).Where(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Select(k => new ViewerHolding(k[prefix.Length..], "", true)).ToArray();
    }

    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        lock (_gate)
        {
            var gone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var c in All(_settings))
                foreach (var key in c.UserMultipliers.Keys.Where(Matches).ToArray())
                {
                    c.UserMultipliers.Remove(key);
                    gone.Add(key);
                }
            if (gone.Count > 0) _file?.ScheduleSave();
            foreach (var key in _tiers.Keys.Where(Matches).ToArray()) _tiers.Remove(key);
            foreach (var key in _lastMessagePay.Keys.Where(k => Matches(k[(k.IndexOf(':') + 1)..])).ToArray()) _lastMessagePay.Remove(key);
            return gone.Count;
        }

        bool Matches(string key) => key.IndexOf(':') is var colon and > 0 && match(new ViewerRef(key[..colon], key[(colon + 1)..], ""));
    }

    /// <summary>
    /// Each currency's share goes to the linked account, so the wallet they had together stays the same to the point: no
    /// maximum is applied and no "threshold reached" runs. Written to disk at once, before the account is erased.
    /// </summary>
    void IViewerDataStore.MoveTo(IReadOnlyList<ViewerMove> moves)
    {
        if (_links is null) throw new InvalidOperationException("Cannot verify the points links.");
        Action raise;
        lock (_gate)
        {
            raise = _vars.Locked(() => _links.WhileLinked(moves, () =>
            {
                var writes = new List<(string Platform, string Id, string? User, string Name, long Value)>();
                foreach (var group in moves.GroupBy(m => (m.To.Platform, m.To.UserId)))
                {
                    var to = group.First().To;
                    foreach (var c in All(_settings))
                    {
                        var share = group.Sum(m => ReadOwn(c, m.From.Platform, m.From.UserId));
                        if (share == 0 && !group.Any(m => _vars.Held(m.From.Platform, m.From.UserId, c.VariableName) > 0)) continue;
                        writes.Add((to.Platform, to.UserId, to.UserName, c.VariableName, checked(ReadOwn(c, to.Platform, to.UserId) + share)));
                    }
                }
                return _vars.MoveBalances(writes, moves);
            }));
        }
        _vars.FlushChecked();
        raise();
    }
}
