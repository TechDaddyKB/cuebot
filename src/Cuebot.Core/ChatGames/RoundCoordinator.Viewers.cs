using System.Text.Json.Nodes;
using Cuebot.Core.Users;

namespace Cuebot.Core.ChatGames;

public sealed partial class RoundCoordinator
{
    string IViewerDataStore.Name => "chat games";

    IEnumerable<ViewerHolding> IViewerDataStore.Holdings(string platform)
    {
        lock (_gate)
            return _rounds.Values.SelectMany(r => r.Players.Select(p => p.Bet.Player).Append(r.Target))
                .OfType<ViewerRef>().Where(v => Same(v.Platform, platform))
                .Select(v => new ViewerHolding(v.UserId, v.UserName, true)).ToArray();
    }

    JsonNode? IViewerDataStore.Export(IReadOnlyList<ViewerRef> accounts)
    {
        var bets = new JsonArray();
        lock (_gate)
            foreach (var r in _rounds.Values)
            {
                foreach (var p in r.Players.Where(p => accounts.Any(a => p.Bet.Accounts.Contains(Key(a)))))
                    bets.Add(new JsonObject { ["game"] = r.Game.Name, ["bet"] = p.Bet.Amount, ["currency"] = r.Currency.Name });
                if (r.Target is { } t && accounts.Any(a => Key(a) == Key(t)))
                    bets.Add(new JsonObject { ["challenge"] = r.Game.Name });
            }
        return bets.Count == 0 ? null : bets;
    }

    void IViewerDataStore.Rename(string platform, IReadOnlyDictionary<string, ViewerName> names)
    {
        ViewerRef Rename(ViewerRef v) => Same(platform, v.Platform) && names.TryGetValue(v.UserId, out var name)
            ? v with { UserName = name.Replace(v.UserName) } : v;
        lock (_gate)
        {
            foreach (var r in _rounds.Values)
            {
                if (r.Target is not null) r.Target = Rename(r.Target);
                for (var i = 0; i < r.Players.Count; i++)
                {
                    var p = r.Players[i];
                    r.Players[i] = p with { Bet = p.Bet with { Player = Rename(p.Bet.Player) } };
                }
            }
            foreach (var (key, s) in _speakers.ToList()) _speakers[key] = (Rename(s.Viewer), s.At);
        }
    }

    // The points store moves the refund shares in the same file as the balances first.
    void IViewerDataStore.MoveTo(IReadOnlyList<ViewerMove> moves) =>
        Forget(v => moves.Any(m => m.SourceKey == Key(v)));

    int IViewerDataStore.Forget(Func<ViewerRef, bool> match) => Forget(match);

    private int Forget(Func<ViewerRef, bool> match)
    {
        var gone = new HashSet<string>();
        Change(after =>
        {
            foreach (var (key, s) in _speakers.ToList())
                if (match(s.Viewer)) { gone.Add(key); _speakers.Remove(key); }
            foreach (var r in _rounds.Values.ToList())
            {
                var people = r.Players.Select(p => p.Bet.Player).Append(r.Target).OfType<ViewerRef>()
                    .Concat(r.Players.SelectMany(p => p.Bet.Accounts.Select(k => k.Split(':', 2)).Select(a => new ViewerRef(a[0], a[1], ""))));
                var affected = people.Where(match).Select(Key).ToList();
                if (affected.Count == 0) continue;
                gone.UnionWith(affected);
                Finish(r, after, cancel: true, silent: true);
            }
        });
        return gone.Count;
    }
}
