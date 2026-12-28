using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Transfer.Profile.Voices;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>What an import does with one item.</summary>
public enum ProfileImportStatus
{
    /// <summary>It is not in Cuebot yet and comes in.</summary>
    New,

    /// <summary>The backup has a newer version, and nobody edited it in Cuebot: it is replaced.</summary>
    Changed,

    /// <summary>It is in Cuebot already, just like this.</summary>
    Unchanged,

    /// <summary>You changed it in Cuebot, so it stays as you made it.</summary>
    YouChanged,

    /// <summary>You deleted it in Cuebot, so it does not come back.</summary>
    YouDeleted,

    /// <summary>Cuebot has something of its own in its place, which is never replaced.</summary>
    Clash,

    /// <summary>It is not brought over; <see cref="ProfileImportItem.Why"/> says why.</summary>
    Skipped,

    /// <summary>It waits in Cuebot, with everything that belongs to it (<see cref="ImportedViewers.Waiting"/>).</summary>
    Waiting,

    /// <summary>Other items bring it over with them, so it has no place of its own; <see cref="ProfileImportItem.Why"/> says how.</summary>
    Inside,
}

/// <summary>One item of the source and what an import does with it.</summary>
public sealed class ProfileImportItem
{
    public required SourceId Source { get; init; }
    public required string Name { get; init; }
    public required MoveGroup Group { get; init; }

    /// <summary>What it is, in plain words.</summary>
    public required string Kind { get; init; }

    /// <summary>The rows it stands for (viewers and quotes are not listed one by one).</summary>
    public long Count { get; init; } = 1;

    /// <summary>The answer of the report, which is made by the same rules.</summary>
    public required MoveOutcome Outcome { get; init; }
    public IReadOnlyList<MoveReason> Reasons { get; init; } = [];
    public required ProfileImportStatus Status { get; init; }

    /// <summary>One sentence about the status, or "".</summary>
    public string Why { get; init; } = "";

    /// <summary>With <see cref="ProfileImportStatus.YouChanged"/> and <see cref="ProfileImportStatus.YouDeleted"/>: the backup has a newer version too.</summary>
    public bool BackupIsNewer { get; init; }

    /// <summary>It was switched on in the other bot. Everything comes in switched off.</summary>
    public bool WasOn { get; init; }

    /// <summary>Why it must stay off for now. Empty when it can be switched on after reading it.</summary>
    public IReadOnlyList<string> KeptOff { get; init; } = [];

    /// <summary>What is a little different, or was left out.</summary>
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>Steps that Cuebot could not translate. They are kept as notes that never run.</summary>
    public IReadOnlyList<string> Placeholders { get; init; } = [];

    /// <summary>The import writes it.</summary>
    public bool IsWritten => Status is ProfileImportStatus.New or ProfileImportStatus.Changed;

    public override string ToString() => $"{nameof(ProfileImportItem)} ({Group}, {Status})";
}

/// <summary>The streamer's choices about an import.</summary>
public sealed record ProfileImportOptions
{
    /// <summary>Items to leave out.</summary>
    public IReadOnlySet<SourceId> Leave { get; init; } = new HashSet<SourceId>();

    /// <summary>Items to take from the backup even though the file is older or they were changed or deleted in Cuebot.</summary>
    public IReadOnlySet<SourceId> TakeBackupVersion { get; init; } = new HashSet<SourceId>();

    /// <summary>Take the items of a file that is older than the last one used, or does not say how old it is. What was changed or deleted in Cuebot stays.</summary>
    public bool UseOlderBackup { get; init; }

    /// <summary>The answers about speech services and voices with an account.</summary>
    public SpeechChoices Speech { get; init; } = new();

    /// <summary>
    /// How the other bot saved the dates of quotes, when the backup does not say. While it is unclear, such a quote comes
    /// over without its date and gets it in a later import with the answer.
    /// </summary>
    public SourceDateOrder QuoteDates { get; init; }

    /// <summary>Do not bring over the streamer's notes and titles about viewers.</summary>
    public bool LeaveViewerNotes { get; init; }

    /// <summary>Go on when the backup of Cuebot's own data fails. Only after asking the streamer.</summary>
    public bool ContinueWithoutBackup { get; init; }

    /// <summary>Where the text files of counters are proposed; null for "Cuebot counters" in the documents folder.</summary>
    public string? CounterFolder { get; init; }
}

/// <summary>An edit to an earlier import, including edits the streamer has elected to replace.</summary>
public sealed record ProfileImportEdit(SourceId Source, string Label, bool Deleted);

/// <summary>What an import would do. Making it changed nothing.</summary>
public sealed class ProfileImportPlan
{
    public required SourceProfile Profile { get; init; }
    public required MoveReport Report { get; init; }
    public required ProfileImportOptions Options { get; init; }
    public IReadOnlyList<ProfileImportItem> Items { get; init; } = [];

    /// <summary>What there is to do afterwards.</summary>
    public IReadOnlyList<MoveTask> Tasks { get; init; } = [];

    /// <summary>The viewers in numbers, or null when the source has none. When they are left out, this is what would come over.</summary>
    public ViewerImportPreview? Viewers => Prepared?.Preview;

    /// <summary>What to ask the streamer about this source. The same whatever was answered.</summary>
    public ImportQuestions Questions { get; init; } = new();

    public IReadOnlyList<ProfileImportEdit> Edits { get; init; } = [];

    /// <summary>An import would write something.</summary>
    public bool HasChanges => Changes.Count > 0;

    public int Count(ProfileImportStatus status) => Items.Count(i => i.Status == status);

    internal string? ProfileId { get; init; }
    internal IReadOnlyList<ImportChange> Changes { get; init; } = [];
    internal IReadOnlyList<ImportedOffItem> SwitchedOff { get; init; } = [];

    /// <summary>The same for two plans that do the same.</summary>
    internal string Signature { get; init; } = "";
    /// <summary>Kept here, because the store of the viewers holds it only as long as the plan lives.</summary>
    internal PreparedViewers? Prepared { get; init; }
    internal ViewerAccounts Accounts { get; init; } = ViewerAccounts.None;

    public override string ToString() => $"{nameof(ProfileImportPlan)} ({Items.Count})";
}
