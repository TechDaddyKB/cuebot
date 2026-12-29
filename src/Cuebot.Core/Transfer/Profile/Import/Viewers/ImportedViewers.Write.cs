using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <remarks>
/// One write goes like this: the record of what was there, a marker that names it, the values, the state, and the marker
/// goes. A marker that is still there says that a write was cut off, and the record puts everything back.
/// </remarks>
public sealed partial class ImportedViewers
{
    private const int Tries = 5;

    /// <summary>For tests: told after every step that is on the disk.</summary>
    internal Action<string>? Written { get; set; }

    /// <summary>Under <see cref="_writing"/>: the import with this token, or the way back to it.</summary>
    private void Write(string? token, bool restoring, CancellationToken cancel)
    {
        using var mine = _files.Lock(_state);
        Repair();
        if (restoring)
        {
            if (_state.Undo.LastOrDefault() is not { } step || step.From != token) throw new ImportStaleException();
            var record = _files.LoadRecord(step.Run) ?? throw new IOException("The undo data of the viewers is missing.");
            Carry(() => Back(record), cancel);
            return;
        }
        if (_state.Switched is not null || token is null || !_prepared.TryGetValue(token, out var weak) || !weak.TryGetTarget(out var import)) throw new ImportStaleException();
        // Somebody may have been erased, or have come to chat, since the plan was made.
        var change = Carry(() => Compute(Renew(import), _state, cancel), cancel);
        // Their year counts from what the other bot saw, not from today.
        if (change.YouTube.Count > 0) _to.YouTube.Record(change.YouTube.Select(y => (y.ChannelId, y.LastActive, (DateTimeOffset?)null)));
        _log.Info("Import", $"Viewers imported: {import.Preview.Written} written, {change.After.Waiting.Count} waiting");

        PreparedViewers Renew(PreparedViewers old) => new()
        {
            People = old.People, Columns = old.Columns, Notes = old.Notes, Token = old.Token, Preview = old.Preview, Decisions = Decide(old.People, _state, cancel),
        };
    }

    /// <summary>
    /// Writes a change that fits what is there now, or nothing at all. <paramref name="make"/> is asked again when somebody
    /// changed a number in the meantime.
    /// </summary>
    private Change Carry(Func<Change> make, CancellationToken cancel = default)
    {
        for (var tries = 0; tries < Tries; tries++)
        {
            cancel.ThrowIfCancellationRequested();
            var change = make();
            // Points that are paid while this goes on would be lost, or make it start again and again.
            using var held = _to.Points.HoldEarning(change.Variables);
            if (TryCarry(change, cancel)) return change;
        }
        throw new ImportStaleException();
    }

    private bool TryCarry(Change change, CancellationToken cancel)
    {
        var record = change.Record;
        try
        {
            _files.SaveRecord(record);
            Written?.Invoke("record");
            cancel.ThrowIfCancellationRequested();
            _files.SaveMoving(record.Run);
            Written?.Invoke("marker");
            if (!Put(change))
            {
                PutBack(record);
                End(record.Run);
                return false;
            }
            cancel.ThrowIfCancellationRequested();
            Save(change.After);
            Written?.Invoke("state");
        }
        catch (Exception)
        {
            if (_state.Run != record.Run)
            {
                _broken = true;   // until everything is back
                if (_files.LoadMoving() is not null) PutBack(record);
                End(record.Run);
                _broken = false;
            }
            throw;
        }
        _files.DeleteMoving();
        Written?.Invoke("done");
        return true;

        void End(Guid run)
        {
            _files.DeleteMoving();
            _files.DeleteRecord(run);
        }
    }

    /// <summary>False when a number is no longer what it was. Some of the change can be written then.</summary>
    private bool Put(Change change)
    {
        if (!_to.Variables.Exchange(change.Values)) return false;
        _to.Variables.FlushChecked();
        Written?.Invoke("points");
        if (!_to.Watch.Exchange(change.Minutes)) return false;
        Written?.Invoke("minutes");
        _to.Links.Replace(change.Links);
        Check(_to.Links.TrySave());
        Written?.Invoke("links");
        if (change.Record.Group is { } group) _to.Groups.Replace(group, change.Group);
        Check(_to.Groups.TrySave());
        if (change.LeaveOut is { } leave) LeaveOut(change.Record.Group, leave);
        Written?.Invoke("groups");
        _to.Notes.Replace(change.Notes);
        Check(_to.Notes.TrySave());
        Written?.Invoke("notes");
        if (change.Record.Strikes is { } strikes)
        {
            if (!WriteStrikes(strikes)) return false;
            Written?.Invoke("strikes");
        }
        return true;
    }

    private void LeaveOut(string? group, bool leave)
    {
        if (group is null) return;
        _to.Watch.UpdateSettings(s =>
        {
            s.IgnoredGroups.RemoveAll(g => string.Equals(g, group, StringComparison.OrdinalIgnoreCase));
            if (leave) s.IgnoredGroups.Add(group);
        });
        Check(_to.Watch.TrySaveSettings());
    }

    private static void Check(Exception? problem)
    {
        if (problem is not null) throw new IOException("Could not save.", problem);
    }

    /// <summary>Finishes or takes back a write that was cut off. Under <see cref="_writing"/>, or at the start.</summary>
    private void Repair()
    {
        if (_files.LoadMoving() is { } moving && moving.Run != _state.Run)
        {
            _broken = true;
            PutBack(_files.LoadRecord(moving.Run) ?? throw new IOException("The undo data of the viewers is missing."));
            _files.DeleteMoving();
            _files.DeleteRecord(moving.Run);
            _log.Warn("Import", "Writing viewers was interrupted. Their numbers were put back as they were before.");
        }
        _files.DeleteMoving();
        _broken = false;
    }

    /// <summary>Everything as the record has it, whatever is there now.</summary>
    private void PutBack(ViewerImportRecord record)
    {
        for (var tries = 0; tries < Tries; tries++)
            if (Put(Restore(record, _state))) return;
        throw new IOException("The numbers of viewers could not be put back.");
    }

    /// <summary>The way back from the last import: what it and the gifts since found, oldest first.</summary>
    private Change Back(ViewerImportRecord import)
    {
        var state = _state;
        var change = Restore(WithGifts(import, state), state);
        var after = import.State ?? new ViewerImportState();
        // Who was erased since stays away. Their other data is in none of these files any more.
        after.Run = change.After.Run;
        after.Salt = state.Salt;
        after.Erased = state.Erased;
        after.LeftOut = state.LeftOut;
        if (after.LeftOut is { Count: > 0 } left) after.Waiting.RemoveAll(w => left.Contains(w.Id));
        after.ErasureKeyId = state.ErasureKeyId;
        after.ErasureKey = state.ErasureKey;
        after.Undo = [.. after.Undo, new(change.Record.Run, state.Token)];
        change.After = after;
        return change;
    }

    private static ViewerImportRecord WithGifts(ViewerImportRecord import, ViewerImportState state)
    {
        if (state.Given.Count == 0) return import;
        var all = new ViewerImportRecord { Run = import.Run, State = import.State, Variables = [.. import.Variables], Rows = import.Rows, Links = new(import.Links), Notes = new(import.Notes), Group = import.Group, GroupBefore = import.GroupBefore, LeftOutBefore = import.LeftOutBefore };
        all.Strikes = WithGifts(import.Strikes, state);
        var rows = import.Rows.ToDictionary(r => r.Key, r => Values(r, import.Variables), StringComparer.Ordinal);
        var who = import.Rows.ToDictionary(r => r.Key, StringComparer.Ordinal);
        foreach (var gift in state.Given)
        {
            foreach (var row in gift.Rows)
            {
                if (who.TryAdd(row.Key, new() { Platform = row.Platform, UserId = row.UserId, Name = row.Name })) rows[row.Key] = [];
                foreach (var (variable, value) in Values(row, gift.Variables)) rows[row.Key].TryAdd(variable, value);
                if (row.HasMinutes && !who[row.Key].HasMinutes) who[row.Key] = Copy(who[row.Key], row.Minutes);
            }
            foreach (var (id, group) in gift.Links) all.Links.TryAdd(id, group);
            foreach (var (key, note) in gift.Notes) all.Notes.TryAdd(key, note);
            if (all.Group is null) (all.Group, all.GroupBefore) = (gift.Group, gift.GroupBefore);
            all.LeftOutBefore ??= gift.LeftOutBefore;
        }
        all.Variables = [.. rows.Values.SelectMany(r => r.Keys).Distinct(StringComparer.OrdinalIgnoreCase)];
        all.Rows = [.. who.Values.Select(r => Full(r, rows[r.Key], all.Variables))];
        return all;

        static Dictionary<string, StoredVariable?> Values(ViewerRecordRow row, List<string> variables) =>
            (row.At ?? []).Select((at, i) => (Name: variables[at], Value: row.Before![i])).ToDictionary(v => v.Name, v => v.Value, StringComparer.OrdinalIgnoreCase);

        static ViewerRecordRow Copy(ViewerRecordRow row, WatchTimeEntry? minutes) => new() { Platform = row.Platform, UserId = row.UserId, Name = row.Name, At = row.At, Before = row.Before, HasMinutes = true, Minutes = minutes };

        static ViewerRecordRow Full(ViewerRecordRow row, Dictionary<string, StoredVariable?> values, List<string> variables) => new()
        {
            Platform = row.Platform, UserId = row.UserId, Name = row.Name, HasMinutes = row.HasMinutes, Minutes = row.Minutes,
            At = [.. values.Keys.Select(v => variables.FindIndex(n => string.Equals(n, v, StringComparison.OrdinalIgnoreCase)))], Before = [.. values.Values],
        };
    }

    /// <summary>A change that puts everything in place as the record has it.</summary>
    private Change Restore(ViewerImportRecord record, ViewerImportState state)
    {
        var change = Start(state, keepsState: true);
        RestoreStrikes(record, state, change);
        change.Record.Variables = record.Variables;
        var values = record.Variables.Select(_to.Variables.ExactValues).ToArray();
        var minutes = _to.Watch.ExactMinutes();
        foreach (var row in record.Rows)
        {
            if (IsErased(state, new(row.Platform, row.UserId, row.Name))) continue;
            var now = new ViewerRecordRow { Platform = row.Platform, UserId = row.UserId, Name = row.Name, At = row.At, Before = row.At is null ? null : new StoredVariable?[row.At.Length] };
            for (var i = 0; i < (row.At?.Length ?? 0); i++)
            {
                var before = row.Before![i] is { } old ? old with { Value = VariableValues.Normalize(old.Value) } : null;
                now.Before![i] = values[row.At![i]].GetValueOrDefault(row.Key);
                if (now.Before[i] != before) change.Values.Add(new(row.Platform, row.UserId, row.Name, record.Variables[row.At[i]], now.Before[i], before));
            }
            if (row.HasMinutes)
            {
                (now.HasMinutes, now.Minutes) = (true, minutes.GetValueOrDefault(row.Key));
                if (now.Minutes != row.Minutes) change.Minutes.Add((row.Key, now.Minutes, row.Minutes));
            }
            change.Record.Rows.Add(now);
        }
        var links = _to.Links.Groups.ToDictionary(g => g.Id, StringComparer.Ordinal);
        // An account that was linked to somebody else since stays there.
        var elsewhere = links.Values.Where(g => !record.Links.ContainsKey(g.Id)).SelectMany(g => g.Accounts).Select(a => a.Key).ToHashSet(StringComparer.Ordinal);
        foreach (var (id, group) in record.Links)
        {
            change.Record.Links[id] = links.GetValueOrDefault(id);
            var rest = group?.Accounts.Where(a => !elsewhere.Contains(a.Key) && !IsErased(state, new(a.Platform, a.UserId, a.UserName))).ToList();
            change.Links[id] = rest is { Count: > 1 } ? new() { Id = id, Accounts = rest, LinkedAt = group!.LinkedAt } : null;
        }
        var notes = _to.Notes.All();
        foreach (var (key, note) in record.Notes)
        {
            change.Record.Notes[key] = notes.GetValueOrDefault(key);
            change.Notes[key] = note is not null && IsErased(state, new(note.Platform, note.UserId, note.UserName)) ? null : note;
        }
        if (record.Group is not null)
        {
            change.Record.Group = record.Group;
            change.Record.GroupBefore = _to.Groups.All().FirstOrDefault(g => string.Equals(g.Name, record.Group, StringComparison.OrdinalIgnoreCase));
            change.Group = record.GroupBefore;
            change.Group?.Users.RemoveAll(u => IsErased(state, new(u.Platform, u.UserId, u.UserName)));
            change.LeaveOut = record.LeftOutBefore;
            if (change.LeaveOut is not null) change.Record.LeftOutBefore = _to.Watch.Settings.IgnoredGroups.Contains(record.Group, StringComparer.OrdinalIgnoreCase);
        }
        return change;
    }

    /// <summary>The streamer had this account erased, or YouTube's rules did. No other import may bring it back either.</summary>
    internal bool WasErased(string platform, string userId) => IsErased(_state, new(platform, userId, ""));

    private static bool IsErased(ViewerImportState state, ViewerRef account) => state.Erased.Count > 0
        && (state.Erased.Contains(Mark(state, account, wholePerson: true)) || state.Erased.Contains(Mark(state, account, wholePerson: false)));
}
