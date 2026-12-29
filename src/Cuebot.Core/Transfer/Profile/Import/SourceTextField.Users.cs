using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Points;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.ViewerQueues;

namespace Cuebot.Core.Transfer.Profile.Import;

internal sealed partial class SourceTextField
{
    private sealed record Person(string Login, string Display, string Id, string? Prefix, UserRecord? Saved)
    {
        /// <summary>The platform of somebody who is not on the viewer list, when it is not that of the action.</summary>
        public string? Site { get; init; }
    }

    private readonly Dictionary<string, Person?> _people = new(StringComparer.Ordinal);
    private IEnumerable<UserRecord> Present => (run.Present.Value ?? []).Where(u => !u.IsBotAccount);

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
        if (who is "randomregular" or "randomanyregular")
        {
            var any = who == "randomanyregular";
            var regulars = run.Watch?.Regulars(absentToo: any, any ? Platform : null) ?? [];
            return regulars.Count == 0 ? null : Watched(regulars[context.Globals.Text.Random.Next(regulars.Count)]);
        }
        if (who == "toptime")
            return run.Watched.Value?.FirstOrDefault() is { } first && run.Watch is { } watch ? Watched(watch.Get(first.Platform, first.UserId, first.UserName)) : null;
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

    private Person Watched(WatchTimeStanding s)
    {
        if (run.Services.Users?.Get(s.Platform, s.UserId) is { } u) return new(u.UserName, u.DisplayName, u.UserId, null, u);
        return new(s.UserName, s.UserName, s.UserId, null, null) { Site = AccountLinks.DisplayName(s.Platform) };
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
        var platform = person.Saved?.Platform ?? person.Site ?? Platform;
        // "createdAt", "title" or "game" of an event are about a quote or a poll, never about the person who caused it.
        string? Get(string key) => (person.Prefix is { } prefix && !(prefix.Length == 0 && key is "CreatedAt" or "Title" or "Game" or "IsLive")
            ? Arg(prefix + key) : null) ?? (id.Length == 0 ? null : run.Read(platform, "id:" + id, key));
        string? IdFor(string site) => id.Length == 0 ? null : Same(site, platform) ? id
            : run.Services.Links?.LinkedTo(platform, id).FirstOrDefault(a => Same(a.Platform, site))?.UserId;
        string? Role(ChatRoles role) => person.Saved is { } u ? (u.Roles & role) != 0 ? "True" : "False" : null;
        var subscribed = Get("IsSubscriber") ?? Get("IsSubscribed") ?? Role(ChatRoles.Subscriber);
        var saved = person.Saved;
        switch (suffix)
        {
            case "name": return person.Login;
            case "displayname": return person.Display.Length > 0 ? person.Display : person.Login;
            // The platform's number of the account. The source had one of its own that means nothing here.
            case "id": return id.Length > 0 ? id : null;
            case "title": return id.Length > 0 && run.Services.Notes is { } titles ? titles.Get(platform, id)?.Title ?? "" : null;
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
            case "twitchcolor" or "color": return Get("Color") is { Length: > 0 } color ? color : Get("UserColor") is { Length: > 0 } other ? other : "#000000";
            case "ismod": return Same(Get("IsBroadcaster"), "true") ? "True" : Flag(Get("IsModerator")) ?? Role(ChatRoles.Moderator | ChatRoles.Broadcaster);
            case "isvip": return Flag(Get("IsVip")) ?? Role(ChatRoles.Vip);
            case "issubscriber": return Flag(subscribed);
            case "isfollower": return Flag(Get("IsFollowing")) ?? (Date(Get("FollowedAt")) is null ? null : "True");
            case "submonths": return Get("CumulativeMonths") ?? Get("Months") ?? Get("MonthsSubscribed") ?? (Same(subscribed, "false") ? "0" : null);
            case "subdurationmonths": return Get("DurationMonths");
            case "substreak": return Get("StreakMonths");
            case "subplan" or "subtier":
                // The tier of a Super Chat is its colour band, not a membership.
                var tier = Get("SubTier") ?? (Same(platform, "YouTube") ? null : Get("Tier")) ?? Get("LevelName");
                if (string.IsNullOrEmpty(tier) && Same(subscribed, "false")) return "Not Subscribed";
                if (tier is null && Same(platform, "Kick") && Get("Months") is not null) return suffix == "subtier" ? "1" : "Tier 1";
                return tier switch { "1" or "1000" => "Tier 1", "2" or "2000" => "Tier 2", "3" or "3000" => "Tier 3", _ => tier };
            case "time": return Watch() is { } w ? HoursAndMinutes(w.Minutes) : null;
            case "hours": return Watch() is { } h ? (h.Minutes / 60).ToString(Inv) : null;
            case "mins": return Watch() is { } m ? (m.Minutes % 60).ToString(Inv) : null;   // what is left after the hours
            case "isregular": return Watch() is { } r ? r.IsRegular ? "True" : "False" : null;
            case "gamequeueposition" when id.Length > 0 && platform.Length > 0 && run.Services.Queue is { } queue:
                return queue.PositionOf(QueuedViewer.Of(platform, id, person.Login)) is > 0 and var place ? place.ToString(Inv) : "not in the queue";
            case "totalchatmessagessent": return saved?.MessageCount.ToString(Inv);
            case "inchat" when id.Length > 0 && run.Services.Users is not null && run.Present.Value is not null:
                return Present.Any(u => Same(u.Platform, platform) && Same(u.UserId, id)) ? "True" : "False";
            case "lastseenage": return saved is not null && saved.LastSeen <= _now ? Age(Local(saved.LastSeen), _now) : null;
            case "lastseendate": return saved is null ? null : Local(saved.LastSeen).ToString("d", Inv);
            case "lastseenprecise": return saved is null ? null : Local(saved.LastSeen).ToString("G", Inv);
            case "lastseendays": return saved is null ? null : Days(Local(saved.LastSeen));
            case "accountage" or "accountdate" or "accountdays":
                if (Date(Get("CreatedAt")) is not { } created || created > _now)
                    return Same(platform, "Twitch") ? null : suffix == "accountdays" ? "0" : "Unknown"; // only Twitch tells
                return suffix switch { "accountage" => Age(created, _now), "accountdate" => created.ToString("d", Inv), _ => Days(created) };
            case "streamgame" or "streamgamename": return Get("Game");
            case "streamtitle": return Get("Title");
            case "streamislive": return Flag(Get("IsLive"));
        }
        WatchTimeStanding? Watch() => id.Length == 0 || platform.Length == 0 ? null : run.Watch?.Get(platform, id);
        if (suffix.StartsWith("follow", StringComparison.Ordinal))
        {
            if (Date(Get("FollowedAt")) is not { } date || date > _now)
                return !Same(Get("IsFollowing"), "false") ? null : suffix is "followage" or "followdate" ? "Not Following" : "0";
            var months = Months(date.Date, _now.Date) + 1; // a month counts from its first day
            return suffix switch
            {
                "followage" => Age(date, _now), "followdate" => date.ToString("d", Inv),
                "followdays" => Days(date), "followmonths" => months.ToString(Inv),
                "followyears" => (months / 12).ToString(Inv), _ => null,
            };
        }
        return Points(suffix, platform, id);
    }

    private string Days(DateTimeOffset since) => (_now.Date - since.Date).Days.ToString(Inv);

    private IReadOnlyList<PointsCurrency>? _currencies;
    private readonly Dictionary<(string Platform, string Id, string Currency), PointsStanding> _standings = [];

    private PointsCurrency? Currency(string key)
    {
        _currencies ??= run.Services.Points?.Currencies ?? [];
        // The code belongs to the currency that came along with it, also when that got another name in Cuebot.
        if (_currencies.Where(c => Same(key, c.Imported?.Code)).Take(2).ToArray() is [var imported]) return imported;
        var matches = _currencies.Where(c => Same(key, string.Concat(c.VariableName.Where(char.IsLetterOrDigit))) ||
            Same(key, string.Concat(c.Name.Where(char.IsLetterOrDigit)))).Take(2).ToArray();
        return matches.Length == 1 ? matches[0] : null;
    }

    private string? Points(string suffix, string platform, string id)
    {
        if (platform.Length == 0 || id.Length == 0 || run.Services.Points is not { } points ||
            run.Names.Currency(suffix) is not { } key || Currency(key) is not { } currency) return null;
        var format = suffix[key.Length..];
        if (currency.Ranks is { Count: > 0 })
        {
            var wallet = (platform, id, currency.VariableName);
            if (!_standings.TryGetValue(wallet, out var standing))
                _standings[wallet] = standing = points.GetRank(platform, id, currency.VariableName);
            switch (format)
            {
                case "": return standing.Points.ToString(Inv);
                case "display": return standing.Points.ToString("N0", Inv);
                case "rank": return standing.Rank?.Name ?? "No rank";
                case "nextrank": return standing.Next?.Name ?? "No rank";
                case "next": return (standing.Next?.Amount ?? 0).ToString(Inv);
                case "nextdisplay": return (standing.Next?.Amount ?? 0).ToString("N0", Inv);
            }
        }
        if (format is "rank" or "nextrank") return null;
        if (format == "position")
        {
            var accounts = run.Services.Links?.LinkedTo(platform, id) ?? [new LinkedAccount(platform, id, "")];
            if (run.Board(currency.VariableName).Value is not { } board) return null;
            var row = board.FirstOrDefault(r => accounts.Any(a => Same(r.Platform, a.Platform) && Same(r.UserId, a.UserId)));
            return (row?.Rank ?? 0).ToString(Inv);
        }
        var amount = points.Get(platform, id, currency.VariableName);
        if (format is "next" or "nextdisplay") amount = currency.Thresholds.Where(n => n > amount).DefaultIfEmpty().Min();
        return amount.ToString(format.EndsWith("display", StringComparison.Ordinal) ? "N0" : "0", Inv);
    }

    private static string HoursAndMinutes(long minutes) => FormattableString.Invariant($"{minutes / 60} Hours & {minutes % 60} Mins");

    private string? QueueUsers(int? count) => count is null || run.Services.Queue is not { } queue ? null
        : queue.Viewers.Take(Math.Min(count.Value, ViewerQueue.MostShown)).ToArray() is { Length: > 0 } waiting ? GetQueueStep.Mentions(waiting) : "No users found";

    private string? TimeLeaders(int? count)
    {
        if (count is not (>= 1 and <= 100) || run.Watched.Value is not { } board) return null;
        return board.Count == 0 ? "No users found" : string.Join(", ", board.Take(count.Value)
            .Select((row, i) => FormattableString.Invariant($"#{i + 1}) {row.UserName} - {HoursAndMinutes(row.Minutes)}")));
    }

    private string? Leaders(string name)
    {
        var end = 3;
        while (end < name.Length && char.IsAsciiDigit(name[end])) end++;
        if (run.Services.Points is null || TextCodes.Number(name[3..end]) is not { } count ||
            count is < 1 or > 100 || Currency(name[end..]) is not { } currency) return null;
        if (run.Board(currency.VariableName).Value is not { } board) return null;
        return board.Count == 0 ? "No users found" : string.Join(", ", board.Take(count)
            .Select((row, i) => FormattableString.Invariant($"#{i + 1}) {row.UserName} - {row.Points:N0}")));
    }
}
