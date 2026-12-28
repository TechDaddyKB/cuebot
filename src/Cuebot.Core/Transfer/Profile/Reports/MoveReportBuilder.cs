using System.Globalization;
using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Core.Transfer.Profile.Voices;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>
/// Joins a source profile with the list of destinations into a <see cref="MoveReport"/>. It only reads: nothing in Cuebot
/// or in the source changes. An item gets the outcome of its worst part, and every row of the source ends in one outcome.
/// </summary>
public sealed partial class MoveReportBuilder
{
    private const int MostTextCodeTasks = 200;

    private readonly ProfileDestinationCatalog _catalog;
    private readonly SourceProfile _profile;
    private readonly StepDestinations _steps;
    private readonly TextCodeNames _names;
    private readonly MoveTasks _tasks = new();
    private readonly List<Draft> _drafts = [];
    private readonly Dictionary<SourceId, Draft> _byId = [];
    private readonly Dictionary<string, long> _kinds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _services = new(StringComparer.OrdinalIgnoreCase);
    private readonly Import.IImportLinks _links;
    private readonly Dictionary<Guid, SourceCommand> _own = [];
    private readonly CancellationToken _cancel;
    private bool _hasChatReplies, _hasSteps;
    private Import.ViewerImportPreview? ViewerPreview { get; init; }
    private string? SkippedViewers { get; init; }

    private MoveReportBuilder(SourceProfile profile, ProfileDestinationCatalog catalog, VoiceNames? voices, SpeechChoices speech, Import.IImportLinks links, CancellationToken cancel,
        SourceReads? reads = null, MoveDecisions? decisions = null)
    {
        (_reads, _decisions, _planned) = (reads, decisions, decisions?.Planned ?? new HashSet<SourceId>());
        (_profile, _catalog, _cancel, _speech, _links, _voiceNames, _steps, _names) = (profile, catalog, cancel, speech, links, voices,
            new StepDestinations(catalog, profile.Settings.Choice("DefaultStreamingSoftware")?.Number, profile.Widgets, profile.OverlayPages), new TextCodeNames(profile));
        foreach (var command in profile.Commands)
            if (command.OwnId is { } id) _own.TryAdd(id, command);
    }

    /// <param name="viewers">Told now and then how many viewers were looked at.</param>
    /// <param name="voices">What this computer can speak with and its audio outputs; null when neither is checked.</param>
    /// <param name="speech">The streamer's answers about speech.</param>
    /// <param name="links">What the import knows about currencies. Without it none has a place yet.</param>
    public static MoveReport Build(SourceProfile profile, IProgress<long>? viewers = null, CancellationToken cancel = default,
        ImportVoiceList? voices = null, SpeechChoices? speech = null, Import.IImportLinks? links = null) =>
        new MoveReportBuilder(profile, ProfileDestinationCatalog.Default, voices is null ? null : new VoiceNames(profile.Info.Id, voices), speech ?? new(), links ?? new Import.NoImportLinks(), cancel).Build(viewers);

    /// <summary>For a plan: the report and the import name the voices together.</summary>
    /// <param name="reads">What the plan used of the source.</param>
    /// <param name="decisions">What becomes of each item.</param>
    internal static MoveReport Build(SourceProfile profile, VoiceNames? voices, SpeechChoices speech, Import.IImportLinks? links, CancellationToken cancel, IProgress<long>? viewers,
        SourceReads reads, MoveDecisions decisions, Import.ViewerImportPreview? viewerPreview, string? skippedViewers) =>
        new MoveReportBuilder(profile, ProfileDestinationCatalog.Default, voices, speech, links ?? new Import.NoImportLinks(), cancel, reads, decisions)
        { ViewerPreview = viewerPreview, SkippedViewers = skippedViewers }.Build(viewers);

    private MoveReport Build(IProgress<long>? viewers)
    {
        _cancel.ThrowIfCancellationRequested();
        Viewers(viewers);
        Commands();
        Community();
        Overlays();
        Settings();
        Logins();
        HiddenTexts();
        Problems();
        Settle();
        FollowCalls();
        Unread();
        foreach (var draft in _drafts) AddTasks(draft);

        return new MoveReport
        {
            CuebotVersion = AppVersion.Current,
            ProfileName = MoveTexts.Line(_profile.Info.Name),
            Saved = _profile.Info.Saved,
            Items = [.. _drafts.Select(d => d.Finish()).OrderBy(i => i.Group).ThenBy(i => Urgency(i.Outcome))],
            Tasks = _tasks.Finish(),
            Voices = SpokenVoices(),
            SpeechChoices = _speech,
            VoiceNames = _voiceNames,
            Totals = [.. _profile.Report.Sections.Select(Total)],
            Warnings = [.. Warnings()],
            Unknown = [.. _profile.Report.Unknown.GroupBy(u => (u.Section, Whole: u.Field is null)).Select(g => UnknownText(g.Key.Section, g.Key.Whole, g.Sum(u => u.Count)))],
            Notes = [.. Notes()],
            PrivacyNotice = _profile.Report.PrivacyNotice,
            Kinds = [.. _kinds.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => new MoveKeyCount(k.Key, k.Value))],
            UnknownCount = _profile.Report.Unknown.Sum(u => u.Count),
            LeftBehindCount = _detailCount, Decided = _decisions?.Stamp, ReadId = _profile.ReadId,
        };
    }

    /// <summary>What the streamer has to act on comes first in its section, and what simply works comes last.</summary>
    private static int Urgency(MoveOutcome outcome) => outcome switch
    {
        MoveOutcome.NeedsYou => 0,
        MoveOutcome.NeedsALook => 1,
        MoveOutcome.NotRead => 2,
        MoveOutcome.Later => 3,
        MoveOutcome.StaysOff => 4,
        MoveOutcome.Differs => 5,
        _ => 6,
    };

    /// <summary>An item while its parts are being judged.</summary>
    private sealed class Draft
    {
        public SourceId? Id { get; set; }
        public required SourceSection Section { get; init; }
        public required MoveGroup Group { get; init; }
        public required string Name { get; init; }
        public required string Kind { get; init; }
        public string Detail { get; init; } = "";
        public long Count { get; init; } = 1;
        public bool IsPartOfOthers { get; set; }
        public MoveOutcome Outcome { get; private set; }
        public List<(MoveOutcome Outcome, string Where, string Text)> Reasons { get; } = [];
        private List<(string Where, string Text)>? _details;
        public List<ProfileDestinationEntry> Asks { get; } = [];
        public Dictionary<string, TextCodeStatus> TextCodes { get; } = new(StringComparer.Ordinal);

        /// <summary>The plan has said all there is to say about it. What its parts could do no longer matters.</summary>
        public bool IsClosed { get; private set; }

        public void Close(MoveOutcome outcome, string why)
        {
            Add(outcome, "", why);
            IsClosed = true;
        }

        public void Add(MoveOutcome outcome, string where, string text)
        {
            Raise(outcome);
            if (text.Length > 0 && !IsClosed) Reasons.Add((outcome, where.TrimEnd(',', ' '), text));
        }

        public void AddDetails(string where, IReadOnlyList<string> names)
        {
            Raise(MoveOutcome.Differs);
            (_details ??= []).Add((where, MoveTexts.NotBroughtOver(names)));
        }

        public void Raise(MoveOutcome outcome)
        {
            if (outcome > Outcome && !IsClosed) Outcome = outcome;
        }

        public MoveItem Finish() => new()
        {
            Id = Id, Section = Section, Group = Group, Name = Name, Kind = Kind, Detail = Detail, Count = Count, Outcome = Outcome, IsPartOfOthers = IsPartOfOthers,
            Reasons = [.. Reasons.GroupBy(r => (r.Outcome, r.Text)).Select(g => new MoveReason(g.Key.Outcome, Places([.. g.Select(r => r.Where).Where(w => w.Length > 0).Distinct()]), g.Key.Text))
                .Concat((_details ?? []).GroupBy(d => d.Text).Select(g => new MoveReason(MoveOutcome.Differs, Places([.. g.Select(d => d.Where).Where(w => w.Length > 0).Distinct()]), g.Key) { IsLeftBehind = true }))
                .OrderByDescending(r => r.Outcome)],
            TextCodes = [.. TextCodes.Select(c => new MoveTextCode(c.Key, c.Value)).OrderByDescending(c => c.Status).ThenBy(c => c.Name, StringComparer.Ordinal)],
        };

        private static string Places(IReadOnlyList<string> all) => all.Count <= 4
            ? string.Join(", ", all) : string.Create(CultureInfo.InvariantCulture, $"{string.Join(", ", all.Take(3))} and {all.Count - 3} more");
    }

    private Draft Add(Draft draft, SourceId? id = null)
    {
        _drafts.Add(draft);
        draft.Id = id;
        // A second item with the same ID is not the one the plan decided about.
        if (id is { } own && _byId.TryAdd(own, draft) && _decisions?.Of(own) is { IsFinal: true } decision)
            draft.Close(decision.Status == Import.ProfileImportStatus.YouChanged ? MoveOutcome.Differs : MoveOutcome.StaysOff, decision.Why);
        return draft;
    }

    internal static MoveOutcome OutcomeOf(ProfileDestinationEntry entry) => entry.Status switch
    {
        DestinationStatus.Works => MoveOutcome.Ready,
        DestinationStatus.Differs => MoveOutcome.Differs,
        DestinationStatus.NeedsYou or DestinationStatus.Secret => MoveOutcome.NeedsYou,
        DestinationStatus.Planned => MoveOutcome.Later,
        DestinationStatus.Kept or DestinationStatus.LeftOut => MoveOutcome.StaysOff,
        _ => MoveOutcome.NeedsALook,
    };

    /// <summary>Adds what the list says about one part. An exact match needs no words.</summary>
    private void Judge(Draft draft, ProfileDestinationEntry entry, string where = "", bool silentWhenReady = false)
    {
        CountKind(entry);
        if (entry.Key is "1:Chat/message as bot" or "1:Chat/message as streamer")
        {
            _hasChatReplies |= !draft.IsClosed;
            return;
        }
        var outcome = OutcomeOf(entry);
        if (entry.Reason == "exact_match" || (silentWhenReady && outcome == MoveOutcome.Ready))
        {
            draft.Raise(outcome);
            return;
        }
        draft.Add(outcome, where, entry.IsKnown ? _catalog.FormatReason(entry) : "Cuebot cannot tell what this does, so it cannot say if it will work.");
        if (outcome == MoveOutcome.NeedsYou) draft.Asks.Add(entry);
    }

    private void CountKind(ProfileDestinationEntry entry)
    {
        // Only keys of Cuebot's own list. The key of an unknown entry can hold what the file said.
        var key = entry.IsKnown ? $"{entry.Area} {entry.Key}" : $"{entry.Area} (not known)";
        _kinds[key] = _kinds.GetValueOrDefault(key) + 1;
    }

    private void Todo(Draft draft, MoveTaskKind kind, string text)
    {
        if (!draft.IsClosed) _tasks.Add(kind, text, draft.Name);
    }

    private void AddTasks(Draft draft)
    {
        if (draft.IsClosed) return;
        foreach (var entry in draft.Asks) _tasks.Add(entry, _catalog.FormatReason(entry), draft.Name, draft.Group == MoveGroup.Settings);
        if (draft.Outcome == MoveOutcome.NeedsALook && draft.Reasons.Any(r => r.Outcome == MoveOutcome.NeedsALook))
            _tasks.Add(MoveTaskKind.Look, "Check the items marked \"Needs a look\". Cuebot cannot judge them.", draft.Name);
        foreach (var code in draft.TextCodes.Where(c => c.Value == TextCodeStatus.Unknown).Take(MostTextCodeTasks))
            _tasks.Add(MoveTaskKind.Look, "Check these words with a $ sign. Cuebot does not know them. They may be ordinary text.", "$" + code.Key);
    }

    private MoveSectionTotal Total(SourceSectionCount section)
    {
        var placed = _drafts.Where(d => d.Section == section.Section).Sum(d => d.Count);
        // The settings are one row in the source and are judged one by one.
        var found = section.Section == SourceSection.Settings && section.Read == 1 ? _profile.Settings.Count + UnknownSettings + section.Skipped : section.Found;
        return new MoveSectionTotal(section.Section, section.State, found, placed);
    }

    /// <summary>Rows that were counted and not read are listed too, as one line for each part.</summary>
    private void Unread()
    {
        foreach (var section in _profile.Report.Sections.Where(s => s.Skipped > 0))
        {
            var draft = Add(new Draft
            {
                Section = section.Section, Group = GroupOf(section.Section), Name = "Rows that could not be read", Kind = MoveTexts.Title(section.Section), Count = section.Skipped,
            });
            draft.Raise(MoveOutcome.NotRead);
            foreach (var problem in _profile.Report.Problems.Where(p => p.Section == section.Section && p.Code is SourceProblemCode.Unreadable or SourceProblemCode.TooLarge or SourceProblemCode.NoId))
                draft.Add(MoveOutcome.NotRead, "", problem.Code switch
                {
                    SourceProblemCode.TooLarge => $"{N(problem.Count)} too large to be real.",
                    SourceProblemCode.NoId => $"{N(problem.Count)} without an ID.",
                    _ => $"{N(problem.Count)} damaged in the backup.",
                });
        }
    }

    private static MoveGroup GroupOf(SourceSection section) => section switch
    {
        SourceSection.Commands => MoveGroup.OtherCommands,
        SourceSection.Quotes => MoveGroup.Quotes,
        SourceSection.Viewers => MoveGroup.Viewers,
        SourceSection.PendingViewers => MoveGroup.WaitingViewers,
        SourceSection.Currencies => MoveGroup.Currencies,
        SourceSection.Counters => MoveGroup.Counters,
        SourceSection.CommandGroups or SourceSection.CooldownGroups => MoveGroup.CommandGroups,
        SourceSection.OverlayPages or SourceSection.Widgets or SourceSection.OldWidgets => MoveGroup.Overlays,
        SourceSection.HotKeys => MoveGroup.HotKeys,
        SourceSection.Statistics => MoveGroup.Statistics,
        SourceSection.Settings => MoveGroup.Settings,
        _ => MoveGroup.Extras,
    };

    private IEnumerable<string> Warnings()
    {
        yield return "If both bots are connected, both can answer chat. Cuebot starts with commands like !points, !top and !slots on. "
            + "An enabled command with the same word takes their place in Cuebot. Turn off duplicate replies before testing.";
        foreach (var warning in _profile.Report.Warnings)
            yield return warning switch
            {
                SourceWarning.ProgramRunning => "The other bot seems to be running. Changes it has not saved yet are missing here. Close it and check again.",
                SourceWarning.JournalApplied => "The other bot was not closed properly, so its data had unfinished changes. Cuebot completed them in its own copy. Compare a few numbers with the other bot.",
                _ => "The file name and the profile inside do not belong together. Check that you picked the right backup.",
            };
        foreach (var section in _profile.Report.Sections.Where(s => s.State == SourceSectionState.Missing))
            yield return $"{MoveTexts.Title(section.Section)}: this part is missing from the backup. That does not mean you have none. Make a new backup and check again.";
        var lost = _profile.Report.Sections.Select(Total).Sum(t => Math.Abs(t.NotAccountedFor));
        if (lost > 0) yield return $"Not accounted for: {N(lost)}. This is a mistake in Cuebot, so do not rely on the numbers in this report.";
    }

    private static string UnknownText(SourceSection section, bool whole, long count) =>
        $"{MoveTexts.Title(section)}: {Many(count, whole ? "part" : "detail")} not known to Cuebot. Not taken over.";

    /// <summary>"1 item", "2 items".</summary>
    private static string Many(long number, string what) => $"{N(number)} {what}{(number == 1 ? "" : "s")}";

    internal static string N(long number) => number.ToString("N0", CultureInfo.InvariantCulture);
    internal static string N(decimal number) => number.ToString("N0", CultureInfo.InvariantCulture);
}
