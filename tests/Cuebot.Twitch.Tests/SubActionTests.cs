using System.Net;
using System.Text.Json;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Logging;
using Cuebot.Twitch.Tests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Twitch.Tests;

/// <summary>Runs Twitch sub-actions in a real action engine against a fake Helix.</summary>
public sealed class SubActionTests : IDisposable
{
    private const string Rewards =
        """
        {"data":[{"id":"r1","title":"Hydrate","prompt":"Drink","cost":500,"background_color":"#00E5CB","is_enabled":true,"is_paused":false,
          "is_in_stock":true,"is_user_input_required":false,"should_redemptions_skip_request_queue":false,
          "max_per_stream_setting":{"is_enabled":false,"max_per_stream":0},
          "max_per_user_per_stream_setting":{"is_enabled":true,"max_per_user_per_stream":2},
          "global_cooldown_setting":{"is_enabled":true,"global_cooldown_seconds":60}}]}
        """;

    private const string ActivePoll =
        """{"data":[{"id":"p1","title":"Best?","status":"ACTIVE","duration":60,"choices":[{"id":"c1","title":"A","votes":3}]}]}""";

    private const string ActivePrediction =
        """
        {"data":[{"id":"pr1","title":"Win?","status":"ACTIVE","prediction_window":60,
          "outcomes":[{"id":"o1","title":"Yes","users":2,"channel_points":200,"color":"BLUE"},{"id":"o2","title":"No","users":1,"channel_points":50,"color":"PINK"}]}]}
        """;

    private readonly ApiHarness _h = new();
    private readonly string _root = Directory.CreateTempSubdirectory("cuebot-twitch-engine-").FullName;

    public SubActionTests()
    {
        _h.On("GET /helix/channel_points/custom_rewards", Rewards)
          .On("GET /helix/polls", ActivePoll)
          .On("GET /helix/predictions", ActivePrediction)
          .On("GET /helix/games", """{"data":[{"id":"509658","name":"Just Chatting","box_art_url":""}]}""")
          .On("GET /helix/channels", """{"data":[{"broadcaster_id":"1337","title":"Old","game_name":"Art","game_id":"1","tags":["Cozy","English"]}]}""")
          .On("GET /helix/chat/pins", PinnedMessage)
          .On("GET /helix/guest_star/session", GuestStarSession)
          .On("POST /helix/guest_star/session", GuestStarSession);
        _h.Api.Counters.SetGroup("r1", "Drinks");
    }

    private const string PinnedMessage =
        """
        {"data":[{"message_id":"pin-1","broadcaster_id":"1337","sender_user_id":"4242","sender_user_login":"target","sender_user_name":"Target",
          "pinned_by_user_id":"1337","pinned_by_user_login":"streamer","pinned_by_user_name":"Streamer",
          "message":{"text":"Read the rules","fragments":[]},"starts_at":"2026-01-01T12:00:00Z","ends_at":null,"updated_at":"2026-01-01T12:00:00Z"}]}
        """;

    private const string GuestStarSession =
        """
        {"data":[{"id":"s1","guests":[
          {"slot_id":"0","is_live":true,"user_id":"1337","volume":100,"assigned_at":"2026-01-01T12:00:00Z",
           "audio":{"is_host_enabled":true,"is_guest_enabled":true,"is_available":true},
           "video":{"is_host_enabled":true,"is_guest_enabled":true,"is_available":true}},
          {"slot_id":"1","is_live":false,"user_id":"55","volume":70,"assigned_at":"2026-01-01T12:00:00Z",
           "audio":{"is_host_enabled":true,"is_guest_enabled":false,"is_available":true},
           "video":{"is_host_enabled":true,"is_guest_enabled":true,"is_available":true}}]}]}
        """;

    public void Dispose()
    {
        _h.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private async Task<(bool Ok, Dictionary<string, object?> Args, AppLog Log)> RunAsync(string type, Dictionary<string, string>? parameters = null,
        Dictionary<string, object?>? args = null)
    {
        var services = new ServiceCollection().AddCuebotCore(new AppPaths(_root));
        foreach (var spec in TwitchSubActions.All) services.AddSingleton<ISubActionHandler>(new TwitchSubAction(spec, () => _h.Api));
        var capture = new CaptureSubAction();
        services.AddSingleton<ISubActionHandler>(capture);
        await using var provider = services.BuildServiceProvider();
        var action = new ActionDefinition
        {
            Name = "test",
            SubActions =
            [
                new SubActionDefinition { Type = type, Parameters = parameters ?? [] },
                new SubActionDefinition { Type = CaptureSubAction.Id },
            ],
        };
        await provider.GetRequiredService<ActionEngine>().RunAsync(action,
            args ?? new Dictionary<string, object?> { ["user"] = "Viewer", ["userId"] = "4242", ["messageId"] = "msg-9" });
        return (capture.Args is not null, capture.Args ?? [], provider.GetRequiredService<AppLog>());
    }

    [Fact]
    public async Task Imported_text_uses_one_channel_read_and_keeps_the_result_out_of_arguments()
    {
        var services = new ServiceCollection().AddCuebotCore(new AppPaths(_root)).AddTwitch();
        services.AddSingleton(_h.Settings);
        using var client = new HttpClient(_h.Http, disposeHandler: false);
        services.AddSingleton(client);
        await using var provider = services.BuildServiceProvider();
        var engine = provider.GetRequiredService<ActionEngine>();
        IReadOnlyDictionary<string, object?>? args = null;
        engine.RunCompleted += run => args = run.Arguments;
        var action = new ActionDefinition
        {
            SourceText = true,
            SubActions =
            [
                new() { Type = "core.setArgument", Parameters = { ["name"] = "a", ["value"] = "$streamtitle ($streamgame)" } },
                new() { Type = "core.setArgument", Parameters = { ["name"] = "b", ["value"] = "$streamerusername $streamtwitchtags" } },
            ],
        };
        Assert.True(await engine.RunAsync(action, new Dictionary<string, object?> { ["platform"] = "Twitch" }));
        Assert.Equal("Old (Art)", args!["a"]);
        Assert.Equal("streamer Cozy, English", args["b"]);
        Assert.False(args.ContainsKey("channelTitle"));
        Assert.Equal("/helix/channels", Assert.Single(_h.Http.Requests).Path);
    }

    public static TheoryData<string, string, string, string, string, string> HelixCases => new()
    {
        // type, parameters (k=v;k=v), method, path, query, body checks (path=json;...)
        { "twitch.sendPinnedMessage", "message=hi", "POST", "/helix/chat/messages", "", "broadcaster_id=\"1337\";sender_id=\"1337\";message=\"hi\";pin=true" },
        { "twitch.sendMessage", "message=hi", "POST", "/helix/chat/messages", "", "broadcaster_id=\"1337\";sender_id=\"1337\";message=\"hi\"" },
        { "twitch.replyToMessage", "message=re", "POST", "/helix/chat/messages", "", "reply_parent_message_id=\"msg-9\"" },
        { "twitch.sendWhisper", "user=target;message=psst", "POST", "/helix/whispers", "from_user_id=1337&to_user_id=4242", "message=\"psst\"" },
        { "twitch.sendAnnouncement", "message=Hello;color=Purple", "POST", "/helix/chat/announcements", "broadcaster_id=1337&moderator_id=1337", "message=\"Hello\";color=\"purple\"" },
        { "twitch.deleteMessage", "", "DELETE", "/helix/moderation/chat", "broadcaster_id=1337&moderator_id=1337&message_id=msg-9", "" },
        { "twitch.clearChat", "", "DELETE", "/helix/moderation/chat", "broadcaster_id=1337&moderator_id=1337", "" },
        { "twitch.getPresentViewers", "", "GET", "/helix/chat/chatters", "broadcaster_id=1337&moderator_id=1337&first=1000", "" },
        { "twitch.setTitle", "title=New title", "PATCH", "/helix/channels", "broadcaster_id=1337", "title=\"New title\"" },
        { "twitch.setGame", "game=just chatting", "PATCH", "/helix/channels", "broadcaster_id=1337", "game_id=\"509658\"" },
        { "twitch.setTags", "tags=English, Cozy #Chill", "PATCH", "/helix/channels", "broadcaster_id=1337", "tags=[\"English\",\"Cozy\",\"Chill\"]" },
        { "twitch.addTag", "tag=New", "PATCH", "/helix/channels", "broadcaster_id=1337", "tags=[\"Cozy\",\"English\",\"New\"]" },
        { "twitch.removeTag", "tag=#cozy", "PATCH", "/helix/channels", "broadcaster_id=1337", "tags=[\"English\"]" },
        { "twitch.clearTags", "", "PATCH", "/helix/channels", "broadcaster_id=1337", "tags=[]" },
        { "twitch.setBrandedContent", "enabled=true", "PATCH", "/helix/channels", "broadcaster_id=1337", "is_branded_content=true" },
        { "twitch.setContentLabel", "label=Gambling;enabled=true", "PATCH", "/helix/channels", "broadcaster_id=1337",
            "content_classification_labels[0].id=\"Gambling\";content_classification_labels[0].is_enabled=true" },
        { "twitch.updateStreamInfo", "title=Only the title", "PATCH", "/helix/channels", "broadcaster_id=1337", "title=\"Only the title\";!game_id;!tags" },
        { "twitch.getChannelInfo", "", "GET", "/helix/channels", "broadcaster_id=1337", "" },
        { "twitch.getStreamInfo", "", "GET", "/helix/streams", "user_id=1337", "" },
        { "twitch.createMarker", "description=clip it", "POST", "/helix/streams/markers", "", "user_id=\"1337\";description=\"clip it\"" },
        { "twitch.createClip", "", "POST", "/helix/clips", "broadcaster_id=1337&has_delay=false", "" },
        { "twitch.runAd", "length=90", "POST", "/helix/channels/commercial", "", "broadcaster_id=\"1337\";length=90" },
        { "twitch.snoozeAd", "", "POST", "/helix/channels/ads/schedule/snooze", "broadcaster_id=1337", "" },
        { "twitch.getAdSchedule", "", "GET", "/helix/channels/ads", "broadcaster_id=1337", "" },
        { "twitch.startRaid", "user=@Target", "POST", "/helix/raids", "from_broadcaster_id=1337&to_broadcaster_id=4242", "" },
        { "twitch.cancelRaid", "", "DELETE", "/helix/raids", "broadcaster_id=1337", "" },
        { "twitch.sendShoutout", "user=target", "POST", "/helix/chat/shoutouts", "from_broadcaster_id=1337&to_broadcaster_id=4242&moderator_id=1337", "" },
        { "twitch.ban", "user=target;reason=spam", "POST", "/helix/moderation/bans", "broadcaster_id=1337&moderator_id=1337",
            "data.user_id=\"4242\";data.reason=\"spam\";!data.duration" },
        { "twitch.timeout", "user=id:99;duration=300;reason=calm down", "POST", "/helix/moderation/bans", "broadcaster_id=1337&moderator_id=1337",
            "data.user_id=\"99\";data.duration=300" },
        { "twitch.unban", "user=target", "DELETE", "/helix/moderation/bans", "broadcaster_id=1337&moderator_id=1337&user_id=4242", "" },
        { "twitch.untimeout", "", "DELETE", "/helix/moderation/bans", "broadcaster_id=1337&moderator_id=1337&user_id=4242", "" },
        { "twitch.warn", "user=target;reason=be nice", "POST", "/helix/moderation/warnings", "broadcaster_id=1337&moderator_id=1337",
            "data.user_id=\"4242\";data.reason=\"be nice\"" },
        { "twitch.addSuspiciousStatus", "user=target;status=Restricted", "POST", "/helix/moderation/suspicious_users", "broadcaster_id=1337&moderator_id=1337",
            "user_id=\"4242\";status=\"RESTRICTED\"" },
        { "twitch.addSuspiciousStatus", "user=id:99", "POST", "/helix/moderation/suspicious_users", "broadcaster_id=1337&moderator_id=1337",
            "user_id=\"99\";status=\"ACTIVE_MONITORING\"" },
        { "twitch.removeSuspiciousStatus", "user=target", "DELETE", "/helix/moderation/suspicious_users",
            "broadcaster_id=1337&moderator_id=1337&user_id=4242", "" },
        { "twitch.getClipDownloadUrls", "clipId=AbcClip, DefClip", "GET", "/helix/clips/downloads",
            "editor_id=1337&broadcaster_id=1337&clip_id=AbcClip&clip_id=DefClip", "" },
        { "twitch.addVip", "user=target", "POST", "/helix/channels/vips", "broadcaster_id=1337&user_id=4242", "" },
        { "twitch.removeVip", "user=target", "DELETE", "/helix/channels/vips", "broadcaster_id=1337&user_id=4242", "" },
        { "twitch.addModerator", "user=target", "POST", "/helix/moderation/moderators", "broadcaster_id=1337&user_id=4242", "" },
        { "twitch.removeModerator", "user=target", "DELETE", "/helix/moderation/moderators", "broadcaster_id=1337&user_id=4242", "" },
        { "twitch.emoteOnly", "enabled=true", "PATCH", "/helix/chat/settings", "broadcaster_id=1337&moderator_id=1337", "emote_mode=true" },
        { "twitch.followerMode", "enabled=true;minutes=10", "PATCH", "/helix/chat/settings", "broadcaster_id=1337&moderator_id=1337",
            "follower_mode=true;follower_mode_duration=10" },
        { "twitch.slowMode", "enabled=true;seconds=5", "PATCH", "/helix/chat/settings", "broadcaster_id=1337&moderator_id=1337",
            "slow_mode=true;slow_mode_wait_time=5" },
        { "twitch.slowMode", "enabled=false", "PATCH", "/helix/chat/settings", "broadcaster_id=1337&moderator_id=1337", "slow_mode=false;!slow_mode_wait_time" },
        { "twitch.subscriberMode", "enabled=false", "PATCH", "/helix/chat/settings", "broadcaster_id=1337&moderator_id=1337", "subscriber_mode=false" },
        { "twitch.uniqueChat", "enabled=true", "PATCH", "/helix/chat/settings", "broadcaster_id=1337&moderator_id=1337", "unique_chat_mode=true" },
        { "twitch.setShieldMode", "enabled=true", "PUT", "/helix/moderation/shield_mode", "broadcaster_id=1337&moderator_id=1337", "is_active=true" },
        { "twitch.getShieldMode", "", "GET", "/helix/moderation/shield_mode", "broadcaster_id=1337&moderator_id=1337", "" },
        { "twitch.addBlockedTerm", "term=badword", "POST", "/helix/moderation/blocked_terms", "broadcaster_id=1337&moderator_id=1337", "text=\"badword\"" },
        { "twitch.resolveAutomod", "messageId=held-1;decision=Deny", "POST", "/helix/moderation/automod/message", "",
            "user_id=\"1337\";msg_id=\"held-1\";action=\"DENY\"" },
        { "twitch.createPoll", "title=Best?;choices=A\nB\nC;duration=120;pointsPerVote=10", "POST", "/helix/polls", "",
            "broadcaster_id=\"1337\";title=\"Best?\";duration=120;choices[2].title=\"C\";channel_points_voting_enabled=true;channel_points_per_vote=10" },
        { "twitch.endPoll", "mode=Archive", "PATCH", "/helix/polls", "", "id=\"p1\";status=\"ARCHIVED\"" },
        { "twitch.endPoll", "", "PATCH", "/helix/polls", "", "id=\"p1\";status=\"TERMINATED\"" },
        { "twitch.getPoll", "", "GET", "/helix/polls", "broadcaster_id=1337&first=1", "" },
        { "twitch.createPrediction", "title=Win?;outcomes=Yes\nNo;window=60", "POST", "/helix/predictions", "",
            "title=\"Win?\";prediction_window=60;outcomes[1].title=\"No\"" },
        { "twitch.lockPrediction", "", "PATCH", "/helix/predictions", "", "id=\"pr1\";status=\"LOCKED\"" },
        { "twitch.cancelPrediction", "", "PATCH", "/helix/predictions", "", "id=\"pr1\";status=\"CANCELED\"" },
        { "twitch.resolvePrediction", "winner=no", "PATCH", "/helix/predictions", "", "status=\"RESOLVED\";winning_outcome_id=\"o2\"" },
        { "twitch.resolvePrediction", "winner=1", "PATCH", "/helix/predictions", "", "winning_outcome_id=\"o1\"" },
        { "twitch.getPrediction", "", "GET", "/helix/predictions", "broadcaster_id=1337&first=1", "" },
        { "twitch.createReward", "title=Stretch;cost=250;prompt=Do it", "POST", "/helix/channel_points/custom_rewards", "broadcaster_id=1337",
            "title=\"Stretch\";cost=250;prompt=\"Do it\";is_enabled=true;is_user_input_required=false" },
        { "twitch.setRewardEnabled", "reward=hydrate;enabled=false", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1", "is_enabled=false" },
        { "twitch.setRewardPaused", "reward=r1;paused=true", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1", "is_paused=true" },
        { "twitch.setRewardCost", "reward=Hydrate;cost=750", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1", "cost=750" },
        { "twitch.setRewardTitle", "reward=Hydrate;title=Water", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1", "title=\"Water\"" },
        { "twitch.setRewardPrompt", "reward=Hydrate;prompt=Sip", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1", "prompt=\"Sip\"" },
        { "twitch.setRewardColor", "reward=Hydrate;color=FF0000", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1",
            "background_color=\"#FF0000\"" },
        { "twitch.setRewardCooldown", "reward=Hydrate;seconds=90", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1",
            "is_global_cooldown_enabled=true;global_cooldown_seconds=90" },
        { "twitch.setRewardMaxPerStream", "reward=Hydrate;max=0", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1",
            "is_max_per_stream_enabled=false;!max_per_stream" },
        { "twitch.setRewardMaxPerUser", "reward=Hydrate;max=3", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1",
            "is_max_per_user_per_stream_enabled=true;max_per_user_per_stream=3" },
        { "twitch.setRewardMaxPerUser", "reward=Hydrate;max=1;additive=true", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1",
            "is_max_per_user_per_stream_enabled=true;max_per_user_per_stream=3" },
        { "twitch.setRewardMaxPerStream", "reward=Hydrate;max=4;additive=true", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1",
            "is_max_per_stream_enabled=true;max_per_stream=4" },
        { "twitch.setRewardMaxPerUser", "reward=Hydrate;max=-5;additive=true", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1",
            "is_max_per_user_per_stream_enabled=false" },
        { "twitch.deleteReward", "reward=Hydrate", "DELETE", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1", "" },
        { "twitch.getRewardInfo", "reward=Hydrate", "GET", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&only_manageable_rewards=true", "" },
        { "twitch.updateRedemption", "rewardId=r1;redemptionId=red-1;status=Cancel", "PATCH", "/helix/channel_points/custom_rewards/redemptions",
            "broadcaster_id=1337&reward_id=r1&id=red-1", "status=\"CANCELED\"" },
        { "twitch.updateRedemption", "rewardId=r1;redemptionId=red-1", "PATCH", "/helix/channel_points/custom_rewards/redemptions",
            "broadcaster_id=1337&reward_id=r1&id=red-1", "status=\"FULFILLED\"" },
        { "twitch.getUserInfo", "user=target", "GET", "/helix/channels", "broadcaster_id=4242", "" },
        { "twitch.getFollowAge", "user=target", "GET", "/helix/channels/followers", "broadcaster_id=1337&user_id=4242", "" },
        { "twitch.getSubStatus", "", "GET", "/helix/subscriptions", "broadcaster_id=1337&user_id=4242", "" },
        { "twitch.getFollowerCount", "", "GET", "/helix/channels/followers", "broadcaster_id=1337&first=1", "" },
        { "twitch.getSubscriberCount", "", "GET", "/helix/subscriptions", "broadcaster_id=1337&first=1", "" },
        { "twitch.getTeamInfo", "user=target", "GET", "/helix/teams/channel", "broadcaster_id=4242", "" },
        { "twitch.getCharityCampaign", "", "GET", "/helix/charity/campaigns", "broadcaster_id=1337", "" },
        { "twitch.getBroadcasterInfo", "", "GET", "/helix/users", "id=1337", "" },
        { "twitch.getRandomUsers", "count=2", "GET", "/helix/chat/chatters", "broadcaster_id=1337&moderator_id=1337&first=1000", "" },
        { "twitch.getPresentUser", "index=0", "GET", "/helix/chat/chatters", "broadcaster_id=1337&moderator_id=1337&first=1000", "" },

        // Pinned messages
        { "twitch.pinMessage", "duration=60", "PUT", "/helix/chat/pins", "broadcaster_id=1337&moderator_id=1337&message_id=msg-9&duration_seconds=60", "" },
        { "twitch.pinMessage", "messageId=m2;duration=5000", "PUT", "/helix/chat/pins",
            "broadcaster_id=1337&moderator_id=1337&message_id=m2&duration_seconds=1800", "" },
        { "twitch.unpinMessage", "", "DELETE", "/helix/chat/pins", "broadcaster_id=1337&moderator_id=1337&message_id=pin-1", "" },
        { "twitch.updatePinnedDuration", "messageId=pin-2;duration=120", "PATCH", "/helix/chat/pins",
            "broadcaster_id=1337&moderator_id=1337&message_id=pin-2&duration_seconds=120", "" },
        { "twitch.updatePinnedDuration", "duration=0", "PATCH", "/helix/chat/pins", "broadcaster_id=1337&moderator_id=1337&message_id=pin-1", "" },
        { "twitch.getPinnedMessage", "", "GET", "/helix/chat/pins", "broadcaster_id=1337&moderator_id=1337", "" },

        // Reward update, counters and groups ("Hydrate" is in the group "Drinks")
        { "twitch.updateReward", "reward=Hydrate;title=Water;cost=2;operator=Multiply", "PATCH", "/helix/channel_points/custom_rewards",
            "broadcaster_id=1337&id=r1", "title=\"Water\";cost=1000;!prompt" },
        { "twitch.updateReward", "reward=Hydrate;prompt=Sip", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1",
            "prompt=\"Sip\";!cost;!title" },
        { "twitch.getRewardCounter", "reward=Hydrate", "GET", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&only_manageable_rewards=true", "" },
        { "twitch.resetRewardCounter", "reward=Hydrate", "GET", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&only_manageable_rewards=true", "" },
        { "twitch.resetRewardUserCounters", "reward=r1", "GET", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&only_manageable_rewards=true", "" },
        { "twitch.setRewardGroupEnabled", "group=Drinks;state=Disabled", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1",
            "is_enabled=false;!is_paused" },
        { "twitch.setRewardGroupPaused", "group=drinks;state=Toggle", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1",
            "is_paused=true;!is_enabled" },
        { "twitch.configureRewards", "disable=Drinks;pause=Hydrate", "PATCH", "/helix/channel_points/custom_rewards", "broadcaster_id=1337&id=r1",
            "is_enabled=false;is_paused=true" },

        // Guest Star
        { "twitch.getGuestStarSettings", "", "GET", "/helix/guest_star/channel_settings", "broadcaster_id=1337&moderator_id=1337", "" },
        { "twitch.updateGuestStarSettings", "slotCount=4;layout=TILED_LAYOUT;moderatorSendLive=On", "PATCH", "/helix/guest_star/channel_settings",
            "broadcaster_id=1337", "slot_count=4;group_layout=\"TILED\";is_moderator_send_live_enabled=true;!is_browser_source_audio_enabled;!regenerate_browser_sources" },
        { "twitch.getGuestStarSession", "", "GET", "/helix/guest_star/session", "broadcaster_id=1337&moderator_id=1337", "" },
        { "twitch.createGuestStarSession", "", "POST", "/helix/guest_star/session", "broadcaster_id=1337", "" },
        { "twitch.endGuestStarSession", "", "DELETE", "/helix/guest_star/session", "broadcaster_id=1337&session_id=s1", "" },
        { "twitch.getGuestStarInvites", "", "GET", "/helix/guest_star/invites", "broadcaster_id=1337&moderator_id=1337&session_id=s1", "" },
        { "twitch.sendGuestStarInvite", "user=target", "POST", "/helix/guest_star/invites",
            "broadcaster_id=1337&moderator_id=1337&session_id=s1&guest_id=4242", "" },
        { "twitch.deleteGuestStarInvite", "user=id:55;sessionId=s9", "DELETE", "/helix/guest_star/invites",
            "broadcaster_id=1337&moderator_id=1337&session_id=s9&guest_id=55", "" },
        { "twitch.assignGuestStarSlot", "user=id:55;slot=2", "POST", "/helix/guest_star/slot",
            "broadcaster_id=1337&moderator_id=1337&session_id=s1&guest_id=55&slot_id=2", "" },
        { "twitch.updateGuestStarSlot", "slot=1;toSlot=3", "PATCH", "/helix/guest_star/slot",
            "broadcaster_id=1337&moderator_id=1337&session_id=s1&source_slot_id=1&destination_slot_id=3", "" },
        { "twitch.deleteGuestStarSlot", "user=id:55;slot=2;reinvite=true", "DELETE", "/helix/guest_star/slot",
            "broadcaster_id=1337&moderator_id=1337&session_id=s1&guest_id=55&slot_id=2&should_reinvite_guest=true", "" },
        { "twitch.updateGuestStarSlotSettings", "slot=2;audio=Off", "PATCH", "/helix/guest_star/slot_settings",
            "broadcaster_id=1337&moderator_id=1337&session_id=s1&slot_id=2&is_audio_enabled=false", "" },

        // Added from the 2026 Twitch API reference
        { "twitch.createClipFromVod", "videoId=v1;endOffset=120;title=Nice;duration=20", "POST", "/helix/videos/clips",
            "editor_id=1337&broadcaster_id=1337&vod_id=v1&vod_offset=120&title=Nice&duration=20.0", "" },
        { "twitch.getVideos", "", "GET", "/helix/videos", "user_id=1337&type=archive&sort=time&first=1", "" },
        { "twitch.searchChannels", "query=cozy", "GET", "/helix/search/channels", "query=cozy&live_only=false&first=5", "" },
        { "twitch.getStreamMarkers", "", "GET", "/helix/streams/markers", "user_id=1337&first=20", "" },
        { "twitch.getHypeTrain", "", "GET", "/helix/hypetrain/status", "broadcaster_id=1337", "" },
        { "twitch.getCreatorGoals", "", "GET", "/helix/goals", "broadcaster_id=1337", "" },
        { "twitch.getBitsLeaderboard", "count=3;period=week", "GET", "/helix/bits/leaderboard", "count=3&period=week", "" },
        { "twitch.getCustomPowerUps", "", "GET", "/helix/bits/custom_power_ups", "broadcaster_id=1337", "" },
        { "twitch.getCharityDonations", "", "GET", "/helix/charity/donations", "broadcaster_id=1337&first=20", "" },
        { "twitch.getUnbanRequests", "", "GET", "/helix/moderation/unban_requests", "broadcaster_id=1337&moderator_id=1337&status=pending&first=100", "" },
        { "twitch.resolveUnbanRequest", "requestId=u1;decision=approve;message=ok", "PATCH", "/helix/moderation/unban_requests",
            "broadcaster_id=1337&moderator_id=1337&unban_request_id=u1&status=approved&resolution_text=ok", "" },
        { "twitch.getBanStatus", "user=target", "GET", "/helix/moderation/banned", "broadcaster_id=1337&first=100&user_id=4242", "" },
        { "twitch.getAutomodSettings", "", "GET", "/helix/moderation/automod/settings", "broadcaster_id=1337&moderator_id=1337", "" },
        { "twitch.setAutomodLevel", "level=2", "PUT", "/helix/moderation/automod/settings", "broadcaster_id=1337&moderator_id=1337", "overall_level=2" },
        { "twitch.blockUser", "user=target", "PUT", "/helix/users/blocks", "target_user_id=4242&source_context=chat", "" },
        { "twitch.unblockUser", "user=target", "DELETE", "/helix/users/blocks", "target_user_id=4242", "" },
        { "twitch.getSchedule", "", "GET", "/helix/schedule", "broadcaster_id=1337&first=5", "" },
        { "twitch.addScheduleSegment", "start=2026-12-01T19:00:00Z;duration=120;title=Games;recurring=true", "POST", "/helix/schedule/segment",
            "broadcaster_id=1337", "start_time=\"2026-12-01T19:00:00Z\";duration=120;is_recurring=true;title=\"Games\";!category_id" },
        { "twitch.cancelScheduleSegment", "segmentId=s1;canceled=true", "PATCH", "/helix/schedule/segment", "broadcaster_id=1337&id=s1", "is_canceled=true" },
        { "twitch.deleteScheduleSegment", "segmentId=s1", "DELETE", "/helix/schedule/segment", "broadcaster_id=1337&id=s1", "" },
        { "twitch.setVacation", "enabled=false", "PATCH", "/helix/schedule/settings", "broadcaster_id=1337&is_vacation_enabled=false", "" },
        { "twitch.getSharedChatSession", "", "GET", "/helix/shared_chat/session", "broadcaster_id=1337", "" },
    };

    [Theory]
    [InlineData(true, 500, true)]
    [InlineData(false, 500, false)]
    [InlineData(true, 501, false)]
    public async Task A_twenty_minute_pin_sends_one_message_or_nothing(bool canPin, int length, bool sent)
    {
        _h.SignInBot();
        _h.Settings.Value.SendChatAsBot = true;
        if (!canPin) _h.Settings.Value.Scopes = [TwitchScopes.WriteChat];
        var (ok, _, _) = await RunAsync("twitch.sendPinnedMessage", new() { ["message"] = new string('a', length) });
        Assert.Equal(sent, ok);
        if (!sent)
        {
            Assert.Empty(_h.Http.Requests);
            return;
        }
        Assert.Equal("/helix/chat/messages", Assert.Single(_h.Http.Requests).Path);
        Assert.True(_h.LastBody.GetProperty("pin").GetBoolean());
        Assert.Equal("1337", _h.LastBody.GetProperty("sender_id").GetString());
        Assert.False(_h.LastBody.TryGetProperty("for_source_only", out _));
    }

    [Fact]
    public async Task A_sent_message_id_is_saved_when_asked_and_can_be_pinned()
    {
        _h.On("POST /helix/chat/messages", """{"data":[{"message_id":"new-1","is_sent":true}]}""");

        var (ok, args, log) = await RunAsync("twitch.sendMessage", Parse("message=rules;messageIdVariable=sent"));

        Assert.True(ok, string.Join(" | ", log.Recent().Select(e => e.Message)));
        Assert.Equal("new-1", args["sent"]);
    }

    [Theory]
    [InlineData("message= ;messageIdVariable=sent")]
    [InlineData("message=rules")]
    public async Task No_message_id_is_kept_without_a_message_or_without_a_variable(string parameters)
    {
        var (ok, args, log) = await RunAsync("twitch.sendMessage", Parse(parameters),
            new Dictionary<string, object?> { ["sent"] = "old-7" });

        Assert.True(ok, string.Join(" | ", log.Recent().Select(e => e.Message)));
        Assert.Equal(parameters.Contains("Variable", StringComparison.Ordinal) ? "" : "old-7", args["sent"]);
    }

    [Theory]
    [InlineData("""{"data":[{"message_id":"new-1","is_sent":true}]}""", 1)]
    [InlineData("""{"data":[{"message_id":"","is_sent":false,"drop_reason":{"message":"held"}}]}""", 0)]
    [InlineData("""{"data":[{"message_id":"held-1","is_sent":false}]}""", 0)]
    [InlineData("""{"data":[]}""", 0)]
    [InlineData("""{"data":[{"message_id":"new-1","is_sent":true}]}""", 0, false)]
    public async Task Only_a_message_that_was_sent_gets_pinned(string reply, int pins, bool canPin = true)
    {
        _h.SignInBot();
        _h.Settings.Value.SendChatAsBot = true;
        if (!canPin) _h.Settings.Value.Scopes = [TwitchScopes.WriteChat];
        _h.On("POST /helix/chat/messages", reply);
        var services = new ServiceCollection().AddCuebotCore(new AppPaths(_root));
        foreach (var spec in TwitchSubActions.All) services.AddSingleton<ISubActionHandler>(new TwitchSubAction(spec, () => _h.Api));
        await using var provider = services.BuildServiceProvider();
        var action = new ActionDefinition
        {
            Name = "send and pin", ContinueAfterFailure = true,
            SubActions =
            [
                new() { Type = "twitch.sendMessage", Parameters = Parse("message=rules;sendAs=Broadcaster;messageIdVariable=sent") },
                new() { Type = "twitch.pinMessage", Parameters = Parse("messageId=%sent%;duration=1200") },
            ],
        };

        await provider.GetRequiredService<ActionEngine>().RunAsync(action, new Dictionary<string, object?> { ["sent"] = "old-7", ["messageId"] = "msg-9" });

        var post = Assert.Single(_h.Http.Requests, r => r.Path == "/helix/chat/messages");
        var body = JsonSerializer.Deserialize<JsonElement>(post.Body);
        Assert.Equal("1337", body.GetProperty("sender_id").GetString());
        Assert.False(body.TryGetProperty("for_source_only", out _));
        var pinned = _h.Http.Requests.Where(r => r.Path == "/helix/chat/pins").ToList();
        Assert.Equal(pins, pinned.Count);
        if (pins > 0) Assert.Contains("message_id=new-1&duration_seconds=1200", pinned[0].Query);
    }

    [Fact]
    public async Task Set_reward_colour_can_pick_a_random_colour()
    {
        var (ok, _, log) = await RunAsync("twitch.setRewardColor", Parse("reward=Hydrate;color=#000000;random=true"));

        Assert.True(ok, string.Join(" | ", log.Recent().Select(e => e.Message)));
        var colour = JsonSerializer.Deserialize<JsonElement>(_h.Last.Body).GetProperty("background_color").GetString()!;
        Assert.Matches("^#[0-9A-F]{6}$", colour);
    }

    [Theory]
    [MemberData(nameof(HelixCases))]
    public async Task Sub_action_sends_the_documented_Helix_request(string type, string parameters, string method, string path, string query, string body)
    {
        var (ok, _, log) = await RunAsync(type, Parse(parameters));

        Assert.True(ok, string.Join(" | ", log.Recent().Select(e => e.Message)));
        // The names of Guest Star guests are looked up after the session.
        var request = path == "/helix/guest_star/session" ? _h.Http.Requests.Last(r => r.Path == path) : _h.Last;
        Assert.Equal(method, request.Method.Method);
        Assert.Equal(path, request.Path);
        Assert.Equal(query, request.Query);
        Assert.Equal("client", request.ClientId);
        Assert.Equal("Bearer broadcaster-token", request.Authorization);
        if (body.Length == 0) return;
        var json = JsonSerializer.Deserialize<JsonElement>(request.Body);
        foreach (var check in body.Split(';'))
        {
            if (check.StartsWith('!'))
            {
                Assert.Null(Find(json, check[1..]));
                continue;
            }
            var (key, expected) = (check[..check.IndexOf('=')], check[(check.IndexOf('=') + 1)..]);
            var actual = Find(json, key) ?? throw new Xunit.Sdk.XunitException($"'{key}' missing in {request.Body}");
            Assert.Equal(expected, actual.GetRawText());
        }
    }

    /// <summary>Sub-actions on Cuebot's own state (no Helix call); covered by <see cref="Local_state_sub_actions"/>.</summary>
    private static readonly string[] LocalSubActions = ["twitch.getLatestSubscriber", "twitch.getSubCounter", "twitch.setSubCounter"];

    [Fact]
    public void Every_sub_action_is_covered_by_a_request_format_case()
    {
        var covered = HelixCases.Select(row => (string)row[0]).Concat(LocalSubActions).ToHashSet();
        Assert.All(TwitchSubActions.All, s => Assert.Contains(s.TypeId, covered));
        Assert.Equal(TwitchSubActions.All.Count, TwitchSubActions.All.Select(s => s.TypeId).Distinct().Count());
    }

    [Fact]
    public async Task Get_actions_write_results_into_arguments()
    {
        _h.On("GET /helix/channels/followers", """{"total":1,"data":[{"user_id":"4242","user_name":"Target","user_login":"target","followed_at":"2020-01-01T00:00:00Z"}]}""")
          .On("GET /helix/streams", """{"data":[]}""")
          .On("POST /helix/clips", """{"data":[{"id":"FunnyClip","edit_url":"https://clips.twitch.tv/FunnyClip/edit"}]}""");

        var follow = (await RunAsync("twitch.getFollowAge")).Args;
        Assert.Equal(true, follow["isFollowing"]);
        Assert.StartsWith("2020-01-01", (string)follow["followedAt"]!);
        Assert.Contains("year", (string)follow["followAge"]!);

        var user = (await RunAsync("twitch.getUserInfo", new() { ["user"] = "target" })).Args;
        Assert.Equal("Target", user["targetUser"]);
        Assert.Equal("4242", user["targetUserId"]);
        Assert.Equal("affiliate", user["targetBroadcasterType"]);
        Assert.Equal("Art", user["targetGame"]);

        Assert.Equal(false, (await RunAsync("twitch.getStreamInfo")).Args["isLive"]);
        Assert.Equal("https://clips.twitch.tv/FunnyClip", (await RunAsync("twitch.createClip")).Args["clipUrl"]);

        // Helix "Get Clips Download" example response: a null URL stays empty.
        _h.On("GET /helix/clips/downloads",
            """{"data":[{"clip_id":"FunnyClip","landscape_download_url":"https://production.assets.clips.twitchcdn.net/a","portrait_download_url":null},{"clip_id":"Other","landscape_download_url":null,"portrait_download_url":"https://production.assets.clips.twitchcdn.net/b"}]}""");
        var downloads = (await RunAsync("twitch.getClipDownloadUrls", new() { ["clipId"] = "FunnyClip,Other" })).Args;
        Assert.Equal(2, downloads["clipDownloadCount"]);
        Assert.Equal("https://production.assets.clips.twitchcdn.net/a", downloads["clipDownloadUrl"]);
        Assert.Equal("", downloads["clipPortraitDownloadUrl"]);
        Assert.Equal("Other", downloads["clipDownload1.clipId"]);
        Assert.Equal("https://production.assets.clips.twitchcdn.net/b", downloads["clipDownload1.portraitUrl"]);

        // Helix "Add Suspicious Status To Chat User" example response.
        _h.On("POST /helix/moderation/suspicious_users",
            """{"data":[{"user_id":"4242","broadcaster_id":"1337","moderator_id":"1337","updated_at":"2025-12-01T23:08:18+00:00","status":"RESTRICTED","types":["MANUALLY_ADDED"]}]}""");
        var suspicious = (await RunAsync("twitch.addSuspiciousStatus", new() { ["status"] = "Restricted" })).Args;
        Assert.Equal("Viewer", suspicious["suspiciousUser"]);
        Assert.Equal("4242", suspicious["suspiciousUserId"]);
        Assert.Equal("RESTRICTED", suspicious["suspiciousStatus"]);
        Assert.Equal("MANUALLY_ADDED", suspicious["suspiciousTypes"]);
        Assert.Equal(true, suspicious["suspiciousStatusResult"]);

        var reward = (await RunAsync("twitch.getRewardInfo", new() { ["reward"] = "Hydrate" })).Args;
        Assert.Equal(500, reward["rewardCost"]);
        Assert.Equal(60, reward["rewardCooldown"]);
        Assert.Equal(2, reward["rewardMaxPerUser"]);
        Assert.Equal(true, reward["rewardIsManageable"]);

        _h.On("GET /helix/chat/chatters",
            """{"data":[{"user_id":"1337","user_login":"streamer","user_name":"Streamer"},{"user_id":"5","user_login":"a","user_name":"A"},{"user_id":"6","user_login":"b","user_name":"B"}],"pagination":{},"total":3}""");
        var random = (await RunAsync("twitch.getRandomUsers", new() { ["count"] = "5" })).Args;
        Assert.Equal(2, random["randomUserCount"]);
        Assert.DoesNotContain("Streamer", new[] { random["randomUser0"], random["randomUser1"] });

        var broadcaster = (await RunAsync("twitch.getBroadcasterInfo")).Args;
        Assert.Equal("1337", broadcaster["broadcasterUserId"]);
        Assert.Equal(true, broadcaster["broadcasterIsAffiliate"]);

        var prediction = (await RunAsync("twitch.getPrediction")).Args;
        Assert.Equal("Win?", prediction["predictionTitle"]);
        Assert.Equal("No", prediction["predictionOutcome1"]);
    }

    /// <summary>Streamer.bot's documented output names (docs: 3.api/1.sub-actions/twitch/**), per sub-action.</summary>
    public static TheoryData<string, string, string> StreamerBotOutputs => new()
    {
        { "twitch.createClip", "", "createClipSuccess,createClipId,createClipCreatedAt,createClipUrl" },
        { "twitch.createMarker", "description=hi", "streamMarkerSuccess,streamMarkerId,streamMarkerCreatedAt,streamMarkerDescription,streamMarkerPosition" },
        { "twitch.setBrandedContent", "enabled=true", "success" },
        { "twitch.setGame", "game=just chatting", "gameSuccess,gameName,gameId,gameBoxArt" },
        { "twitch.setTitle", "title=T", "titleSuccess" },
        { "twitch.clearChat", "", "clearSuccess" },
        { "twitch.getFollowAge", "", "isFollowing,followDate,followAgeLong,followAgeShort,followAgeDays,followAgeMinutes,followAgeSeconds,followUser,followUserName,followUserId,followAge.years,followAge.months,followAge.days,followAge.hours,followAge.minutes,followAge.seconds" },
        { "twitch.ban", "user=target", "bannedUser,bannedUserName,bannedUserId,bannedUserType,banResult" },
        { "twitch.timeout", "user=target;duration=60", "timedOutUser,timedOutUserName,timedOutUserId,timedOutUserType,timeoutResult" },
        { "twitch.unban", "user=target", "unbannedUser,unbannedUserName,unbannedUserId,unbannedUserType,unbanResult" },
        { "twitch.untimeout", "user=target", "unTimedOutUser,unTimedOutUserName,unTimedOutUserId,unTimedOutUserType,unTimedOutResult" },
        { "twitch.warn", "user=target;reason=r", "warnedUser,warnedUserName,warnedUserId,warnedUserType,warnedResult" },
        { "twitch.sendShoutout", "user=target", "shoutoutSuccess" },
        { "twitch.startRaid", "user=target", "startRaidSuccess" },
        { "twitch.getAdSchedule", "", "prerollFree,prerollFreeSeconds,snoozeCount" },
        { "twitch.snoozeAd", "", "snooze.success,snoozeCount" },
        { "twitch.getStreamInfo", "", "viewerCount" },
        { "twitch.createPoll", "title=Q;choices=A|B", "pollId,success" },
        { "twitch.getPoll", "", "active,poll.Title,poll.Id,poll.Duration,poll.choices.count,poll.choice0.title,poll.choice0.id,poll.choice0.votes,poll.choice0.rewardVotes,poll.choice0.totalVotes,poll.votes,poll.rewardVotes,poll.totalVotes" },
        { "twitch.createPrediction", "title=Q;outcomes=A|B", "success,prediction.Id" },
        { "twitch.getPrediction", "", "active,prediction.Id,prediction.Title,prediction.PredictionWindow,prediction.outcome0.id,prediction.outcome0.title,prediction.outcome0.users,prediction.outcome0.points,prediction.outcome0.color" },
        { "twitch.lockPrediction", "", "active,locked,prediction.Id,prediction.outcome1.title" },
        { "twitch.cancelPrediction", "", "active,cancelled,prediction.Id" },
        { "twitch.resolvePrediction", "winner=No", "success,prediction.winningIndex,prediction.winningOutcome.id,prediction.winningCutcome.title,prediction.winningOutcome.title,prediction.winningOutcome.users,prediction.winningOutcome.points,prediction.winningOutcome.color" },
        { "twitch.getRewardInfo", "reward=Hydrate", "rewardId,rewardCost,rewardTitle,rewardBackgroundColor,rewardEnabled,rewardPaused,rewardPrompt,rewardSkipRequestQueue,rewardMaxPerStream,rewardMaxPerUserPerStream,rewardGlobalCooldown,rewardIsOurs" },
        { "twitch.getSubCounter", "", "subCounter.count,subCounter.rollover,subCounter.rolloverCount" },
        { "twitch.setSubCounter", "count=3", "setResult" },
        { "twitch.getBroadcasterInfo", "", "broadcastUser,broadcastUserName,broadcastUserId,broadcastUserType,broadcastIsAffiliate,broadcastIsPartner,broadcasterProfileUrl,broadcasterOfflineUrl,broadcasterCreatedAt,broadcasterDescription" },
        { "twitch.getPresentUser", "index=0", "presentUsersCount,presentUser,presentUserName,presentUserId,presentUserType" },
        { "twitch.getRandomUsers", "count=1", "randomUser0,randomUserName0,randomUserId0,randomUserType0" },
        { "twitch.getUserInfo", "user=target", "addTargetResult,targetUser,targetUserName,targetUserId,targetDescription,targetDescriptionEscaped,targetUserProfileImageUrl,targetUserProfileImageUrlEscaped,targetUserType,targetIsAffiliate,targetIsPartner,targetIsSubscribed,targetSubscriptionTier,targetIsModerator,targetIsVip,targetChannelTitle,game,gameId,createdAt,accountAge,tagCount,tag0,tags,tagsDelimited" },
    };

    [Theory]
    [MemberData(nameof(StreamerBotOutputs))]
    public async Task Sub_actions_write_Streamer_bot_output_names(string type, string parameters, string expected)
    {
        const string prediction =
            """{"data":[{"id":"pr1","title":"Win?","status":"STATUS","winning_outcome_id":"WIN","prediction_window":60,"outcomes":[{"id":"o1","title":"Yes","users":2,"channel_points":200,"color":"BLUE"},{"id":"o2","title":"No","users":1,"channel_points":50,"color":"PINK"}]}]}""";
        _h.On("GET /helix/channels/followers", """{"total":1,"data":[{"user_id":"4242","user_name":"Target","user_login":"target","followed_at":"2020-01-01T00:00:00Z"}]}""")
          .On("GET /helix/streams", """{"data":[]}""")
          .On("POST /helix/clips", """{"data":[{"id":"FunnyClip","edit_url":"https://clips.twitch.tv/FunnyClip/edit"}]}""")
          .On("POST /helix/streams/markers", """{"data":[{"id":"mk1","position_seconds":125,"description":"hi"}]}""")
          .On("GET /helix/channels/ads", """{"data":[{"next_ad_at":0,"last_ad_at":0,"duration":60,"preroll_free_time":90,"snooze_count":2,"snooze_refresh_at":0}]}""")
          .On("POST /helix/channels/ads/schedule/snooze", """{"data":[{"snooze_count":1,"snooze_refresh_at":0,"next_ad_at":0}]}""")
          .On("POST /helix/polls", ActivePoll)
          .On("POST /helix/predictions", ActivePrediction)
          .On("GET /helix/subscriptions", """{"data":[{"user_id":"4242","user_login":"target","user_name":"Target","tier":"2000","is_gift":false}]}""")
          .On("GET /helix/chat/chatters", """{"data":[{"user_id":"5","user_login":"a","user_name":"A"}],"pagination":{},"total":1}""")
          .On("POST /helix/raids", """{"data":[{"created_at":"2026-01-01T12:00:00Z","is_mature":false}]}""");
        var status = type switch { "twitch.lockPrediction" => "LOCKED", "twitch.cancelPrediction" => "CANCELED", _ => "RESOLVED" };
        _h.On("PATCH /helix/predictions", prediction.Replace("STATUS", status).Replace("WIN", status == "RESOLVED" ? "o2" : ""));

        var values = parameters.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => p[1]);
        var (ok, args, log) = await RunAsync(type, values,
            new Dictionary<string, object?> { ["user"] = "Viewer", ["userName"] = "viewer", ["userId"] = "4242" });

        Assert.True(ok, string.Join(" | ", log.Recent().Select(e => e.Message)));
        foreach (var name in expected.Split(','))
            Assert.True(args.ContainsKey(name), $"{type} did not set Streamer.bot's '{name}'");
    }

    [Fact]
    public async Task Streamer_bot_output_values()
    {
        _h.On("GET /helix/channels/followers", """{"total":1,"data":[{"user_id":"4242","user_name":"Target","user_login":"target","followed_at":"2020-01-01T00:00:00Z"}]}""");

        var ban = (await RunAsync("twitch.ban", new() { ["user"] = "target" })).Args;
        Assert.Equal("Target", ban["bannedUser"]);
        Assert.Equal("target", ban["bannedUserName"]);
        Assert.Equal("4242", ban["bannedUserId"]);
        Assert.Equal("twitch", ban["bannedUserType"]);
        Assert.Equal(true, ban["banResult"]);

        var poll = (await RunAsync("twitch.getPoll")).Args;
        Assert.Equal(true, poll["active"]);
        Assert.Equal("Best?", poll["poll.Title"]);
        Assert.Equal("A", poll["poll.choice0.title"]);
        Assert.Equal(3, poll["poll.choice0.totalVotes"]);

        var follow = (await RunAsync("twitch.getFollowAge")).Args;
        Assert.Equal("target", follow["followUserName"]);
        Assert.Matches(@"^\d+ years?", (string)follow["followAgeLong"]!);
        Assert.Matches(@"^\d+y", (string)follow["followAgeShort"]!);
        Assert.IsType<int>(follow["followAge.years"]);

        var user = (await RunAsync("twitch.getUserInfo", new() { ["user"] = "target" })).Args;
        Assert.Equal("affiliate", user["targetUserType"]);
        Assert.Equal(true, user["targetIsAffiliate"]);
        Assert.Equal("p.png", user["targetUserProfileImageUrl"]);
        Assert.Equal(2, user["tagCount"]);
        Assert.Equal("Cozy", user["tag0"]);
        Assert.Equal("Cozy,English", user["tagsDelimited"]);
    }

    /// <summary>Twitch's documented names; the old ones of saved steps and imports keep working where Twitch still has the layout.</summary>
    [Theory]
    [InlineData("SCREENSHARE_LAYOUT", "SCREENSHARE")]
    [InlineData("tiled", "TILED")]
    [InlineData("HORIZONTAL_LAYOUT", null)]
    [InlineData("VERTICAL_LAYOUT", null)]
    public async Task Guest_Star_layouts_use_Twitchs_names_and_a_removed_one_says_so(string saved, string? sent)
    {
        var (ok, _, log) = await RunAsync("twitch.updateGuestStarSettings", new() { ["layout"] = saved });

        Assert.Equal(sent is not null, ok);
        if (sent is not null) Assert.Equal(sent, _h.LastBody.GetProperty("group_layout").GetString());
        else
        {
            Assert.Empty(_h.Http.Requests);
            Assert.Contains(log.Recent(), e => e.Message.Contains("Choose Tiled or Screen share", StringComparison.Ordinal));
        }
    }

    /// <summary>What Twitch cannot do any more, or does without an error, is said instead of reported as done.</summary>
    [Fact]
    public async Task Steps_say_what_Twitch_silently_leaves_out()
    {
        var volume = await RunAsync("twitch.updateGuestStarSlotSettings", new() { ["slot"] = "2", ["audio"] = "On", ["volume"] = "50" });
        Assert.True(volume.Ok);
        Assert.DoesNotContain("volume", _h.Last.Query);
        Assert.Contains(volume.Log.Recent(), e => e.Message.Contains("volume did not change"));

        var onlyVolume = await RunAsync("twitch.updateGuestStarSlotSettings", new() { ["slot"] = "2", ["volume"] = "50" });
        Assert.False(onlyVolume.Ok);
        Assert.Contains(onlyVolume.Log.Recent(), e => e.Message.Contains("set Audio, Video or Live"));

        var prompt = await RunAsync("twitch.setRewardPrompt", new() { ["reward"] = "Hydrate", ["prompt"] = " " });
        Assert.Contains(prompt.Log.Recent(), e => e.Message.Contains("prompt did not change"));

        var whisper = await RunAsync("twitch.sendWhisper", new() { ["user"] = "target", ["message"] = new string('a', 501) });
        Assert.True(whisper.Ok);
        Assert.Contains(whisper.Log.Recent(), e => e.Message.Contains("longer than 500 characters"));
        var shorter = await RunAsync("twitch.sendWhisper", new() { ["user"] = "target", ["message"] = new string('a', 500) });
        Assert.DoesNotContain(shorter.Log.Recent(), e => e.Message.Contains("longer than 500 characters"));
    }

    [Fact]
    public async Task Snoozing_an_ad_keeps_what_Twitch_does_not_answer()
    {
        _h.On("POST /helix/channels/ads/schedule/snooze", """{"data":[{"snooze_count":1,"snooze_refresh_at":0,"next_ad_at":1767268800}]}""");

        var args = (await RunAsync("twitch.snoozeAd", args: new() { ["adDuration"] = 60, ["lastAdAt"] = "earlier", ["prerollFree"] = true })).Args;

        Assert.Equal((60, "earlier", true), (args["adDuration"], args["lastAdAt"], args["prerollFree"]));
        Assert.Equal(1, args["snoozeCount"]);
        Assert.StartsWith("2026-01-01", (string)args["nextAdAt"]!);
    }

    [Fact]
    public async Task Stream_markers_have_their_link()
    {
        // Helix "Get Stream Markers" example response: the field really is upper case.
        _h.On("GET /helix/streams/markers", """
            {"data":[{"user_id":"1337","user_name":"Streamer","user_login":"streamer","videos":[{"video_id":"456","markers":[
              {"id":"m1","created_at":"2026-01-01T12:00:00Z","description":"hello","position_seconds":244,"URL":"https://twitch.tv/streamer/manager/highlighter/456?t=0h4m06s"}]}]}],"pagination":{}}
            """);

        var marker = Assert.Single(await _h.Api.GetStreamMarkersAsync());

        Assert.Equal("https://twitch.tv/streamer/manager/highlighter/456?t=0h4m06s", marker.Url);
    }

    [Fact]
    public async Task New_get_actions_write_results_into_arguments()
    {
        var pinned = (await RunAsync("twitch.getPinnedMessage")).Args;
        Assert.Equal(true, pinned["isPinned"]);
        Assert.Equal("pin-1", pinned["pinnedMessageId"]);
        Assert.Equal("Read the rules", pinned["pinnedMessage"]);
        Assert.Equal("Target", pinned["pinnedUser"]);
        Assert.Equal("", pinned["pinnedUntil"]);

        _h.On("GET /helix/users", """{"data":[{"id":"55","login":"guest","display_name":"Guest"}]}""");
        var session = (await RunAsync("twitch.getGuestStarSession")).Args;
        Assert.Equal("id=1337&id=55", _h.Last.Query);
        Assert.Equal("s1", session["guestStarSessionId"]);
        Assert.Equal(2, session["guestStarGuestCount"]);
        Assert.Equal("Guest", session["guestStarGuest1"]);
        Assert.Equal("1", session["guestStarGuest1Slot"]);
        Assert.Equal("guest", session["guestStarGuest1UserName"]);
        Assert.Equal(70, session["guestStarGuest1Volume"]);
        Assert.Equal("1337", session["guestStarGuest0"]);   // Twitch did not give this name: the id is better than nothing
        var guests = (await _h.Api.GetGuestStarSessionAsync())!.Guests;
        Assert.Equal((false, true), (guests[1].AudioEnabled, guests[1].VideoEnabled));

        _h.On("GET /helix/guest_star/invites", """{"data":[{"user_id":"55","invited_at":"2026-01-01T12:00:00Z","status":"READY","is_video_enabled":true}]}""");
        var invites = (await RunAsync("twitch.getGuestStarInvites")).Args;
        Assert.Equal(1, invites["guestStarInviteCount"]);
        Assert.Equal("READY", invites["guestStarInvite0Status"]);

        _h.On("GET /helix/chat/chatters", """{"data":[{"user_id":"5","user_login":"a","user_name":"A"},{"user_id":"6","user_login":"b","user_name":"B"}],"pagination":{}}""");
        var present = (await RunAsync("twitch.getPresentUser", new() { ["index"] = "1" })).Args;
        Assert.Equal("B", present["presentUser"]);
        Assert.Equal("6", present["presentUserId"]);
        Assert.Equal(2, present["presentUsersCount"]);
        Assert.Equal(false, (await RunAsync("twitch.getPresentUser", new() { ["index"] = "7" })).Args["presentUser"]);

        _h.Api.Counters.CountRedemption("r1", "4242");
        _h.Api.Counters.CountRedemption("r1", "4242");
        _h.Api.Counters.CountRedemption("r1", "1");
        var counters = (await RunAsync("twitch.getRewardCounter", new() { ["reward"] = "Hydrate" })).Args;
        Assert.Equal(3, counters["counter"]);
        Assert.Equal(2, counters["userCounter"]);
        await RunAsync("twitch.resetRewardUserCounters", new() { ["reward"] = "Hydrate" });
        Assert.Equal((3, 0), _h.Api.Counters.GetRewardCounter("r1", "4242"));
        await RunAsync("twitch.resetRewardCounter", new() { ["reward"] = "Hydrate" });
        Assert.Equal((0, 0), _h.Api.Counters.GetRewardCounter("r1", "4242"));
    }

    [Fact]
    public async Task Local_state_sub_actions()
    {
        _h.Settings.Value.SubCounter.Rollover = 50;
        var set = (await RunAsync("twitch.setSubCounter", new() { ["count"] = "12", ["rolloverCount"] = "3" })).Args;
        Assert.Equal(true, set["setResult"]);
        var get = (await RunAsync("twitch.getSubCounter")).Args;
        Assert.Equal(12, get["subCounter.count"]);
        Assert.Equal(50, get["subCounter.rollover"]);
        Assert.Equal(3, get["subCounter.rolloverCount"]);
        Assert.Equal(false, (await RunAsync("twitch.setSubCounter", new() { ["count"] = "lots" })).Args["setResult"]);
        Assert.Equal(12, _h.Api.Counters.SubCounter.Count);

        _h.Api.Counters.SetLatestSubscriber("4242", "target", "Target", "2", true, DateTimeOffset.UnixEpoch);
        var latest = (await RunAsync("twitch.getLatestSubscriber")).Args;
        Assert.Equal("Target", latest["latestSubscriber.userName"]);
        Assert.Equal("target", latest["latestSubscriber.userLogin"]);
        Assert.Equal("Tier2", latest["latestSubscriber.tier"]);
        Assert.Equal(true, latest["latestSubscriber.isGift"]);
        Assert.Empty(_h.Http.Requests);
    }

    [Fact]
    public async Task Reward_groups_skip_rewards_already_in_the_state_and_report_unknown_names()
    {
        var (_, enabled, _) = await RunAsync("twitch.setRewardGroupEnabled", new() { ["group"] = "Drinks", ["state"] = "Enabled" });
        Assert.Equal(0, enabled["rewardsChanged"]);
        Assert.DoesNotContain(_h.Http.Requests, r => r.Method == HttpMethod.Patch);

        var (ok, _, log) = await RunAsync("twitch.configureRewards", new() { ["enable"] = "No such reward" });
        Assert.False(ok);
        Assert.Contains(log.Recent(), e => e.Message.Contains("No such reward"));

        var (_, none, _) = await RunAsync("twitch.configureRewards", new() { ["disableNotConfigured"] = "true" });
        Assert.Equal(0, none["rewardsChanged"]);
        _h.Api.Counters.SetGroup("r1", "");
        var (_, notConfigured, _) = await RunAsync("twitch.configureRewards", new() { ["disableNotConfigured"] = "true" });
        Assert.Equal(1, notConfigured["rewardsChanged"]);
    }

    [Theory]
    [InlineData(500, 100, "Set", 100)]
    [InlineData(500, 100, "Add", 600)]
    [InlineData(500, 600, "Subtract", 1)]
    [InlineData(500, 1.5, "Multiply", 750)]
    [InlineData(500, 4, "Divide", 125)]
    [InlineData(500, 0, "Divide", 500)]
    public void Reward_cost_operators(int current, double amount, string op, int expected) =>
        Assert.Equal(expected, TwitchSubActions.ApplyCost(current, amount, op));

    [Fact]
    public async Task Missing_scope_fails_the_action_with_a_clear_message_and_sends_nothing()
    {
        _h.Settings.Value.Scopes = [TwitchScopes.ReadChat, TwitchScopes.WriteChat];

        var (ok, _, log) = await RunAsync("twitch.ban", new() { ["user"] = "id:1" });

        Assert.False(ok);
        Assert.Contains(log.Recent(), e => e.Message.Contains("moderator:manage:banned_users"));
        Assert.Empty(_h.Http.Requests);
    }

    [Fact]
    public async Task Resolve_prediction_by_title_guards_against_the_wrong_prediction()
    {
        var error = await Assert.ThrowsAsync<TwitchApiException>(() => _h.Api.ResolvePredictionAsync("Yes", "Another question"));
        Assert.Contains("Win?", error.Message);
        Assert.DoesNotContain(_h.Http.Requests, r => r.Method == HttpMethod.Patch);
    }

    [Fact]
    public async Task Ending_a_poll_without_an_active_one_is_a_clear_error()
    {
        _h.On("GET /helix/polls", """{"data":[{"id":"p1","title":"Old","status":"COMPLETED","choices":[]}]}""");
        var error = await Assert.ThrowsAsync<TwitchApiException>(() => _h.Api.EndPollAsync());
        Assert.Contains("no active poll", error.Message);
    }

    [Fact]
    public async Task Script_functions_mirror_sub_actions_and_return_written_arguments()
    {
        _h.On("POST /helix/streams/markers", """{"data":[{"id":"mk1","position_seconds":125,"description":"hi"}]}""");
        var functions = TwitchSubActions.ScriptFunctions(() => _h.Api).ToDictionary(f => f.Name);
        Assert.Contains("twitch.sendMessage", functions.Keys);
        Assert.Equal(["message", "sendAs", "messageIdVariable"], functions["twitch.sendMessage"].ParameterNames);

        var services = new ServiceCollection().AddCuebotCore(new AppPaths(_root));
        var capture = new ScriptCapture(functions["twitch.createMarker"]);
        services.AddSingleton<ISubActionHandler>(capture);
        await using var provider = services.BuildServiceProvider();
        await provider.GetRequiredService<ActionEngine>().RunAsync(new ActionDefinition
        {
            Name = "script",
            SubActions = [new SubActionDefinition { Type = ScriptCapture.Id }],
        });

        var result = Assert.IsType<Dictionary<string, object?>>(capture.Result);
        Assert.Equal("mk1", result["markerId"]);
        Assert.Equal(125, result["markerPosition"]);
    }

    private static Dictionary<string, string> Parse(string parameters) =>
        parameters.Split(';', StringSplitOptions.RemoveEmptyEntries).Select(p => p.Split('=', 2))
            .ToDictionary(p => p[0], p => p.Length > 1 ? p[1] : "");

    /// <summary>Resolves "a.b[2].c" in a JSON element; null when missing.</summary>
    private static JsonElement? Find(JsonElement root, string path)
    {
        var current = root;
        foreach (var part in path.Split('.'))
        {
            var name = part;
            int? index = null;
            if (part.EndsWith(']'))
            {
                var open = part.IndexOf('[');
                index = int.Parse(part[(open + 1)..^1]);
                name = part[..open];
            }
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(name, out var next)) return null;
            current = next;
            if (index is { } i)
            {
                if (current.ValueKind != JsonValueKind.Array || current.GetArrayLength() <= i) return null;
                current = current[i];
            }
        }
        return current;
    }

    private sealed class CaptureSubAction : ISubActionHandler
    {
        public const string Id = "test.capture";
        public Dictionary<string, object?>? Args { get; private set; }
        public string TypeId => Id;
        public string Category => "Test";
        public string DisplayName => "Capture";
        public IReadOnlyList<ParameterDescriptor> Parameters { get; } = [];

        public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues parameters, CancellationToken ct)
        {
            Args = new Dictionary<string, object?>(context.Args, StringComparer.OrdinalIgnoreCase);
            return Task.FromResult(SubActionResult.Next);
        }
    }

    private sealed class ScriptCapture(Cuebot.Core.Scripting.ScriptFunction function) : ISubActionHandler
    {
        public const string Id = "test.script";
        public object? Result { get; private set; }
        public string TypeId => Id;
        public string Category => "Test";
        public string DisplayName => "Script";
        public IReadOnlyList<ParameterDescriptor> Parameters { get; } = [];

        public async Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues parameters, CancellationToken ct)
        {
            Result = await function.Invoke(context, JsonSerializer.SerializeToElement(new { description = "hi" }), ct);
            return SubActionResult.Next;
        }
    }
}
