using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Kick;

internal sealed class KickSourceText(KickService service) : ISourceTextProvider
{
    public string Platform => "Kick";

    public Task<IReadOnlyDictionary<string, object?>> ReadAsync(SourceTextQuery query, string user, CancellationToken ct)
    {
        var values = new Dictionary<string, object?>();
        if (query == SourceTextQuery.Accounts) values = service.BroadcasterInfo();
        else if (user.Length == 0 && service.Channel is { } channel)
        {
            values["channelTitle"] = channel.Title;
            values["channelGame"] = channel.Category?.Name;
            values["channelGameId"] = channel.Category?.Id;
            values["streamStartedAt"] = channel.StartTime;
            values["viewerCount"] = channel.ViewerCount;
            values["isLive"] = channel.IsLive;
            values["subscriberCount"] = channel.ActiveSubscribers;
        }
        return Task.FromResult<IReadOnlyDictionary<string, object?>>(values);
    }
}
