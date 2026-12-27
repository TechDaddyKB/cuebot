namespace Cuebot.Core.Transfer.Profile;

/// <summary>Why a profile of another bot could not be read.</summary>
public enum SourceProfileFailure
{
    /// <summary>The file or folder is not there, or cannot be opened.</summary>
    NotFound,

    /// <summary>It is not a profile of a bot Cuebot can read.</summary>
    NotAProfile,

    /// <summary>The folder has more than one profile: choose one of <see cref="SourceProfileReader.Find"/>.</summary>
    SeveralProfiles,

    /// <summary>The settings or the database belonging to them is missing.</summary>
    Incomplete,

    /// <summary>The other bot has the files open or keeps changing them.</summary>
    InUse,

    /// <summary>The other bot is in the middle of a repair of its own.</summary>
    UnfinishedRepair,
    Damaged,

    /// <summary>The file has things in it that an honest backup never has.</summary>
    Unsafe,
    TooLarge,
    TooOld,
    TooNew,

    /// <summary>No room or no right to write Cuebot's private working copy.</summary>
    NoWorkingCopy,
}

/// <summary>
/// The profile was not read; nothing in Cuebot changed. The message is in plain words, safe to show and to log: it never
/// has file contents, names or paths. The cause is not attached for the same reason.
/// </summary>
public sealed class SourceProfileException(SourceProfileFailure failure, string message) : Exception(message)
{
    public SourceProfileFailure Failure => failure;

    internal static SourceProfileException Damaged(string what) =>
        new(SourceProfileFailure.Damaged, $"{what} is damaged and could not be read. Make a new backup in the other bot and try again.");

    internal static SourceProfileException TooLarge(string what) =>
        new(SourceProfileFailure.TooLarge, $"{what} is larger than Cuebot accepts, so it was not read.");
}
