using System.Globalization;
using System.Text.Json;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>State belongs to one running engine. Explaining a trigger never consumes a viewer's turn.</summary>
internal sealed class ImportedEvents
{
    private readonly HashSet<(Guid, string, string)> _seen = [];
    private readonly Dictionary<(Guid, string), Dictionary<string, IReadOnlyDictionary<string, object?>>> _present = [];

    public static bool Matches(ImportedStart start, string type, Dictionary<string, object?> args)
    {
        if (start.RewardId is { } reward && !string.Equals(reward, args.GetString("rewardId"), StringComparison.OrdinalIgnoreCase)) return false;
        if (start.Minimum is { } min && (!Number(args, type == "twitch.cheer" ? "bits" : "kicks", out var amount)
            || amount < min || amount > start.Maximum)) return false;
        if (start.GiftLimit is > 0 and var limit)
        {
            if (start.Event is 22 or 222 or 322 or 622)
            {
                if (Number(args, "gifts", out var gifts) && gifts > limit) return false;
                if (limit == 1 && args.GetString("communityGiftId").Length > 0) return false;
            }
            else if ((Number(args, "total", out var total) || Number(args, "gifts", out total)) && total <= limit) return false;
        }
        return start.Event switch
        {
            60 => args.GetBool("isNewUser"),
            240 => args.GetBool("isHighlighted"),
            241 => args.GetBool("isUserIntro"),
            252 => Number(args, "duration", out var seconds) && seconds is > 0 and <= 86400,
            1031 or 1033 => args.ContainsKey("isTeam") && args.GetBool("isTeam") == (start.Event == 1033),
            1092 or 1093 => args.ContainsKey("communityGift") && args.GetBool("communityGift") == (start.Event == 1093),
            1094 => args.GetBool("isSubscriptionAlert"),
            _ => true,
        };
    }

    private static bool Number(IReadOnlyDictionary<string, object?> args, string key, out long number) =>
        long.TryParse(args.GetString(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out number);

    public IReadOnlyList<Dictionary<string, object?>> Runs(TriggerMatch match)
    {
        var start = match.Trigger.Imported!;
        var args = match.Args;
        var platform = args.GetString("platform");
        if (platform.Length == 0)
        {
            platform = match.Trigger.Type.Split('.')[0] switch { "twitch" => "Twitch", "youtube" => "YouTube", "kick" => "Kick", var name => name };
            if (platform is "Twitch" or "Kick" or "YouTube") args["platform"] = platform;
        }
        if (start.Event is 54 or 55) return Presence(match.Trigger.Id, platform, start.Event == 54, args);
        if (start.Event is 1 or 2 or 4 or 10 or 20 or 21 or 59 or 100 or 101 or 200 or 201 or 203 or 204 or 210 or 220 or 221
            or 300 or 301 or 320 or 321 or 600 or 601 or 610 or 620 or 621)
        {
            var actor = args.GetString("userId");
            if (actor.Length == 0) actor = args.GetString("userName");
            lock (_seen)
                if (!_seen.Add((match.Trigger.Id, platform.ToUpperInvariant(), actor))) return [];
        }

        if (args.TryGetValue("userInput", out var input)) args["rawInput"] = args["message"] = input;
        if (args.TryGetValue("recipientUserName", out var recipient))
        {
            args["targetUserName"] = recipient;
            args["targetUserId"] = args.GetValueOrDefault("recipientUserId");
            args["targetUser"] = args.GetValueOrDefault("recipientUser") ?? recipient;
            args["rawInput"] = recipient;
        }
        if (match.Trigger.Type == "youtube.giftMembershipReceived")
        {
            args["rawInput"] = args["targetUserName"] = args.GetValueOrDefault("userName");
            args["targetUserId"] = args.GetValueOrDefault("userId");
            args["targetUser"] = args.GetValueOrDefault("user");
            args["userId"] = args.GetValueOrDefault("gifterId");
            args["userName"] = args["user"] = args.GetValueOrDefault("gifterName");
        }
        if (match.Trigger.Type is "twitch.sub" or "twitch.resub" or "kick.subscription" or "kick.resubscription" or "youtube.newSponsor" or "youtube.memberMilestone")
        {
            args["isSubscriber"] = true;
            if (args.TryGetValue("tier", out var tier)) args["subTier"] = tier;
        }
        if (match.Trigger.Type.StartsWith("obs.", StringComparison.Ordinal)) args.TryAdd("obsScene", args.GetValueOrDefault("sceneName"));
        if (start.BodyFields is { } fields)
        {
            // Do not let a webhook body supply viewer IDs, roles or other admission arguments.
            var body = args.GetString("body");
            args.Clear();
            args["body"] = body;
            try
            {
                using var json = JsonDocument.Parse(body);
                foreach (var (name, path) in fields)
                {
                    var value = json.RootElement;
                    foreach (var part in path.Split('/'))
                    {
                        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty(part, out var child)) value = child;
                        else if (value.ValueKind == JsonValueKind.Array && int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var i)
                            && i < value.GetArrayLength()) value = value[i];
                        else { value = default; break; }
                    }
                    args["hook." + name] = value.ValueKind == JsonValueKind.Undefined ? "" : value.ToString();
                }
            }
            catch (JsonException) { } // A hook without JSON still starts its command.
        }
        return [args];
    }

    private List<Dictionary<string, object?>> Presence(Guid id, string platform, bool joining, Dictionary<string, object?> args)
    {
        if (args.GetValueOrDefault("users") is not IEnumerable<IReadOnlyDictionary<string, object?>> users) return [];
        var now = users.Where(u => u.GetString("id").Length > 0).DistinctBy(u => u.GetString("id")).ToDictionary(u => u.GetString("id"));
        var runs = new List<Dictionary<string, object?>>();
        lock (_seen)
        {
            var before = _present.GetValueOrDefault((id, platform)) ?? [];
            _present[(id, platform)] = now;
            foreach (var (key, viewer) in joining ? now : before)
            {
                if ((joining ? before : now).ContainsKey(key) || !_seen.Add((id, platform, key))) continue;
                runs.Add(new(StringComparer.OrdinalIgnoreCase)
                {
                    ["platform"] = platform, ["userId"] = key, ["userName"] = viewer.GetString("userName"), ["user"] = viewer.GetString("display"),
                    ["isSubscriber"] = viewer.GetBool("isSubscribed"), ["isModerator"] = viewer.GetString("role") == "3",
                    ["isVip"] = viewer.GetString("role") == "2", ["isBroadcaster"] = viewer.GetString("role") == "4",
                });
            }
        }
        return runs;
    }
}
