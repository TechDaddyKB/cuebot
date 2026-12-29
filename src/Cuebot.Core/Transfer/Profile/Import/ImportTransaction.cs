using Cuebot.Core.Logging;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>An item to write to one of the stores.</summary>
/// <param name="Owner">The source item it belongs to (<see cref="ImportJournalItem.Owner"/>).</param>
/// <param name="Print">The print of <see cref="ImportWrite.After"/>, or null when the item is removed.</param>
internal sealed record ImportChange(IImportStore Store, Guid Owner, ImportWrite Write, string? Print);

/// <summary>An item that was left alone because it is no longer as the import wrote it.</summary>
/// <param name="Kind">What it is ("commands").</param>
public sealed record ImportKeptItem(string Kind, string Name)
{
    public override string ToString() => $"{nameof(ImportKeptItem)} ({Kind})";
}

/// <summary>Writes to several stores as one: all of it, or nothing, also when Cuebot stops in the middle.</summary>
/// <param name="stores">In the order they are written. The ledger is the last one.</param>
internal sealed class ImportTransaction(IReadOnlyList<IImportStore> stores, ImportLedger ledger, ImportJournal journal, AppLog log)
{
    /// <summary>For tests: told after every write to the disk.</summary>
    internal Action<string>? Written { get; set; }

    public IImportStore Store(string kind) => stores.First(s => s.Kind == kind);

    /// <exception cref="ImportFailedException">It did not work. It says whether everything is as it was.</exception>
    /// <exception cref="ImportStaleException">Something changed meanwhile. Everything is as it was.</exception>
    public async Task RunAsync(ImportJournalFile file, IReadOnlyList<ImportChange> changes, Action checkProfile, CancellationToken cancel = default, IProgress<ProfileImportProgress>? progress = null)
    {
        var positions = changes.Where(c => c.Write.After is null).Select(c => c.Store).OfType<IOrderedImportStore>().Distinct()
            .ToDictionary(s => s, s => s.OrderedIds.Select((id, index) => (id, index)).ToDictionary(p => p.id.ToString("D"), p => p.index));
        var last = new ImportWrite(ImportLedger.Run, ledger.Read([ImportLedger.Run]).GetValueOrDefault(ImportLedger.Run), ImportJson.Write(file.Id));
        changes = [.. changes, new ImportChange(ledger, Guid.Empty, last, ledger.Print(last.After!))];
        file.Items = [.. changes.Select(c => new ImportJournalItem { Store = c.Store.Kind, Key = c.Write.Key, Owner = c.Owner, Before = c.Write.Before, Print = c.Print,
            Position = c.Write.After is null && c.Store is IOrderedImportStore ordered ? positions[ordered][c.Write.Key] : null })];
        try
        {
            journal.Begin(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ImportFailedException($"The import could not start, so nothing was changed ({ex.GetType().Name}).", true, new IOException());
        }
        Written?.Invoke("begin");

        var current = "";
        var (part, parts) = (0, changes.Select(c => c.Store).Distinct().Count());
        try
        {
            foreach (var store in stores)
            {
                var writes = changes.Where(c => c.Store == store).Select(c => c.Write).ToArray();
                if (writes.Length == 0) continue;
                checkProfile();
                cancel.ThrowIfCancellationRequested();
                current = store.Title;
                progress?.Report(new(current, part++, parts));
                await store.WriteAsync(writes, cancel).ConfigureAwait(false);
                if (store.TrySave() is { } unsaved) throw new IOException(unsaved.Message, unsaved);
                Written?.Invoke(store.Kind);
            }
        }
        catch (Exception ex)
        {
            var (kept, notSaved) = await PutBackAsync(file).ConfigureAwait(false);
            if (kept.Count == 0 && notSaved is null) journal.Drop();   // otherwise the next start tries again
            if (ex is ImportStaleException or ImportProfileChangedException && kept.Count == 0 || ex is OperationCanceledException && kept.Count == 0 && notSaved is null) throw;
            var message = $"The import stopped while saving your {current} ({ex.GetType().Name}). "
                + (kept.Count == 0
                    ? "Everything is as it was before." + (notSaved is null ? "" : " Cuebot keeps trying to save it.")
                    : $"Cuebot could not put everything back: check your {string.Join(", ", kept.Select(k => k.Kind).Distinct())}.");
            log.Error("Import", message);
            throw new ImportFailedException(message, kept.Count == 0, new IOException(message));
        }
        journal.Complete(file);
        Written?.Invoke("complete");
        Completed(file);
    }

    private void Completed(ImportJournalFile file) => Completed(s => !file.Undo && file.Items.Exists(i => i.Store == s.Kind));

    /// <summary>There is no import to undo any more, so no store has to keep anything for it.</summary>
    public void NothingToUndo() => Completed(_ => false);

    private void Completed(Func<IImportStore, bool> canUndo)
    {
        foreach (var store in stores)
        {
            try
            {
                store.Completed(canUndo(store));
            }
            catch (Exception ex)
            {
                log.Warn("Import", $"Could not clear old undo data of your {store.Title} ({ex.GetType().Name})");
            }
        }
    }

    /// <summary>
    /// Finishes or takes back what a crash or a full disk left half done. Null when there was nothing. Safe to call at any
    /// time while no import runs.
    /// </summary>
    public async Task<ProfileImportRecovery?> RecoverAsync()
    {
        ledger.CheckCurrent();
        journal.ClearTemporary();
        if (journal.Running is not { } file) return null;
        if (ledger.LastRun == file.Id)
        {
            journal.Complete(file);
            Completed(file);
            log.Info("Import", "Cuebot closed just after an import. The import is complete.");
            return new ProfileImportRecovery(true, []);
        }
        var (kept, notSaved) = await PutBackAsync(file).ConfigureAwait(false);
        if (notSaved is not null)
            throw new ImportFailedException("The interrupted import could not be saved. Check free space and try again.", false, new IOException());
        journal.Drop();
        log.Warn("Import", (file.Undo ? "An undo" : "An import") + " was interrupted. Everything was put back as it was before"
            + (kept.Count > 0 ? $", except {kept.Count} item(s) that were changed since." : "."));
        return new ProfileImportRecovery(false, kept);
    }

    /// <summary>
    /// Puts back what was there before, last written first. What is neither the old nor the written version was changed by
    /// somebody else: it is kept and named.
    /// </summary>
    private async Task<(IReadOnlyList<ImportKeptItem> Kept, Exception? NotSaved)> PutBackAsync(ImportJournalFile file)
    {
        var kept = new List<ImportKeptItem>();
        Exception? notSaved = null;
        foreach (var store in stores.Reverse())
        {
            var items = file.Items.Where(i => i.Store == store.Kind).ToArray();
            if (items.Length == 0) continue;
            try
            {
                var now = store.Read([.. items.Select(i => i.Key)]);
                var writes = new List<ImportWrite>();
                foreach (var item in items)
                {
                    var current = now.GetValueOrDefault(item.Key);
                    if (string.Equals(current, item.Before, StringComparison.Ordinal)) continue;
                    if (current is null ? item.Print is null : item.Print is not null && store.SamePrint(item.Print, store.Print(current)))
                        writes.Add(new ImportWrite(item.Key, current, item.Before) { Position = item.Position, Restoring = true });
                    else if (current is not null || item.Before is not null)
                        kept.Add(new ImportKeptItem(store.Title, current is null ? "" : store.Name(item.Key, current)));
                }
                if (writes.Count > 0) await store.WriteAsync(writes).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                // Something that listens to the store can fail after the data is back, so look at the data itself.
                if (Differs(store, items)) kept.Add(new ImportKeptItem(store.Title, ""));
                log.Error("Import", $"Putting back your {store.Title} reported a problem ({ex.GetType().Name})");
            }
            notSaved = store.TrySave() ?? notSaved;
            Written?.Invoke("back:" + store.Kind);
        }
        return (kept, notSaved);
    }

    private static bool Differs(IImportStore store, IReadOnlyCollection<ImportJournalItem> items)
    {
        var now = store.Read([.. items.Select(i => i.Key)]);
        return items.Any(i => !string.Equals(now.GetValueOrDefault(i.Key), i.Before, StringComparison.Ordinal));
    }
}

/// <summary>What <see cref="ProfileImportService.Recover"/> found at the start.</summary>
/// <param name="Finished">The import was complete; otherwise it was taken back.</param>
/// <param name="Kept">Items that could not be put back because they were changed since.</param>
public sealed record ProfileImportRecovery(bool Finished, IReadOnlyList<ImportKeptItem> Kept);
