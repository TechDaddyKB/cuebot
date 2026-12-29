using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Transfer.Profile.Voices;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>
/// Works out what an import of a source profile would do, and changes nothing. The outcomes are those of the
/// <see cref="MoveReport"/>; what is new, changed or edited comes from the ledger and from Cuebot as it is now.
/// </summary>
public sealed class ImportPlanner
{
    private readonly ProfileService _profile;
    private readonly CommandStore _commands;
    private readonly GlobalVariables _globals;
    private readonly IReadOnlyList<IImportStore> _stores;
    private readonly ImportLedger _ledger;
    private readonly ImportToDoList _toDo;
    private readonly Func<IEnumerable<IProfileImportPart>> _parts;
    private readonly TimeProvider _time;
    private readonly Func<string?> _profileId;
    private readonly Func<ImportVoiceList?> _voices;

    /// <summary>What the parts know about currencies, for the report.</summary>
    internal IImportLinks? Links { get; init; }

    internal ImportPlanner(ProfileService profile, CommandStore commands, GlobalVariables globals, IReadOnlyList<IImportStore> stores, ImportLedger ledger,
        ImportToDoList toDo, Func<IEnumerable<IProfileImportPart>> parts, TimeProvider time, Func<string?> profileId, Func<ImportVoiceList?> voices) =>
        (_profile, _commands, _globals, _stores, _ledger, _toDo, _parts, _time, _profileId, _voices) = (profile, commands, globals, stores, ledger, toDo, parts, time, profileId, voices);

    /// <summary>For the window: read the source and plan away from the UI thread.</summary>
    public Task<ProfileImportPlan> PlanAsync(SourceProfile source, MoveReport? report = null, ProfileImportOptions? options = null, CancellationToken cancel = default) =>
        Task.Run(() => Plan(source, report, options, cancel), cancel);

    /// <param name="report">The report the streamer read; made here when there is none.</param>
    /// <param name="viewers">Told how many viewers the report has counted.</param>
    public ProfileImportPlan Plan(SourceProfile source, MoveReport? report = null, ProfileImportOptions? options = null, CancellationToken cancel = default, IProgress<long>? viewers = null)
    {
        options ??= new();
        var voices = _voices();
        // Answers, voices, output devices or alias names may have changed since the report was shown.
        if (report is not null && (report.ReadId != source.ReadId || report.SpeechChoices != options.Speech || report.VoiceNames?.Voices != voices)) report = null;
        return Plan(source, report, options, ViewerAccounts.Of(source, cancel), report is not null ? report.VoiceNames : voices is null ? null : new VoiceNames(source.Info.Id, voices), cancel, viewers);
    }

    /// <summary>
    /// The same source with other answers, for Cuebot as it is now. The source may be closed: what an import needs of it was read
    /// for the first plan.
    /// </summary>
    public Task<ProfileImportPlan> PlanAgainAsync(ProfileImportPlan plan, ProfileImportOptions options, CancellationToken cancel = default) => Task.Run(() =>
    {
        var voices = _voices();
        var same = plan.Report.SpeechChoices == options.Speech && plan.Report.VoiceNames?.Voices == voices;
        return Plan(plan.Profile, same ? plan.Report : null, options, plan.Accounts, same ? plan.Report.VoiceNames : voices is null ? null : new VoiceNames(plan.Profile.Info.Id, voices), cancel);
    }, cancel);

    /// <summary>The same plan for Cuebot as it is now.</summary>
    internal ProfileImportPlan Again(ProfileImportPlan plan, CancellationToken cancel = default) => Plan(plan.Profile, plan.Report, plan.Options, plan.Accounts, plan.Report.VoiceNames, cancel);

    private ProfileImportPlan Plan(SourceProfile source, MoveReport? report, ProfileImportOptions options, ViewerAccounts accounts, VoiceNames? voices, CancellationToken cancel, IProgress<long>? viewers = null)
    {
        var builder = new ProfileImportBuilder(source, options, _profile.Snapshot, _commands.Snapshot, _globals, _stores, _ledger, accounts, cancel)
        {
            VoiceNames = voices, AudioDevices = voices?.Voices.Devices,
        };
        foreach (var part in _parts().OrderBy(p => p.Order)) part.Plan(builder);
        cancel.ThrowIfCancellationRequested();

        var drafts = builder.Drafts.ToDictionary(d => d.Source);
        var current = drafts.Values.SelectMany(d => d.Parts).GroupBy(p => p.Store)
            .ToDictionary(g => g.Key, g => g.Key.Read([.. g.Select(p => p.Key)]));
        var edits = new List<ProfileImportEdit>();
        var decided = drafts.Values.ToDictionary(d => d.Source, d => Decide(d, options, current, source.Info.Saved, edits));
        string? skippedViewers = null;
        if (builder.Viewers is { } prepared)
        {
            var viewersDecision = decided[ViewerImport.All];
            if (viewersDecision.Parts.Count == 0)
            {
                skippedViewers = viewersDecision.Why;
                prepared.Preview = ViewerImport.Skipped(prepared.Preview, skippedViewers);
            }
            else ViewerImport.Tasks(builder, prepared.Preview);
        }

        // The currency part has now resolved names and the streamer's choices for this plan.
        var planned = decided.Where(d => d.Value.Parts.Count > 0).Select(d => d.Key).ToHashSet();
        if (source.CommandGroups.Count + source.CooldownGroups.Count > 0)
        {
            GroupUse.Of(source, planned).Describe(builder, drafts);
            foreach (var draft in builder.Drafts)
                if (drafts.TryAdd(draft.Source, draft))
                    decided.Add(draft.Source, Decide(draft, options, current, source.Info.Saved, edits));
        }
        var counted = drafts.Values.Where(d => d.Counted is not null).GroupBy(d => (d.Source.Section, d.Name)).ToDictionary(g => g.Key, g => Count(g).ToList());
        foreach (var rows in builder.Counts.GroupBy(c => (c.Source.Section, c.Name))) counted[rows.Key] = [.. rows.Select(Counted)];
        // The report says what this plan decided. One that was made without a plan, or for other choices, is made new.
        // Waiting accounts, edited strikes and the decision to skip all viewers can change between previews.
        var decisions = new MoveDecisions(drafts.Values.Where(d => d.Counted is null).ToDictionary(d => d.Source, d => decided[d.Source] is var made
            ? new MoveDecision(made.Status, made.Why, made.IsFinal, d.KeptOff, d.Blocked, d.Placeholders) : null!), planned, counted.Values.SelectMany(c => c)) { QuoteDates = options.QuoteDates };
        if (builder.Viewers is not null || report?.Decided != decisions.Stamp)
            report = MoveReportBuilder.Build(source, voices, options.Speech, Links, cancel, viewers, builder.Reads, decisions, builder.Viewers?.Preview, skippedViewers);
        foreach (var line in report.Items)
            if (line.Id is { } id && drafts.TryGetValue(id, out var draft))
                foreach (var left in line.Reasons.Where(r => r.IsLeftBehind)) draft.Note(left.Where.Length > 0 ? $"{left.Where}: {left.Text}" : left.Text);
        var written = decided.Values.SelectMany(d => d.Parts).Where(p => p.Write is not null).ToList();
        NameTargets(written);

        var items = new List<ProfileImportItem>();
        var listed = new HashSet<SourceId>();
        foreach (var line in report.Items)
        {
            // Rows that could not be read stay with the report: the import never sees them.
            if (line.Id is null && line.Outcome != MoveOutcome.NotRead && builder.Replaced.Contains(line.Section))
            {
                if (counted.GetValueOrDefault((line.Section, line.Name)) is { } rows && rows.FindIndex(r => r.Count == line.Count && r.Reasons.All(line.Reasons.Contains)) is >= 0 and var at)
                {
                    var row = rows[at];
                    items.Add(new()
                    {
                        Source = row.Source, Name = row.Name, Group = row.Group, Kind = row.Kind, Count = row.Count, Outcome = line.Outcome, Reasons = line.Reasons,
                        Status = row.Status, Why = row.Why, BackupIsNewer = row.BackupIsNewer,
                    });
                    rows.RemoveAt(at);
                }
                continue;
            }
            var draft = line.Id is { } id && listed.Add(id) ? drafts.GetValueOrDefault(id) : null;
            items.Add(Item(line, draft, draft is null ? null : decided[draft.Source]));
        }
        // What the report has no line for, such as the queues.
        foreach (var draft in drafts.Values.Where(d => d.Counted is null && d.IsListed && !listed.Contains(d.Source)))
            items.Add(Item(new MoveItem { Id = draft.Source, Section = draft.Source.Section, Group = draft.Group, Name = draft.Name, Kind = draft.Kind, Outcome = MoveOutcome.Ready }, draft, decided[draft.Source]));

        items.AddRange(counted.Values.SelectMany(c => c));

        var tasks = report.Tasks.Where(t => !builder.Answered.Contains(t.Text)).Concat(builder.Tasks).ToList();
        var notes = items.Where(i => i.Placeholders.Count > 0 && planned.Contains(i.Source)).Select(i => i.Name).ToArray();
        if (notes.Length > 0)
            tasks.Add(new(MoveTaskKind.Look, "Look at the steps that did not come over. They are notes in the imported actions.", notes));
        if (decided.Values.SelectMany(d => d.Parts).Any(p => p.Planned.Store.Kind == ActionStore.Id))
            tasks.Add(new(MoveTaskKind.Review, "Read the imported actions, approve them, and switch them on.", []));

        var off = SwitchedOff(items, decided, drafts).DistinctBy(i => i.Id).ToArray();
        var changes = Changes(decided.Values, tasks, source.Info.Saved, off.Where(i => i.WasOn).Select(i => i.Id).ToHashSet());
        var age = !decided.Values.Any(d => d.Older) ? ImportSourceAge.Newer : source.Info.Saved is null ? ImportSourceAge.Unknown : ImportSourceAge.Older;
        return new ProfileImportPlan
        {
            ProfileId = _profileId(), Profile = source, Report = report, Options = options, Accounts = accounts, Items = items, Tasks = tasks,
            Questions = ImportQuestions.Of(source, voices, options.Speech, age, planned, cancel),
            Prepared = builder.Viewers, Edits = edits, Changes = changes, SwitchedOff = off,
            Signature = ImportJson.Hash($"{builder.Viewers?.BalanceStamp:X8} " + string.Join('\n', decided.Values.SelectMany(d => d.Parts.Select(p => $"{p.Planned.Entry:D} {d.Status} {p.Write is not null} {p.Print} {(p.Now is null ? "-" : ImportJson.Hash(p.Now))}")))),
        };

        // One line for all rows that share their fate.
        IEnumerable<ProfileImportItem> Count(IEnumerable<ProfileImportDraft> rows) => rows
            .GroupBy(d => (d.Source.Section, d.Group, d.Name, d.Kind, Reason: d.Counted!, decided[d.Source].Status, decided[d.Source].Why, decided[d.Source].Newer))
            .Select(g => Rows(new SourceId(g.Key.Section, ""), g.Key.Name, g.Key.Group, g.Key.Kind, g.LongCount(), g.Key.Reason, g.Key.Status, g.Key.Why, g.Key.Newer));

        ProfileImportItem Counted(CountedRows rows)
        {
            var item = decided[rows.Item];
            var comes = item.Status is ProfileImportStatus.New or ProfileImportStatus.Changed or ProfileImportStatus.Unchanged;
            return Rows(rows.Source, rows.Name, rows.Group, rows.Kind, rows.Count, rows.Reason, comes ? rows.Status ?? item.Status : item.Status, comes ? rows.Why : item.Why, item.Newer);
        }

        static ProfileImportItem Rows(SourceId source, string name, MoveGroup group, string kind, long count, MoveReason judged, ProfileImportStatus status, string why, bool newer)
        {
            var reasons = MoveDecisions.Settle(status, why, judged);
            return new()
            {
                Source = source, Name = name, Group = group, Kind = kind, Count = count, Outcome = reasons.Max(r => r.Outcome), Reasons = [.. reasons.Where(r => r.Text.Length > 0)],
                Status = status, Why = why, BackupIsNewer = newer,
            };
        }
    }

    /// <summary>One Cuebot item with what becomes of it.</summary>
    private sealed class Part(ImportPart part, string? now, string print)
    {
        public ImportPart Planned => part;
        public string? Now => now;

        /// <summary>The print of the source's version.</summary>
        public string Print => print;

        /// <summary>What is written, or null.</summary>
        public string? Write { get; set; }

        /// <summary>It is there already but not in the ledger, for example after an older backup of Cuebot was put back.</summary>
        public bool Adopt { get; set; }
        public bool SwitchChanged { get; set; }
    }

    /// <param name="Older">The file is older than the last one used, or does not say how old it is, whatever was answered about that.</param>
    /// <param name="IsFinal">It stays out, and not because of what it is.</param>
    private sealed record Decision(ProfileImportStatus Status, string Why, bool Newer, List<Part> Parts, bool Older = false, bool IsFinal = false);

    private Decision Decide(ProfileImportDraft draft, ProfileImportOptions options,
        Dictionary<IImportStore, IReadOnlyDictionary<string, string>> current, DateTimeOffset? saved, List<ProfileImportEdit> edits)
    {
        if (draft.Clashes is { } clash) return new(ProfileImportStatus.Clash, clash, false, [], IsFinal: true);
        if (draft.Skipped is { } why) return new(ProfileImportStatus.Skipped, why, false, [], IsFinal: draft.IsLeftOut);
        if (draft.Inside is { } how) return new(ProfileImportStatus.Inside, how, false, []);
        if (draft.Parts.Count == 0) return new(ProfileImportStatus.Skipped, "Cuebot cannot bring this over yet.", false, []);

        var parts = new List<Part>();
        Part? touched = null;   // what the streamer changed or deleted: a reply inside a game only when nothing else was
        bool added = false, changed = false, edited = false, deleted = false, newer = false, older = false;
        foreach (var part in draft.Parts)
        {
            var now = current[part.Store].GetValueOrDefault(part.Key);
            var entry = _ledger.Find(part.Entry);
            var known = entry?.Print;
            // What a later look would merely pick differently, such as which voice of this computer, is decided once.
            var state = new Part(part, now, known is not null && now is not null && part.Store.SamePick(now, part.Json) ? known : part.Store.Print(part.Json));
            parts.Add(state);
            state.SwitchChanged = entry is not null && entry.WasOn != part.WasOn;
            var differs = known is not null && (state.SwitchChanged || !part.Store.SamePrint(known, state.Print));
            older |= differs && (saved < entry?.SourceSaved || draft.AsksWithoutDate && saved is null && entry?.SourceSaved is not null);
            var isNewer = differs && !older;
            if (now is null)
            {
                deleted |= known is not null;
                if (known is not null) Touched(state);
                added |= known is null;
                newer |= isNewer;
            }
            else if (part.Store.Print(now) is var print && part.Store.SamePrint(state.Print, print))
            {
                state.Adopt = known is null || isNewer;
                changed |= state.SwitchChanged;
            }
            else if (known is null || !part.Store.SamePrint(known, print))
            {
                edited = true;
                Touched(state);
                newer |= isNewer;
            }
            else changed = true;
        }

        if (options.Leave.Contains(draft.Source)) return new(ProfileImportStatus.Skipped, "You left it out.", false, [], IsFinal: true);
        var status = deleted ? ProfileImportStatus.YouDeleted : edited ? ProfileImportStatus.YouChanged
            : changed || added && parts.Any(p => p.Now is not null) ? ProfileImportStatus.Changed : added ? ProfileImportStatus.New : ProfileImportStatus.Unchanged;
        // A counted line (for example quotes) can stand for many independent choices.
        if ((deleted || edited) && draft.Source != ViewerImport.All && parts.Any(p => _ledger.Find(p.Planned.Entry) is not null))
        {
            var first = (touched ?? parts[0]).Planned;
            var label = first.Store.Kind switch
            {
                QuoteImportStore.Id when first.Key != QuoteImportStore.Numbering => $"Quote #{first.Key}",
                GlobalStore.Id => $"Counter {first.Key} (backup value {ImportJson.Read<ImportedGlobal>(first.Json).Value})",
                _ => $"{first.Store.Title} — {first.Store.Name(first.Key, first.Json)}",
            };
            edits.Add(new(draft.Source, label, deleted));
        }
        if ((deleted || edited) && !options.TakeBackupVersion.Contains(draft.Source))
            return new(status, deleted ? "You deleted it in Cuebot, so it stays away." : "You changed it in Cuebot, so it stays as it is.", newer, [], IsFinal: true);
        older &= !deleted && !edited;
        if (older && !options.UseOlderBackup && !options.TakeBackupVersion.Contains(draft.Source))
            return new(ProfileImportStatus.Skipped, (saved is null ? "This file does not say when it was made, so it may be older than the last one." : "This file is older than the last one used for this item.") + " Choose its version to replace the current one.", false, [], true);
        if (deleted || edited) status = parts.All(p => p.Now is null) ? ProfileImportStatus.New : ProfileImportStatus.Changed;

        foreach (var part in parts.Where(p => p.SwitchChanged || p.Now is null || !p.Planned.Store.SamePrint(p.Print, p.Planned.Store.Print(p.Now))))
            part.Write = part.Now is null ? part.Planned.Json : part.Planned.Store.Update(part.Now, part.Planned.Json, draft.KeptOff.Count == 0 && part.Planned.WasOn);
        // A change of words or price is a new way to run the action, even when all its steps are identical.
        if (parts.Any(p => p.Planned.Store.Kind is ChatCommandStore.Id or GameStore.Id && p.Write is not null))
            foreach (var action in parts.Where(p => p.Planned.Store.Kind == ActionStore.Id && p.Write is null && p.Now is not null))
                action.Write = ActionStore.Lock(action.Now!);
        return new(status, "", false, parts, older);

        void Touched(Part part)
        {
            if (touched is null || touched.Planned.Store.Kind == ActionStore.Id && part.Planned.Store.Kind != ActionStore.Id) touched = part;
        }
    }

    /// <summary>
    /// The import names other actions by id. In the actions that are written it says their names instead, as the editor does,
    /// wherever a name leads to exactly that action.
    /// </summary>
    private void NameTargets(List<Part> written)
    {
        var actions = Named(_profile.Snapshot.Actions.Select(a => (a.Id, a.Name)), ActionStore.Id, json => ImportJson.Read<ActionDefinition>(json).Name);
        var queues = Named(_profile.Snapshot.Queues.Select(q => (q.Id, q.Name)), QueueStore.Id, json => ImportJson.Read<QueueDefinition>(json).Name);
        var single = actions.Values.GroupBy(n => n, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() == 1).Select(g => g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var part in written.Where(p => p.Planned.Store.Kind == ActionStore.Id))
        {
            var action = ImportJson.Read<ActionDefinition>(part.Write!);
            TransferReferences.Rewrite(action, (kind, value) =>
            {
                if (!Guid.TryParse(value, out var id)) return null;
                if (kind == TransferKind.Queue) return queues.GetValueOrDefault(id, "");
                return kind == TransferKind.Action && actions.TryGetValue(id, out var name) && single.Contains(name) && TransferReferences.IsLiteral(name) && !Guid.TryParse(name, out _) ? name : null;
            });
            part.Write = ImportJson.Write(action);
        }

        Dictionary<Guid, string> Named(IEnumerable<(Guid Id, string Name)> now, string store, Func<string, string> nameOf)
        {
            var names = now.DistinctBy(n => n.Id).ToDictionary(n => n.Id, n => n.Name.Trim());
            foreach (var part in written.Where(p => p.Planned.Store.Kind == store)) names[Guid.Parse(part.Planned.Key)] = nameOf(part.Write!).Trim();
            return names;
        }
    }

    private List<ImportChange> Changes(IEnumerable<Decision> decisions, List<MoveTask> tasks, DateTimeOffset? saved, HashSet<Guid> offered)
    {
        var changes = new List<ImportChange>();
        var at = _time.GetUtcNow();
        foreach (var decision in decisions)
            foreach (var part in decision.Parts)
            {
                // Every part of one item is undone or kept together with the others.
                var owner = decision.Parts[0].Planned.Entry;
                if (part.Write is { } json) changes.Add(new(part.Planned.Store, owner, new(part.Planned.Key, part.Now, json), part.Print));
                if (part.Write is null && !part.Adopt) continue;
                var key = part.Planned.Entry.ToString("D");
                var entry = ImportJson.Write(new ImportLedgerEntry { Source = owner, Kind = part.Planned.Store.Kind, Print = part.Print, WasOn = part.Planned.WasOn, OfferSwitchOn = offered.Contains(part.Planned.Entry), At = at, SourceSaved = saved });
                changes.Add(new(_ledger, owner, new(key, _ledger.Read([key]).GetValueOrDefault(key), entry), _ledger.Print(entry)));
            }
        var list = _toDo.From(tasks);
        var now = _toDo.Read([ImportToDoList.Key]).GetValueOrDefault(ImportToDoList.Key);
        // The list belongs to an import that brings something, or to the first one.
        if (list != now && (changes.Count > 0 || now is null)) changes.Add(new(_toDo, Guid.Empty, new(ImportToDoList.Key, now, list), list is null ? null : _toDo.Print(list)));
        return changes;
    }

    private static ProfileImportItem Item(MoveItem line, ProfileImportDraft? draft, Decision? decision) => new()
    {
        Source = line.Id ?? new SourceId(line.Section, ""), Name = line.Name, Group = line.Group, Kind = line.Kind, Count = line.Count, Outcome = decision is { IsFinal: true } ? line.Outcome : Held(line.Outcome, draft), Reasons = line.Reasons,
        Status = decision?.Status ?? (line.IsPartOfOthers ? ProfileImportStatus.Inside : ProfileImportStatus.Skipped),
        Why = decision?.Why ?? (line.Outcome == MoveOutcome.NotRead ? "It could not be read." : line.Reasons.FirstOrDefault()?.Text ?? "There is no separate item to import."),
        BackupIsNewer = decision?.Newer ?? false, WasOn = draft?.Parts.FirstOrDefault(p => p.Store.Kind == GameStore.Id)?.WasOn ?? draft?.Parts.Any(p => p.WasOn) ?? false,
        KeptOff = decision is { IsFinal: true } ? [] : draft?.KeptOff ?? [],
        Notes = decision is { IsFinal: true } ? [] : draft?.Notes ?? [],
        Placeholders = decision is { IsFinal: true } ? [] : draft?.Placeholders ?? [],
    };

    /// <summary>Something the import could not do never looks as if it works. The lines of the report know that already.</summary>
    private static MoveOutcome Held(MoveOutcome outcome, ProfileImportDraft? draft) =>
        draft is { KeptOff.Count: > 0 } or { Placeholders.Count: > 0 } && outcome < MoveOutcome.NeedsYou ? MoveOutcome.NeedsYou : outcome;

    /// <summary>What comes in switched off and may be switched on after reading it.</summary>
    private static IEnumerable<ImportedOffItem> SwitchedOff(IEnumerable<ProfileImportItem> items, Dictionary<SourceId, Decision> decided, Dictionary<SourceId, ProfileImportDraft> drafts)
    {
        foreach (var item in items)
        {
            if (!item.IsWritten || item.KeptOff.Count > 0 || !decided.TryGetValue(item.Source, out var decision)) continue;
            foreach (var part in decision.Parts.Where(p => p.Write is not null && (p.Now is null || p.Planned.Store.Kind == ActionStore.Id)))
            {
                (TransferKind Kind, bool On) made = part.Planned.Store.Kind switch
                {
                    ActionStore.Id => (TransferKind.Action, ImportJson.Read<ActionDefinition>(part.Write!).Enabled),
                    ChatCommandStore.Id => (TransferKind.Command, ImportJson.Read<CommandDefinition>(part.Write!).Enabled),
                    TimerGroupStore.Id => (TransferKind.TimerGroup, ImportJson.Read<TimerGroupDefinition>(part.Write!).Enabled),
                    _ => (TransferKind.Global, true),
                };
                if (made.On) continue;
                yield return new ImportedOffItem(made.Kind, Guid.Parse(part.Planned.Key), part.Planned.Store.Name(part.Planned.Key, part.Write!), part.Planned.WasOn,
                    made.Kind == TransferKind.Action ? "Comes from your other bot. Read it first." : "", [.. drafts[item.Source].Notes]);
            }
        }
    }
}
