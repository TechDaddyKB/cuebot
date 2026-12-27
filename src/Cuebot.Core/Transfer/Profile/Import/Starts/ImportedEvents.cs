using System.Globalization;
using System.Text.Json;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>State belongs to one running engine. Explaining a trigger never consumes a viewer's turn.</summary>
internal sealed class ImportedEvents
{
    private readonly HashSet<(Guid, string, string)> _seen = [];
    private readonly Dictionary<string, long> _bundles = new(StringComparer.Ordinal);
    private readonly Dictionary<(Guid, string), Dictionary<string, IReadOnlyDictionary<string, object?>>> _present = [];

    public static bool Matches(ImportedStart start, IReadOnlyDictionary<string, string> settings, Dictionary<string, object?> args)
    {
        // A reward chosen in the trigger takes the place of the ID that came with the import.
        if (start.RewardId is not null && !Chosen(settings) && !SameReward(start, args) && !SameTitle(start, args)) return false;
        if (start.GiftLimit is > 0 and var limit)
        {
            if (start.Event is 22 or 222 or 322 or 622)
            {
                // Each platform says in its own way how many gifts belong together.
                if (Number(args, "gifts", out var gifts) && gifts > limit || Number(args, "subBombCount", out gifts) && gifts > limit) return false;
            }
            else if ((Number(args, "total", out var total) || Number(args, "gifts", out total)) && total <= limit) return false;
        }
        return start.Event switch
        {
            20 or 220 => !args.GetBool("isGift"), // a gift has a command of its own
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

    private static bool Chosen(IReadOnlyDictionary<string, string> settings) =>
        !string.IsNullOrWhiteSpace(settings.GetValueOrDefault("rewardTitle")) || !string.IsNullOrWhiteSpace(settings.GetValueOrDefault("reward"));
    private static bool SameReward(ImportedStart start, IReadOnlyDictionary<string, object?> args) =>
        string.Equals(start.RewardId, args.GetString("rewardId"), StringComparison.OrdinalIgnoreCase);
    private static bool SameTitle(ImportedStart start, IReadOnlyDictionary<string, object?> args) =>
        start.RewardName is { } name && string.Equals(name, args.GetString("rewardTitle"), StringComparison.OrdinalIgnoreCase);

    /// <summary>Only the title of the reward is the same. A trigger that knows its ID goes first.</summary>
    public static bool OnlyByTitle(TriggerMatch match) =>
        match.Trigger.Imported is { RewardId: not null } start && !Chosen(match.Trigger.Settings) && !SameReward(start, match.Args);
    public static bool ById(TriggerMatch match) =>
        match.Trigger.Imported is { RewardId: not null } start && !Chosen(match.Trigger.Settings) && SameReward(start, match.Args);

    /// <summary>A viewer with a welcome of their own did not also get the one for everybody.</summary>
    public static bool IsWelcome(TriggerMatch match, bool personal) =>
        match.Trigger.Imported?.Event == 59 && string.IsNullOrWhiteSpace(match.Trigger.Settings.GetValueOrDefault("welcome")) != personal;

    /// <summary>How many amounts a trigger answers to. Only the one with the fewest runs. Zero is no maximum.</summary>
    public static long Width(TriggerDefinition trigger)
    {
        long Setting(string name) => trigger.Settings.Where(s => s.Key.StartsWith(name, StringComparison.Ordinal))
            .Select(s => long.TryParse(s.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) ? n : 0).FirstOrDefault();
        var (min, max) = (Setting("min"), Setting("max"));
        return max <= 0 || max < min ? long.MaxValue : max - Math.Max(0, min);
    }

    /// <summary>Nobody in chat caused it. The other bot then ran the command as the streamer.</summary>
    public static bool IsStreamersOwn(ImportedStart start, IReadOnlyDictionary<string, object?> args) => start.Event is not 56
        && !args.GetBool("isAnonymous") && new[] { "userId", "userName", "user", "name", "from" }.All(k => args.GetString(k).Length == 0);

    public static async Task<IReadOnlyDictionary<string, object?>> AsStreamerAsync(IReadOnlyDictionary<string, object?> args, SourceTextServices? services, CancellationToken ct)
    {
        var own = new Dictionary<string, object?>(args, StringComparer.OrdinalIgnoreCase) { ["isBroadcaster"] = true };
        var platform = args.GetString("platform");
        foreach (var provider in services?.Providers?.Where(p => platform.Length == 0 || p.Platform.Equals(platform, StringComparison.OrdinalIgnoreCase)) ?? [])
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(services!.ReadLimit);
            try
            {
                var data = await provider.ReadAsync(SourceTextQuery.Accounts, "", limit.Token).WaitAsync(limit.Token).ConfigureAwait(false);
                var login = data.GetString("broadcastUserName");
                var name = data.GetString("broadcastUser");
                if (login.Length + name.Length == 0) continue;
                (own["userName"], own["user"], own["userId"]) = (login.Length > 0 ? login : name, name.Length > 0 ? name : login, data.GetString("broadcastUserId"));
                break;
            }
            catch (Exception) when (!ct.IsCancellationRequested) { } // Signed out. The command still runs, without a name.
        }
        return own;
    }

    private static bool Number(IReadOnlyDictionary<string, object?> args, string key, out long number) =>
        long.TryParse(args.GetString(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out number);

    /// <summary>YouTube tells about a gift of memberships first, and then about each viewer who got one.</summary>
    public void Remember(string type, IReadOnlyDictionary<string, object?> args)
    {
        if (type != "youtube.membershipGift" || args.GetString("messageId") is not { Length: > 0 } id || !Number(args, "total", out var total)) return;
        lock (_seen)
        {
            if (_bundles.Count > 100) _bundles.Clear();
            _bundles[id] = total;
        }
    }

    public IReadOnlyList<Dictionary<string, object?>> Runs(TriggerMatch match, SourceTextServices? services = null)
    {
        var start = match.Trigger.Imported!;
        var args = match.Args;
        if (match.Trigger.Type == "youtube.giftMembershipReceived")
            lock (_seen)
                if (_bundles.TryGetValue(args.GetString("giftId"), out var bundle) && bundle > (start.GiftLimit ?? 0)) return [];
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
            var id = actor;
            if (actor.Length == 0) actor = args.GetString("userName");
            if (IsWelcome(match, personal: false) && services?.LeftOut?.Invoke(platform, id, args.GetString("userName")) == true) return [];
            // The other bot welcomed a person once, whichever of their accounts they wrote with.
            var others = start.Event == 59 && id.Length > 0 && services?.Links is { } links ? links.LinkedTo(platform, id) : [];
            lock (_seen)
            {
                if (others.Any(o => _seen.Contains((match.Action.Id, o.Platform.ToUpperInvariant(), o.UserId)))) return [];
                if (!_seen.Add((match.Action.Id, platform.ToUpperInvariant(), actor))) return [];
            }
        }

        if (args.TryGetValue("userInput", out var input)) args["rawInput"] = args["message"] = input;
        if (args.TryGetValue("recipientUserName", out var recipient))
        {
            args["targetUserName"] = recipient;
            args["targetUserId"] = args.GetValueOrDefault("recipientUserId");
            args["targetUser"] = args.GetValueOrDefault("recipientUser") ?? recipient;
            args["rawInput"] = recipient;
        }
        if (match.Trigger.Type is "twitch.resub" or "twitch.cheer") args.TryAdd("rawInput", args.GetValueOrDefault("message"));
        if (match.Trigger.Type == "kick.massGiftSubscription") args["rawInput"] = args.GetString("recipients").Replace(",", "", StringComparison.Ordinal);
        Affected(start.Event, match.Trigger.Type, args);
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
        // The event for each message keeps the platform's own values together.
        if (args.Remove(ChatHub.PlatformArgsKey, out var own) && own is IReadOnlyDictionary<string, object?> more)
            foreach (var (key, value) in more) args.TryAdd(key, value);
        if (start.BodyFields is null) ImportedEventTexts.Fill(start.Event, match.Trigger.Type, args);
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

    /// <summary>
    /// Cuebot names the viewer something happened to. The other bot called that viewer the target, and the user was who did
    /// it, or the streamer when the platform did not say.
    /// </summary>
    private static void Affected(int number, string type, Dictionary<string, object?> args)
    {
        if (type == "youtube.messageDeleted")
        {
            args["user"] = args["userName"] = args.GetValueOrDefault("targetUser");
            args["userId"] = args.GetValueOrDefault("targetUserId");
            args["message"] = args.GetValueOrDefault("targetMessage");
        }
        if (number is not (51 or 52 or 56 or 57 or 204 or 290 or 292)) return;
        var login = args.GetString("userName") is { Length: > 0 } name ? name : args.GetString("user");
        if (login.Length == 0) return;
        (args["targetUserName"], args["targetUser"], args["targetUserId"]) = (login, args.GetValueOrDefault("user"), args.GetValueOrDefault("userId"));
        args["rawInput"] = number is 56 or 204 ? login : "@" + login;
        if (number == 56) return; // here it is the writer who also counts as the user
        foreach (var key in args.Keys.Where(k => k.StartsWith("user", StringComparison.OrdinalIgnoreCase)
            || k is "isModerator" or "isVip" or "isSubscriber" or "isSubscribed" or "isBroadcaster" or "isFollowing").ToArray()) args.Remove(key);
        if (number is not (290 or 292)) return;
        (args["user"], args["userName"], args["userId"], args["isModerator"]) = (args.GetValueOrDefault("moderator"),
            args.GetValueOrDefault("moderatorUserName"), args.GetValueOrDefault("moderatorUserId"), true);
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
