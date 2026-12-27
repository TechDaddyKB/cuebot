using System.Globalization;
using System.Text.Json;
using Cuebot.Core.Commands;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Values that old event texts used and Cuebot keeps under another name or in another form.</summary>
internal static class ImportedEventTexts
{
    /// <summary>In front of a text code that only means something in its own event.</summary>
    internal const string Prefix = "code.";

    /// <summary>What the vertical canvas plugin for OBS sends, in the order of the event numbers from 1300.</summary>
    private static readonly string[] Vertical =
    [
        "switch_scene", "streaming_starting", "streaming_started", "streaming_stopping", "streaming_stopped", "recording_starting",
        "recording_started", "recording_stopping", "recording_stopped", "backtrack_starting", "backtrack_started", "backtrack_stopping",
        "backtrack_stopped", "backtrack_saving", "backtrack_saved", "virtual_camera_starting", "virtual_camera_started",
        "virtual_camera_stopping", "virtual_camera_stopped",
    ];

    public static (string Vendor, string Type)? Plugin(int number) => number switch
    {
        >= 1300 and <= 1318 => ("aitum-vertical-canvas", Vertical[number - 1300]),
        1319 => ("aitum-multistream", "output_started"),
        1320 => ("aitum-multistream", "output_stopped"),
        _ => null,
    };

    public static void Fill(int number, string type, Dictionary<string, object?> args)
    {
        // A shop knows only a name.
        if (args.GetString("userName").Length == 0 && args.GetString("user") is { Length: > 0 } name) args["userName"] = name;
        if (args.GetString("user").Length == 0 && args.GetString("userName") is { Length: > 0 } login) args["user"] = login;

        void Copy(string code, string key) => args[Prefix + code] = args.GetValueOrDefault(key) ?? "";
        if (Donation(type) is { } donation)
        {
            args["service"] = donation;
            args.TryAdd("message", "");
            args.TryAdd("donorAvatarUrl", args.GetValueOrDefault("throne.itemThumbnailUrl") ?? "");
            args[Prefix + "donationtype"] = type switch
            {
                "fourthwall.donation" => "DONATION", "fourthwall.orderPlaced" => "ORDER_PLACED", "fourthwall.giftPurchase" => "GIFT_PURCHASE",
                "throne.giftPurchased" => "gift_purchased", "throne.contributionPurchased" => "contribution_purchased",
                "throne.giftCrowdfunded" => "gift_crowdfunded", "treatstream.treat" => args.GetString("treat"), _ => args.GetString("kofiType"),
            };
        }
        switch (type.Split('.')[0])
        {
            case "kofi":
                Copy("kofitiername", "tier");
                args[Prefix + "kofishopitemname"] = string.Join(", ", Enumerable.Range(0, int.TryParse(args.GetString("itemCount"), NumberStyles.None, CultureInfo.InvariantCulture, out var items) ? Math.Min(items, 100) : 0).Select(i =>
                    FormattableString.Invariant($"{args.GetString($"item{i}.variation")} x{(args.GetString($"item{i}.quantity") is { Length: > 0 } count ? count : "1")}")));
                break;
            case "throne": Copy("throneitemname", "item"); break;
            case "fourthwall":
                args[Prefix + "fourthwallitemname"] = args.GetString("fw.offer.name") is { Length: > 0 } offer ? offer : args.GetString("fw.variants[0].name");
                break;
            case "patreon": Copy("patreontiername", "tier"); break;
            case "pulsoid": Copy("pulsoidheartrate", "heartRate"); break;
            case "crowdcontrol":
                foreach (var (code, key) in new[] { ("effectid", "effectId"), ("effectname", "effectName"), ("effectdescription", "effectDescription"), ("effectimage", "effectImage"), ("gamename", "gameName") })
                    Copy("crowdcontrol" + code, key);
                break;
            case "streamloots":
                foreach (var (code, key) in new[] { ("cardname", "cardName"), ("carddescription", "cardDescription"), ("cardimage", "imageUrl"), ("cardvideo", "videoUrl"), ("cardsound", "soundUrl"),
                    ("cardrarity", "cardRarity"), ("cardalertmessage", "alertMessage"), ("message", number == 1094 ? "alertMessage" : "message"), ("purchasequantity", "quantity") })
                    Copy("streamloots" + code, key);
                args[Prefix + "streamlootscardhasvideo"] = Flag(args.GetString("videoUrl").Length > 0);
                if (type == "streamloots.packGifted") args["rawInput"] = args.GetString("giftee");
                else if (type == "streamloots.cardRedeemed") args["rawInput"] = args.GetString("message");
                break;
            case "veadotube":
                Copy("veadotubestateid", "stateId");
                Copy("veadotubestatename", "state");
                Copy("veadotubepreviousstateid", "previousStateId");
                Copy("veadotubepreviousstatename", "previousState");
                args[Prefix + "veadotubepushtotalk"] = Flag(args.GetBool("value"));
                break;
        }
        switch (type)
        {
            case "twitch.sub" or "twitch.resub" or "twitch.subGift" or "twitch.giftBomb" or "twitch.giftSub" or "twitch.primePaidUpgrade" or "twitch.giftPaidUpgrade":
                var tier = args.GetString("tier") switch { "2000" or "2" or "Tier 2" => 2, "3000" or "3" or "Tier 3" => 3, _ => 1 };
                var points = tier switch { 1 => 1, 2 => 2, _ => 6 };
                args[Prefix + "usersubplanname"] = "Tier " + tier.ToString(CultureInfo.InvariantCulture);
                args[Prefix + "usersubpoints"] = points;
                args[Prefix + "substotalpoints"] = (int.TryParse(args.GetString("total"), NumberStyles.None, CultureInfo.InvariantCulture, out var total) ? (long)total : 0) * points;
                args[Prefix + "isprimeupgrade"] = Flag(type == "twitch.primePaidUpgrade");
                args[Prefix + "isgiftupgrade"] = Flag(type == "twitch.giftPaidUpgrade");
                break;
            case "kick.subscription" or "kick.resubscription" or "kick.giftSubscription" or "kick.massGiftSubscription":
                args[Prefix + "usersubplanname"] = "Tier 1"; // Kick has one kind of subscription
                break;
            case "twitch.modiversary": Copy("usermodiversarymonths", "months"); break;
            case "twitch.userWarned": Copy("warnreason", "reason"); break;
            case "twitch.powerUp": args.TryAdd("emoteName", args.GetValueOrDefault("powerUpEmoteName")); break;
            case "twitch.upcomingAd": args["adDuration"] = args.GetValueOrDefault("adLength"); break;
            case "youtube.jewelsGifted": Copy("giftcombocount", "comboCount"); break;
            case "obs.vendorEvent" when Plugin(number) is not null: PluginData(args); break;
        }
        if (type.StartsWith("twitch.hypeTrain", StringComparison.Ordinal))
            args[Prefix + "hypetrainistreasure"] = args.GetString("trainType") == "treasure" ? "true" : "false";
        if (number == 56) Copy("reason", "reason");
    }

    private static string? Donation(string type) => type switch
    {
        "streamlabs.donation" => "Streamlabs", "streamelements.tip" => "StreamElements", "tipeeestream.donation" => "TipeeeStream",
        "treatstream.treat" => "TreatStream", "twitch.charityDonation" => "Twitch", "pally.campaignTip" => "Pally",
        "donordrive.donation" or "donordrive.incentive" => "DonorDrive",
        "throne.giftPurchased" or "throne.contributionPurchased" or "throne.giftCrowdfunded" => "Throne",
        "fourthwall.donation" or "fourthwall.orderPlaced" or "fourthwall.giftPurchase" => "Fourthwall",
        "kofi.donation" or "kofi.subscription" or "kofi.resubscription" or "kofi.shopOrder" or "kofi.commission" => "KoFi",
        _ => null,
    };

    private static void PluginData(Dictionary<string, object?> args)
    {
        try
        {
            using var json = JsonDocument.Parse(args.GetString("eventData") is { Length: > 0 } text ? text : "{}");
            foreach (var (code, field) in new[] { ("width", "width"), ("height", "height"), ("scene", "new_scene"), ("previousscene", "old_scene"),
                ("code", "code"), ("lasterror", "last_error"), ("outputname", "name") })
                args[Prefix + "aitum" + code] = json.RootElement.ValueKind == JsonValueKind.Object && json.RootElement.TryGetProperty(field, out var value) ? value.ToString() : "";
        }
        catch (JsonException) { } // The command still runs; its codes stay as they were written.
    }

    private static string Flag(bool value) => value ? "True" : "False";
}
