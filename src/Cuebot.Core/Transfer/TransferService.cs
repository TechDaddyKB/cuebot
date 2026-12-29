using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Logging;
using Cuebot.Core.Transfer.StreamerBot;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer;

/// <summary>
/// Import/export against the live profile, commands and globals. Preview never changes anything; apply writes the
/// chosen items, with everything that could start by itself switched off (<see cref="ImportItem.StartsOff"/>). Nothing in
/// an import is executed.
/// </summary>
public sealed class TransferService(ProfileService profile, CommandStore commands, GlobalVariables globals,
    Func<Registry?>? registry = null, AppPaths? paths = null, AppLog? log = null,
    Func<IEnumerable<IImportDependencySource>>? dependencySources = null)
{
    /// <summary>Optional user mapping additions for Streamer.bot type codes (see <see cref="StreamerBotMappingTable"/>).</summary>
    public const string MappingFileName = "streamerbot-mapping.json";

    private readonly SemaphoreSlim _applying = new(1, 1);
    private readonly ImportWaiting _waiting = new(paths, log);

    /// <summary>What earlier imports brought in that is still switched off, also after a restart. Ones that are on or gone by now are forgotten.</summary>
    public IReadOnlyList<ImportedOffItem> Waiting()
    {
        var all = _waiting.Items(ActiveProfile?.Invoke().Id);
        if (all.Count == 0) return all;
        var now = profile.Snapshot;
        var off = now.Actions.Where(a => !a.Enabled).Select(a => a.Id).Concat(now.Timers.Where(t => !t.Enabled).Select(t => t.Id))
            .Concat((now.TimerGroups ?? []).Where(g => !g.Enabled).Select(g => g.Id)).Concat(commands.Snapshot.Where(c => !c.Enabled).Select(c => c.Id)).ToHashSet();
        _waiting.Remove(all.Where(i => !off.Contains(i.Id)).Select(i => i.Id));
        return [.. all.Where(i => off.Contains(i.Id))];
    }

    /// <summary>The user wants these to stay off, so they are not offered again.</summary>
    public void LeaveOff(IEnumerable<ImportedOffItem> items) => _waiting.Remove(items.Select(i => i.Id));

    /// <summary>What an import left for the user, like signing in; kept until they say it is done.</summary>
    public IReadOnlyList<string> ToDo => _waiting.ToDo;
    internal void KeepToDo(IEnumerable<string> tasks) => _waiting.SetToDo(tasks);
    public void ToDoDone(string task) => _waiting.SetToDo(_waiting.ToDo.Where(t => t != task));

    /// <summary>The actions a command or timer starts, by its id: without one of them switched on it does nothing.</summary>
    public ILookup<Guid, Guid> StartedBy(IReadOnlyCollection<ImportedOffItem> items)
    {
        var starters = items.Where(i => i.Kind is TransferKind.Command or TransferKind.Timer).ToList();
        return (from action in profile.Snapshot.Actions
                from trigger in action.Triggers
                where trigger.Enabled && TransferReferences.TriggerRefs.ContainsKey(trigger.Type)
                let reference = TransferReferences.TriggerRefs[trigger.Type]
                let value = trigger.Settings.GetValueOrDefault(reference.Key)?.Trim() ?? ""
                from starter in starters
                where starter.Kind == reference.Kind && (Guid.TryParse(value, out var id) ? id == starter.Id : value.Equals(starter.Name, StringComparison.OrdinalIgnoreCase))
                select (starter.Id, Action: action.Id)).Distinct().ToLookup(s => s.Id, s => s.Action);
    }

    public TransferBundle Export(ExportSelection selection) =>
        BundleExporter.Create(profile.Snapshot, commands.Snapshot, globals.Snapshot(), selection);

    public string ExportString(ExportSelection selection) => TransferCodec.Encode(Export(selection));

    public TransferTarget CurrentTarget() =>
        TransferTarget.From(profile.Snapshot, commands.Snapshot, globals.Snapshot().Select(g => g.Name));

    /// <summary>Decodes a pasted string or file content and builds the preview. Throws <see cref="TransferFormatException"/>.</summary>
    public ImportPlan Preview(string text)
    {
        if (Profile.SourceProfileText.IsBackup(text)) throw Profile.SourceProfileText.NotHere();
        var payload = TransferCodec.Decode(text);
        if (payload.Kind == PayloadKind.StreamerBot && Profile.SourceProfileText.IsSettings(payload.Json)) throw Profile.SourceProfileText.NotHere();
        TransferBundle bundle;
        ImportReport report;
        if (payload.Kind == PayloadKind.Cuebot)
        {
            bundle = TransferCodec.ParseBundle(payload.Json);
            report = new ImportReport();
        }
        else
        {
            (bundle, report) = new StreamerBotImporter(MappingTable()).Convert(payload.Json);
        }
        return Preview(bundle, payload.Kind, report);
    }

    /// <summary>The same for the JSON of a Streamer.bot folder.</summary>
    internal ImportPlan PreviewStreamerBot(string json)
    {
        var (bundle, report) = new StreamerBotImporter(MappingTable()).Convert(json);
        return Preview(bundle, PayloadKind.StreamerBot, report);
    }

    /// <summary>A plan without items, for an import that only has other data.</summary>
    internal ImportPlan Empty() => Preview(new TransferBundle(), PayloadKind.StreamerBot, new ImportReport());

    private ImportPlan Preview(TransferBundle bundle, PayloadKind kind, ImportReport report)
    {
        var plan = BundleImporter.Preview(bundle, CurrentTarget(), kind, report);
        if (registry?.Invoke() is { } known) FlagUnknownTypes(plan, known);
        plan.ProfileId = ActiveProfile?.Invoke().Id;
        return plan;
    }

    /// <summary>The open profile, and whether Cuebot is switching to another one. The app sets it; null without profiles.</summary>
    public Func<(string? Id, bool Switching)>? ActiveProfile { get; set; }

    private DependencyAnalyzer Analyzer() => new(dependencySources?.Invoke() ?? [], registry?.Invoke());

    /// <summary>
    /// What the included actions of <paramref name="plan"/> need, with the choices made so far. Nothing is started,
    /// connected or changed to find out.
    /// </summary>
    public IReadOnlyList<ImportDependency> Dependencies(ImportPlan plan) => Analyzer().Analyze(plan, CurrentTarget());

    /// <summary>The bundle actions that need something, through other actions of the import too (bundle id → what).</summary>
    public IReadOnlyDictionary<Guid, IReadOnlyList<ImportDependency>> Unresolved(ImportPlan plan) =>
        Unresolved(plan, Dependencies(plan));

    /// <summary>As above, from the result of <see cref="Dependencies"/>.</summary>
    public static IReadOnlyDictionary<Guid, IReadOnlyList<ImportDependency>> Unresolved(ImportPlan plan, IReadOnlyList<ImportDependency> dependencies) =>
        DependencyAnalyzer.PerAction(plan.Bundle.Actions, dependencies).ToDictionary(i => i.Id, i => i.Needs);

    /// <summary>What <paramref name="items"/> still need now, as they are in the profile.</summary>
    public IReadOnlyList<ImportUnresolvedItem> Recheck(IReadOnlyCollection<ImportedOffItem> items)
    {
        var asked = items.Where(i => i.Kind == TransferKind.Action).Select(i => i.Id).ToHashSet();
        if (asked.Count == 0) return [];
        var imported = items.SelectMany(i => i.ImportedActions).Concat(asked).ToHashSet();
        return Check(imported).Where(i => asked.Contains(i.Id)).ToList();
    }

    /// <summary>What the actions of an import that is in still need now, also those that came in switched on.</summary>
    public IReadOnlyList<ImportUnresolvedItem> Recheck(ImportChanges changes) => Check(changes.Actions.Select(a => a.Id).ToHashSet());

    private IReadOnlyList<ImportUnresolvedItem> Check(HashSet<Guid> actionIds)
    {
        var actions = profile.Snapshot.Actions.Where(a => actionIds.Contains(a.Id)).ToList();
        return DependencyAnalyzer.PerAction(actions, Analyzer().Analyze(actions, CurrentTarget()));
    }

    private void ThrowIfOtherProfile(string? id)
    {
        if (ActiveProfile?.Invoke() is { } now && (now.Switching || now.Id != id)) throw new ImportProfileChangedException();
    }

    /// <summary>
    /// Makes a backup before an import that overwrites something and returns its file name, or null when the user
    /// switched those backups off (or there is nothing to back up). Throws when the backup failed. The app sets it.
    /// </summary>
    public Func<string?>? BackupBeforeReplace { get; set; }

    /// <summary>
    /// Writes the included items of <paramref name="plan"/> into the profile, commands and globals: all of them, or none.
    /// Throws <see cref="ImportBackupException"/> before anything changed when the backup failed, and
    /// <see cref="ImportFailedException"/> when a store could not take its part (the others are put back).
    /// </summary>
    public async Task<ImportChanges> ApplyAsync(ImportPlan plan, ImportOptions? options = null)
    {
        await _applying.WaitAsync().ConfigureAwait(false);
        try
        {
            ThrowIfOtherProfile(plan.ProfileId);
            var replaces = plan.Items.Any(i => i.Include && i.HasConflict && i.Mode == ImportMode.Overwrite);
            var backup = (replaces || options?.Backup is not null) && options?.ContinueWithoutBackup != true ? await BackUpAsync(options?.Backup ?? BackupBeforeReplace).ConfigureAwait(false) : null;
            var changes = BundleImporter.Resolve(plan, CurrentTarget());   // after the backup, which can take a while
            changes.Backup = backup;
            ThrowIfOtherProfile(plan.ProfileId);   // the backup can take a while
            await WriteAsync(changes, options?.Also).ConfigureAwait(false);
            ReportUnresolved(changes, plan.ProfileId);
            log?.Info("Import", $"Imported '{plan.Bundle.Header.Name}': {changes.Summary}");
            return changes;
        }
        finally
        {
            _applying.Release();
        }
    }

    /// <summary>The import is in by now, so a check that fails must not look like an import that failed.</summary>
    private void ReportUnresolved(ImportChanges changes, string? profileId)
    {
        var ids = changes.Actions.Select(a => a.Id).ToHashSet();
        foreach (var item in changes.SwitchedOff) (item.ImportedActions, item.ProfileId) = (ids, profileId);
        _waiting.Add(changes.SwitchedOff);
        try
        {
            changes.Unresolved = Check(ids);
            var needs = changes.Unresolved.ToDictionary(u => u.Id, u => u.Needs);
            foreach (var item in changes.SwitchedOff) item.Unresolved = needs.GetValueOrDefault(item.Id) ?? [];
        }
        catch (Exception ex)
        {
            log?.Error("Import", "Could not check what the imported actions need", ex);
        }
    }

    /// <summary>
    /// Switches on items an import brought in off. Returns how many were switched on (deleted ones are skipped). Throws
    /// <see cref="ImportUnresolvedException"/>, with nothing switched on, when one of them still needs something, unless
    /// <paramref name="evenUnresolved"/>: that is the user's own choice, after reading what is missing.
    /// </summary>
    public async Task<int> EnableAsync(IReadOnlyCollection<ImportedOffItem> items, bool evenUnresolved = false)
    {
        foreach (var item in items) ThrowIfOtherProfile(item.ProfileId);
        if (!evenUnresolved && Recheck(items) is { Count: > 0 } unresolved) throw new ImportUnresolvedException(unresolved);
        var count = 0;
        var ids = items.Where(i => i.Kind is TransferKind.Action or TransferKind.Timer or TransferKind.TimerGroup).Select(i => (i.Kind, i.Id)).ToHashSet();
        if (ids.Count > 0)
        {
            await profile.EditAsync(p =>
            {
                foreach (var action in p.Actions.Where(a => !a.Enabled && ids.Contains((TransferKind.Action, a.Id))))
                {
                    action.Enabled = true;
                    count++;
                }
                foreach (var timer in p.Timers.Where(t => !t.Enabled && ids.Contains((TransferKind.Timer, t.Id))))
                {
                    timer.Enabled = true;
                    count++;
                }
                foreach (var group in (p.TimerGroups ?? []).Where(g => !g.Enabled && ids.Contains((TransferKind.TimerGroup, g.Id))))
                {
                    group.Enabled = true;
                    count++;
                }
            }).ConfigureAwait(false);
        }
        foreach (var item in items.Where(i => i.Kind == TransferKind.Command))
            if (commands.SetEnabled(item.Id, true)) count++;
        log?.Info("Import", $"Switched on {count} imported item(s)");
        return count;
    }

    private async Task<string?> BackUpAsync(Func<string?>? make)
    {
        if (make is not { } backup) return null;
        try
        {
            return await Task.Run(() =>
            {
                // The backup reads the files, so the latest edits have to be in them.
                if ((profile.TrySave() ?? commands.TrySave() ?? globals.TrySave()) is { } unsaved) throw new IOException(unsaved.Message, unsaved);
                return backup();
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            log?.Error("Import", "The backup before the import failed, so nothing was imported", ex);
            throw new ImportBackupException($"The backup before the import failed, so nothing was imported: {ex.Message}", ex);
        }
    }

    /// <summary>
    /// Commands, then globals, then the profile (whose actions use them), each saved to disk before the next. When one
    /// fails, that one and the earlier ones are put back.
    /// </summary>
    private async Task WriteAsync(ImportChanges changes, Func<ImportChanges, Task>? also)
    {
        var undo = new Stack<(string Store, Func<Task<Exception?>> Undo)>();
        var store = "";
        try
        {
            store = "commands";
            if (changes.Commands.Count > 0)
            {
                var before = changes.Commands.Select(c => (c.Id, Old: commands.Get(c.Id))).ToList();
                undo.Push((store, () => PutBackCommands(before)));
                foreach (var command in changes.Commands) commands.Save(command);
                ThrowIfUnsaved(commands.TrySave());
            }

            store = "global variables";
            if (changes.Globals.Count > 0)
            {
                var existing = globals.Snapshot().ToDictionary(g => g.Name, StringComparer.OrdinalIgnoreCase);
                var before = changes.Globals.Select(g => (g.Name, Old: existing.GetValueOrDefault(g.Name))).ToList();
                undo.Push((store, () => PutBackGlobals(before)));
                foreach (var global in changes.Globals) globals.SetValue(global.Name, VariableValues.Normalize(global.Value), global.Persisted);
                ThrowIfUnsaved(globals.TrySave());
            }

            store = "actions, queues and timers";
            if (changes.Queues.Count + changes.Timers.Count + changes.TimerGroups.Count + changes.ChatGames.Count + changes.Actions.Count > 0)
            {
                List<Action<BotProfile>> putBack = [];
                undo.Push((store, () => PutBackProfile(putBack)));
                await profile.EditAsync(p =>
                {
                    putBack.Add(Upsert(p, x => x.Queues, changes.Queues, q => q.Id));
                    putBack.Add(Upsert(p, x => x.Timers, changes.Timers, t => t.Id));
                    if (changes.TimerGroups.Count > 0)
                    {
                        var wasMissing = p.TimerGroups is null;
                        var undoGroups = Upsert(p, x => x.TimerGroups ??= [], changes.TimerGroups, g => g.Id);
                        putBack.Add(wasMissing ? x => x.TimerGroups = null : undoGroups);
                    }
                    if (changes.ChatGames.Count > 0)
                    {
                        var wasMissing = p.ChatGames is null;
                        var undoGames = Upsert(p, x => x.ChatGames ??= [], changes.ChatGames, g => g.Id);
                        putBack.Add(wasMissing ? x => x.ChatGames = null : undoGames);
                    }
                    KeepReviews(p, changes.Actions);
                    putBack.Add(Upsert(p, x => x.Actions, changes.Actions, a => a.Id));
                }).ConfigureAwait(false);
                ThrowIfUnsaved(profile.TrySave());
            }

            store = "viewers, counters and settings";
            if (also is not null) await also(changes).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            var kept = new List<string>();
            if (ex is StreamerBot.Folder.ImportPartsNotPutBackException) kept.Add(store);
            var saving = "";
            while (undo.TryPop(out var step))
            {
                try
                {
                    if (await step.Undo().ConfigureAwait(false) is not { } unsaved) continue;
                    // The store that failed never got the import onto the disk; an earlier one did, so its file is behind.
                    if (step.Store == store) saving = $" Cuebot keeps trying to save your {store}.";
                    else kept.Add($"{step.Store} (not saved to disk yet, Cuebot keeps trying: {unsaved.Message})");
                }
                catch (Exception undoError)
                {
                    kept.Add($"{step.Store} ({undoError.Message})");
                }
            }
            var message = $"The import stopped while saving your {store}: {ex.Message} "
                + (kept.Count == 0
                    ? "Nothing was imported; everything is as it was before." + saving
                    : $"Cuebot could not put everything back: check your {string.Join(", ", kept)}.");
            log?.Error("Import", message, ex);
            throw new ImportFailedException(message, kept.Count == 0, ex);
        }
    }

    private Task<Exception?> PutBackCommands(List<(Guid Id, CommandDefinition? Old)> before)
    {
        // One failing listener must not keep the rest from being put back.
        var errors = new List<Exception>();
        foreach (var (id, old) in before)
        {
            Try(errors, () =>
            {
                if (old is not null) commands.Save(old);
                else commands.Remove(id);
            });
        }
        var current = commands.Snapshot.ToDictionary(c => c.Id);
        var ok = before.All(b => b.Old is null
            ? !current.ContainsKey(b.Id)
            : current.TryGetValue(b.Id, out var now) && Storage.Json.Same(now, b.Old));
        ThrowIfNotPutBack(ok, errors);
        return Task.FromResult(commands.TrySave());
    }

    private Task<Exception?> PutBackGlobals(List<(string Name, GlobalVariableInfo? Old)> before)
    {
        var errors = new List<Exception>();
        foreach (var (name, old) in before)
        {
            Try(errors, () =>
            {
                if (old is not null) globals.SetValue(old.Name, old.Value, old.Persisted);
                else globals.Remove(name);
            });
        }
        var ok = before.All(b => globals.Contains(b.Name) == b.Old is not null && (b.Old is null || Equals(globals.GetValue(b.Name), b.Old.Value)));
        ThrowIfNotPutBack(ok, errors);
        return Task.FromResult(globals.TrySave());
    }

    private async Task<Exception?> PutBackProfile(List<Action<BotProfile>> putBack)
    {
        var errors = new List<Exception>();
        var done = false;
        try
        {
            await profile.EditAsync(p =>
            {
                foreach (var undo in putBack) undo(p);
                done = true;
            }).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            errors.Add(ex);
        }
        ThrowIfNotPutBack(done, errors);
        return profile.TrySave();
    }

    private static void Try(List<Exception> errors, Action action)
    {
        try { action(); }
        catch (Exception ex) { errors.Add(ex); }
    }

    /// <summary>A listener that throws after the data was put back does not make the data wrong.</summary>
    private static void ThrowIfNotPutBack(bool putBack, List<Exception> errors)
    {
        if (!putBack) throw errors.FirstOrDefault() ?? new InvalidOperationException("it changed meanwhile");
    }

    private static void ThrowIfUnsaved(Exception? error)
    {
        if (error is not null) throw new IOException(error.Message, error);
    }

    private StreamerBotMappingTable MappingTable()
    {
        var table = StreamerBotMappingTable.CreateDefault();
        var file = paths?.File(MappingFileName);
        if (file is null || !File.Exists(file)) return table;
        try
        {
            table.AddAliasesJson(File.ReadAllText(file));
        }
        catch (Exception ex) when (ex is TransferFormatException or IOException or UnauthorizedAccessException)
        {
            log?.Warn("Import", $"{MappingFileName} ignored: {ex.Message}");
        }
        return table;
    }

    private static void FlagUnknownTypes(ImportPlan plan, Registry registry)
    {
        foreach (var action in plan.Bundle.Actions)
        {
            var item = plan.Items.FirstOrDefault(i => i.Kind == TransferKind.Action && i.SourceId == action.Id);
            var missing = TransferReferences.Walk(action.SubActions).Select(s => s.Type).Where(t => registry.GetSubAction(t) is null)
                .Concat(action.Triggers.Select(t => t.Type).Where(t => registry.GetTrigger(t) is null))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var type in missing)
            {
                var message = $"'{action.Name}' uses '{type}', which this Cuebot does not have (is its module enabled?).";
                item?.Warnings.Add(message);
                if (!plan.Report.Warnings.Contains(message)) plan.Report.Warnings.Add(message);
            }
        }
    }

    /// <summary>Replacing a reviewed action from a file does not lift its review: what came in has to be approved.</summary>
    private static void KeepReviews(BotProfile profile, IEnumerable<ActionDefinition> incoming)
    {
        foreach (var action in incoming.Where(a => a.Review is null))
            action.Review = ActionReview.Unapproved(profile.Actions.FirstOrDefault(a => a.Id == action.Id)?.Review);
    }

    /// <summary>Adds or replaces the items and returns what undoes it (the replaced objects themselves go back).</summary>
    private static Action<BotProfile> Upsert<T>(BotProfile p, Func<BotProfile, List<T>> listOf, List<T> items, Func<T, Guid> id) where T : class
    {
        var before = new List<(Guid Id, T? Old)>();
        var list = listOf(p);
        foreach (var item in items)
        {
            var index = list.FindIndex(x => id(x) == id(item));
            before.Add((id(item), index >= 0 ? list[index] : null));
            if (index >= 0) list[index] = item;
            else list.Add(item);
        }
        return profile =>
        {
            var current = listOf(profile);
            for (var i = before.Count - 1; i >= 0; i--)
            {
                var (key, old) = before[i];
                var index = current.FindIndex(x => id(x) == key);
                if (old is null)
                {
                    if (index >= 0) current.RemoveAt(index);
                }
                else if (index >= 0) current[index] = old;
                else current.Add(old);
            }
        };
    }
}
