using System.Security.Cryptography;
using System.Text;
using Cuebot.Core.Points;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.Profile.Import;

public sealed partial class ImportedViewers
{
    /// <summary>Everything one write does: what it puts in place, the record to go back, and the state afterwards.</summary>
    private sealed class Change
    {
        public required ViewerImportRecord Record { get; init; }
        public required ViewerImportState After { get; set; }
        public List<VariableExchange> Values { get; } = [];
        public List<(string Key, WatchTimeEntry? Before, WatchTimeEntry? After)> Minutes { get; } = [];
        public Dictionary<string, AccountLinkGroup?> Links { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, ViewerNote?> Notes { get; } = new(StringComparer.Ordinal);
        public GroupDefinition? Group { get; set; }

        /// <summary>Watch time has to leave the group out (true) or not any more (false).</summary>
        public bool? LeaveOut { get; set; }

        /// <summary>YouTube viewers who are written, and when they were last active.</summary>
        public List<(string ChannelId, DateTimeOffset? LastActive)> YouTube { get; } = [];

        public int LinksMade { get; set; }
        public int LinksKept { get; set; }
        public int NotesMade { get; set; }
        public int NotesKept { get; set; }

        /// <summary>Accounts whose numbers changed in Cuebot since the last import, and are set again.</summary>
        public int Dropped { get; set; }
        public int StrikesKept { get; set; }

        /// <summary>The accounts whose strikes the streamer changed, and which person of the source stands for an account.</summary>
        public HashSet<string> StrikesKeptFor { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, Guid> StrikesFrom { get; } = new(StringComparer.Ordinal);

        public bool IsEmpty => Record.Strikes is null && Values.Count == 0 && Minutes.Count == 0 && Links.Count == 0 && Notes.Count == 0 && Record.Group is null && LeaveOut is null;

        public IReadOnlyCollection<string> Variables => [.. Record.Variables.Concat(Values.Select(v => v.Name)).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The balances and minutes to write, account by account, with what was there.</summary>
    private sealed class Numbers(ImportedViewers owner, IReadOnlyList<string?> variables, Change change)
    {
        private readonly Dictionary<string, StoredVariable>[] _values = [.. variables.Select(v => v is null ? [] : owner._to.Variables.ExactValues(v))];
        private readonly DateTimeOffset _now = owner._time.GetUtcNow();
        private readonly int[] _at = [.. variables.Select(v => v is null ? -1 : At(change.Record, v))];

        public Dictionary<string, WatchTimeEntry> Minutes { get; } = owner._to.Watch.ExactMinutes();
        public Dictionary<string, StoredVariable> Values(int currency) => _values[currency];
        public long Now(int currency, string key) => Points(_values[currency].GetValueOrDefault(key));

        private static int At(ViewerImportRecord record, string variable)
        {
            record.Variables.Add(variable);
            return record.Variables.Count - 1;
        }

        /// <summary>Null leaves the number as it is.</summary>
        public void Set(ViewerRef who, Func<int, long?> points, long? minutes)
        {
            var key = KeyOf(who);
            List<int>? at = null;
            List<StoredVariable?>? before = null;
            for (var i = 0; i < _values.Length; i++)
            {
                if (_at[i] < 0 || points(i) is not { } wanted) continue;
                var now = _values[i].GetValueOrDefault(key);
                if (now is null ? wanted == 0 : now.Value is long same && same == wanted) continue;
                change.Values.Add(new(who.Platform, who.UserId, who.UserName, variables[i]!, now, new(wanted, true, _now)));
                (at ??= []).Add(_at[i]);
                (before ??= []).Add(now);
            }
            var entry = Minutes.GetValueOrDefault(key);
            var moves = minutes is { } wantedMinutes && wantedMinutes != (entry?.Minutes ?? 0);
            if (moves) change.Minutes.Add((key, entry, (entry ?? new(who.Platform, who.UserId, who.UserName, 0, _now)) with { Minutes = minutes!.Value, Updated = _now }));
            if (at is null && !moves) return;
            change.Record.Rows.Add(new() { Platform = who.Platform, UserId = who.UserId, Name = who.UserName, At = at?.ToArray(), Before = before?.ToArray(), HasMinutes = moves, Minutes = moves ? entry : null });
        }
    }

    private static Change Start(ViewerImportState state, bool keepsState)
    {
        var after = state.Copy();
        after.Run = Guid.NewGuid();
        return new Change { After = after, Record = new ViewerImportRecord { Run = after.Run, State = keepsState ? state : null } };
    }

    /// <summary>What the import has to write for things to be as the source says.</summary>
    private Change Compute(PreparedViewers import, ViewerImportState state, CancellationToken cancel)
    {
        var change = Start(state, keepsState: true);
        var after = change.After;
        if (after.Salt.Length == 0) after.Salt = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        after.Currencies = [.. state.Currencies.Union(import.Columns.Select(c => c.Id).OfType<Guid>())];
        after.Accounts = new(state.Accounts, StringComparer.Ordinal);
        (after.Linked, after.Marked, after.Noted) = (new(state.Linked, StringComparer.Ordinal), new(state.Marked, StringComparer.Ordinal), new(state.Noted, StringComparer.Ordinal));
        after.Given = [];
        after.Recipients = new(state.Recipients);
        var numbers = new Numbers(this, [.. after.Currencies.Select(VariableOf)], change);
        var column = import.Columns.Select(c => c.Id is { } id ? after.Currencies.IndexOf(id) : -1).ToArray();
        var comes = new bool[after.Currencies.Count];
        foreach (var at in column)
            if (at >= 0) comes[at] = true;
        RememberStart(state, after, numbers);

        var groups = _to.Links.Groups.ToDictionary(g => g.Id, StringComparer.Ordinal);
        var groupOf = groups.Values.SelectMany(g => g.Accounts.Select(a => (a.Key, g.Id))).DistinctBy(a => a.Key).ToDictionary(a => a.Key, a => a.Id, StringComparer.Ordinal);
        var wanted = new Dictionary<string, (ViewerRef Who, long[] Points, long Minutes)>(StringComparer.Ordinal);
        var written = import.Decisions.Where(d => d.Fate == ViewerFate.Written).ToList();
        foreach (var decision in import.Decisions)
        {
            if (!after.Recipients.Remove(decision.Person.Id, out var previous) || decision.Fate == ViewerFate.LeftOut) continue;
            if (decision.Fate == ViewerFate.Written && previous == KeyOf(decision.Accounts[0])) continue;
            var at = previous.IndexOf(':');
            if (at > 0) Want(new(previous[..at], previous[(at + 1)..], ""));
        }
        // A credit can move from a matched account back to the waiting list, for example
        // when the next backup adds a second Twitch account to the same person.
        foreach (var decision in import.Decisions.Where(d => d.Fate == ViewerFate.Waits))
            foreach (var account in decision.Accounts)
                if (state.Accounts.GetValueOrDefault(KeyOf(account))?.Wrote is not null) Want(account);
        foreach (var d in written)
        {
            after.Recipients[d.Person.Id] = KeyOf(d.Accounts[0]);
            var target = Want(d.Accounts[0]);
            for (var i = 0; i < column.Length; i++)
                if (column[i] >= 0) target.Points[column[i]] = checked(target.Points[column[i]] + d.Person.Points[i]);
            wanted[KeyOf(d.Accounts[0])] = target with { Minutes = target.Minutes + d.Person.Minutes };
            // Cuebot adds linked accounts together, so the others go back to their own number.
            foreach (var account in d.Accounts)
            {
                Want(account);
                if (groupOf.TryGetValue(KeyOf(account), out var id))
                    foreach (var linked in groups[id].Accounts) Want(new(linked.Platform, linked.UserId, linked.UserName));
                if (account.Platform == ViewerData.YouTube) change.YouTube.Add((account.UserId, d.Person.LastActive));
            }
        }
        cancel.ThrowIfCancellationRequested();
        // A different backup can have the same target values even after a viewer has spent points.
        // Include the live numbers in the preview check, never in the ledger or the log.
        var balances = new HashCode();
        balances.Add(state.Revision);
        foreach (var (key, (who, points, minutes)) in wanted)
        {
            balances.Add(key, StringComparer.Ordinal);
            balances.Add(numbers.Minutes.GetValueOrDefault(key)?.Minutes ?? 0);
            for (var i = 0; i < comes.Length; i++)
                if (comes[i]) balances.Add(numbers.Now(i, key));
            var known = after.Accounts.GetValueOrDefault(key);
            var before = known?.Before;
            var total = new long[after.Currencies.Count];
            for (var i = 0; i < total.Length; i++) total[i] = comes[i] ? checked((before is not null && i < before.Length ? before[i] : 0) + points[i]) : numbers.Now(i, key);
            var time = checked((known?.MinutesBefore ?? 0) + minutes);
            if (state.HasMinutes && IsChanged(state.Accounts.GetValueOrDefault(key), key, state.Currencies.Count, numbers, comes)) change.Dropped++;
            numbers.Set(who, i => comes[i] ? total[i] : null, time);
            after.Accounts[key] = new ViewerImportAccount { Before = before, MinutesBefore = known?.MinutesBefore ?? 0, Wrote = total, MinutesWrote = time };
        }
        cancel.ThrowIfCancellationRequested();
        import.BalanceStamp = balances.ToHashCode();
        LinkAccounts(written, groups, groupOf, change);
        MarkExcluded(written, state, change);
        AssignViewers(import.Decisions, state, change);
        if (import.Notes) WriteNotes(written, change);
        cancel.ThrowIfCancellationRequested();

        var asked = state.Waiting.Where(w => w.Asked is not null).SelectMany(w => w.Accounts.Select(a => (Key: KeyOf(a), w.Asked))).DistinctBy(w => w.Key).ToDictionary(w => w.Key, w => w.Asked, StringComparer.Ordinal);
        foreach (var (channel, when) in _missing) asked[ViewerMove.Key(ViewerData.YouTube, channel)] = when;
        after.Waiting = [.. import.Decisions.Where(d => d.Fate == ViewerFate.Waits || d.Link is not null).Select(d => Waiting(d, import, asked))];
        var noticed = state.Waiting.Where(w => w.Noticed is not null).ToDictionary(w => w.Id, w => w.Noticed);
        var now = _time.GetUtcNow();
        foreach (var entry in after.Waiting)
            if ((entry.LastActive is null || entry.LastActive > now) && entry.Accounts.Any(a => a.Platform == ViewerData.YouTube))
                entry.Noticed = noticed.GetValueOrDefault(entry.Id) ?? now;
        after.Token = import.Token;
        after.Undo = [.. state.Undo, new(change.Record.Run, state.Token)];
        return change;

        (ViewerRef Who, long[] Points, long Minutes) Want(ViewerRef who)
        {
            if (!wanted.TryGetValue(KeyOf(who), out var row)) wanted[KeyOf(who)] = row = (who, new long[after.Currencies.Count], 0);
            return row;
        }
    }

    /// <summary>What everybody had before the first import of a currency, and of minutes. Never saved again: a later import still starts from there.</summary>
    private static void RememberStart(ViewerImportState state, ViewerImportState after, Numbers numbers)
    {
        for (var i = state.Currencies.Count; i < after.Currencies.Count; i++)
            foreach (var (key, value) in numbers.Values(i))
            {
                if (Points(value) is var points && points == 0) continue;
                var old = after.Accounts.GetValueOrDefault(key);
                var before = new long[after.Currencies.Count];
                old?.Before?.CopyTo(before, 0);
                before[i] = points;
                after.Accounts[key] = new() { Before = before, MinutesBefore = old?.MinutesBefore ?? 0, Wrote = old?.Wrote, MinutesWrote = old?.MinutesWrote };
            }
        if (state.HasMinutes) return;
        foreach (var (key, entry) in numbers.Minutes.Where(m => m.Value.Minutes > 0))
        {
            var old = after.Accounts.GetValueOrDefault(key);
            after.Accounts[key] = new() { Before = old?.Before, MinutesBefore = entry.Minutes, Wrote = old?.Wrote, MinutesWrote = old?.MinutesWrote };
        }
        after.HasMinutes = true;
    }

    /// <param name="currencies">How many the last import knew.</param>
    private static bool IsChanged(ViewerImportAccount? known, string key, int currencies, Numbers numbers, bool[] comes)
    {
        var last = known?.Wrote ?? known?.Before ?? [];
        for (var i = 0; i < currencies; i++)
            if (comes[i] && numbers.Now(i, key) != (i < last.Length ? last[i] : 0)) return true;
        return (numbers.Minutes.GetValueOrDefault(key)?.Minutes ?? 0) != (known?.MinutesWrote ?? known?.MinutesBefore ?? 0);
    }

    private static WaitingEntry Waiting(ViewerDecision d, PreparedViewers import, Dictionary<string, DateTimeOffset?> asked)
    {
        if (d.Link is { } link) return new() { Id = d.Person.Id, Accounts = [link], Welcome = d.Person.Welcome, LinkTo = d.Accounts[0], LastActive = d.Person.LastActive, Asked = asked.GetValueOrDefault(KeyOf(link)), Reason = asked.ContainsKey(KeyOf(link)) ? ViewerWaitReason.NotFound : ViewerWaitReason.NotChecked };
        var points = new Dictionary<Guid, long>();
        for (var i = 0; i < import.Columns.Length; i++)
            if (import.Columns[i].Id is { } id && d.Person.Points[i] != 0) points[id] = d.Person.Points[i];
        return new()
        {
            Id = d.Person.Id, Reason = d.Reason, Accounts = d.Accounts, Others = d.Person.Others.Length == 0 ? null : d.Person.Others,
            Points = points.Count == 0 ? null : points, Minutes = d.Person.Minutes, Title = import.Notes ? d.Person.Title : null, Note = import.Notes ? d.Person.Note : null,
            Strikes = Math.Max(0, d.Person.Strikes), Welcome = d.Person.Welcome, Excluded = d.Person.Excluded, LastActive = d.Person.LastActive, Asked = d.Accounts.Select(a => asked.GetValueOrDefault(KeyOf(a))).FirstOrDefault(a => a is not null),
        };
    }

    // ---- links, the group of excluded viewers, and notes ----

    /// <summary>
    /// The other bot keeps two accounts in one entry only when the viewer confirmed it there, so their points and minutes are
    /// one wallet in Cuebot too. Nothing more follows from it: identity links, which moderators and bans use, are not made.
    /// A link the viewer or the streamer took away in Cuebot is not made again, and one they made there stays.
    /// </summary>
    private void LinkAccounts(IEnumerable<ViewerDecision> written, Dictionary<string, AccountLinkGroup> groups, Dictionary<string, string> groupOf, Change change)
    {
        var now = _time.GetUtcNow();
        foreach (var accounts in written.Select(d => d.Accounts).Where(a => a.Length > 1))
        {
            var fresh = accounts.Skip(1).Where(a => !change.After.Linked.Contains(KeyOf(a))).Prepend(accounts[0]).ToArray();
            if (fresh.Length == 1) continue;
            Link(fresh, now, groups, groupOf, change);
            foreach (var account in fresh) change.After.Linked.Add(KeyOf(account));
        }
    }

    private static void Link(ViewerRef[] accounts, DateTimeOffset now, Dictionary<string, AccountLinkGroup> groups, Dictionary<string, string> groupOf, Change change)
    {
        var there = accounts.Select(a => groupOf.GetValueOrDefault(KeyOf(a))).OfType<string>().Distinct().ToArray();
        var all = there.SelectMany(id => groups[id].Accounts).Concat(accounts.Select(a => new LinkedAccount(a.Platform, a.UserId, a.UserName) { Imported = true })).DistinctBy(a => a.Key).ToList();
        if (there.Length == 1 && all.Count == groups[there[0]].Accounts.Count) return;
        if (there.Length > 1 || all.DistinctBy(a => a.Platform).Count() < all.Count)
        {
            change.LinksKept++;
            return;
        }
        var id = there.Length == 1 ? there[0] : Guid.NewGuid().ToString("N");
        change.Record.Links.TryAdd(id, there.Length == 1 ? groups[id] : null);
        change.Links[id] = groups[id] = new() { Id = id, Accounts = all, LinkedAt = now };
        foreach (var account in all) groupOf[account.Key] = id;
        change.LinksMade++;
    }

    /// <summary>
    /// Viewers the other bot kept out of points and watch time become members of a user group that Cuebot leaves out the same
    /// way (<see cref="PointsCurrency.IgnoredGroups"/>), where the streamer can see and change them.
    /// </summary>
    private void MarkExcluded(IEnumerable<ViewerDecision> written, ViewerImportState state, Change change)
    {
        var excluded = written.Where(d => d.Person.Excluded).SelectMany(d => d.Accounts).ToArray();
        Exclude(excluded, state, change);
    }

    private void Exclude(IReadOnlyCollection<ViewerRef> accounts, ViewerImportState state, Change change)
    {
        accounts = [.. accounts.Where(a => !state.Marked.Contains(KeyOf(a)))];
        if (accounts.Count == 0) return;
        var name = GroupName(state);
        var now = _to.Groups.All().FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));
        var group = new GroupDefinition { Name = now?.Name ?? name, Users = [.. now?.Users ?? []] };
        var members = group.Users.Select(u => ViewerMove.Key(u.Platform, u.UserId)).ToHashSet(StringComparer.Ordinal);
        group.Users.AddRange(accounts.Where(a => members.Add(KeyOf(a))).Select(a => new GroupMember { Platform = a.Platform, UserId = a.UserId, UserName = a.UserName }));
        (change.Record.Group, change.Record.GroupBefore, change.Group) = (group.Name, now, group);
        change.After.Group = group.Name;
        change.After.Marked = [.. state.Marked, .. accounts.Select(KeyOf)];
        if (_to.Watch.Settings.IgnoredGroups.Contains(group.Name, StringComparer.OrdinalIgnoreCase)) return;
        (change.LeaveOut, change.Record.LeftOutBefore) = (true, false);
    }

    /// <summary>The group of viewers who earn nothing: the one of an earlier import, or a name that is free.</summary>
    internal string GroupName() => GroupName(_state);

    private string GroupName(ViewerImportState state) => state.Group ?? BundleImporter.UniqueName("Excluded", _to.Groups.Names.ToHashSet(StringComparer.OrdinalIgnoreCase));

    private void WriteNotes(IEnumerable<ViewerDecision> written, Change change)
    {
        var all = _to.Notes.All();
        foreach (var d in written.Where(d => d.Person.Title is not null || d.Person.Note is not null))
            Note(d.Accounts, d.Person.Title, d.Person.Note, all, change);
    }

    private static void Note(ViewerRef[] accounts, string? title, string? note, Dictionary<string, ViewerNote> all, Change change)
    {
        var there = accounts.Select(a => all.GetValueOrDefault(KeyOf(a))).FirstOrDefault(n => n is not null);
        var who = accounts[0];
        var wanted = there is null ? new ViewerNote(who.Platform, who.UserId, who.UserName, title ?? "", note ?? "") : there with { Title = title ?? "", Note = note ?? "" };
        var print = NotePrint(change.After, wanted);
        var known = change.After.Noted.GetValueOrDefault(wanted.Key);
        if (known == print) return;   // as it came over once; what happened to it since is the streamer's
        if (there is not null && there != wanted && known != NotePrint(change.After, there))
        {
            change.NotesKept++;
            return;
        }
        change.After.Noted[wanted.Key] = print;
        if (there == wanted) return;
        change.Record.Notes[wanted.Key] = there;
        change.Notes[wanted.Key] = wanted;
        change.NotesMade++;
    }

    private static string NotePrint(ViewerImportState state, ViewerNote note) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{state.Salt}:{note.Title}\n{note.Note}")).AsSpan(0, 16));
}
