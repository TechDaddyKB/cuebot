using System.Text.Json.Nodes;

namespace Cuebot.Core.Users;

/// <summary>One viewer as a store knows them.</summary>
public sealed record ViewerRef(string Platform, string UserId, string UserName)
{
    public string Key => UserRecord.KeyOf(Platform, UserId, UserName);
}

/// <summary>What one store holds about one viewer, so it can be decided how long to keep them.</summary>
/// <param name="UserId">Empty when the store only knows a name.</param>
/// <param name="WorthKeeping">The streamer or the viewer would miss it: points, minutes, notes, groups, quotes...</param>
/// <param name="Seen">When the viewer last did something in chat, as far as this store knows.</param>
/// <param name="Written">When the store last wrote it; only used when nobody knows when the viewer was seen.</param>
public sealed record ViewerHolding(string UserId, string UserName, bool WorthKeeping, DateTimeOffset? Seen = null, DateTimeOffset? Written = null)
{
    /// <summary>A second name for the same viewer (the display name), when it differs.</summary>
    public string OtherName { get; init; } = "";
}

/// <summary>A viewer's shared things go to another of their linked accounts before this one is erased.</summary>
public sealed record ViewerMove(ViewerRef From, ViewerRef To)
{
    // Wallets keep the original case of the channel id, unlike the old chat counters.
    internal static string Key(string platform, string userId) => platform.ToLowerInvariant() + ":" + userId;
    internal string SourceKey => Key(From.Platform, From.UserId);
}

/// <summary>A viewer's current name on the platform.</summary>
/// <param name="Handle">With its '@', or empty.</param>
public sealed record ViewerName(string Title, string Handle)
{
    /// <summary>The current name in the form <paramref name="stored"/> has: a handle stays a handle, a title stays a title.</summary>
    public string Replace(string stored)
    {
        if (stored.StartsWith('@')) return Handle.Length > 0 ? Handle : stored;
        if (Handle.Length > 1 && string.Equals(Handle[1..], stored, StringComparison.OrdinalIgnoreCase)) return stored;
        return Title.Length > 0 ? Title : stored;
    }
}

/// <summary>A store that keeps data about viewers and can forget some of them.</summary>
public interface IViewerDataStore
{
    /// <summary>Shown in results, e.g. "user variables".</summary>
    string Name { get; }

    /// <summary>Removes (or anonymizes) every viewer the predicate matches; returns how many viewers were affected.</summary>
    int Forget(Func<ViewerRef, bool> match);

    /// <summary>What it holds about the viewers of one platform (a viewer may be listed more than once).</summary>
    IEnumerable<ViewerHolding> Holdings(string platform) => [];

    /// <summary>Gives what linked accounts share (points, refunds still owed) to the other account. Throws when it cannot.</summary>
    void MoveTo(IReadOnlyList<ViewerMove> moves)
    {
    }

    /// <summary>
    /// These accounts are being erased, whether the store holds anything about them or not. For a store that has to refuse
    /// them later: an import, or its undo, could bring them back.
    /// </summary>
    /// <param name="wholePerson">On request, for all accounts of the person; false when only these accounts go.</param>
    void Erased(IReadOnlyList<ViewerRef> accounts, bool wholePerson)
    {
    }

    /// <summary>Automatic removal at the end of the retention period.</summary>
    void Expired(IReadOnlyList<ViewerRef> accounts) => Erased(accounts, wholePerson: false);

    /// <summary>Puts current names (by user id) in place of the stored ones.</summary>
    void Rename(string platform, IReadOnlyDictionary<string, ViewerName> names)
    {
    }

    /// <summary>What it holds about these accounts, for a viewer who asks; null when nothing, or when it cannot say.</summary>
    JsonNode? Export(IReadOnlyList<ViewerRef> accounts) => null;
}
