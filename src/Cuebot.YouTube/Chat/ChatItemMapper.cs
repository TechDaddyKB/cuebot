using System.Globalization;
using System.Text.Json;
using Cuebot.Core.Events;

namespace Cuebot.YouTube.Chat;

/// <summary>State the mapper needs across items of one chat: who the bot is, recent authors, polls seen.</summary>
internal sealed class ChatContext(string broadcastId, string liveChatId, ChatterDirectory chatters)
{
    private readonly HashSet<string> _polls = [];
    private readonly Dictionary<string, (int Combo, long Jewels, int Counted)> _gifts = [];

    public string BroadcastId { get; } = broadcastId;
    public string LiveChatId { get; } = liveChatId;
    public ChatterDirectory Chatters { get; } = chatters;

    /// <summary>
    /// When the chat is known to be new from this moment (the broadcast went live, or a stopped reader is restarting,
    /// while Cuebot watched): items published since then are not history even on the first page.
    /// </summary>
    public DateTimeOffset? LiveSince { get; init; }

    /// <summary>Channel id of the bot account, so its own messages can be flagged <c>isBotAccount</c>.</summary>
    public string BotChannelId { get; set; } = "";

    /// <summary>True the first time a poll id is seen.</summary>
    public bool FirstSightOfPoll(string id) => _polls.Add(id);

    /// <summary>
    /// The Jewels of a gift that were not reported yet. YouTube sends a combo again under the same id with a higher count.
    /// Its pages do not say whether <paramref name="jewels"/> is then the value of one gift or of the whole combo: a value
    /// that stays the same while the count grows is one gift's, a value that grows is the combo's.
    /// Null when nothing was added. <paramref name="history"/> only remembers the gift.
    /// </summary>
    public long? NewJewels(string id, int combo, long jewels, bool history = false)
    {
        var known = _gifts.TryGetValue(id, out var last);
        if (known && combo <= last.Combo) return null;
        _gifts[id] = (combo, jewels, history || known ? combo : 1);
        return !known ? jewels : jewels > last.Jewels ? jewels - last.Jewels : jewels * (combo - last.Counted);
    }
}

/// <summary>Result of mapping one chat item.</summary>
internal sealed record ChatItemResult(IReadOnlyList<BotEvent> Events, bool ChatEnded = false)
{
    public static ChatItemResult None { get; } = new([]);
}

/// <summary>
/// Maps liveChatMessages resources to <see cref="BotEvent"/>s. Pure apart from the <see cref="ChatContext"/>, which
/// remembers authors (to name the author of a deleted message) and polls (to tell started from updated).
/// </summary>
internal static class ChatItemMapper
{
    public const string Platform = "YouTube";

    /// <summary>
    /// Identity for de-duplication. YouTube sends some items again under the same id: a poll as votes change, a gift as its
    /// combo grows, and a message, once deleted, as a tombstone. Their keys include what changed. The older
    /// messageDeletedEvent shares the tombstone's key, so a deletion counts once.
    /// </summary>
    public static string DedupeKey(JsonElement item)
    {
        var id = item.Str("id");
        var snippet = item.Prop("snippet");
        switch (snippet.Str("type"))
        {
            case "tombstone":
                return id + DeletedKey;
            case "messageDeletedEvent" when snippet.At("messageDeletedDetails").Str("deletedMessageId") is { Length: > 0 } deleted:
                return deleted + DeletedKey;
            case "giftEvent":
                return id + ":combo" + Combo(item).ToString(CultureInfo.InvariantCulture);
            case "pollEvent":
                break;
            default:
                return id;
        }
        // Status and votes only: the page's active poll may leave out a field that the poll's own item has.
        var details = snippet.Prop("pollDetails");
        return $"{id}:{details.Str("status")}:{string.Join(',', details.Prop("metadata").Items("options").Select(o => o.Long("tally")))}";
    }

    private const string DeletedKey = ":deleted";

    /// <summary>How many times in a row a gift was sent; YouTube leaves it out for a single gift.</summary>
    public static int Combo(JsonElement item) => Math.Max(1, item.At("snippet", "giftDetails").Int("comboCount"));

    /// <summary>Remembers an item from before Cuebot connected (authors, polls, gift combos), which triggers nothing.</summary>
    public static void Remember(JsonElement item, ChatContext ctx)
    {
        var snippet = item.Prop("snippet");
        if (snippet.Str("type") == "pollEvent")
            ctx.FirstSightOfPoll(snippet.At("pollDetails").Str("id") is { Length: > 0 } id ? id : item.Str("id"));
        else if (snippet.Str("type") == "giftEvent")
            ctx.NewJewels(item.Str("id"), Combo(item), snippet.At("giftDetails").Long("jewelsAmount"), history: true);
        if (item.Prop("authorDetails") is var a && a.Str("channelId").Length > 0)
            ctx.Chatters.Remember(a.Str("channelId"), a.Str("displayName"));
    }

    public static ChatItemResult Map(JsonElement item, ChatContext ctx)
    {
        var snippet = item.Prop("snippet");
        var author = item.Prop("authorDetails");
        var type = snippet.Str("type");
        var id = item.Str("id");
        if (author.Str("channelId") is { Length: > 0 } authorId)
        {
            ctx.Chatters.Remember(authorId, author.Str("displayName"));
            ctx.Chatters.RememberDetails(authorId, author.Str("profileImageUrl"), author.Bool("isChatSponsor"));
        }

        switch (type)
        {
            case "textMessageEvent":
            {
                var text = snippet.At("textMessageDetails").Str("messageText");
                if (text.Length == 0) text = snippet.Str("displayMessage");
                var args = Base(item, ctx);
                args["message"] = text;
                args["rawInput"] = text;
                ctx.Chatters.RememberMessage(id, author.Str("channelId"), author.Str("displayName"), text);
                return One(YouTubeEventTypes.ChatMessage, args);
            }
            case "superChatEvent":
            {
                var d = snippet.Prop("superChatDetails");
                var args = Base(item, ctx);
                var comment = d.Str("userComment");
                args["message"] = comment;
                args["rawInput"] = comment;
                AddMoney(args, d);
                ctx.Chatters.RememberMessage(id, author.Str("channelId"), author.Str("displayName"), comment);
                return One(YouTubeEventTypes.SuperChat, args);
            }
            case "superStickerEvent":
            {
                var d = snippet.Prop("superStickerDetails");
                var meta = d.Prop("superStickerMetadata");
                var args = Base(item, ctx);
                args["stickerId"] = meta.Str("stickerId");
                args["stickerAltText"] = meta.Str("altText");
                args["stickerLanguage"] = meta.Str("altTextLanguage");
                args["message"] = meta.Str("altText");
                AddMoney(args, d);
                return One(YouTubeEventTypes.SuperSticker, args);
            }
            case "newSponsorEvent":
            {
                var d = snippet.Prop("newSponsorDetails");
                var args = Base(item, ctx);
                args["levelName"] = d.Str("memberLevelName");
                args["isUpgrade"] = d.Bool("isUpgrade");
                args["message"] = snippet.Str("displayMessage");
                return One(YouTubeEventTypes.NewSponsor, args);
            }
            case "memberMilestoneChatEvent":
            {
                var d = snippet.Prop("memberMilestoneChatDetails");
                var args = Base(item, ctx);
                args["months"] = d.Int("memberMonth");
                args["levelName"] = d.Str("memberLevelName");
                args["message"] = d.Str("userComment");
                args["rawInput"] = d.Str("userComment");
                return One(YouTubeEventTypes.MemberMilestone, args);
            }
            case "membershipGiftingEvent":
            {
                var d = snippet.Prop("membershipGiftingDetails");
                var args = Base(item, ctx);
                args["total"] = d.Int("giftMembershipsCount");
                args["levelName"] = d.Str("giftMembershipsLevelName");
                args["message"] = snippet.Str("displayMessage");
                return One(YouTubeEventTypes.MembershipGift, args);
            }
            case "giftMembershipReceivedEvent":
            {
                var d = snippet.Prop("giftMembershipReceivedDetails");
                var args = Base(item, ctx);
                var gifterId = d.Str("gifterChannelId");
                args["levelName"] = d.Str("memberLevelName");
                args["gifterId"] = gifterId;
                args["gifterName"] = ctx.Chatters.NameOf(gifterId) ?? "";
                if (ctx.Chatters.DetailsOf(gifterId) is { } gifter)
                {
                    // Streamer.bot: gifterProfileUrl, gifterIsSponsor
                    args["gifterProfileUrl"] = gifter.ProfileUrl;
                    args["gifterIsSponsor"] = gifter.IsSponsor;
                }
                args["giftId"] = d.Str("associatedMembershipGiftingMessageId");
                args["message"] = snippet.Str("displayMessage");
                return One(YouTubeEventTypes.GiftMembershipReceived, args);
            }
            case "giftEvent":
                return JewelsArgs(item, ctx) is { } jewels ? One(YouTubeEventTypes.JewelsGifted, jewels) : ChatItemResult.None;
            case "tombstone" when id.Length > 0:
                return Tombstone(item, ctx);
            case "messageDeletedEvent":
                return MessageDeleted(item, ctx);
            case "userBannedEvent":
                return UserBanned(item, ctx);
            case "sponsorOnlyModeStartedEvent":
                return One(YouTubeEventTypes.SponsorOnlyStarted, ModeratorArgs(item, ctx));
            case "sponsorOnlyModeEndedEvent":
                return One(YouTubeEventTypes.SponsorOnlyEnded, ModeratorArgs(item, ctx));
            case "pollEvent":
                return Poll(item, ctx);
            case "chatEndedEvent":
                return new ChatItemResult([], ChatEnded: true);
            default:
                return ChatItemResult.None;   // types Cuebot does not handle
        }
    }

    private static Dictionary<string, object?> Base(JsonElement item, ChatContext ctx)
    {
        var snippet = item.Prop("snippet");
        var a = item.Prop("authorDetails");
        var channelId = a.Str("channelId");
        if (channelId.Length == 0) channelId = snippet.Str("authorChannelId");
        var member = a.Bool("isChatSponsor");
        return new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["platform"] = Platform,
            ["user"] = a.Str("displayName"),
            ["userName"] = a.Str("displayName"),
            ["userId"] = channelId,
            ["userProfileUrl"] = a.Str("profileImageUrl"),
            ["channelUrl"] = a.Str("channelUrl"),
            ["messageId"] = item.Str("id"),
            ["publishedAt"] = snippet.Str("publishedAt"),
            ["broadcastId"] = ctx.BroadcastId,
            ["liveChatId"] = ctx.LiveChatId,
            ["isBroadcaster"] = a.Bool("isChatOwner"),
            ["isModerator"] = a.Bool("isChatModerator"),
            ["isSubscriber"] = member,
            ["isMember"] = member,
            ["isSponsor"] = member,
            ["isVerified"] = a.Bool("isVerified"),
            ["isBotAccount"] = ctx.BotChannelId.Length > 0 && channelId == ctx.BotChannelId,
        };
    }

    private static void AddMoney(Dictionary<string, object?> args, JsonElement details)
    {
        var micros = details.Long("amountMicros");
        args["amount"] = micros / 1_000_000d;
        args["amountMicros"] = micros;
        args["currency"] = details.Str("currency");
        args["amountText"] = details.Str("amountDisplayString");
        args["tier"] = details.Int("tier");
    }

    private static Dictionary<string, object?> ModeratorArgs(JsonElement item, ChatContext ctx)
    {
        var args = Base(item, ctx);
        args["moderator"] = args["user"];
        args["moderatorId"] = args["userId"];
        return args;
    }

    /// <summary>
    /// A deleted message, as YouTube reports it now: the message's own id with only its author's channel id, chat and
    /// publish time. YouTube does not say who deleted it, so the moderator (and the user, who is the moderator in this
    /// event) stays empty.
    /// </summary>
    private static ChatItemResult Tombstone(JsonElement item, ChatContext ctx)
    {
        var args = Base(item, ctx);
        var authorId = item.Prop("snippet").Str("authorChannelId");
        foreach (var key in (string[])["user", "userName", "userId", "moderator", "moderatorId"]) args[key] = "";
        foreach (var flag in (string[])["isBroadcaster", "isModerator", "isSubscriber", "isMember", "isSponsor", "isVerified", "isBotAccount"])
            args.Remove(flag);
        var target = ctx.Chatters.MessageAuthor(item.Str("id")) ?? new MessageAuthor(authorId, ctx.Chatters.NameOf(authorId) ?? "", "");
        return Deleted(item, item.Str("id"), args, target, ctx);
    }

    /// <summary>The older deletion event. Google's documentation dropped it on 2026-06-23 because the API does not send it.</summary>
    private static ChatItemResult MessageDeleted(JsonElement item, ChatContext ctx)
    {
        var deletedId = item.At("snippet", "messageDeletedDetails").Str("deletedMessageId");
        return Deleted(item, deletedId, ModeratorArgs(item, ctx), ctx.Chatters.MessageAuthor(deletedId), ctx);
    }

    private static ChatItemResult Deleted(JsonElement item, string deletedId, Dictionary<string, object?> args, MessageAuthor? target, ChatContext ctx)
    {
        args["messageId"] = deletedId;
        args["targetMessageId"] = deletedId;
        args["deletionEventId"] = item.Str("id");
        args["targetUser"] = target?.UserName ?? "";
        args["targetUserId"] = target?.UserId ?? "";
        args["targetMessage"] = target?.Text ?? "";
        var neutral = new Dictionary<string, object?>
        {
            ["platform"] = Platform,
            ["messageId"] = deletedId,
            ["userId"] = target?.UserId ?? "",
            ["user"] = target?.UserName ?? "",
            ["moderator"] = args["moderator"],
            ["liveChatId"] = ctx.LiveChatId,
        };
        return new ChatItemResult([
            new BotEvent(YouTubeEventTypes.MessageDeleted, args),
            new BotEvent(YouTubeEventTypes.NeutralMessageDeleted, neutral),
        ]);
    }

    private static ChatItemResult UserBanned(JsonElement item, ChatContext ctx)
    {
        var d = item.At("snippet", "userBannedDetails");
        var banned = d.Prop("bannedUserDetails");
        var temporary = d.Str("banType") == "temporary";
        var duration = d.Long("banDurationSeconds");
        var args = ModeratorArgs(item, ctx);
        args["user"] = banned.Str("displayName");
        args["userName"] = banned.Str("displayName");
        args["userId"] = banned.Str("channelId");
        args["userProfileUrl"] = banned.Str("profileImageUrl");
        args["channelUrl"] = banned.Str("channelUrl");
        args["banType"] = temporary ? "temporary" : "permanent";
        args["duration"] = temporary ? duration : 0L;
        foreach (var flag in (string[])["isBroadcaster", "isModerator", "isSubscriber", "isMember", "isSponsor", "isVerified", "isBotAccount"])
            args.Remove(flag);
        var neutral = new Dictionary<string, object?>
        {
            ["platform"] = Platform,
            ["userId"] = banned.Str("channelId"),
            ["user"] = banned.Str("displayName"),
            ["userName"] = banned.Str("displayName"),
            ["moderator"] = args["moderator"],
            ["liveChatId"] = ctx.LiveChatId,
        };
        if (temporary) neutral["duration"] = duration;
        return new ChatItemResult([
            new BotEvent(temporary ? YouTubeEventTypes.UserTimedOut : YouTubeEventTypes.UserBanned, args),
            new BotEvent(temporary ? YouTubeEventTypes.NeutralUserTimedOut : YouTubeEventTypes.NeutralUserBanned, neutral),
        ]);
    }

    private static ChatItemResult Poll(JsonElement item, ChatContext ctx)
    {
        var details = item.At("snippet", "pollDetails");
        var meta = details.Prop("metadata");
        var id = details.Str("id") is { Length: > 0 } pollId ? pollId : item.Str("id");
        var args = ModeratorArgs(item, ctx);
        args["pollId"] = id;
        args["pollMessageId"] = item.Str("id");
        args["pollTitle"] = meta.Str("questionText");
        var status = details.Str("status");
        args["pollStatus"] = status;
        var options = meta.Items("options").ToArray();
        long total = 0, best = -1;
        var winner = "";
        for (var i = 0; i < options.Length; i++)
        {
            var text = options[i].Str("optionText");
            var votes = options[i].Long("tally");
            var n = i.ToString(CultureInfo.InvariantCulture);
            args["pollChoice" + n + "Title"] = text;
            args["pollChoice" + n + "Votes"] = votes;
            total += votes;
            if (votes > best) { best = votes; winner = text; }
        }
        args["pollChoiceCount"] = options.Length;
        args["pollTotalVotes"] = total;
        args["pollWinningChoice"] = options.Length > 0 ? winner : "";
        args["pollWinningVotes"] = Math.Max(best, 0);

        var first = ctx.FirstSightOfPoll(id);
        var type = status == "closed" ? YouTubeEventTypes.PollClosed
            : first ? YouTubeEventTypes.PollStarted
            : YouTubeEventTypes.PollUpdated;
        return One(type, args);
    }

    /// <summary>
    /// Jewels gifts (YouTube's vertical-live gifts). For a combo sent again with a higher count, the Jewels are only the new
    /// ones; null when nothing was added.
    /// </summary>
    private static Dictionary<string, object?>? JewelsArgs(JsonElement item, ChatContext ctx)
    {
        var snippet = item.Prop("snippet");
        var details = snippet.Prop("giftDetails");
        var combo = Combo(item);
        if (ctx.NewJewels(item.Str("id"), combo, details.Long("jewelsAmount")) is not { } jewels) return null;
        var args = Base(item, ctx);
        args["jewels"] = jewels;
        args["amount"] = jewels;
        args["giftName"] = details.Str("giftName") is { Length: > 0 } giftName ? giftName : details.Str("altText");
        args["comboCount"] = combo;
        // Streamer.bot's gift.* names for YouTube's fields.
        foreach (var (field, name) in ((string, string)[])[("giftUrl", "url"), ("altText", "altText"), ("language", "altTextLanguage")])
            if (details.Str(field) is { Length: > 0 } value) args["gift." + name] = value;
        // "3.5s"; Streamer.bot's field is a whole number of seconds.
        if (double.TryParse(details.Str("giftDuration").TrimEnd('s'), NumberStyles.Float, CultureInfo.InvariantCulture, out var seconds))
            args["gift.durationInSeconds"] = (int)Math.Round(seconds, MidpointRounding.AwayFromZero);
        if (details.Prop("hasVisualEffect").Exists()) args["gift.hasVisualEffect"] = details.Bool("hasVisualEffect");
        args["message"] = snippet.Str("displayMessage");
        return args;
    }

    private static ChatItemResult One(string type, Dictionary<string, object?> args) => new([new BotEvent(type, args)]);
}
