using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Points;

/// <summary>A named rank and the balance it needs.</summary>
public sealed record PointsRank(string Name, long Amount);

/// <summary>Where a viewer's balance stands: <paramref name="Rank"/> is null below the first rank, <paramref name="Next"/> at the top.</summary>
public sealed record PointsStanding(string Currency, long Points, PointsRank? Rank, PointsRank? Next)
{
    /// <summary>How much is missing for the next rank; 0 at the top.</summary>
    public long ToNext => Next is null ? 0 : Next.Amount - Points;
}

/// <summary>
/// Named ranks. Nothing is stored per viewer: the rank follows from the balance of the whole wallet, so linked accounts
/// have one rank, and looking it up costs the same with ten viewers as with a hundred thousand.
/// </summary>
public sealed partial class PointsService
{
    /// <summary>A viewer's balance, rank and next rank.</summary>
    /// <exception cref="InvalidOperationException">Unknown currency.</exception>
    public PointsStanding GetRank(string platform, string userId, string? currency = null)
    {
        lock (_gate)
        {
            var c = Resolve(currency);
            return Standing(c, Read(c, platform, userId));
        }
    }

    /// <summary>1-based place of a user's whole wallet on the leaderboard (0 when they have no balance or are hidden from it).</summary>
    public int Rank(string platform, string userId, string? currency = null)
    {
        PointsCurrency c;
        lock (_gate) c = Json.Clone(Resolve(currency));
        var mine = Wallet(platform, userId).Select(a => UserKey(a.Platform, a.UserId)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var groups = _links?.Groups ?? [];
        var groupOf = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < groups.Count; i++)
            foreach (var a in groups[i].Accounts) groupOf[UserKey(a.Platform, a.UserId)] = i;

        var accounts = _vars.ValuesOf(c.VariableName);
        var shared = new long?[groups.Count];
        var saved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // the names linked balances are saved under
        long? own = null;
        foreach (var (p, id, name, value) in accounts)
        {
            var key = UserKey(p, id);
            var points = ToLong(value);
            if (mine.Contains(key)) own = (own ?? 0) + points;
            if (!groupOf.TryGetValue(key, out var group)) continue;
            shared[group] = (shared[group] ?? 0) + points;
            saved[key] = name;
        }
        if (own is not { } balance) return 0;

        // Whether somebody is hidden is only worth asking for those above this viewer, and for the viewer.
        var ahead = 0;
        foreach (var (p, id, name, value) in accounts)
        {
            var key = UserKey(p, id);
            if (mine.Contains(key))
            {
                if (HiddenFromBoard(c, p, id, name)) return 0;
            }
            else if (!groupOf.ContainsKey(key) && ToLong(value) > balance && !HiddenFromBoard(c, p, id, name)) ahead++;
        }
        for (var i = 0; i < groups.Count; i++)
        {
            var isMine = groups[i].Accounts.Any(a => mine.Contains(UserKey(a.Platform, a.UserId)));
            if (!isMine && !(shared[i] > balance)) continue;
            var hidden = groups[i].Accounts.Any(a => HiddenFromBoard(c, a.Platform, a.UserId, a.UserName)
                || saved.TryGetValue(UserKey(a.Platform, a.UserId), out var name) && HiddenFromBoard(c, a.Platform, a.UserId, name));
            if (isMine && hidden) return 0;
            if (!isMine && !hidden) ahead++;
        }
        return ahead + 1;
    }

    /// <summary>For a command's rank rule. No rank yet is below every rank. Null: no such currency or rank.</summary>
    bool? ICommandRanks.Meets(string platform, string userId, string currency, string rank, RankComparison comparison)
    {
        lock (_gate)
        {
            if (Find(currency) is not { } c || c.Ranks?.Find(r => string.Equals(r.Name, rank.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } wanted)
                return null;
            var accounts = _links?.ForAccess(platform, userId) ?? Wallet(platform, userId);
            var has = Standing(c, accounts.Sum(a => ReadOwn(c, a.Platform, a.UserId))).Rank?.Amount ?? -1;
            return comparison switch
            {
                RankComparison.AtLeast => has >= wanted.Amount,
                RankComparison.Equal => has == wanted.Amount,
                RankComparison.AtMost => has <= wanted.Amount,
                _ => null,
            };
        }
    }

    IReadOnlyDictionary<string, object?>? ICommandRanks.Variables(string platform, string userId, string currency)
    {
        if (!CurrencyExists(currency)) return null;
        var args = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        StoreRank(args, GetRank(platform, userId, currency));
        return args;
    }

    /// <summary>rankName, rankAmount, nextRankName, nextRankAmount, pointsToNextRank (empty names and 0 when there is none).</summary>
    public static void StoreRank(IDictionary<string, object?> args, PointsStanding standing)
    {
        args["rankName"] = standing.Rank?.Name ?? "";
        args["rankAmount"] = standing.Rank?.Amount ?? 0;
        args["nextRankName"] = standing.Next?.Name ?? "";
        args["nextRankAmount"] = standing.Next?.Amount ?? 0;
        args["pointsToNextRank"] = standing.ToNext;
    }

    private static PointsStanding Standing(PointsCurrency c, long balance)
    {
        var ranks = c.Ranks;
        if (ranks is null) return new(c.Name, balance, null, null);
        // Sorted by amount: find how many ranks the balance reaches.
        var (low, high) = (0, ranks.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (ranks[middle].Amount <= balance) low = middle + 1;
            else high = middle;
        }
        return new(c.Name, balance, low > 0 ? ranks[low - 1] : null, low < ranks.Count ? ranks[low] : null);
    }

    private readonly Queue<BotEvent> _rankEvents = new();
    private bool _publishingRanks;

    // Capture the rank table and order while holding the balance lock, before a listener can earn more.
    private void QueueRank(PointsChange change, PointsCurrency c)
    {
        if (c.Ranks is null) return;
        var before = Standing(c, change.OldPoints);
        var after = Standing(c, change.NewPoints);
        if (before.Rank == after.Rank) return;
        var args = new Dictionary<string, object?>
        {
            ["platform"] = change.Platform,
            ["userId"] = change.UserId,
            ["user"] = change.UserName,
            ["userName"] = change.UserName,
            ["oldRankName"] = before.Rank?.Name ?? "",
            ["points"] = change.NewPoints,
            ["previousPoints"] = change.OldPoints,
            ["pointsName"] = after.Currency,
            ["currency"] = after.Currency,
            ["pointsFormatted"] = FormatWith(c, change.NewPoints),
        };
        StoreRank(args, after);
        _rankEvents.Enqueue(new BotEvent(change.NewPoints > change.OldPoints ? PointsEvents.RankUp : PointsEvents.RankDown, args));
    }

    // A single publisher drains the queue outside the lock, including rewards added by a rank listener.
    private void PublishRanks()
    {
        if (Monitor.IsEntered(_gate)) return;
        lock (_gate)
        {
            if (_publishingRanks || _rankEvents.Count == 0) return;
            _publishingRanks = true;
        }
        while (true)
        {
            BotEvent next;
            lock (_gate)
            {
                if (_rankEvents.Count == 0)
                {
                    _publishingRanks = false;
                    return;
                }
                next = _rankEvents.Dequeue();
            }
            _bus.Publish(next);
        }
    }

    /// <summary>Unused options go back to null, so they stay out of the file.</summary>
    private static void NormalizeOptions(PointsCurrency c)
    {
        c.Ranks = c.Ranks?.Where(r => r is not null).Select(r => r with { Name = r.Name?.Trim() ?? "" }).OrderBy(r => r.Amount).ToList();
        if (c.Ranks is { Count: 0 }) c.Ranks = null;
        if (c.GroupExtras is { } extras)
        {
            var kept = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            foreach (var (group, amount) in extras)
                if (amount > 0 && !string.IsNullOrWhiteSpace(group)) kept[group.Trim()] = amount;
            c.GroupExtras = kept.Count > 0 ? kept : null;
        }
        c.ActiveMinutes = Math.Max(0, c.ActiveMinutes);
        if (c.Reset is { } reset && (reset.Every == PointsResetEvery.Never || !Enum.IsDefined(reset.Every))) c.Reset = null;
    }

    private static void ValidateRanks(PointsCurrency c)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var amounts = new HashSet<long>();
        foreach (var rank in c.Ranks ?? [])
        {
            if (rank.Name.Length == 0) throw new InvalidOperationException("Every rank needs a name");
            if (rank.Amount < 0) throw new InvalidOperationException($"The rank '{rank.Name}' cannot need less than 0");
            if (!names.Add(rank.Name)) throw new InvalidOperationException($"Two ranks are called '{rank.Name}'");
            if (!amounts.Add(rank.Amount)) throw new InvalidOperationException($"Two ranks need {rank.Amount}; give each its own amount");
        }
    }
}
