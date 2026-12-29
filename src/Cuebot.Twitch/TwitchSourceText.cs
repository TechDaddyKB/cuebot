using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Twitch;

/// <summary>Read just the Twitch resource used by an imported text, without running any steps.</summary>
internal sealed class TwitchSourceText(TwitchService service) : ISourceTextProvider
{
    public string Platform => "Twitch";

    public async Task<IReadOnlyDictionary<string, object?>> ReadAsync(SourceTextQuery query, string user, CancellationToken ct)
    {
        var values = new Dictionary<string, object?>();
        if (!service.IsAuthorized) return values;
        var api = service.Api;
        var id = user.StartsWith("id:", StringComparison.Ordinal) ? user[3..] : null;
        switch (query)
        {
            case SourceTextQuery.Ads:
                var ads = await api.GetAdScheduleAsync(ct).ConfigureAwait(false);
                values["snoozeCount"] = ads.SnoozeCount;
                values["adDuration"] = ads.Duration;
                values["nextAdAt"] = ads.NextAdAt;
                break;
            case SourceTextQuery.Accounts:
                values["broadcastUserName"] = api.Broadcaster.Login;
                values["broadcastUserId"] = api.Broadcaster.UserId;
                values["botUserName"] = api.Bot.Login;
                values["botUserId"] = api.Bot.UserId;
                var latest = api.Counters.LatestSubscriber;
                values["latestSubscriberUserName"] = latest.UserLogin;
                values["latestSubscriberUser"] = latest.UserName;
                values["latestSubscriberUserId"] = latest.UserId;
                break;
            case SourceTextQuery.Channel:
                if (await api.GetChannelAsync(id, ct).ConfigureAwait(false) is not { } channel) break;
                values["Title"] = values["channelTitle"] = channel.Title;
                values["Game"] = values["channelGame"] = channel.GameName;
                values["channelGameId"] = channel.GameId;
                values["channelTags"] = string.Join(", ", channel.Tags);
                break;
            case SourceTextQuery.Stream:
                var live = await api.GetStreamAsync(id, ct).ConfigureAwait(false);
                values["IsLive"] = values["isLive"] = live is not null;
                values["viewerCount"] = live?.ViewerCount ?? 0;
                values["streamStartedAt"] = live?.StartedAt;
                break;
            case SourceTextQuery.Followers:
                var followers = await api.GetFollowerCountAsync(ct).ConfigureAwait(false);
                values["followerCount"] = followers.Total;
                values["latestFollowerUserName"] = followers.LatestUserLogin;
                values["latestFollowerUserId"] = followers.LatestUserId;
                values["latestFollower"] = followers.LatestUserName;
                break;
            case SourceTextQuery.Subscribers:
                var subscribers = await api.GetSubscriberCountAsync(ct).ConfigureAwait(false);
                values["subscriberCount"] = subscribers.Total;
                values["subPoints"] = subscribers.Points;
                break;
            case SourceTextQuery.User:
                if (await api.GetUserAsync(user, ct).ConfigureAwait(false) is not { } account) break;
                values["userName"] = account.Login;
                values["userId"] = account.Id;
                values["user"] = account.DisplayName;
                values["ProfileImageUrl"] = account.ProfileImageUrl;
                values["CreatedAt"] = account.CreatedAt;
                break;
            case SourceTextQuery.Follow when id is not null:
                var follow = await api.GetFollowAsync(id, ct).ConfigureAwait(false);
                values["IsFollowing"] = follow is not null;
                values["FollowedAt"] = follow?.FollowedAt;
                break;
            case SourceTextQuery.Subscription when id is not null:
                var subscription = await api.GetSubscriptionAsync(id, ct).ConfigureAwait(false);
                values["IsSubscribed"] = subscription is not null;
                values["SubTier"] = subscription?.Tier;
                break;
        }
        return values;
    }
}
