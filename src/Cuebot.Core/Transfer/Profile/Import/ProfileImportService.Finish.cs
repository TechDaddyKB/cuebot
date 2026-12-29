namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>What finishing an import gives up. The imported things all stay.</summary>
public sealed class ProfileImportFinish
{
    /// <summary>The import that cannot be undone afterwards, or null when there is none to undo.</summary>
    public DateTimeOffset? ImportedAt { get; init; }

    /// <summary>Viewers who still wait. What they had in the other bot is deleted.</summary>
    public int WaitingViewers { get; init; }

    /// <summary>Finishing also says "I have switched", because the numbers of viewers cannot be imported again after it.</summary>
    public bool Switches { get; init; }
    internal Guid? Run { get; init; }
    internal Guid? Viewers { get; init; }
    internal string? ProfileId { get; init; }
}

/// <summary>How long the last import can be undone.</summary>
/// <param name="Ends">The undo data is deleted after this, at the start or when the import page is opened.</param>
/// <param name="EndsSoon">The streamer has to be told now.</param>
public sealed record ProfileImportUndoLimit(DateTimeOffset ImportedAt, DateTimeOffset Ends, bool EndsSoon);

/// <remarks>
/// Undo data holds old balances and notes of viewers, so it may not stay for ever. The streamer deletes it with "finish", which
/// also deletes the waiting list. A mark on the disk says that it was asked for, so a finish that was cut off is
/// completed at the next start. Without it the undo data goes after <see cref="UndoDays"/> days, and never sooner than
/// <see cref="NoticeDays"/> days after the streamer was first told.
/// </remarks>
public sealed partial class ProfileImportService
{
    public const int UndoDays = 60;
    public const int NoticeDays = 7;

    /// <summary>For tests.</summary>
    internal TimeProvider Time { set => _time = value; }

    /// <summary>For tests: told after every step of a finish that is on the disk.</summary>
    internal Action<string>? FinishStep { get; set; }

    /// <summary>Whether an undo record can still be checked after a temporary file error.</summary>
    public bool CanRetryUndoCheck => _journal.HasUndo && !_journal.IsFinishing;

    /// <summary>What <see cref="FinishAsync"/> would give up, or null when there is nothing left to finish.</summary>
    public ProfileImportFinish? PreviewFinish()
    {
        if (_journal.IsFinishing) return null;
        var undo = _journal.Undoable;
        var viewers = _stores.OfType<ImportedViewers>().FirstOrDefault();
        if (undo is null && !_stores.Any(s => s.HasImportData)) return null;
        return new()
        {
            Run = _ledger.LastRun, Viewers = viewers?.State.Revision, ProfileId = ActiveProfile?.Invoke().Id,
            ImportedAt = undo?.At, WaitingViewers = viewers?.WaitingCount ?? 0,
            Switches = viewers is { Switched: null } && ((IImportStore)viewers).HasImportData,
        };
    }

    /// <summary>
    /// The streamer keeps the import. Its undo data, the waiting viewers and every private working copy are deleted for good. What was
    /// imported stays, with the to-do list. Null when there was nothing to finish.
    /// </summary>
    /// <exception cref="ImportFailedException">
    /// Not everything could be deleted. When it is not rolled back, it has begun and is completed at the next start or try.
    /// </exception>
    public Task<ProfileImportFinish?> FinishAsync() => FinishAsync(null);

    public async Task<ProfileImportFinish?> FinishAsync(ProfileImportFinish? expected)
    {
        await _busy.WaitAsync().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            var open = ActiveProfile?.Invoke();
            ThrowIfOtherProfile(open?.Id);
            using var lease = _journal.Acquire();
            using var held = Hold is null ? null : await Hold().ConfigureAwait(false);
            ThrowIfPlaying();
            ThrowIfOtherProfile(open?.Id);
            await RecoverAllAsync().ConfigureAwait(false);
            if (PreviewFinish() is not { } finish) return null;
            if (expected is not null && (expected.Run != finish.Run || expected.Viewers != finish.Viewers || expected.ProfileId != finish.ProfileId))
                throw new ImportStaleException();
            try
            {
                ThrowIfOtherProfile(open?.Id);
                _journal.BeginFinish(_time.GetUtcNow());
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new ImportFailedException($"Cuebot could not start to finish the import ({ex.GetType().Name}). Nothing was deleted.", true, new IOException());
            }
            FinishStep?.Invoke("mark");
            CompleteFinish();
            return finish;
        }
        finally
        {
            _busy.Release();
        }
    }

    /// <summary>An import that was cut off, then a finish that was. Under the journal's lock.</summary>
    private async Task<ProfileImportRecovery?> RecoverAllAsync()
    {
        var found = await _transaction.RecoverAsync().ConfigureAwait(false);
        if (_journal.IsFinishing) CompleteFinish();
        return found;
    }

    /// <summary>Every step can be done again, so it does not matter where the last try stopped.</summary>
    private void CompleteFinish()
    {
        try
        {
            var at = _journal.Finishing ?? _time.GetUtcNow();
            foreach (var store in _stores)
            {
                store.Finish(at);
                FinishStep?.Invoke(store.Kind);
            }
            _journal.DeleteForGood();
            FinishStep?.Invoke("undo");
            var root = SourceWorkFolder.RootOf(_paths);
            SourceWorkFolder.CleanUp(root);
            // A reader or a locked file can prevent cleanup. Keep the finish marker and retry.
            if (Directory.Exists(root) && Directory.EnumerateDirectories(root).Any())
                throw new IOException("A private working copy is still open.");
            _journal.EndFinish();
            FinishStep?.Invoke("done");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ImportStaleException)
        {
            _log.Error("Import", $"Could not delete all undo data of the import ({ex.GetType().Name}). Cuebot tries again at the next start");
            throw new ImportFailedException("Cuebot could not delete everything yet. It tries again when it starts. What you imported stays.", false, new IOException());
        }
        _log.Info("Import", "The import is finished: its undo data and the waiting viewers were deleted");
    }

    /// <summary>
    /// How long the last import can still be undone, or null when it cannot. Deletes undo data whose time is up. Not on the UI
    /// thread: the undo data can be large.
    /// </summary>
    public async Task<ProfileImportUndoLimit?> CheckUndoLimitAsync()
    {
        await _busy.WaitAsync().ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
        try
        {
            if (!_journal.HasUndo) return null;
            using var lease = _journal.Acquire();
            await RecoverAllAsync().ConfigureAwait(false);
            return LimitUndo();
        }
        finally
        {
            _busy.Release();
        }
    }

    private (TimeProvider Clock, DateTimeOffset At, long Ticks)? _lastCheck;

    /// <summary>Under the journal's lock. Startup can expire a notice, but a log line alone must not start the week.</summary>
    private ProfileImportUndoLimit? LimitUndo(bool showNotice = true)
    {
        if (_journal.Undoable is not { } file)
        {
            _transaction.NothingToUndo();   // it was damaged
            return null;
        }
        var now = _time.GetUtcNow();
        var ticks = _time.GetTimestamp();
        var previous = _lastCheck;
        _lastCheck = (_time, now, ticks);
        // While running, compare the wall clock to elapsed time. After a long absence
        // there is no trusted elapsed time, so err on the side of another week's notice.
        var jumped = previous is { } last && last.Clock == _time
            ? now - last.At > _time.GetElapsedTime(last.Ticks, ticks) + TimeSpan.FromMinutes(1)
            : now - file.Noticed > TimeSpan.FromDays(2 * NoticeDays);
        var ends = PlusDays(file.At, UndoDays);
        if (file.Noticed is { } earlier && (earlier > now || jumped))
        {
            file.Noticed = null;
            _journal.SaveUndoable(file);
        }
        if (now < ends.AddDays(-NoticeDays)) return new(file.At, ends, false);
        if (file.Noticed is not { } noticed)
        {
            if (!showNotice) return null;
            file.Noticed = noticed = now;
            _journal.SaveUndoable(file);
            _log.Warn("Import", $"The import from another bot can be undone for {NoticeDays} more days or a little longer. See Import from another bot");
        }
        if (PlusDays(noticed, NoticeDays) is var least && least > ends) ends = least;
        if (now < ends || now - noticed < TimeSpan.FromDays(NoticeDays) || now - file.At < TimeSpan.FromDays(UndoDays))
            return new(file.At, ends, true);
        _transaction.NothingToUndo();
        FinishStep?.Invoke("expired");
        _journal.DropUndo();   // last, so a start after a crash comes here again
        _log.Info("Import", $"The import from another bot is older than {UndoDays} days, so its undo data was deleted");
        return null;
    }

    private static DateTimeOffset PlusDays(DateTimeOffset at, int days) =>
        at >= DateTimeOffset.MaxValue.AddDays(-days) ? DateTimeOffset.MaxValue : at.AddDays(days);
}
