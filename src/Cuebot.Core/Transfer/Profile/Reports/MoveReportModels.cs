using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Voices;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>
/// What happens to an item when the move comes, from best to worst: an item gets the worst outcome of its parts.
/// </summary>
public enum MoveOutcome
{
    Ready,
    Differs,
    NeedsYou,

    /// <summary>Cuebot cannot judge it. It says so instead of guessing.</summary>
    NeedsALook,
    Later,
    StaysOff,

    /// <summary>The row could not be read from the source, so nothing is known about it.</summary>
    NotRead,
}

/// <summary>The sections of the report.</summary>
public enum MoveGroup
{
    ChatCommands,
    ActionGroups,
    Timers,
    Events,
    Rewards,
    ServiceCommands,
    Games,
    OtherCommands,
    CommandGroups,
    Currencies,
    Ranks,
    Quotes,
    Counters,
    Overlays,
    HotKeys,
    Extras,
    Viewers,
    WaitingViewers,
    Settings,
    Statistics,
}

/// <summary>One reason for an item's outcome.</summary>
/// <param name="Where">The parts it is about ("Step 2 (Sound)"), or "" for the whole item.</param>
public sealed record MoveReason(MoveOutcome Outcome, string Where, string Text)
{
    /// <summary>It names what the streamer had set and what did not come over. Everything else of the item did.</summary>
    public bool IsLeftBehind { get; init; }

    public override string ToString() => $"{nameof(MoveReason)} ({Outcome})";
}

public enum TextCodeStatus
{
    /// <summary>Cuebot has the same value today.</summary>
    Answered,

    /// <summary>Cuebot has it, in another form or not everywhere.</summary>
    Differs,

    /// <summary>A code of the other bot that Cuebot cannot answer.</summary>
    NotYet,

    /// <summary>Not in Cuebot's list. It may be ordinary text.</summary>
    Unknown,
}

/// <summary>A text code found in an item, without the dollar sign and in lower case.</summary>
public sealed record MoveTextCode(string Name, TextCodeStatus Status)
{
    public override string ToString() => $"{nameof(MoveTextCode)} ({Status})";
}

/// <summary>
/// One item of the source, or <see cref="Count"/> rows with the same answer (viewers, quotes and unreadable rows are never
/// listed one by one). Names are the streamer's own and private.
/// </summary>
public sealed class MoveItem
{
    /// <summary>The row of the source it stands for; null for a line about many rows or about none.</summary>
    public SourceId? Id { get; init; }
    public required SourceSection Section { get; init; }
    public required MoveGroup Group { get; init; }
    public required string Name { get; init; }

    /// <summary>What it is, in plain words.</summary>
    public required string Kind { get; init; }
    public string Detail { get; init; } = "";
    public long Count { get; init; } = 1;
    public required MoveOutcome Outcome { get; init; }
    public IReadOnlyList<MoveReason> Reasons { get; init; } = [];
    public IReadOnlyList<MoveTextCode> TextCodes { get; init; } = [];

    /// <summary>A setting that other items bring over with them, such as the time between timers.</summary>
    public bool IsPartOfOthers { get; init; }

    public override string ToString() => $"{nameof(MoveItem)} ({Group}, {Outcome})";
}

/// <summary>What the streamer has to do, in the order it is shown.</summary>
public enum MoveTaskKind
{
    SignIn,
    EnterKey,
    PickFile,
    Rewards,
    WebLinks,
    Question,
    Review,
    Look,
}

/// <summary>One thing to do, named once however many items need it.</summary>
public sealed record MoveTask(MoveTaskKind Kind, string Text, IReadOnlyList<string> Items)
{
    public override string ToString() => $"{nameof(MoveTask)} ({Kind}, {Items.Count})";
}

/// <summary>
/// The rows of one part of the source against the report. <see cref="NotAccountedFor"/> is always 0 unless Cuebot has a
/// mistake, which the report then shows. For settings, <see cref="Found"/> counts the single settings that were read.
/// </summary>
public sealed record MoveSectionTotal(SourceSection Section, SourceSectionState State, long Found, long Placed)
{
    public long NotAccountedFor => Found - Placed;
}

/// <summary>How often a known kind of thing was found. <see cref="Key"/> is Cuebot's own key from the destination list.</summary>
public sealed record MoveKeyCount(string Key, long Count);

/// <summary>One voice of the other bot and what speaks its steps in Cuebot.</summary>
/// <param name="Source">The voice as the other bot saved it.</param>
/// <param name="Speaks">What speaks in Cuebot, or "" when nothing can.</param>
/// <param name="Alias">The voice alias to change it for all these steps, or "".</param>
/// <param name="Sample">A voice on this computer to listen to now, or null.</param>
public sealed record MoveVoice(string Source, string Service, string Speaks, string Alias, long Steps, IReadOnlyList<string> Notes, ImportedVoice? Sample)
{
    public override string ToString() => $"{nameof(MoveVoice)} ({Steps})";
}

/// <summary>What a move of a source profile would do. Making it changed nothing.</summary>
public sealed class MoveReport
{
    public required string CuebotVersion { get; init; }
    public required string ProfileName { get; init; }
    public DateTimeOffset? Saved { get; init; }
    public IReadOnlyList<MoveItem> Items { get; init; } = [];
    public IReadOnlyList<MoveTask> Tasks { get; init; } = [];

    /// <summary>The voices of its speech steps, with the same rule the import follows. Empty when speech was not judged.</summary>
    public IReadOnlyList<MoveVoice> Voices { get; init; } = [];

    internal VoiceNames? VoiceNames { get; init; }

    /// <summary>The answers about speech the report was made with.</summary>
    public SpeechChoices SpeechChoices { get; init; } = new();
    public IReadOnlyList<MoveSectionTotal> Totals { get; init; } = [];

    /// <summary>What to know before trusting the report: the other bot was running, a part is missing, and so on.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];

    /// <summary>What was found but not recognised, by place and count. Never with names from the file.</summary>
    public IReadOnlyList<string> Unknown { get; init; } = [];

    /// <summary>Smaller remarks, such as unreadable numbers and data left out on purpose.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];
    public required string PrivacyNotice { get; init; }

    /// <summary>For the anonymous summary: known kinds only.</summary>
    public IReadOnlyList<MoveKeyCount> Kinds { get; init; } = [];
    public long UnknownCount { get; init; }

    /// <summary>How many details the streamer had set and the import does not bring over. 0 when no import was planned.</summary>
    public long LeftBehindCount { get; init; }

    /// <summary>The decisions of the plan it was made for (<see cref="MoveDecisions.Stamp"/>), or null without a plan.</summary>
    internal string? Decided { get; init; }
    internal object? ReadId { get; init; }

    /// <summary>Rows found in the source and missing from this report. Not zero means Cuebot has a mistake.</summary>
    public long NotAccountedFor => Totals.Sum(t => Math.Abs(t.NotAccountedFor));

    /// <summary>What runs by itself or in chat: commands, action groups, timers, events and so on.</summary>
    public static bool IsCommand(MoveGroup group) => group <= MoveGroup.OtherCommands;

    public long Count(MoveGroup group, MoveOutcome? outcome = null) => Items.Where(i => i.Group == group && (outcome is null || i.Outcome == outcome)).Sum(i => i.Count);

    /// <summary>Commands of all kinds with this outcome: the big numbers.</summary>
    public long Commands(MoveOutcome? outcome = null) => Items.Where(i => IsCommand(i.Group) && (outcome is null || i.Outcome == outcome)).Sum(i => i.Count);

    public override string ToString() => nameof(MoveReport);
}
