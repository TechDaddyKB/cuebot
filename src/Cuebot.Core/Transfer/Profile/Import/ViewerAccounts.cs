namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>
/// The accounts of the few viewers who own a personal command. Read once: the viewers are gone when the profile is closed,
/// and there can be very many of them.
/// </summary>
internal sealed class ViewerAccounts
{
    /// <summary>The platforms Cuebot has, by the numbers of the other bot.</summary>
    public static readonly IReadOnlyDictionary<long, string> Platforms = new Dictionary<long, string> { [2] = "Twitch", [3] = "YouTube", [7] = "Kick" };

    public const long EveryPlatform = 99999;

    private readonly Dictionary<Guid, IReadOnlyList<(string Platform, string Id)>> _accounts = [];

    public static ViewerAccounts None { get; } = new();

    public static ViewerAccounts Of(SourceProfile profile, CancellationToken cancel = default)
    {
        var found = new ViewerAccounts();
        var wanted = profile.Commands.Select(c => c.ViewerId).OfType<Guid>().ToHashSet();
        if (wanted.Count == 0) return found;
        foreach (var viewer in profile.Viewers)
        {
            cancel.ThrowIfCancellationRequested();
            if (!wanted.Remove(viewer.OwnId)) continue;
            found._accounts[viewer.OwnId] = [.. viewer.Accounts.Where(a => Platforms.ContainsKey(a.Platform.Number) && !string.IsNullOrWhiteSpace(a.PlatformId))
                .Select(a => (Platforms[a.Platform.Number], a.PlatformId!)).OrderBy(a => a.Item1, StringComparer.Ordinal)];
            if (wanted.Count == 0) break;
        }
        return found;
    }

    public IReadOnlyList<(string Platform, string Id)> Find(Guid viewer) => _accounts.GetValueOrDefault(viewer) ?? [];
}
