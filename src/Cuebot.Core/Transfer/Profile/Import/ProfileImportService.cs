using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Logging;
using Cuebot.Core.Transfer.Profile.Voices;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>How far an import or undo is.</summary>
/// <param name="Saving">What is being saved ("actions"), or "" while the backup is made.</param>
public sealed record ProfileImportProgress(string Saving, int Done, int Total);

/// <summary>What an import did.</summary>
public sealed class ProfileImportResult
{
    public required ProfileImportPlan Plan { get; init; }

    /// <summary>The file name of the backup made before, if one was made.</summary>
    public string? Backup { get; init; }

    /// <summary>What came in off and can be switched on with <see cref="TransferService.EnableAsync"/>. What has to stay off is not in it.</summary>
    public IReadOnlyList<ImportedOffItem> SwitchedOff { get; init; } = [];
}

/// <summary>What an undo of the last import does, or did.</summary>
public sealed class ProfileImportUndo
{
    public required DateTimeOffset ImportedAt { get; init; }

    /// <summary>Items the import brought in, which go away.</summary>
    public int Removed { get; init; }

    /// <summary>Items the import changed, which get their old content back.</summary>
    public int PutBack { get; init; }

    /// <summary>Items that were edited, used or deleted since. They stay as they are.</summary>
    public IReadOnlyList<ImportKeptItem> Kept { get; init; } = [];

    /// <summary>What else the undo takes back, one sentence each. Show it before asking whether to go on.</summary>
    public IReadOnlyList<string> Lost { get; init; } = [];

    /// <summary>Other items that use something the undo takes away.</summary>
    public IReadOnlyList<ImportKeptItem> StillUsing { get; init; } = [];

    /// <summary>The numbers and notes of viewers go back too.</summary>
    public bool RestoresViewers => Changes.Any(c => c.Store.Kind == ImportedViewers.Id);
    internal string? ProfileId { get; init; }
    internal Guid? ViewerRevision { get; init; }
    internal ImportJournalFile File { get; init; } = new();
    internal IReadOnlyList<ImportChange> Changes { get; init; } = [];
}

/// <summary>
/// Brings a source profile into Cuebot: plan, apply, undo, and the to-do list afterwards. Nothing imported runs or fires
/// because of it: actions come in switched off and have to be approved.
/// </summary>
public sealed partial class ProfileImportService : IDisposable
{
    private readonly ProfileService _profile;
    private readonly CommandStore _commands;
    private readonly ImportLedger _ledger;
    private readonly ImportToDoList _toDo;
    private readonly ImportJournal _journal;
    private readonly ImportTransaction _transaction;
    private readonly IReadOnlyList<IImportStore> _stores;
    private readonly AppPaths _paths;
    private readonly AppLog _log;
    private TimeProvider _time;
    private readonly SemaphoreSlim _busy = new(1, 1);

    /// <param name="moreStores">Stores of further kinds of items. They are written before the ledger.</param>
    internal ProfileImportService(ProfileService profile, CommandStore commands, GlobalVariables globals, AppPaths paths, AppLog log,
        Func<IEnumerable<IProfileImportPart>> parts, IEnumerable<IImportStore>? moreStores = null, TimeProvider? time = null, IImportLinks? links = null, Func<ImportVoiceList?>? voices = null)
    {
        (_profile, _paths, _log, _time) = (profile, paths, log, time ?? TimeProvider.System);
        _commands = commands;
        _ledger = new ImportLedger(paths, log);
        _toDo = new ImportToDoList(paths, log);
        _journal = new ImportJournal(paths, log);
        // Actions name queues, commands and timers name actions. The ledger is last: it says that all of it is there.
        _stores = [new QueueStore(profile), new ActionStore(profile), new ChatCommandStore(commands), new TimerGroupStore(profile), new GlobalStore(globals), .. moreStores ?? [], _toDo, _ledger];
        foreach (var viewers in _stores.OfType<ImportedViewers>()) viewers.ChangeWaiting = ChangeWaitingAsync;
        _transaction = new ImportTransaction(_stores, _ledger, _journal, log);
        Planner = new ImportPlanner(profile, commands, globals, _stores, _ledger, _toDo, parts, _time, () => ActiveProfile?.Invoke().Id, voices ?? (() => null)) { Links = links };
    }

    public ImportPlanner Planner { get; }

    /// <summary>Makes a backup of Cuebot's own data and returns its file name, or null when there is nothing to back up. The app sets it.</summary>
    public Func<string?>? Backup { get; set; }

    /// <summary>The open profile, and whether Cuebot is switching to another one. Null without profiles.</summary>
    public Func<(string? Id, bool Switching)>? ActiveProfile { get; set; }

    internal Func<bool>? QueueIsJoining { get; init; }

    /// <summary>A chat game holds points of viewers right now.</summary>
    internal Func<bool>? GameIsOpen { get; init; }

    /// <summary>Viewers wait for a spin of a prize wheel they may have paid for.</summary>
    internal Func<bool>? WheelIsOpen { get; init; }
    /// <summary>Holds back events and actions until the result is disposed: nobody earns and nothing starts while an import or undo writes.</summary>
    internal Func<Task<IDisposable>>? Hold { get; init; }

    // Undo puts exact balances back. A bet that is returned afterwards would add points the viewer never had.
    // The same is true of the price of a waiting spin, and the wheel and its prize actions must not change under it.
    private void ThrowIfPlaying()
    {
        var message = QueueIsJoining?.Invoke() == true ? "A paid viewer queue command is still running. Wait for it to finish and try again. Nothing was changed."
            : GameIsOpen?.Invoke() == true ? "A chat game has open bets. Wait until it ends or cancel it, then try again. Nothing was changed."
            : WheelIsOpen?.Invoke() == true ? "A prize wheel is spinning or has spins waiting. Wait until it stops or cancel the waiting spins, then try again. Nothing was changed."
            : null;
        if (message is null) return;
        throw new ImportFailedException(message, true, new InvalidOperationException(message));
    }

    // Do not let a claim slip between the viewer write and a rollback, or into a finish.
    private async Task<bool> ChangeWaitingAsync(Func<bool> change)
    {
        var open = ActiveProfile?.Invoke();
        ThrowIfOtherProfile(open?.Id);
        await _busy.WaitAsync().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            using var lease = _journal.Acquire();
            using var held = Hold is null ? null : await Hold().ConfigureAwait(false);
            ThrowIfOtherProfile(open?.Id);
            ThrowIfPlaying();
            if (_journal.IsFinishing || _journal.NeedsRecovery) throw new ImportStaleException();
            _ledger.CheckCurrent();
            return change();
        }
        finally
        {
            _busy.Release();
        }
    }

    internal ImportTransaction Transaction => _transaction;

    /// <summary>There was an import before, and it was not taken back.</summary>
    public bool HasImported => _ledger.HasItems;

    /// <summary>What to do after the last import.</summary>
    public IReadOnlyList<ImportToDoItem> ToDo => _toDo.Items;

    /// <summary>Ticks a task off, or on again. False when it is not on the list.</summary>
    public bool SetDone(Guid task, bool done) => _toDo.SetDone(task, done);

    /// <summary>
    /// Finishes or takes back an import that was cut off when Cuebot closed. Call it at the start, before anything runs or
    /// can be edited. Null when there was nothing. Never throws.
    /// </summary>
    public ProfileImportRecovery? Recover()
    {
        try
        {
            if (!_journal.HasFiles) return null;
            using var lease = _journal.Acquire();
            var found = Task.Run(RecoverAllAsync).GetAwaiter().GetResult();
            LimitUndo(showNotice: false);
            return found;
        }
        catch (Exception)
        {
            _log.Error("Import", "Could not repair an interrupted import. Cuebot tries again at the next start");
            return null;
        }
    }

    /// <summary>Carries out <paramref name="plan"/>: all of it, or nothing.</summary>
    /// <exception cref="ImportStaleException">Cuebot changed since the plan was made. Make a new one. Nothing was changed.</exception>
    /// <exception cref="ImportBackupException">The backup failed. Nothing was changed. Ask, then set <see cref="ProfileImportOptions.ContinueWithoutBackup"/>.</exception>
    /// <exception cref="ImportFailedException">A file could not be written. It says whether everything is as it was.</exception>
    /// <exception cref="OperationCanceledException">It was cancelled. Everything is as it was.</exception>
    public async Task<ProfileImportResult> ApplyAsync(ProfileImportPlan plan, bool continueWithoutBackup = false, CancellationToken cancel = default,
        IProgress<ProfileImportProgress>? progress = null, Func<bool>? sourceChanged = null)
    {
        // Even an uncontended import has a plan to check and files to write. Only profile edits need the UI thread.
        await _busy.WaitAsync(cancel).ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            ThrowIfOtherProfile(plan.ProfileId);
            ThrowIfPlaying();
            using var lease = _journal.Acquire();
            await RecoverAllAsync().ConfigureAwait(false);   // of an import a full disk stopped
            var now = Again(plan);
            if (!now.HasChanges) return new ProfileImportResult { Plan = now };

            progress?.Report(new("", 0, 0));
            var backup = continueWithoutBackup || plan.Options.ContinueWithoutBackup ? null : await BackUpAsync().ConfigureAwait(false);
            // The backup can take a while. Check the source before holding back chat.
            if (sourceChanged?.Invoke() == true) throw new ImportStaleException();
            using var held = Hold is null ? null : await Hold().ConfigureAwait(false);
            now = Again(plan);
            ThrowIfOtherProfile(plan.ProfileId);
            ThrowIfPlaying();
            await _transaction.RunAsync(new ImportJournalFile { Id = Guid.NewGuid(), At = _time.GetUtcNow() }, now.Changes, () => ThrowIfOtherProfile(plan.ProfileId), cancel, progress).ConfigureAwait(false);
            var ids = now.SwitchedOff.Where(i => i.Kind == TransferKind.Action).Select(i => i.Id).ToHashSet();
            foreach (var item in now.SwitchedOff) (item.ProfileId, item.ImportedActions) = (plan.ProfileId, ids);
            _log.Info("Import", $"Imported another bot's profile: {now.Count(ProfileImportStatus.New)} new, {now.Count(ProfileImportStatus.Changed)} changed, "
                + $"{now.Count(ProfileImportStatus.Unchanged)} unchanged, {now.Count(ProfileImportStatus.YouChanged) + now.Count(ProfileImportStatus.YouDeleted)} left as you made them");
            return new ProfileImportResult { Plan = now, Backup = backup, SwitchedOff = now.SwitchedOff };
        }
        finally
        {
            _busy.Release();
        }

        ProfileImportPlan Again(ProfileImportPlan old)
        {
            var again = Planner.Again(old, cancel);
            return again.Signature == old.Signature ? again : throw new ImportStaleException();
        }
    }

    /// <summary>What an undo of the last import would do, or null when there is none to undo.</summary>
    public ProfileImportUndo? PreviewUndo()
    {
        if (_journal.IsFinishing || _journal.Undoable is not { } file) return null;
        var current = file.Items.GroupBy(i => i.Store).ToDictionary(g => g.Key, g => _transaction.Store(g.Key).Read([.. g.Select(i => i.Key)]));
        var states = file.Items.Where(i => i.Store != ImportLedger.Id || i.Key != ImportLedger.Run).Select(i =>
        {
            var store = _transaction.Store(i.Store);
            var now = current[i.Store].GetValueOrDefault(i.Key);
            var same = now is null ? i.Print is null : i.Print is not null && store.SamePrint(i.Print, store.Print(now));
            return (Item: i, Store: store, Now: now, Same: same, Undone: string.Equals(now, i.Before, StringComparison.Ordinal));
        }).ToList();

        // Parts of one item stay together. The records of an item follow the item.
        var edited = states.Where(s => !s.Same && (!s.Undone || s.Now is null) && s.Store != _toDo).ToList();
        var keep = edited.Select(s => s.Item.Owner).ToHashSet();
        var leaving = states.Where(s => !keep.Contains(s.Item.Owner)).ToList();
        KeepUsed();

        var changes = new List<ImportChange>();
        foreach (var (item, store, now, _, undone) in leaving)
        {
            if (undone) continue;
            var before = item.Before is { } old && now is not null ? store.Restore(now, old) : item.Before;
            if (!string.Equals(now, before, StringComparison.Ordinal)) changes.Add(new(store, item.Owner, new(item.Key, now, before) { Restoring = true }, before is null ? null : store.Print(before)));
        }
        var things = changes.Where(c => c.Store != _ledger && c.Store != _toDo && c.Store.Counts(c.Write.Key)).ToList();
        var gone = things.Where(c => c.Write.After is null).Select(c => c.Write.Key).ToHashSet(StringComparer.Ordinal);
        return new ProfileImportUndo
        {
            ProfileId = ActiveProfile?.Invoke().Id, ViewerRevision = _stores.OfType<ImportedViewers>().FirstOrDefault()?.State.Revision,
            ImportedAt = file.At, File = file, Changes = changes, Removed = gone.Count, PutBack = things.Count - gone.Count,
            Kept = [.. edited.Where(s => s.Store != _ledger).Select(s => new ImportKeptItem(s.Store.Title, s.Now is null ? "" : s.Store.Name(s.Item.Key, s.Now)))],
            StillUsing = [.. StillUsing(gone)], Lost = [.. changes.Select(c => c.Store).Distinct().SelectMany(s => s.LostByRestore())],
        };

        // A queue somebody's action waits in may not go: the action would fall out of the line. The same is true of the
        // voice it speaks with and the key that starts it.
        void KeepUsed()
        {
            var removed = leaving.Where(s => s.Store.Kind == ActionStore.Id && s.Item.Before is null).Select(s => s.Item.Key).ToHashSet(StringComparer.Ordinal);
            var staying = _profile.Snapshot.Actions.Where(a => !removed.Contains(a.Id.ToString("D"))).ToList();
            var used = staying.Select(a => a.Queue.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var voices = staying.SelectMany(a => TransferReferences.Walk(a.SubActions)).Where(s => s.Type == "speech.speak")
                .Select(s => s.Parameters.GetValueOrDefault("alias", "")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var keys = staying.SelectMany(a => a.Triggers).Select(t => t.Settings.GetValueOrDefault("hotkey", "")).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var owners = leaving.Where(s => s.Now is not null && s.Store.Kind switch
            {
                QueueStore.Id => used.Contains(s.Store.Name(s.Item.Key, s.Now)),
                "voiceAlias" => voices.Contains(s.Item.Key),
                HotkeyImportStore.Id => keys.Contains(s.Item.Key),
                _ => false,
            }).Select(s => s.Item.Owner).ToHashSet();
            leaving.RemoveAll(s => owners.Contains(s.Item.Owner));
        }
    }

    private IEnumerable<ImportKeptItem> StillUsing(HashSet<string> gone)
    {
        var snapshot = _profile.Snapshot;
        bool Goes(string value) => snapshot.FindAction(value) is { } action && gone.Contains(action.Id.ToString("D"));
        foreach (var action in snapshot.Actions.Where(a => !gone.Contains(a.Id.ToString("D"))))
            if (TransferReferences.Find(action).Any(r => r.Kind == TransferKind.Action ? Goes(r.Value) : r.Kind == TransferKind.Command && gone.Contains(r.Value)))
                yield return new("actions", action.Name);
        foreach (var group in snapshot.TimerGroups.Where(g => !gone.Contains(g.Id.ToString("D"))))
            if (group.Members.Any(m => m.ActionId is { } id && gone.Contains(id.ToString("D")))) yield return new("timer groups", group.Name);
        if (!gone.Contains(ModerationStore.Id) && _stores.OfType<ModerationStore>().Any(s => s.UsesAny(gone)))
            yield return new("auto-moderation", ModerationImport.Name);
        foreach (var game in snapshot.ChatGames.Where(g => !gone.Contains(g.Id.ToString("D"))))
            if (game.Replies().Any(r => r.ActionId is { } id && gone.Contains(id.ToString("D")))) yield return new("chat games", game.Name);
    }

    /// <summary>Takes the last import back, except what was edited since. Null when there is none to undo.</summary>
    /// <exception cref="ImportFailedException">A file could not be written. It says whether everything is as it was.</exception>
    public Task<ProfileImportUndo?> UndoAsync() => UndoAsync(null);

    public async Task<ProfileImportUndo?> UndoAsync(IProgress<ProfileImportProgress>? progress, ProfileImportUndo? expected = null)
    {
        // Even an uncontended import has a plan to check and files to write. Only profile edits need the UI thread.
        await _busy.WaitAsync().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            var open = ActiveProfile?.Invoke();
            ThrowIfOtherProfile(open?.Id);
            ThrowIfPlaying();
            using var lease = _journal.Acquire();
            await RecoverAllAsync().ConfigureAwait(false);
            using var held = Hold is null ? null : await Hold().ConfigureAwait(false);
            ThrowIfPlaying();
            ThrowIfOtherProfile(open?.Id);
            if (PreviewUndo() is not { } undo) return null;
            if (expected is not null && (expected.File.Id != undo.File.Id || expected.ProfileId != undo.ProfileId || expected.ViewerRevision != undo.ViewerRevision
                || !expected.Lost.SequenceEqual(undo.Lost) || !expected.Kept.SequenceEqual(undo.Kept) || !expected.StillUsing.SequenceEqual(undo.StillUsing)
                || !expected.Changes.SequenceEqual(undo.Changes))) throw new ImportStaleException();
            await _transaction.RunAsync(new ImportJournalFile { Id = Guid.NewGuid(), At = _time.GetUtcNow(), Undo = true }, undo.Changes, () => ThrowIfOtherProfile(open?.Id), progress: progress).ConfigureAwait(false);
            _log.Info("Import", $"Took the last import back: {undo.Removed} removed, {undo.PutBack} put back, {undo.Kept.Count} kept because they were changed");
            return undo;
        }
        finally
        {
            _busy.Release();
        }
    }

    private void ThrowIfOtherProfile(string? id)
    {
        if (ActiveProfile?.Invoke() is { } now && (now.Switching || now.Id != id)) throw new ImportProfileChangedException();
    }

    private async Task<string?> BackUpAsync()
    {
        if (Backup is not { } backup) return null;
        try
        {
            return await Task.Run(() =>
            {
                // The backup reads the files, so the latest edits have to be in them.
                foreach (var store in _stores)
                    if (store.TrySave() is { } unsaved) throw new IOException(unsaved.Message, unsaved);
                return backup();
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            var message = $"The backup before the import failed ({ex.GetType().Name}), so nothing was imported.";
            _log.Error("Import", message);
            throw new ImportBackupException(message, new IOException(message));
        }
    }

    public void Dispose()
    {
        _ledger.Dispose();
        _toDo.Dispose();
        _busy.Dispose();
    }
}
