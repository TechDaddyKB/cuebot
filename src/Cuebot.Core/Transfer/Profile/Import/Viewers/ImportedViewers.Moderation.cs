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

    private void AssignViewers(List<ViewerDecision> decisions, ViewerImportState state, Change change)
    {
        change.After.Welcomes = null;
        var strikes = new List<(ViewerRef, int)>();
        foreach (var d in decisions)
        {
            if (d.Fate == ViewerFate.LeftOut) continue;
            if (d.Fate == ViewerFate.Written && d.Person.Welcome is { } welcome && welcome != Guid.Empty)
                foreach (var account in d.Accounts)
                    if (d.Person.Accounts.Any(a => KeyOf(a) == KeyOf(account)))
                        (change.After.Welcomes ??= [])[KeyOf(account)] = welcome;
            // Linked accounts share the count. A manual match for points cannot transfer strikes from a different ID.
            if (d.Person.Strikes < 0) continue;
            foreach (var account in d.Person.Accounts)
            {
                var count = d.Fate == ViewerFate.Written && KeyOf(account) == KeyOf(d.Accounts[0]) ? d.Person.Strikes : 0;
                if (count != 0 || state.Strikes?.ContainsKey(KeyOf(account)) == true) strikes.Add((account, count));
            }
        }
        SetCounts(strikes, state, change);
    }

    private void AssignWaiting(IReadOnlyList<(WaitingEntry Entry, ViewerRef Account)> gifts, ViewerImportState state, Change change)
    {
        if (state.Welcomes is not null) change.After.Welcomes = new(state.Welcomes);
        var strikes = new List<(ViewerRef, int)>();
        foreach (var (entry, account) in gifts)
        {
            if (!entry.Accounts.Any(a => KeyOf(a) == KeyOf(account))) continue;
            if (entry.Welcome is { } welcome && welcome != Guid.Empty) (change.After.Welcomes ??= [])[KeyOf(account)] = welcome;
            if (entry.Strikes > 0) strikes.Add((account, entry.Strikes));
        }
        SetCounts(strikes, state, change);
    }

    private void SetCounts(List<(ViewerRef Account, int Count)> wanted, ViewerImportState state, Change change)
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
            Platform = r.Who.Platform, UserId = r.Who.UserId, Count = r.After.Count, Last = r.After.Last,
        })], current => rows.All(r => Stamp(current.GetValueOrDefault(KeyOf(r.Who))) == r.Before));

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
        if (record.Strikes is null && !_state.Given.Any(g => g.Strikes is not null)) return;
        var now = _to.Moderation.StrikeSnapshot();
        var rows = (record.Strikes ?? []).Concat(_state.Given.SelectMany(g => g.Strikes ?? [])).ToArray();
        var kept = rows.Count(r => Stamp(now.GetValueOrDefault(KeyOf(r.Who))) != r.After);
        lost.Add(FormattableString.Invariant($"Strike counts restored: {rows.Length - kept}. Changed or cleared since the import and kept as they are: {kept}."));
    }
}
