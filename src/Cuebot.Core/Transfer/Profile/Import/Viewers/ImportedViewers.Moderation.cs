using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Users;

namespace Cuebot.Core.Transfer.Profile.Import;

internal readonly record struct StrikeStamp(int Count, DateTimeOffset Last);
internal sealed record StrikeChange(ViewerRef Who, StrikeStamp Before, StrikeStamp After);

public sealed partial class ImportedViewers
{
    // The public action contains only a link. The viewer IDs stay with the private, erasable viewer data.
    internal bool Welcomes(string platform, string id, Guid welcome) => id.Length > 0 && welcome != Guid.Empty &&
        _state.Welcomes?.GetValueOrDefault(ViewerMove.Key(platform, id)) == welcome;

    /// <summary>
    /// A viewer who waited without an account of their own gets both once the streamer says which account is theirs. What the
    /// source kept for exactly that account goes first.
    /// </summary>
    private void AssignViewers(List<ViewerDecision> decisions, ViewerImportState state, Change change)
    {
        change.After.Welcomes = null;
        var strikes = new Dictionary<string, (ViewerRef Account, int Count)>(StringComparer.Ordinal);
        foreach (var d in decisions.Where(d => d.Fate != ViewerFate.LeftOut).OrderBy(d => d.Fate == ViewerFate.Written && !IsOwn(d.Person.Accounts, d.Accounts[0])))
        {
            var written = d.Fate == ViewerFate.Written ? d.Accounts : [];
            if (d.Person.Welcome is { } welcome && welcome != Guid.Empty)
                foreach (var account in written) (change.After.Welcomes ??= []).TryAdd(KeyOf(account), welcome);
            if (d.Person.Strikes < 0) continue;
            // Linked accounts share the count.
            foreach (var account in d.Person.Accounts.Concat(written).DistinctBy(KeyOf))
            {
                var key = KeyOf(account);
                var count = written.Length > 0 && key == KeyOf(written[0]) ? d.Person.Strikes : 0;
                if (strikes.GetValueOrDefault(key).Count != 0)
                {
                    if (count != 0) change.RepeatedStrikes.Add(d.Person.Id);
                }
                else if (count != 0 || state.Strikes?.ContainsKey(key) == true) strikes[key] = (account, count);
            }
        }
        SetCounts(strikes.Values, state, change);
    }

    private static bool IsOwn(ViewerRef[] accounts, ViewerRef account) => Array.Exists(accounts, a => KeyOf(a) == KeyOf(account));

    private void AssignWaiting(IReadOnlyList<(WaitingEntry Entry, ViewerRef Account)> gifts, ViewerImportState state, Change change)
    {
        if (state.Welcomes is not null) change.After.Welcomes = new(state.Welcomes);
        var strikes = new Dictionary<string, (ViewerRef Account, int Count)>(StringComparer.Ordinal);
        foreach (var (entry, account) in gifts.OrderBy(g => !IsOwn(g.Entry.Accounts, g.Account)))
        {
            var key = KeyOf(account);
            if (entry.Welcome is { } welcome && welcome != Guid.Empty)
            {
                var welcomes = change.After.Welcomes ??= [];
                if (IsOwn(entry.Accounts, account)) welcomes[key] = welcome;
                else welcomes.TryAdd(key, welcome);
            }
            if (entry.Strikes > 0 && !(state.Strikes?.GetValueOrDefault(key).Count > 0)) strikes.TryAdd(key, (account, entry.Strikes));
        }
        SetCounts(strikes.Values, state, change);
    }

    private void SetCounts(IReadOnlyCollection<(ViewerRef Account, int Count)> wanted, ViewerImportState state, Change change)
    {
        if (wanted.Count == 0) return;
        var current = _to.Moderation.StrikeSnapshot();
        var written = change.After.Strikes = new(state.Strikes ?? [], StringComparer.Ordinal);
        var now = _time.GetUtcNow();
        foreach (var (account, count) in wanted)
        {
            var key = KeyOf(account);
            var before = Stamp(current.GetValueOrDefault(key));
            if (before != written.GetValueOrDefault(key))
            {
                change.StrikesKept++;
                change.StrikesKeptFor.Add(key);
                continue;
            }
            if (before.Count == count) continue;
            var after = count == 0 ? default : new StrikeStamp(count, now);
            (change.Record.Strikes ??= []).Add(new(account, before, after));
            written[key] = after;
        }
    }

    private static StrikeStamp Stamp(AutoModStrikes? row) => row is null ? default : new(row.Count, row.Last);

    private bool WriteStrikes(List<StrikeChange> rows) => _to.Moderation.SetStrikes(
        [.. rows.Select(r => new AutoModStrikes
        {
            Platform = r.Who.Platform, UserId = r.Who.UserId, UserName = r.Who.UserName, Count = r.After.Count, Last = r.After.Last,
        })], current => rows.All(r => Stamp(current.GetValueOrDefault(KeyOf(r.Who))) == r.Before));

    /// <summary>What an import and the gifts since then did to each account, as one step. The records stay as they are.</summary>
    private static List<StrikeChange>? WithGifts(List<StrikeChange>? import, ViewerImportState state)
    {
        if (!state.Given.Exists(g => g.Strikes is not null)) return import;
        var all = new Dictionary<string, StrikeChange>(StringComparer.Ordinal);
        foreach (var row in (import ?? []).Concat(state.Given.SelectMany(g => g.Strikes ?? [])))
            all[KeyOf(row.Who)] = all.TryGetValue(KeyOf(row.Who), out var first) ? first with { After = row.After } : row;
        return [.. all.Values];
    }

    private void RestoreStrikes(ViewerImportRecord record, ViewerImportState state, Change change)
    {
        if (record.Strikes is not { Count: > 0 } rows) return;
        var now = _to.Moderation.StrikeSnapshot();
        foreach (var row in rows)
            if (!IsErased(state, row.Who) && Stamp(now.GetValueOrDefault(KeyOf(row.Who))) == row.After)
                (change.Record.Strikes ??= []).Add(new(row.Who, row.After, row.Before));
    }

    private void DescribeStrikes(ViewerImportRecord record, List<string> lost)
    {
        if (WithGifts(record.Strikes, _state) is not { } rows) return;
        var now = _to.Moderation.StrikeSnapshot();
        var kept = rows.Count(r => Stamp(now.GetValueOrDefault(KeyOf(r.Who))) != r.After);
        lost.Add(FormattableString.Invariant($"Strike counts restored: {rows.Count - kept}. Changed or cleared since the import and kept as they are: {kept}."));
    }
}
