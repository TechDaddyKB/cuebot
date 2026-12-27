using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Points;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users;

namespace Cuebot.Core.Transfer.Profile.Import;

internal sealed partial class SourceTextField
{
    private sealed record Person(string Login, string Display, string Id, string? Prefix, UserRecord? Saved);
    private readonly Dictionary<string, Person?> _people = new(StringComparer.Ordinal);
    private IEnumerable<UserRecord> Present => (run.Present.Value ?? []).Where(u => !u.IsBotAccount && (Platform is "" or "All" || Same(u.Platform, Platform)));

    private Person? Select(string who)
    {
        if (!_people.TryGetValue(who, out var selected)) _people[who] = selected = Find(who);
        return selected;
    }

    private Person? Find(string who)
    {
        static Person Saved(UserRecord u) => new(u.UserName, u.DisplayName, u.UserId, null, u);
        if (who is "random" or "randomsubscriber")
        {
            var pool = Present.Where(u => who == "random" || u.Roles.HasFlag(ChatRoles.Subscriber)).ToArray();
            return pool.Length == 0 ? null : Saved(pool[context.Globals.Text.Random.Next(pool.Length)]);
        }
        if (who == "target" && Same(Arg("hasNoTarget"), "true")) return null;
        var prefix = who switch
        {
            "streamer" => "broadcast", "latestfollower" => "latestFollower", "latestsubscriber" => "latestSubscriber", _ => who,
        };
        var login = Value(prefix + "UserName");
        var display = Value(prefix + "User");
        var id = Value(prefix + "UserId") ?? "";
        if (who == "streamer")
        {
            login ??= Value("broadcasterUserName") ?? Value("channelUserName");
            display ??= Value("broadcaster") ?? Value("channelUser");
            if (id.Length == 0) id = Value("broadcasterUserId") ?? Value("channelId") ?? "";
        }
        if (who == "latestfollower") display ??= Value("latestFollower");
        if (who == "latestsubscriber")
        {
            login ??= Value("latestSubscriber.userLogin");
            display ??= Value("latestSubscriber.userName");
            if (id.Length == 0) id = Value("latestSubscriber.userId") ?? "";
        }
        if (who.StartsWith("arg", StringComparison.Ordinal) || who == "target" &&
            (Same(Arg("targetFound"), "false") || string.IsNullOrEmpty(login) && string.IsNullOrEmpty(display) && id.Length == 0))
        {
            var word = LoginWord(who);
            if (word.Length > 0)
            {
                var user = run.Find(Platform, word);
                if (user is not null && Same(user.UserName, word)) return Saved(user);
                if (Same(run.Read(Platform, word, "userName"), word))
                    return new(word, run.Read(Platform, word, "user") ?? word, run.Read(Platform, word, "userId") ?? "", null, null);
            }
            return who == "target" ? Select("") : null;
        }
        var record = id.Length > 0 ? run.Services.Users?.Get(Platform, id) : null;
        login = string.IsNullOrEmpty(login) ? record?.UserName ?? display : login;
        return string.IsNullOrEmpty(login) && id.Length == 0 ? null : new(login ?? "", display ?? record?.DisplayName ?? "", id, prefix, record);
    }

    private string LoginWord(string who)
    {
        var index = who == "target" ? 1 : TextCodes.Number(who[3..]) ?? 0;
        return Words.ElementAtOrDefault(index - 1)?.Replace("@", "", StringComparison.Ordinal).Trim().ToLowerInvariant() ?? "";
    }

    private string? UserValue(string name)
    {
        var at = name.IndexOf("user", StringComparison.Ordinal);
        var person = Select(name[..at]);
        if (person is null) return null;
        var suffix = name[(at + 4)..];
        var id = person.Id;
        var platform = person.Saved?.Platform ?? Platform;
        string? Get(string key) => (person.Prefix is { } prefix ? Arg(prefix + key) : null)
            ?? (id.Length == 0 ? null : run.Read(Platform, "id:" + id, key));
        string? IdFor(string site) => id.Length == 0 ? null : Same(site, platform) ? id
            : run.Services.Links?.LinkedTo(platform, id).FirstOrDefault(a => Same(a.Platform, site))?.UserId;
        string? Role(ChatRoles role) => person.Saved is { } u ? VariableResolver.Format((u.Roles & role) != 0) : null;
        var saved = person.Saved;
        switch (suffix)
        {
            case "name": return person.Login;
            case "displayname": return person.Display.Length > 0 ? person.Display : person.Login;
            case "twitchid": return IdFor("Twitch");
            case "youtubeid": return IdFor("YouTube");
            case "kickid": return IdFor("Kick");
            case "url": return platform.ToLowerInvariant() switch
            {
                "twitch" when person.Login.Length > 0 => "https://www.twitch.tv/" + Uri.EscapeDataString(person.Login),
                "kick" when person.Login.Length > 0 => "https://kick.com/" + Uri.EscapeDataString(person.Login),
                "youtube" when id.Length > 0 => "https://www.youtube.com/channel/" + Uri.EscapeDataString(id),
                _ => null,
            };
            case "avatar": return Get("ProfileImageUrl") ?? Get("UserProfileImageUrl");
            case "twitchcolor" when !Same(platform, "Twitch"): return null;
            case "twitchcolor" or "color": return Get("Color") ?? Get("UserColor");
            case "ismod": return Same(Get("IsBroadcaster"), "true") ? "true" : Get("IsModerator") ?? Role(ChatRoles.Moderator | ChatRoles.Broadcaster);
            case "isvip": return Get("IsVip") ?? Role(ChatRoles.Vip);
            case "issubscriber": return Get("IsSubscriber") ?? Get("IsSubscribed") ?? Role(ChatRoles.Subscriber);
            case "isfollower": return Get("IsFollowing") ?? (Date(Get("FollowedAt")) is null ? null : "true");
            case "submonths": return Get("CumulativeMonths") ?? Get("Months") ?? Get("MonthsSubscribed");
            case "subdurationmonths": return Get("DurationMonths");
            case "substreak": return Get("StreakMonths");
            case "subplan" or "subtier":
                var tier = Get("SubTier") ?? Get("Tier") ?? Get("LevelName");
                if (tier is null && Same(platform, "Kick") && Get("Months") is not null) return suffix == "subtier" ? "1" : "Tier 1";
                return tier switch { "1" or "1000" => "Tier 1", "2" or "2000" => "Tier 2", "3" or "3000" => "Tier 3", _ => tier };
            case "totalchatmessagessent": return saved?.MessageCount.ToString(Inv);
            case "inchat" when id.Length > 0 && run.Services.Users is not null && run.Present.Value is not null:
                return VariableResolver.Format(Present.Any(u => Same(u.Platform, platform) && Same(u.UserId, id)));
            case "lastseenage": return saved is not null && saved.LastSeen <= _now ? Distance(saved.LastSeen.UtcDateTime, _now.UtcDateTime) : null;
            case "lastseendate": return saved?.LastSeen.ToString("d", Inv);
            case "lastseenprecise": return saved?.LastSeen.ToString("G", Inv);
            case "lastseendays": return saved is null ? null : (_now - saved.LastSeen).Days.ToString(Inv);
            case "accountage": return Date(Get("CreatedAt")) is { } start && start <= _now ? Distance(start.UtcDateTime, _now.UtcDateTime) : null;
            case "accountdate": return Date(Get("CreatedAt"))?.ToString("d", Inv);
            case "accountdays": return Get("AccountAgeDays") ?? (Date(Get("CreatedAt")) is { } created ? (_now - created).Days.ToString(Inv) : null);
            case "streamgame" or "streamgamename": return Get("Game");
            case "streamtitle": return Get("Title");
            case "streamislive": return Get("IsLive");
        }
        if (suffix.StartsWith("follow", StringComparison.Ordinal))
        {
            if (suffix == "followdays" && Get("FollowAgeDays") is { } days) return days;
            if (Date(Get("FollowedAt")) is not { } date || date > _now)
                return Same(Get("IsFollowing"), "false") && suffix is "followdays" or "followmonths" or "followyears" ? "0" : null;
            var months = Months(date.DateTime, _now.DateTime);
            return suffix switch
            {
                "followage" => Distance(date.DateTime, _now.DateTime), "followdate" => date.ToString("d", Inv),
                "followdays" => (_now - date).Days.ToString(Inv), "followmonths" => months.ToString(Inv),
                "followyears" => (months / 12).ToString(Inv), _ => null,
            };
        }
        return Points(suffix, platform, id);
    }

    private PointsCurrency? Currency(string key) => run.Services.Points?.Currencies.FirstOrDefault(c =>
        Same(key, string.Concat(c.VariableName.Where(char.IsLetterOrDigit))) || Same(key, string.Concat(c.Name.Where(char.IsLetterOrDigit))));

    private string? Points(string suffix, string platform, string id)
    {
        if (platform.Length == 0 || id.Length == 0 || run.Services.Points is not { } points ||
            run.Names.Currency(suffix) is not { } key || Currency(key) is not { } currency) return null;
        var amount = points.Get(platform, id, currency.VariableName);
        var format = suffix[key.Length..];
        if (format == "position")
        {
            var accounts = run.Services.Links?.LinkedTo(platform, id) ?? [new LinkedAccount(platform, id, "")];
            if (run.Board(currency.VariableName).Value is not { } board) return null;
            var row = board.FirstOrDefault(r => accounts.Any(a => Same(r.Platform, a.Platform) && Same(r.UserId, a.UserId)));
            return (row?.Rank ?? 0).ToString(Inv);
        }
        if (format is "next" or "nextdisplay") amount = currency.Thresholds.Where(n => n > amount).DefaultIfEmpty().Min();
        return amount.ToString(format.EndsWith("display", StringComparison.Ordinal) ? "N0" : "0", Inv);
    }

    private string? Leaders(string name)
    {
        var end = 3;
        while (end < name.Length && char.IsAsciiDigit(name[end])) end++;
        if (run.Services.Points is null || TextCodes.Number(name[3..end]) is not { } count ||
            count is < 1 or > 100 || Currency(name[end..]) is not { } currency) return null;
        if (run.Board(currency.VariableName).Value is not { } board) return null;
        return string.Join(", ", board.Take(count)
            .Select((row, i) => FormattableString.Invariant($"{i + 1}. {row.UserName} ({row.Points:N0})")));
    }
}
