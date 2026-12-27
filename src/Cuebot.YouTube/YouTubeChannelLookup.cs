using System.Text.Json;
using Cuebot.Core.Users.YouTube;
using Cuebot.YouTube.Api;

namespace Cuebot.YouTube;

/// <summary>
/// Asks YouTube about viewers' channels for the monthly refresh and for imports, as the signed-in broadcaster. Leaves the
/// quota kept for reading chat alone (<see cref="YouTubeQuotaBudget"/>).
/// </summary>
internal sealed class YouTubeChannelLookup(YouTubeService youtube) : IYouTubeChannelLookup
{
    private readonly YouTubeQuotaBudget _budget = YouTubeQuotaBudget.For(youtube);

    public bool IsSignedIn => youtube.IsBroadcasterSignedIn;

    public string AccountId => IsSignedIn ? youtube.Settings.Broadcaster.ChannelId : "";

    public DateTimeOffset QuotaResetsAt => youtube.QuotaResetsAt;

    public string? WhyNot() => IsSignedIn ? _budget.Refuse(QuotaCosts.ChannelsList) : "Cuebot is not signed in to YouTube. Sign in on the YouTube page.";

    public async Task<YouTubeChannelAnswer> AskAsync(IReadOnlyList<string> channelIds, CancellationToken ct)
    {
        try
        {
            return await youtube.ChannelNamesAsync(channelIds, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException or YouTubeApiException or JsonException or IOException
                                   || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return YouTubeChannelAnswer.Failed("YouTube could not be asked: " + ex.Message.TrimEnd('.') + ".");
        }
    }
}
