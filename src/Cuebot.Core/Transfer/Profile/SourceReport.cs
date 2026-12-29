namespace Cuebot.Core.Transfer.Profile;

public enum SourceSectionState
{
    Read,

    /// <summary>The rows were counted and are not taken over.</summary>
    CountedOnly,

    /// <summary>This profile has no such table, which is normal for the version that wrote it.</summary>
    NotPresent,

    /// <summary>A table every profile has is missing: the source is not complete, so do not read this as "none".</summary>
    Missing,
}

/// <summary>
/// The rows of one part of the source. <see cref="Found"/> is always <see cref="Read"/> plus <see cref="Skipped"/>.
/// </summary>
public sealed record SourceSectionCount(SourceSection Section, SourceSectionState State, long Found, long Read)
{
    public long Skipped => Found - Read;
}

/// <summary>What is wrong with a row. Skipped rows have one of the first group.</summary>
public enum SourceProblemCode
{
    // The row was skipped.
    Unreadable,
    TooLarge,
    NoId,

    // The row was kept.
    /// <summary>The row and its content disagree about the id. The content's id is used.</summary>
    IdMismatch,
    TypeMismatch,
    DuplicateId,

    /// <summary>One name appears twice in an object. The last one counts, as in the other bot.</summary>
    DuplicateField,

    /// <summary>A number could not be read exactly. It is left out, never rounded or guessed, and not in the sums.</summary>
    BadNumber,
    BadDate,
    BadText,

    /// <summary>A field holds another kind of value than expected.</summary>
    BadValue,

    /// <summary>Steps nested deeper than the limit were left out.</summary>
    TooDeep,

    /// <summary>A number whose meaning changed between versions: ask the streamer.</summary>
    NumberMayHaveMoved,

    /// <summary>A viewer without any platform account.</summary>
    NoAccount,

    /// <summary>A platform account with details but without an id and a name. It is left out and given to nobody.</summary>
    NamelessAccount,

    /// <summary>The same platform account is in more than one viewer row. See <see cref="SourceViewers.SharedAccounts"/>.</summary>
    DuplicateAccount,

    /// <summary>A viewer's platform id differs from the one in the database's lookup column. The viewer's own data is used.</summary>
    LookupMismatch,

    /// <summary>An amount of a currency, inventory or pass that no longer exists. It is in the sums, marked unknown.</summary>
    UnknownCurrency,

    /// <summary>A sum became too large to be exact.</summary>
    SumTooLarge,
}

/// <summary>One problem in one field, counted. Examples are ids, never contents.</summary>
public sealed record SourceProblem(SourceProblemCode Code, SourceSection Section, string? Field, long Count, IReadOnlyList<SourceId> Examples)
{
    public override string ToString() => $"{Code} in {Section}: {Count}";
}

/// <summary>Things about the whole source the streamer should know.</summary>
public enum SourceWarning
{
    /// <summary>The other bot seems to be running. Changes made since it last saved are not in what was read.</summary>
    ProgramRunning,

    /// <summary>The database had unfinished changes, which were completed or undone in Cuebot's copy as the database rules say.</summary>
    JournalApplied,

    /// <summary>The file name and the settings disagree about the profile's id.</summary>
    ProfileIdMismatch,
}

/// <summary>A type or field this reader does not know: only its known parent and count, never its name or value.</summary>
public sealed record SourceUnknown(SourceSection Section, string Type, string? Field, long Count);

/// <summary>Known data that was left out on purpose, because it can be fetched again or names people it need not name.</summary>
public sealed record SourceLeftOut(SourceSection Section, string Field, long Count);

/// <summary>Why a piece of text was replaced.</summary>
public enum SecretReason
{
    /// <summary>Equal to a login or key of the same profile.</summary>
    KnownSecret,

    /// <summary>User name and password in a web address.</summary>
    Login,

    /// <summary>Its name says it is a key, token, password or similar.</summary>
    FieldName,
    Header,

    /// <summary>A part of a web address that looks random.</summary>
    Address,

    /// <summary>The well-known form of a key, token or private link.</summary>
    Pattern,

    /// <summary>The public link of one of the profile's webhooks.</summary>
    WebhookLink,
}

/// <summary>
/// One replaced piece of text; the text has <c>[[redacted:n]]</c> in its place. <see cref="Place"/> names fields and
/// positions inside the item, such as <c>steps/0/Url</c>.
/// </summary>
public sealed record SourceRedaction(int Number, SourceId Item, string Place, SecretReason Reason)
{
    public override string ToString() => $"Redaction {Number} ({Item.Section}, {Reason})";
}

/// <summary>
/// The exact sum of one currency, pass or inventory item over all rows that were read. Null when it is too large to be exact.
/// Accounts that appear in several rows are counted in each, as they are in the source.
/// </summary>
/// <param name="Id">The currency, pass or inventory.</param>
/// <param name="ItemId">The item, for inventories.</param>
/// <param name="IsKnown">False when the profile has amounts but no longer the currency itself.</param>
public sealed record SourceSum(SourceSection Section, Guid Id, Guid? ItemId, bool IsKnown, long? Viewers, long? Pending, long ViewerRows, long PendingRows, long NegativeRows)
{
    public long? Total => Viewers is { } v && Pending is { } p && !Overflows(v, p) ? v + p : null;

    private static bool Overflows(long a, long b) => b > 0 ? a > long.MaxValue - b : a < long.MinValue - b;
}

/// <summary>
/// What was found, read, skipped and removed. Counts, codes, field names and ids only: safe to show, and free of viewer
/// names and secrets.
/// </summary>
public sealed class SourceReport
{
    public string PrivacyNotice => "Keep this profile private. Check scripts, web requests and other text before sharing. "
        + "Cuebot can miss hidden keys and short passwords inside longer text. Viewer names and notes are private too.";

    public IReadOnlyList<SourceSectionCount> Sections { get; init; } = [];
    public IReadOnlyList<SourceSum> Sums { get; init; } = [];

    /// <summary>Watch time of all viewers and waiting viewers; null when too large to be exact.</summary>
    public long? MinutesWatched { get; init; }
    public long? PendingMinutesWatched { get; init; }
    public IReadOnlyList<SourceWarning> Warnings { get; init; } = [];
    public IReadOnlyList<SourceProblem> Problems { get; init; } = [];
    public IReadOnlyList<SourceUnknown> Unknown { get; init; } = [];
    public IReadOnlyList<SourceLeftOut> LeftOut { get; init; } = [];

    /// <summary>The settings that held a login, key or private address, so the streamer knows what to sign in to again.</summary>
    public IReadOnlyList<string> RemovedLogins { get; init; } = [];

    /// <summary>The first <see cref="MaxRedactions"/> replaced texts; <see cref="RedactionCount"/> counts all.</summary>
    public IReadOnlyList<SourceRedaction> Redactions { get; init; } = [];
    public int RedactionCount { get; init; }

    public const int MaxRedactions = 10_000;

    public SourceSectionCount this[SourceSection section] =>
        Sections.FirstOrDefault(s => s.Section == section) ?? new SourceSectionCount(section, SourceSectionState.NotPresent, 0, 0);

    public override string ToString() => nameof(SourceReport);
}
