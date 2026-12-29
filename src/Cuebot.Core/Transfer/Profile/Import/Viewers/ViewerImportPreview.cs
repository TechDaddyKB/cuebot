using Cuebot.Core.Users;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Why a viewer of the other bot is not in Cuebot yet.</summary>
public enum ViewerWaitReason
{
    /// <summary>YouTube has not confirmed the channel yet. Goes on by itself, and at once when the viewer chats.</summary>
    NotChecked,

    /// <summary>YouTube did not know the channel when asked. It can be hidden for a while, so Cuebot asks again later.</summary>
    NotFound,

    /// <summary>Only a name is known, and a name can be anybody's.</summary>
    NameOnly,
    OtherPlatform,

    /// <summary>Several accounts on one platform, or none at all: the streamer has to say who it is.</summary>
    Unclear,
    NoAccount,
}

/// <summary>A number of viewers and why.</summary>
public sealed record ViewerImportCount(string Why, long Viewers);

/// <summary>Points or minutes that do not come over, with the number of viewers (or entries) they belong to.</summary>
public sealed record ViewerImportLeftOut(string Why, long Count, decimal Sum);

/// <summary>
/// One kind of points, the minutes or the strikes. <see cref="Source"/> is always <see cref="Written"/> + <see cref="Waiting"/> + the
/// sums of <see cref="LeftOut"/>, to the last point.
/// </summary>
public sealed record ViewerImportSum(string Name, decimal Source, decimal Written, decimal Waiting, IReadOnlyList<ViewerImportLeftOut> LeftOut)
{
    internal long IncludedCount { get; init; }
}

/// <summary>What an import does with the viewers of the other bot, in numbers. Names nobody.</summary>
public sealed record ViewerImportPreview
{
    /// <summary>Entries in the other bot. Always the written, merged, waiting and left out ones together.</summary>
    public long Entries { get; init; }

    /// <summary>People who are in Cuebot afterwards.</summary>
    public long Written { get; init; }

    /// <summary>Further entries of those people, added to them.</summary>
    public long Merged { get; init; }
    public IReadOnlyList<ViewerImportCount> Waiting { get; init; } = [];
    public IReadOnlyList<ViewerImportCount> LeftOut { get; init; } = [];
    public IReadOnlyList<ViewerImportSum> Points { get; init; } = [];
    public ViewerImportSum Minutes { get; init; } = new("Watch time in minutes", 0, 0, 0, []);

    /// <summary>YouTube channels to ask YouTube about first (<see cref="ImportedViewers.CheckYouTubeAsync"/>).</summary>
    public int YouTubeToCheck { get; init; }

    /// <summary>Numbers in the other bot that are no whole numbers. They count as zero.</summary>
    public long NotNumbers { get; init; }

    /// <summary>People whose points or minutes changed in Cuebot since the last import. The import drops those changes.</summary>
    public int ChangedInCuebot { get; init; }

    /// <summary>People whose accounts get linked, and those who keep another link they made in Cuebot.</summary>
    public int Links { get; init; }
    public int LinksKept { get; init; }

    /// <summary>YouTube accounts of people who come over, that wait to be linked until YouTube confirms them.</summary>
    public int LinksWaiting { get; init; }
    public int Notes { get; init; }

    /// <summary>Notes that stay as the streamer has them in Cuebot.</summary>
    public int NotesKept { get; init; }
    internal bool NotesLeftOut { get; init; }
    public int Excluded { get; init; }

    /// <summary>The strikes themselves. The numbers below are accounts.</summary>
    public ViewerImportSum Strikes { get; init; } = new("Strikes", 0, 0, 0, []);
    public int StrikesWritten { get; init; }
    public int StrikesWaiting { get; init; }
    public int StrikesKept { get; init; }
}

/// <summary>A viewer of the other bot who waits, with everything they own.</summary>
/// <param name="Accounts">What is known of them. An account without an id is only a name.</param>
/// <param name="Points">By the name the currency has in Cuebot now.</param>
public sealed record WaitingViewer(Guid Id, ViewerWaitReason Reason, IReadOnlyList<ViewerRef> Accounts, IReadOnlyDictionary<string, long> Points, long Minutes,
    string Title, string Note, DateTimeOffset? LastActive)
{
    /// <summary>The person is in Cuebot already. Only the link to this account waits.</summary>
    public bool OnlyALink { get; init; }
    public int Strikes { get; init; }
    public bool HasWelcome { get; init; }
    internal WaitingEntry? Entry { get; init; }

    public override string ToString() => $"{nameof(WaitingViewer)} ({Reason})";
}

/// <summary>What YouTube said about viewers of the other bot.</summary>
/// <param name="Confirmed">Channels that exist.</param>
/// <param name="Gone">Channels YouTube does not know now. They stay on the waiting list.</param>
/// <param name="Left">Channels still to ask about.</param>
/// <param name="Problem">Why it stopped before the end, or null.</param>
public sealed record ViewerCheckResult(int Confirmed, int Gone, int Left, string? Problem);
