using Cuebot.Core.Chat;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Points;

internal sealed record GameBet(ViewerRef Player, long Amount, string[] Accounts, OpenStake[] Shares);

public sealed partial class PointsService
{
    // Same lock order as command charges and viewer moves. Do not publish while staging balances.
    internal T WithGameLock<T>(Func<T> play)
    {
        lock (_gate) return _vars.WithBetLock(() => _links is null ? play() : _links.Locked(play));
    }

    private long AvailableLimit(PointsCurrency c, IReadOnlyList<LinkedAccount> wallet)
    {
        var max = c.MaxBalance > 0 ? c.MaxBalance : long.MaxValue;
        var held = wallet.Sum(a => (decimal)_vars.Held(a.Platform, a.UserId, c.VariableName));
        return (long)Math.Max(0, max - held);
    }

    internal bool GameAllowed(PointsCurrency currency, ViewerRef player)
    {
        foreach (var account in Wallet(player.Platform, player.UserId))
        {
            var known = _users?.Names(account.Platform, account.UserId);
            if (known is { IsBotAccount: true } || known?.Roles.HasFlag(ChatRoles.Broadcaster) == true) return false;
            foreach (var name in new[] { player.UserName, account.UserName, known?.UserName, known?.DisplayName })
                if (IsIgnored(currency.KnownBots, name) || IsIgnored(currency.IgnoredUsers, name)) return false;
        }
        return true;
    }

    // Called under WithGameLock. A bet can draw on several accounts. Remember exactly which ones paid.
    internal GameBet PlanBet(Guid round, PointsCurrency currency, ViewerRef player, long amount)
    {
        var wallet = Wallet(player.Platform, player.UserId);
        var balance = wallet.Sum(a => (decimal)ReadOwn(currency, a.Platform, a.UserId));
        if (balance > AvailableLimit(currency, wallet) || wallet.Any(a => ReadOwn(currency, a.Platform, a.UserId) < 0))
            throw new InvalidOperationException("Check this balance and the highest balance allowed.");
        if (amount < 1 || amount > balance) throw new InvalidOperationException("There aren't enough points for that bet.");
        var shares = new List<OpenStake>();
        var left = amount;
        foreach (var a in wallet)
        {
            var take = Math.Min(left, ReadOwn(currency, a.Platform, a.UserId));
            if (take > 0) shares.Add(new(round, a.Platform, a.UserId, currency.VariableName, take)
            {
                Limit = currency.MaxBalance > 0 ? currency.MaxBalance : long.MaxValue,
            });
            left -= take;
            if (left == 0) break;
        }
        return new(player, amount, wallet.Select(a => a.Key).Order(StringComparer.Ordinal).ToArray(), [.. shares]);
    }

    internal bool HasShares(GameBet bet) => bet.Shares.All(_vars.Bets.Contains);

    internal bool Intact(GameBet bet) => HasShares(bet) &&
        Wallet(bet.Player.Platform, bet.Player.UserId).Select(a => a.Key).Order(StringComparer.Ordinal).SequenceEqual(bet.Accounts);

    internal bool AlreadyPlayed(string key) => _vars.AlreadyPlayed(key);

    internal Action TakeBets(PointsCurrency currency, IReadOnlyList<GameBet> bets, string messageKey, bool save)
    {
        var shares = bets.SelectMany(b => b.Shares).ToList();
        var changes = bets.Select(b =>
        {
            var p = b.Player;
            var old = Read(currency, p.Platform, p.UserId);
            return new PointsChange(p.Platform, p.UserId, p.UserName, old, old - b.Amount, "chat game", currency.Name);
        }).ToList();
        var writes = shares.Select(s => (s.Platform, s.Id,
            bets.FirstOrDefault(b => b.Player.Platform == s.Platform && b.Player.UserId == s.Id)?.Player.UserName,
            s.Variable, ReadOwn(currency, s.Platform, s.Id) - s.Amount)).ToList();
        return Commit(currency, changes, _vars.CommitBets([.. _vars.Bets, .. shares], writes, messageKey, save));
    }

    // Return null if a transfer won't fit. The coordinator then returns both stakes instead of destroying the excess.
    internal Action? PayBets(Guid round, PointsCurrency currency, IReadOnlyList<(GameBet Bet, decimal Gross)> results,
        bool transfer, List<PointsChange> changes)
    {
        var writes = new List<(string, string, string?, string, long)>();
        foreach (var (bet, gross) in results)
        {
            var p = bet.Player;
            var wallet = Wallet(p.Platform, p.UserId);
            var old = Read(currency, p.Platform, p.UserId);
            var room = (decimal)AvailableLimit(currency, wallet) + bet.Amount - old;
            if (room < 0 || transfer && gross > room) return null;
            var paid = (long)Math.Min(room, gross);
            // A protected player in a failed Steal keeps each original share, even across links.
            if (paid == bet.Amount)
                foreach (var s in bet.Shares)
                    writes.Add((s.Platform, s.Id, null, s.Variable, checked(ReadOwn(currency, s.Platform, s.Id) + s.Amount)));
            else if (paid > 0)
                writes.Add((p.Platform, p.UserId, p.UserName, currency.VariableName, checked(ReadOwn(currency, p.Platform, p.UserId) + paid)));
            changes.Add(new(p.Platform, p.UserId, p.UserName, old, old + paid, "chat game result", currency.Name));
        }
        return Commit(currency, changes, _vars.CommitBets(_vars.Bets.Where(b => b.Round != round).ToList(), writes));
    }

    internal Action ReturnBets(Guid round, PointsCurrency currency)
    {
        var writes = _vars.Bets.Where(b => b.Round == round).GroupBy(b => (b.Platform, b.Id, b.Variable))
            .Select(g => (g.Key.Platform, g.Key.Id, (string?)null, g.Key.Variable,
                checked(ToLong(_vars.Get(g.Key.Platform, g.Key.Id, g.Key.Variable)) + g.Sum(b => b.Amount)))).ToList();
        if (writes.Count == 0) return () => { };
        var changes = new List<PointsChange>();
        foreach (var group in writes.GroupBy(w => Wallet(w.Platform, w.Id).Select(a => a.Key).Min(StringComparer.Ordinal)))
        {
            var first = group.First();
            var wallet = Wallet(first.Platform, first.Id);
            var old = wallet.Sum(a => (decimal)ReadOwn(currency, a.Platform, a.UserId));
            var amount = group.Sum(w => (decimal)w.Item5 - ReadOwn(currency, w.Platform, w.Id));
            // Even if a new link pushed the combined total past Int64, each original share still fits.
            if (old + amount <= long.MaxValue && old >= 0)
                changes.Add(new(first.Platform, first.Id, _users?.Names(first.Platform, first.Id)?.UserName ?? first.Id,
                    (long)old, (long)(old + amount), "chat game refund", currency.Name));
        }
        return Commit(currency, changes, _vars.CommitBets(_vars.Bets.Where(b => b.Round != round).ToList(), writes));
    }

    private Action Commit(PointsCurrency currency, List<PointsChange> changes, Action notify) => () =>
    {
        try { notify(); }
        catch (Exception ex) { _log.Error("Points", "A balance listener failed", ex); }
        foreach (var change in changes)
        {
            try
            {
                lock (_gate) QueueRank(change, currency);
                Publish(change, currency);
            }
            catch (Exception ex) { _log.Error("Points", "A game points listener failed", ex); }
        }
    };
}
