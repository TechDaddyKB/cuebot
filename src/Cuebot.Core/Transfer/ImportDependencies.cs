using Cuebot.Core.Actions;

namespace Cuebot.Core.Transfer;

/// <summary>What an imported action can need from outside itself.</summary>
public enum DependencyKind
{
    /// <summary>A named OBS connection.</summary>
    ObsConnection,
    ObsScene,

    /// <summary>A scene item: an input, a scene or a group.</summary>
    ObsSource,
    ObsInput,
    ObsTransition,
    ObsProfile,
    ObsSceneCollection,
    StreamlabsScene,
    StreamlabsSource,
    File,
    Folder,

    /// <summary>A file on the computer OBS runs on.</summary>
    ObsFile,

    /// <summary>A voice alias.</summary>
    Voice,

    /// <summary>A signed-in account ("Twitch", "Twitch bot").</summary>
    Account,

    /// <summary>An app or service Cuebot connects to ("VTube Studio").</summary>
    Connection,
    Queue,
    Global,
    Action,
    Command,
    Timer,
    Overlay,

    /// <summary>A step or trigger this Cuebot cannot run: a placeholder, or a type it does not have.</summary>
    Step,

    /// <summary>Code or a raw request. Reported only: Cuebot neither looks inside nor changes it.</summary>
    Script,
    TimerGroup,
    ChatGame,
}

public enum DependencyState
{
    Present,
    Missing,

    /// <summary>Cuebot cannot tell right now (OBS is not connected, a network path, a file on another computer).</summary>
    Unknown,
}

/// <summary>Identifies one thing an import needs. The same scene used by ten steps is one key.</summary>
/// <param name="Connection">For OBS kinds: the connection the steps name ("" = the default one). For the platform of a
/// "Send chat message (any platform)" step: <see cref="ChatScope"/>.</param>
/// <param name="Canvas">For OBS kinds: the canvas the steps name.</param>
public sealed record DependencyKey(DependencyKind Kind, string Value, string Connection = "", string Canvas = "")
{
    public const string ChatScope = "chat";

    /// <summary>OBS names and paths differ by letter case; Cuebot's own names do not.</summary>
    private StringComparer Values => Kind is DependencyKind.ObsScene or DependencyKind.ObsSource or DependencyKind.ObsInput
        or DependencyKind.ObsTransition or DependencyKind.ObsProfile or DependencyKind.ObsSceneCollection or DependencyKind.StreamlabsScene
        or DependencyKind.StreamlabsSource or DependencyKind.File or DependencyKind.Folder or DependencyKind.ObsFile
        ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    public bool Equals(DependencyKey? other) => other is not null && Kind == other.Kind && Values.Equals(Value, other.Value)
        && string.Equals(Connection, other.Connection, StringComparison.OrdinalIgnoreCase)
        && string.Equals(Canvas, other.Canvas, StringComparison.Ordinal);

    public override int GetHashCode() => HashCode.Combine(Kind, Values.GetHashCode(Value),
        StringComparer.OrdinalIgnoreCase.GetHashCode(Connection), StringComparer.Ordinal.GetHashCode(Canvas));
}

/// <summary>An item of the import that needs something, and how often.</summary>
public sealed record DependencyUser(Guid ItemId, string Name, int Count);

/// <summary>One thing an import needs, whether it is there, and what can be picked instead.</summary>
public sealed record ImportDependency(DependencyKey Key, DependencyState State, IReadOnlyList<DependencyUser> UsedBy)
{
    /// <summary>Why, or what to do; empty when there is nothing to add.</summary>
    public string Note { get; init; } = "";

    /// <summary>Another one can be picked instead (<see cref="ImportPlan.Map"/>).</summary>
    public bool CanMap { get; init; }

    /// <summary>What there is to pick from, as far as Cuebot knows (a file is picked from the disk).</summary>
    public IReadOnlyList<string> Choices { get; init; } = [];

    /// <summary>What the user picked instead. <see cref="State"/> is then the state of that.</summary>
    public string? MappedTo { get; init; }

    /// <summary>Missing or not checked. Code is not counted: it has its own review.</summary>
    public bool IsUnresolved => State != DependencyState.Present && Key.Kind != DependencyKind.Script;

    /// <summary>"Scene", "Voice"...: what it is, in the words the app uses.</summary>
    public string KindText => Key.Kind switch
    {
        DependencyKind.TimerGroup => "Timer group",
        DependencyKind.ChatGame => "Chat game",
        DependencyKind.ObsConnection => "OBS connection",
        DependencyKind.ObsScene => "OBS scene",
        DependencyKind.ObsSource => "OBS source",
        DependencyKind.ObsInput => "OBS input",
        DependencyKind.ObsTransition => "OBS transition",
        DependencyKind.ObsProfile => "OBS profile",
        DependencyKind.ObsSceneCollection => "OBS scene collection",
        DependencyKind.StreamlabsScene => "Streamlabs Desktop scene",
        DependencyKind.StreamlabsSource => "Streamlabs Desktop source",
        DependencyKind.ObsFile => "File for OBS",
        DependencyKind.Account when Key.Connection == DependencyKey.ChatScope => "Chat",
        DependencyKind.Connection => "App",
        DependencyKind.Global => "Global variable",
        DependencyKind.Step => "Step or trigger",
        DependencyKind.Script => "Code",
        _ => Key.Kind.ToString(),
    };

    public string StateText => State switch
    {
        DependencyState.Present => "found",
        DependencyState.Missing => "missing",
        _ => "not checked",
    };

    /// <summary>"OBS scene 'Raid' (missing)".</summary>
    public override string ToString() =>
        $"{KindText} '{MappedTo ?? Key.Value}'{(Key.Connection.Length > 0 && Key.Connection != DependencyKey.ChatScope ? $" on {Key.Connection}" : "")} ({StateText})";
}

/// <summary>An imported action that still needs something.</summary>
/// <param name="Needs">What it needs itself, or through an imported action it runs (<see cref="ImportDependency.UsedBy"/> says which).</param>
public sealed record ImportUnresolvedItem(Guid Id, string Name, IReadOnlyList<ImportDependency> Needs);

/// <param name="OnlyTriggers">Only triggers name it, which match any connection and any letter case.</param>
public sealed record DependencyQuery(DependencyKind Kind, string Value, string Connection, string Canvas, bool OnlyTriggers);

/// <param name="Choices">What exists, to pick from; empty when that is not known.</param>
public sealed record DependencyAnswer(DependencyState State, IReadOnlyList<string> Choices, string Note = "")
{
    public static DependencyAnswer Unknown(string note) => new(DependencyState.Unknown, [], note);

    /// <summary>Present when <paramref name="known"/> holds <paramref name="value"/>.</summary>
    public static DependencyAnswer Of(string value, IReadOnlyList<string> known, StringComparer comparer, string missingNote = "") =>
        known.Contains(value, comparer) ? new(DependencyState.Present, known) : new(DependencyState.Missing, known, missingNote);
}

/// <summary>
/// A module's view of what exists outside an import. Answers come from what the module already knows: never connect,
/// start, change or run anything to find out.
/// </summary>
public interface IImportDependencySource
{
    IReadOnlyCollection<DependencyKind> Kinds { get; }
    DependencyAnswer Check(DependencyQuery query);
}

/// <summary>An account steps and triggers can need.</summary>
/// <param name="CanChat">It is a platform "Send chat message (any platform)" can send to.</param>
public sealed record ImportAccount(string Name, Func<bool> SignedIn, bool CanChat = false);

/// <summary>Some of the items to switch on still need something. Ask, then pass <c>evenUnresolved</c>.</summary>
public sealed class ImportUnresolvedException(IReadOnlyList<ImportUnresolvedItem> items)
    : Exception("Not everything these need is there: " + string.Join("; ", items.Select(i => $"{i.Name}: {string.Join(", ", i.Needs)}")))
{
    public IReadOnlyList<ImportUnresolvedItem> Items { get; } = items;
}

/// <summary>Another profile is open (or opening) than the one the import was checked for, so nothing was changed.</summary>
public sealed class ImportProfileChangedException()
    : InvalidOperationException("Cuebot is on another profile than when you previewed this import, or is switching. Nothing was changed. Preview it again.");
