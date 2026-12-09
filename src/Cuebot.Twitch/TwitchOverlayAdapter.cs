using System.Text.Json.Nodes;
using Cuebot.Core.Events;
using Cuebot.Core.Overlays.Events;
using static Cuebot.Core.Overlays.Events.OverlayAlerts;

namespace Cuebot.Twitch;

/// <summary>
/// Twitch events as StreamElements overlay alerts, and Twitch chat badges as images (Twitch's own, loaded when the
/// broadcaster connects; Cuebot's built-in icons until then).
/// </summary>
internal sealed class TwitchOverlayAdapter(Func<IReadOnlyDictionary<string, (string Url, string Title)>> badges) : IOverlayEventAdapter
{
    /// <summary>Twitch badge sets with a built-in stand-in icon.</summary>
    /// <summary>
    /// The charity campaign as Cuebot found it when connecting (<c>active</c> false when none runs), so charity widgets
    /// drop a campaign that ended while Cuebot was off. Only for overlays: it is not a trigger.
    /// </summary>
    internal const string CharityState = "twitch.charityState";

    /// <summary>"ended" when the campaign stopped, "stopped" when none ran at connect, else "active".</summary>
    private static string CharityStatus(BotEvent e)
    {
        if (e.Type == TwitchEventTypes.CharityCompleted) return "ended";
        if (e.Type == CharityState && !Bool(e.Args, "active")) return "stopped";
        return "active";
    }

    private static readonly Dictionary<string, string> Fallbacks = new(StringComparer.Ordinal)
    {
        ["broadcaster"] = "broadcaster", ["moderator"] = "moderator", ["lead_moderator"] = "moderator", ["vip"] = "vip",
        ["subscriber"] = "subscriber", ["founder"] = "founder", ["staff"] = "staff", ["partner"] = "verified",
        ["sub-gifter"] = "gifter",
    };

    public TwitchOverlayAdapter(TwitchService service) : this(() => service.ChatBadges)
    {
    }

    public string Platform => TwitchChatAdapter.PlatformName;
    public string Service => "twitch";

    public IReadOnlyList<OverlayBadge> Badges(IReadOnlyDictionary<string, object?> platformArgs)
    {
        var known = badges();
        var list = new List<OverlayBadge>();
        foreach (var entry in Str(platformArgs, "badges").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var slash = entry.IndexOf('/');
            var (set, version) = slash < 0 ? (entry, "1") : (entry[..slash], entry[(slash + 1)..]);
            if (known.TryGetValue($"{set}/{version}", out var image)) list.Add(new OverlayBadge(set, version, image.Url, image.Title));
            else if (Fallbacks.TryGetValue(set, out var icon) && BuiltInBadges.Get(icon, set, version) is { } fallback)
                list.Add(fallback with { Type = set });
        }
        return list;
    }

    public OverlayAlert? ToAlert(BotEvent e)
    {
        var a = e.Args;
        switch (e.Type)
        {
            case TwitchEventTypes.Follow:
                return new(Follower, Event(e, "follower"));
            case TwitchEventTypes.Sub when !Bool(a, "isGift"):   // gifted subs arrive as subGift with the gifter
                return new(Subscriber, Event(e, "subscriber", 1, extra: Sub(a)));
            case TwitchEventTypes.Resub:
                return new(Subscriber, Event(e, "subscriber", Math.Max(1, Number(a, "cumulativeMonths")), extra: Sub(a)));
            case TwitchEventTypes.PrimePaidUpgrade or TwitchEventTypes.GiftPaidUpgrade:
                return new(Subscriber, Event(e, "subscriber", 1, extra: Sub(a)));
            case TwitchEventTypes.SubGift:
                return new(Subscriber, Event(e, "subscriber", 1, name: Str(a, "recipientUser"), extra:
                [
                    .. Sub(a),
                    new("gifted", true),
                    new("sender", Str(a, "user")),
                    new("isCommunityGift", Number(a, "subBombCount") > 0),
                    new("providerId", Str(a, "recipientUserId")),
                ]));
            case TwitchEventTypes.GiftBomb:
                // The recipients arrive as subGift alerts and are counted there.
                return new(Subscriber, Event(e, "subscriber", Math.Max(1, Number(a, "total")), extra:
                [
                    .. Sub(a),
                    new("bulkGifted", true),
                    new("sender", Str(a, "user")),
                ]), Count: 0);
            case TwitchEventTypes.Cheer:
                return new(Cheer, Event(e, "cheer", Number(a, "bits")));
            case TwitchEventTypes.Raid:
                return new(Raid, Event(e, "raid", Number(a, "viewers")));
            case TwitchEventTypes.CharityDonation:
                return new(CharityDonation, Event(e, "charityCampaignDonation", Number(a, "amount"), extra:
                [
                    new("currency", Str(a, "currency")),
                    new("charity", Str(a, "charityName")),
                ]));
            case TwitchEventTypes.CharityStarted or TwitchEventTypes.CharityProgress or TwitchEventTypes.CharityCompleted or CharityState:
                // The campaign itself, for charity widgets (not an alert, so it is not counted in the stream totals).
                return new(Charity, new JsonObject
                {
                    ["campaignId"] = Str(a, "campaignId"),
                    ["charity"] = Str(a, "charityName"),
                    ["description"] = Str(a, "charityDescription"),
                    ["logo"] = Str(a, "charityLogo"),
                    ["website"] = Str(a, "charityWebsite"),
                    ["raised"] = OverlayAlerts.ToNode(Number(a, "currentAmount")),
                    ["target"] = OverlayAlerts.ToNode(Number(a, "targetAmount")),
                    ["currency"] = Str(a, "currency"),
                    ["status"] = CharityStatus(e),
                    ["service"] = "twitch",
                });
            case TwitchEventTypes.RewardRedemption:
                return new(Redemption, Event(e, "channelPointsRedemption", Number(a, "rewardCost"), message: Str(a, "userInput"), extra:
                [
                    new("redemption", Str(a, "rewardTitle")),
                    new("rewardId", Str(a, "rewardId")),
                ]));
            default:
                return null;
        }
    }

    private static KeyValuePair<string, JsonNode?>[] Sub(IReadOnlyDictionary<string, object?> a) =>
    [
        new("tier", Tier(Bool(a, "isPrime") ? "prime" : Str(a, "tier"))),
        new("gifted", false),
    ];
}
