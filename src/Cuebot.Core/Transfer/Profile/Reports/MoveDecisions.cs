using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>What a plan decided about one item.</summary>
/// <param name="IsFinal">It stays out whatever its parts could do, so nothing else is said about it.</param>
/// <param name="KeptOff">Why it comes over and has to stay off.</param>
/// <param name="Blocked">Those of <paramref name="KeptOff"/> that Cuebot has no answer to.</param>
/// <param name="Placeholders">Steps that come over as notes.</param>
internal sealed record MoveDecision(ProfileImportStatus Status, string Why, bool IsFinal, IReadOnlyList<string> KeptOff, IReadOnlySet<string> Blocked, IReadOnlyList<string> Placeholders)
{
    public bool Comes => Status is ProfileImportStatus.New or ProfileImportStatus.Changed or ProfileImportStatus.Unchanged;
}

/// <summary>
/// The decisions of a plan. The report is made with them, so that its lines, its counts and its files say what the import
/// does. A report without them says what an import could do.
/// </summary>
internal sealed class MoveDecisions
{
    private readonly IReadOnlyDictionary<SourceId, MoveDecision> _items;
    private readonly ILookup<(SourceSection, string), ProfileImportItem> _rows;

    /// <param name="rows">What becomes of rows that are only counted, by the line of the report they are in.</param>
    public MoveDecisions(IReadOnlyDictionary<SourceId, MoveDecision> items, IReadOnlySet<SourceId> planned, IEnumerable<ProfileImportItem> rows)
    {
        (_items, Planned) = (items, planned);
        _rows = rows.ToLookup(r => (r.Source.Section, r.Name));
        // What is new and what is there already read the same, so a report outlives its import.
        Stamp = ImportJson.Hash(string.Join('\n', items.Select(i => $"{i.Key.Section}/{i.Key.Key} {(i.Value.Comes ? "comes" : i.Value.Status)} {planned.Contains(i.Key)} {i.Value.Why}"
                + string.Concat(i.Value.KeptOff.Concat(i.Value.Placeholders).Select(t => "\t" + t)))
            .Concat(_rows.SelectMany(r => r).Select(r => $"{r.Source.Section} {r.Name} {r.Count} {r.Outcome}\t{string.Join('\t', r.Reasons.Select(w => w.Text))}"))));
    }

    /// <summary>The streamer's answer about the dates of quotes.</summary>
    public SourceDateOrder QuoteDates { get; init; }

    /// <summary>The items the import makes something of.</summary>
    public IReadOnlySet<SourceId> Planned { get; }

    /// <summary>The same for plans about which a report says the same.</summary>
    public string Stamp { get; }

    public MoveDecision? Of(SourceId? id) => id is { } known ? _items.GetValueOrDefault(known) : null;

    public IEnumerable<ProfileImportItem> Rows(SourceSection section, string name) => _rows[(section, name)];

    /// <summary>What to say about rows that are only counted.</summary>
    /// <param name="judged">What they could do.</param>
    public static IReadOnlyList<MoveReason> Settle(ProfileImportStatus status, string why, MoveReason judged) => status switch
    {
        _ when why.Length == 0 || why == judged.Text => [judged],
        ProfileImportStatus.Waiting => [judged with { Outcome = Worse(judged.Outcome, MoveOutcome.Differs) }, new(Worse(judged.Outcome, MoveOutcome.Differs), "", why)],
        ProfileImportStatus.YouChanged => [new(MoveOutcome.Differs, "", why)],
        ProfileImportStatus.Skipped or ProfileImportStatus.YouDeleted or ProfileImportStatus.Clash => [new(MoveOutcome.StaysOff, "", why)],
        _ => [judged],
    };

    public static MoveOutcome Worse(MoveOutcome one, MoveOutcome other) => one > other ? one : other;
}
