namespace Cuebot.Core.Transfer.Profile;

/// <summary>Collects the <see cref="SourceReport"/> while reading. Takes only codes, ids and names from the source schema.</summary>
internal sealed class SourceReadLog
{
    private const int MaxExamples = 20;
    private const string OtherName = "(other)";

    private readonly Dictionary<SourceSection, (SourceSectionState State, long Found, long Read)> _sections = [];
    private readonly Dictionary<(SourceProblemCode, SourceSection, string?), (long Count, List<SourceId> Examples)> _problems = [];
    private readonly Dictionary<(SourceSection, string, string?), long> _unknown = [];
    private readonly Dictionary<(SourceSection, string), long> _leftOut = [];
    private readonly SortedSet<string> _logins = new(StringComparer.Ordinal);
    private readonly List<SourceRedaction> _redactions = [];
    private readonly SortedSet<SourceWarning> _warnings = [];
    private int _redactionCount;

    // Keep the link to the affected item even after the list of examples fills up.
    public long UnreadDetails { get; private set; }

    public void State(SourceSection section, SourceSectionState state) => _sections[section] = (state, 0, 0);

    public void Row(SourceSection section, bool read)
    {
        var (state, found, ok) = _sections.GetValueOrDefault(section);
        _sections[section] = (state, found + 1, ok + (read ? 1 : 0));
    }

    public void CountOnly(SourceSection section, long rows) => _sections[section] = (SourceSectionState.CountedOnly, rows, rows);

    public void Problem(SourceProblemCode code, SourceId item, string? field = null)
    {
        if (code is SourceProblemCode.BadNumber or SourceProblemCode.BadValue or SourceProblemCode.BadText or SourceProblemCode.TooDeep)
            UnreadDetails++;
        var key = (code, item.Section, field);
        if (!_problems.TryGetValue(key, out var known)) known = (0, []);
        if (known.Examples.Count < MaxExamples && item.Key.Length > 0 && !Named(item)) known.Examples.Add(item);
        _problems[key] = (known.Count + 1, known.Examples);
    }

    /// <summary>Only the declaring type of an unknown field comes from the schema. Never echo an input name.</summary>
    public void Unknown(SourceSection section, string type, string? field, long count = 1)
    {
        UnreadDetails++;
        var key = (section, field is null ? OtherName : type, field is null ? null : OtherName);
        _unknown[key] = _unknown.GetValueOrDefault(key) + count;
    }

    public void UnknownTables(long count)
    {
        if (count > 0) _unknown[(SourceSection.Settings, "Database", OtherName)] = count;
    }

    public void LeftOut(SourceSection section, string field) => _leftOut[(section, field)] = _leftOut.GetValueOrDefault((section, field)) + 1;

    public void Login(string field) => _logins.Add(field);

    public void Warn(SourceWarning warning) => _warnings.Add(warning);

    /// <summary>The number of the new redaction.</summary>
    public int Redaction(SourceId item, string place, SecretReason reason)
    {
        var number = ++_redactionCount;
        if (number <= SourceReport.MaxRedactions) _redactions.Add(new SourceRedaction(number, Named(item) ? new SourceId(item.Section, "") : item, place, reason));
        return number;
    }

    public SourceReport Finish(IReadOnlyList<SourceSum> sums, long? minutes, long? pendingMinutes) => new()
    {
        Sections = [.. _sections.OrderBy(s => s.Key).Select(s => new SourceSectionCount(s.Key, s.Value.State, s.Value.Found, s.Value.Read))],
        Sums = sums,
        MinutesWatched = minutes,
        PendingMinutesWatched = pendingMinutes,
        Warnings = [.. _warnings],
        Problems = [.. _problems.Select(p => new SourceProblem(p.Key.Item1, p.Key.Item2, p.Key.Item3, p.Value.Count, p.Value.Examples)).OrderBy(p => p.Section).ThenBy(p => p.Code)],
        Unknown = [.. _unknown.Select(u => new SourceUnknown(u.Key.Item1, u.Key.Item2, u.Key.Item3, u.Value))],
        LeftOut = [.. _leftOut.Select(l => new SourceLeftOut(l.Key.Item1, l.Key.Item2, l.Value))],
        RemovedLogins = [.. _logins],
        Redactions = _redactions,
        RedactionCount = _redactionCount,
    };

    private static bool Named(SourceId item) => item.Section is
        SourceSection.Counters or SourceSection.HotKeys or SourceSection.CooldownGroups or SourceSection.CommandGroups;
}
