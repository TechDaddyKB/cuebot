using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.YouTube;

internal sealed class YouTubeSourceText(YouTubeService service) : ISourceTextProvider
{
    public string Platform => "YouTube";

    public Task<IReadOnlyDictionary<string, object?>> ReadAsync(SourceTextQuery query, string user, CancellationToken ct)
    {
        var values = new Dictionary<string, object?>();
        if (query == SourceTextQuery.Accounts)
        {
            values["broadcastUser"] = service.Settings.Broadcaster.ChannelTitle;
            values["broadcastUserId"] = service.Settings.Broadcaster.ChannelId;
            values["botUser"] = service.Settings.Bot.ChannelTitle;
            values["botUserId"] = service.Settings.Bot.ChannelId;
        }
        else if (user.Length == 0 && service.IsConnected)
        {
            values["isLive"] = service.IsLive;
            if (service.LatestBroadcast is { } live)
            {
                if (service.IsLive) values["broadcastId"] = live.Id;
                values["channelTitle"] = live.Title;
                values["streamStartedAt"] = live.ActualStart;
                values["viewerCount"] = service.StatisticsOf(live.Id)?.ConcurrentViewers;
            }
        }
        return Task.FromResult<IReadOnlyDictionary<string, object?>>(values);
    }
}
