using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Transfer.Profile.Voices;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>What the parts of an import share while a plan is made: the source, and what is in Cuebot now. Read only.</summary>
public sealed class ProfileImportBuilder
{
    private readonly Dictionary<string, IImportStore> _stores;
    private readonly Dictionary<string, Dictionary<Guid, string>> _existing = [];
    private readonly Dictionary<string, HashSet<string>> _taken = [];
    private readonly Dictionary<SourceId, ProfileImportDraft> _drafts = [];
    private readonly HashSet<(SourceId, string)> _ids = [];
    private readonly Dictionary<Guid, SourceCommand> _commands = [];
    private readonly ImportLedger _ledger;

    internal ProfileImportBuilder(SourceProfile source, ProfileImportOptions options, ProfileSnapshot profile, IReadOnlyList<CommandDefinition> commands,
        GlobalVariables globals, IEnumerable<IImportStore> stores, ImportLedger ledger, ViewerAccounts accounts, CancellationToken cancel = default)
    {
        (Source, Options, Profile, Commands, Globals, _ledger, Accounts, Cancel) = (source, options, profile, commands, globals, ledger, accounts, cancel);
        _stores = stores.ToDictionary(s => s.Kind);
        foreach (var command in source.Commands)
            if (command.OwnId is { } id) _commands.TryAdd(id, command);
    }

    public SourceProfile Source { get; }
    public ProfileImportOptions Options { get; }

    /// <summary>Cuebot's actions, queues and timers as they are now.</summary>
    public ProfileSnapshot Profile { get; }
    public IReadOnlyList<CommandDefinition> Commands { get; }
    public GlobalVariables Globals { get; }
    internal ViewerAccounts Accounts { get; }
    internal CancellationToken Cancel { get; }

    /// <summary>What was used of each item. Follow it only while one item is being made.</summary>
    internal SourceReads Reads { get; } = new();
    internal IReadOnlyCollection<ProfileImportDraft> Drafts => _drafts.Values;

    /// <summary>What has to be done afterwards, besides the tasks of the report.</summary>
    internal List<MoveTask> Tasks { get; } = [];

    /// <summary>The shared names of imported command and action groups, also used by steps that switch groups.</summary>
    internal Dictionary<string, string> CommandGroups { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal HashSet<int> EventNumbers { get; } = [];
    internal IReadOnlyList<(string Id, string Name)>? AudioDevices { get; set; }

    /// <summary>What this computer can speak with, and the voice aliases made so far by name.</summary>
    internal VoiceNames? VoiceNames { get; init; }
    internal Dictionary<string, ImportedVoice> SpeechAliases { get; } = new(StringComparer.OrdinalIgnoreCase);

    internal Dictionary<string, string> SharedVariables { get; } = new(StringComparer.OrdinalIgnoreCase);
    internal bool UsesDefaultOverlay { get; set; }

    internal Dictionary<string, ImportedCounter> Counters { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>By the id of the source.</summary>
    internal Dictionary<Guid, ImportedCurrency> Currencies { get; } = [];

    internal IImportStore Store(string kind) => _stores[kind];

    /// <summary>The Cuebot id of a part of a source item: the same in every import of this profile.</summary>
    public Guid IdOf(SourceId source, string role) =>
        SourceProfileIds.Derive(Source.Info.Id.ToString("D"), $"{source.Section}/{source.Key}/{role}");

    /// <summary>The plan of a source item, made on first use. Name, group and kind are only for items the report does not list.</summary>
    public ProfileImportDraft Item(SourceId source, string name = "", MoveGroup group = MoveGroup.Extras, string kind = "")
    {
        if (!_drafts.TryGetValue(source, out var draft))
            _drafts[source] = draft = new ProfileImportDraft(this, source) { Name = name, Group = group, Kind = kind };
        return draft;
    }

    /// <summary>The plan of a row that is counted with others like it, and never listed by itself.</summary>
    internal ProfileImportDraft CountedItem(SourceId source, string name, MoveGroup group, string kind, MoveOutcome outcome, string why)
    {
        if (!_drafts.TryGetValue(source, out var draft))
            _drafts[source] = draft = new ProfileImportDraft(this, source) { Name = name, Group = group, Kind = kind, Counted = new(outcome, "", why) };
        return draft;
    }

    /// <summary>The import counts the rows of this section itself, with what becomes of them, in place of the lines of the report.</summary>
    internal void ReplaceLines(SourceSection section) => Replaced.Add(section);

    internal HashSet<SourceSection> Replaced { get; } = [];

    /// <summary>Rows that are counted and belong to one item, such as all viewers.</summary>
    internal List<CountedRows> Counts { get; } = [];

    /// <summary>What becomes of the viewers.</summary>
    internal PreparedViewers? Viewers { get; set; }

    /// <summary>Questions of the report that the streamer has answered.</summary>
    internal HashSet<string> Answered { get; } = new(StringComparer.Ordinal);

    /// <summary>The command other items mean with this id.</summary>
    public SourceCommand? FindCommand(Guid id) => _commands.GetValueOrDefault(id);

    /// <summary>Two rows with one id: only the first can be told from later ones, so the others are left out.</summary>
    internal bool IsFirst(SourceId source, string role) => _ids.Add((source, role));

    /// <summary>Something with this id was brought in before.</summary>
    internal bool IsKnown(SourceId source, string role) => _ledger.Find(IdOf(source, role)) is not null;

    /// <summary>
    /// A free name for an item. An item that is in Cuebot already keeps its name when that is the same but for a number.
    /// </summary>
    public string NameFor(string store, Guid id, string wanted)
    {
        wanted = MoveTexts.Line(wanted) is { Length: > 0 } line ? line : "(no name)";
        if (!_taken.TryGetValue(store, out var taken))
        {
            _taken[store] = taken = Names(store).Select(n => n.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
            _existing[store] = Names(store).DistinctBy(n => n.Id).ToDictionary(n => n.Id, n => n.Name);
        }
        if (_existing[store].TryGetValue(id, out var now) && IsVersionOf(now, wanted)) return now;
        var name = BundleImporter.UniqueName(wanted, taken);
        taken.Add(name);
        return name;
    }

    private string? _welcomeQueue;

    /// <summary>The name of the queue for welcome commands, which steps pause and resume by themselves.</summary>
    internal string WelcomeQueue
    {
        get
        {
            if (_welcomeQueue is not null) return _welcomeQueue;
            var id = IdOf(QueueImport.Source, QueueImport.Welcome);
            // A queue from an earlier import keeps the name the streamer gave it since.
            return _welcomeQueue = Profile.Queues.FirstOrDefault(q => q.Id == id)?.Name ?? NameFor(QueueStore.Id, id, "Welcome commands (imported)");
        }
    }

    private IEnumerable<(Guid Id, string Name)> Names(string store) => store switch
    {
        GameStore.Id => Profile.ChatGames.Select(g => (g.Id, g.Name)),
        ActionStore.Id => Profile.Actions.Select(a => (a.Id, a.Name)),
        QueueStore.Id => Profile.Queues.Select(q => (q.Id, q.Name)).Append((Guid.Empty, QueueService.DefaultQueue)),
        TimerGroupStore.Id => Profile.TimerGroups.Select(g => (g.Id, g.Name)),
        ChatCommandStore.Id => Commands.Select(c => (c.Id, c.Name)),
        _ => [],
    };

    internal static bool IsVersionOf(string name, string wanted) =>
        string.Equals(name, wanted, StringComparison.Ordinal)
        || name.StartsWith(wanted + " (", StringComparison.Ordinal) && name[^1] == ')' && name[(wanted.Length + 2)..^1] is { Length: > 0 and < 7 } number && number.All(char.IsAsciiDigit);
}

/// <param name="Item">The item they belong to. When that is not written, they share its fate.</param>
/// <param name="Status">Null for the status of the item.</param>
internal sealed record CountedRows(SourceId Item, SourceId Source, string Name, MoveGroup Group, string Kind, MoveReason Reason, long Count, ProfileImportStatus? Status, string Why);

/// <summary>A counter of the source.</summary>
/// <param name="Variable">The global variable that holds it, or null.</param>
/// <param name="Problem">Why there is none.</param>
/// <param name="Decimals">It counts in fractions.</param>
internal sealed record ImportedCounter(string? Variable, string? Problem, bool Decimals = false);
