using Cuebot.Core.Games;
using Cuebot.YouTube.Api;

namespace Cuebot.YouTube;

/// <summary>
/// YouTube for the category switcher. YouTube only has broad video categories, so a game sets "Gaming"; a name that is
/// one of YouTube's categories ("Entertainment", "People &amp; Blogs") sets that one. Changes the live broadcast, else
/// the next upcoming one.
/// </summary>
internal sealed class YouTubeCategoryTarget(YouTubeService youtube) : IStreamCategoryTarget
{
    /// <summary>YouTube's standard video categories (YouTube Data API ids).</summary>
    internal static readonly Dictionary<string, string> Categories = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Film & Animation"] = "1", ["Autos & Vehicles"] = "2", ["Music"] = "10", ["Pets & Animals"] = "15", ["Sports"] = "17",
        ["Travel & Events"] = "19", ["Gaming"] = "20", ["People & Blogs"] = "22", ["Comedy"] = "23", ["Entertainment"] = "24",
        ["News & Politics"] = "25", ["Howto & Style"] = "26", ["Education"] = "27", ["Science & Technology"] = "28",
        ["Nonprofits & Activism"] = "29",
    };

    private readonly object _gate = new();
    private (string Broadcast, string Category)? _lastSet;

    public string Platform => "YouTube";

    /// <summary>"Gaming" answers any game, so it is only proposed for a game Twitch or Kick knows (see the switcher).</summary>
    public bool HasOnlyBroadCategories => true;

    public bool CanSet => youtube.IsConnected && (youtube.LatestBroadcast is not null || youtube.UpcomingBroadcasts.Count > 0);

    /// <summary>
    /// The category Cuebot last set on the broadcast it would change now; null (unknown, so proposed) otherwise, as
    /// reading it costs quota. A change made in YouTube Studio is not seen.
    /// </summary>
    public Task<string?> CurrentAsync(CancellationToken ct = default)
    {
        lock (_gate)
            return Task.FromResult(_lastSet is { } last && last.Broadcast == TargetBroadcast() ? last.Category : null);
    }

    private string? TargetBroadcast() => youtube.LatestBroadcast?.Id ?? youtube.UpcomingBroadcasts.FirstOrDefault()?.Id;

    public Task<string?> FindAsync(string game, CancellationToken ct = default) =>
        Task.FromResult<string?>(Categories.Keys.FirstOrDefault(k => string.Equals(k, game.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Gaming");

    public async Task<string> SetAsync(string category, CancellationToken ct = default)
    {
        if (!Categories.TryGetValue(category.Trim(), out var id)) throw new ArgumentException($"'{category}' is not a YouTube category.");
        var broadcast = TargetBroadcast();
        await youtube.UpdateBroadcastAsync(new VideoChange(CategoryId: id), null, ct).ConfigureAwait(false);
        var name = Categories.First(c => c.Value == id).Key;
        lock (_gate) _lastSet = broadcast is null ? null : (broadcast, name);
        return name;
    }
}
