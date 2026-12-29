using System.Text.Json.Nodes;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <remarks>
/// A viewer who is erased goes from the state, the waiting list and the undo data. What stays is a keyed hash, only to
/// recognise them, so that neither the next import nor an undo brings them back.
/// </remarks>
public sealed partial class ImportedViewers : IViewerDataStore
{
    string IViewerDataStore.Name => "viewers from another bot";

    void IViewerDataStore.Erased(IReadOnlyList<ViewerRef> accounts, bool wholePerson) => Erase(accounts, wholePerson, automatic: false);

    void IViewerDataStore.Expired(IReadOnlyList<ViewerRef> accounts) => Erase(accounts, wholePerson: false, automatic: true);

    private void Erase(IReadOnlyList<ViewerRef> accounts, bool wholePerson, bool automatic)
    {
        lock (_writing)
        {
            using var mine = _files.Lock(_state);
            // An explicit request also applies to backups imported for the first time later.
            if (automatic && _state.Salt.Length == 0) return;
            var now = _state.Copy();
            _files.RequireErasureKey(now);
            var keys = accounts.Where(a => a.UserId.Length > 0).Select(KeyOf).ToHashSet(StringComparer.Ordinal);
            now.Erased = new(_state.Erased, StringComparer.Ordinal);
            foreach (var account in accounts.Where(a => a.UserId.Length > 0)) now.Erased.Add(Mark(now, account, wholePerson));
            if (wholePerson)
            {
                foreach (var (id, recipient) in now.Recipients)
                    if (keys.Contains(recipient)) now.Erased.Add(SourceMark(now, id));
                foreach (var waiting in now.Waiting)
                    if (waiting.Accounts.Any(a => keys.Contains(KeyOf(a)))) now.Erased.Add(SourceMark(now, waiting.Id));
            }
            foreach (var (id, account) in now.Known)
                if (keys.Contains(KeyOf(account))) now.Erased.Add(SourceMark(now, id));
            if (now.Erased.Count == _state.Erased.Count) return;
            Save(now);
        }
    }

    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        var count = 0;
        lock (_writing)
        {
            using var mine = _files.Lock(_state);
            foreach (var run in _files.Records())
            {
                if (_files.LoadRecord(run) is not { } record) continue;
                var changed = Strip(record, match);
                if (record.State is { } old && Without(old, match, out _) is { } stripped) (record.State, changed) = (stripped, true);
                if (changed) _files.SaveRecord(record);
            }
            if (Without(_state, match, out count) is { } state) Save(state);
        }
        if (count > 0) Changed?.Invoke();
        return count;
    }

    /// <summary>The state without these viewers, or null when there are none in it.</summary>
    private static ViewerImportState? Without(ViewerImportState state, Func<ViewerRef, bool> match, out int count)
    {
        var known = new Dictionary<string, bool>(StringComparer.Ordinal);
        var gone = state.Accounts.Keys.Concat(state.Strikes?.Keys.AsEnumerable() ?? []).Concat(state.Welcomes?.Keys.AsEnumerable() ?? []).Concat(state.Linked).Concat(state.Marked).Concat(state.Noted.Keys).Where(Goes).ToHashSet(StringComparer.Ordinal);
        // All that somebody owns goes with any of their accounts.
        var waiting = state.Waiting.Where(w => w.Accounts.Concat(w.Others ?? []).Append(w.LinkTo).Any(a => a is not null && match(a))).ToHashSet();
        var given = state.Given.Select(Copy).ToList();
        var changed = given.Aggregate(false, (all, g) => Strip(g, match) | all);
        var people = state.Known.Where(k => match(k.Value)).Select(k => k.Key).ToHashSet();
        count = gone.Count + waiting.Count;
        if (count == 0 && !changed && people.Count == 0) return null;
        var now = state.Copy();
        now.Accounts = new(state.Accounts.Where(a => !gone.Contains(a.Key)), StringComparer.Ordinal);
        now.Strikes = state.Strikes?.Where(s => !gone.Contains(s.Key)).ToDictionary();
        now.Welcomes = state.Welcomes?.Where(s => !gone.Contains(s.Key)).ToDictionary();
        now.Linked = new(state.Linked.Where(k => !gone.Contains(k)), StringComparer.Ordinal);
        now.Marked = new(state.Marked.Where(k => !gone.Contains(k)), StringComparer.Ordinal);
        now.Noted = new(state.Noted.Where(n => !gone.Contains(n.Key)), StringComparer.Ordinal);
        now.Recipients = state.Recipients.Where(k => !gone.Contains(k.Value)).ToDictionary();
        now.Known = state.Known.Where(k => !people.Contains(k.Key)).ToDictionary(k => k.Key, k => k.Value);
        now.Waiting = [.. state.Waiting.Where(w => !waiting.Contains(w))];
        now.Given = given;
        return now;

        bool Goes(string key)
        {
            if (known.TryGetValue(key, out var goes)) return goes;
            var colon = key.IndexOf(':');
            return known[key] = match(new ViewerRef(key[..colon], key[(colon + 1)..], ""));
        }

        static ViewerImportRecord Copy(ViewerImportRecord r) => new()
        {
            Run = r.Run, Strikes = r.Strikes?.ToList(), Variables = r.Variables, Rows = [.. r.Rows], Links = new(r.Links), Notes = new(r.Notes), Group = r.Group,
            GroupBefore = r.GroupBefore is null ? null : new() { Name = r.GroupBefore.Name, Users = [.. r.GroupBefore.Users] }, LeftOutBefore = r.LeftOutBefore,
        };
    }

    private static bool Strip(ViewerImportRecord record, Func<ViewerRef, bool> match)
    {
        var removed = record.Rows.RemoveAll(r => match(new(r.Platform, r.UserId, r.Name)));
        removed += record.Strikes?.RemoveAll(s => match(s.Who)) ?? 0;
        foreach (var (id, group) in record.Links.ToArray())
        {
            if (group is null || !group.Accounts.Exists(Goes)) continue;
            var rest = group.Accounts.Where(a => !Goes(a)).ToList();
            record.Links[id] = rest.Count > 1 ? new() { Id = id, Accounts = rest, LinkedAt = group.LinkedAt } : null;
            removed++;
        }
        foreach (var key in record.Notes.Keys.Where(k => k.IndexOf(':') is var colon && match(new(k[..colon], k[(colon + 1)..], record.Notes[k]?.UserName ?? ""))).ToArray())
            if (record.Notes.Remove(key)) removed++;
        removed += record.GroupBefore?.Users.RemoveAll(u => match(new(u.Platform, u.UserId, u.UserName))) ?? 0;
        return removed > 0;

        bool Goes(LinkedAccount a) => match(new(a.Platform, a.UserId, a.UserName));
    }

    /// <summary>
    /// The account that takes over the points and minutes of a linked one takes over what is remembered about them, so a
    /// later import and an undo come to the right number for the person.
    /// </summary>
    void IViewerDataStore.MoveTo(IReadOnlyList<ViewerMove> moves)
    {
        lock (_writing)
        {
            using var mine = _files.Lock(_state);
            foreach (var run in _files.Records())
                if (_files.LoadRecord(run) is { } record)
                {
                    foreach (var move in moves) Move(record, move);
                    if (record.State is { } old) record.State = Moved(old, moves);
                    _files.SaveRecord(record);
                }
            if (moves.Any(m => _state.Accounts.ContainsKey(m.SourceKey) || _state.Welcomes?.ContainsKey(m.SourceKey) == true || _state.Given.Exists(g => g.Rows.Exists(r => r.Key == m.SourceKey)))) Save(Moved(_state, moves));
        }
    }

    private ViewerImportState Moved(ViewerImportState state, IReadOnlyList<ViewerMove> moves)
    {
        var now = state.Copy();
        now.Accounts = new(state.Accounts, StringComparer.Ordinal);
        var targets = moves.ToDictionary(m => m.SourceKey, m => KeyOf(m.To), StringComparer.Ordinal);
        now.Recipients = state.Recipients.ToDictionary(k => k.Key, k => targets.GetValueOrDefault(k.Value, k.Value));
        foreach (var gift in now.Given)
            foreach (var move in moves) Move(gift, move);
        if (state.Welcomes is not null)
        {
            now.Welcomes = new(state.Welcomes);
            foreach (var move in moves)
                if (now.Welcomes.Remove(move.SourceKey, out var welcome)) now.Welcomes.TryAdd(KeyOf(move.To), welcome);
        }
        foreach (var move in moves)
        {
            if (!now.Accounts.Remove(move.SourceKey, out var from)) continue;
            var key = KeyOf(move.To);
            var to = now.Accounts.GetValueOrDefault(key) ?? new();
            now.Accounts[key] = new()
            {
                Before = Sum(from.Before, to.Before), MinutesBefore = from.MinutesBefore + to.MinutesBefore,
                Wrote = Sum(from.Wrote, to.Wrote), MinutesWrote = from.MinutesWrote is null && to.MinutesWrote is null ? null : (from.MinutesWrote ?? 0) + (to.MinutesWrote ?? 0),
            };
        }
        return now;

        static long[]? Sum(long[]? a, long[]? b) => a is null ? b : b is null ? a : [.. Enumerable.Range(0, Math.Max(a.Length, b.Length)).Select(i => (i < a.Length ? a[i] : 0) + (i < b.Length ? b[i] : 0))];
    }

    /// <summary>What the leaving account had before is added to what the other one had.</summary>
    private void Move(ViewerImportRecord record, ViewerMove move)
    {
        var at = record.Rows.FindIndex(r => r.Key == move.SourceKey);
        if (at < 0) return;
        var from = record.Rows[at];
        record.Rows.RemoveAt(at);
        var key = KeyOf(move.To);
        var there = record.Rows.FindIndex(r => r.Key == key);
        var to = there < 0 ? new ViewerRecordRow { Platform = move.To.Platform, UserId = move.To.UserId, Name = move.To.UserName } : record.Rows[there];
        var values = (to.At ?? []).Zip(to.Before ?? []).ToDictionary(v => v.First, v => v.Second);
        for (var i = 0; i < (from.At?.Length ?? 0); i++)
        {
            var variable = from.At![i];
            // Not in the import itself, so it had what it has now but for the points that just came from the other account.
            var had = values.TryGetValue(variable, out var known) ? Points(known) : Math.Max(0, Points(_to.Variables.ExactValues(record.Variables[variable]).GetValueOrDefault(key)) - Wrote(from.Key, record.Variables[variable]));
            var sum = checked(had + Points(from.Before![i]));
            values[variable] = sum == 0 ? null : new(sum, true, from.Before[i]?.LastWrite ?? known?.LastWrite ?? _time.GetUtcNow());
        }
        (to.At, to.Before) = ([.. values.Keys], [.. values.Values]);
        if (from.HasMinutes)
        {
            var now = to.HasMinutes ? to.Minutes : _to.Watch.SavedFor(move.To.Platform, move.To.UserId) is { } saved
                ? saved with { Minutes = Math.Max(0, saved.Minutes - (_state.Accounts.GetValueOrDefault(from.Key)?.MinutesWrote ?? 0)), OfflineMinutes = Math.Max(0, saved.OfflineMinutes - (from.Minutes?.OfflineMinutes ?? 0)) } : null;
            to.Minutes = from.Minutes is not { } old ? now
                : (now ?? new(move.To.Platform, move.To.UserId, move.To.UserName, 0, old.Updated)) with { Minutes = (now?.Minutes ?? 0) + old.Minutes, OfflineMinutes = (now?.OfflineMinutes ?? 0) + old.OfflineMinutes };
            to.HasMinutes = true;
        }
        if (there < 0) record.Rows.Add(to);
    }

    private long Wrote(string key, string variable)
    {
        var at = _state.Currencies.FindIndex(c => string.Equals(VariableOf(c), variable, StringComparison.OrdinalIgnoreCase));
        return at >= 0 && _state.Accounts.GetValueOrDefault(key)?.Wrote is { } wrote && at < wrote.Length ? wrote[at] : 0;
    }

    // The waiting list is not listed in Holdings: its viewers come from a file of the streamer and not from YouTube, and they
    // are taken off it by their last activity (Expire).

    void IViewerDataStore.Rename(string platform, IReadOnlyDictionary<string, ViewerName> names)
    {
        platform = UserVariables.NormalizePlatform(platform);
        lock (_writing)
        {
            using var mine = _files.Lock(_state);
            if (!_state.Waiting.Exists(w => w.Accounts.Any(Renamed))) return;
            var now = _state.Copy();
            now.Waiting = [.. now.Waiting.Select(w =>
            {
                if (!w.Accounts.Any(Renamed)) return w;
                var copy = w.Copy();
                copy.Accounts = [.. w.Accounts.Select(a => Renamed(a) ? a with { UserName = names[a.UserId].Replace(a.UserName) } : a)];
                return copy;
            })];
            Save(now);
        }

        bool Renamed(ViewerRef a) => a.Platform == platform && names.TryGetValue(a.UserId, out var name) && name.Replace(a.UserName) != a.UserName;
    }

    JsonNode? IViewerDataStore.Export(IReadOnlyList<ViewerRef> accounts)
    {
        var state = _state;
        bool Mine(ViewerRef a) => accounts.Any(m => ViewerData.Same(m, a.Platform, a.UserId, a.UserName));
        var names = _to.Points.Currencies.Where(c => c.Imported is not null).DistinctBy(c => c.Imported!.Id).ToDictionary(c => c.Imported!.Id, c => c.Name);
        string NameOf(Guid currency) => names.GetValueOrDefault(currency, "points");
        var waiting = new JsonArray([.. state.Waiting.Where(w => w.Accounts.Concat(w.Others ?? []).Any(Mine)).Select(w => (JsonNode)new JsonObject
        {
            ["accounts"] = new JsonArray([.. w.Accounts.Concat(w.Others ?? []).Select(a => (JsonNode)new JsonObject { ["platform"] = a.Platform, ["userId"] = a.UserId, ["name"] = a.UserName })]),
            ["points"] = new JsonObject((w.Points ?? []).GroupBy(p => NameOf(p.Key)).Select(p => KeyValuePair.Create(p.Key, (JsonNode?)p.Sum(x => x.Value)))),
            ["strikes"] = w.Strikes, ["hasWelcome"] = w.Welcome is not null, ["minutes"] = w.Minutes, ["title"] = w.Title, ["note"] = w.Note, ["lastActive"] = w.LastActive?.ToString("O"),
        })]);
        JsonObject Amounts(long[]? values) => new((values ?? []).Select((b, i) => (Name: NameOf(state.Currencies[i]), Value: b))
            .GroupBy(b => b.Name).Select(b => KeyValuePair.Create(b.Key, (JsonNode?)b.Sum(x => x.Value))));
        var before = new JsonArray([.. accounts.Where(a => a.UserId.Length > 0 && state.Accounts.ContainsKey(KeyOf(a))).Select(a =>
        {
            var known = state.Accounts[KeyOf(a)];
            return (JsonNode)new JsonObject
            {
                ["platform"] = a.Platform, ["userId"] = a.UserId, ["minutesBefore"] = known.MinutesBefore,
                ["pointsBefore"] = Amounts(known.Before), ["pointsAtLastImport"] = Amounts(known.Wrote),
                ["minutesAtLastImport"] = known.MinutesWrote,
                ["strikesAtLastImport"] = state.Strikes?.GetValueOrDefault(KeyOf(a)).Count ?? 0, ["hasWelcome"] = state.Welcomes?.ContainsKey(KeyOf(a)) == true,
            };
        })]);
        return waiting.Count + before.Count == 0 ? null : new JsonObject { ["waiting"] = waiting, ["beforeTheImport"] = before };
    }
}
