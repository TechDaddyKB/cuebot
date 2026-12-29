using System.Globalization;
using Cuebot.Core.Chat;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>What the old codes printed: format, dates, and the words for a value that is missing.</summary>
public sealed class SourceTextFactsTests : IDisposable
{
    private readonly SourceTextBench _bench = new();
    public void Dispose() => _bench.Dispose();

    [Theory]
    [InlineData("adisautomatic", "isAutomatic")]
    [InlineData("isanonymous", "isAnonymous")]
    [InlineData("goalachieved", "isAchieved")]
    [InlineData("gifthasvisualeffect", "gift.hasVisualEffect")]
    [InlineData("obssourcevisible", "visible")]
    [InlineData("obsfiltervisible", "filterEnabled")]
    [InlineData("lookupsuccess", "targetFound")]
    [InlineData("userismod", "isModerator")]
    [InlineData("userisvip", "isVip")]
    [InlineData("userissubscriber", "isSubscriber")]
    public async Task Yes_and_no_start_with_a_capital(string code, string key)
    {
        _bench.Args[key] = true;
        Assert.Equal("True", await _bench.Text(new SourceTextConverter().Convert("$" + code).Text));
        _bench.Args[key] = "false";
        Assert.Equal("False", await _bench.Text("$" + code));
    }

    [Theory]
    [InlineData("messageid")]
    [InlineData("clipid")]
    [InlineData("streamtogetherparticipantscount")]
    [InlineData("lastmessage")]
    public void Codes_without_an_exact_equal_are_reported(string code) =>
        Assert.Equal(code, Assert.Single(new SourceTextConverter().Convert("$" + code).Unknown));

    [Fact]
    public async Task Command_names_types_and_the_YouTube_id()
    {
        Assert.Equal("Imported", await _bench.Text("$commandname"));
        _bench.Args["commandName"] = "hug";
        _bench.Args["types"] = "manually_added,ban_evader";
        Assert.Equal("hug manually_added, ban_evader $streamyoutubeid", await _bench.Text("$commandname $suspicioususertypes $streamyoutubeid"));
        _bench.YouTube.Data[SourceTextQuery.Stream] = new() { ["broadcastId"] = "yt1" };
        Assert.Equal("yt1", await _bench.Text("$streamyoutubeid"));
    }

    [Fact]
    public async Task Leaderboards()
    {
        Assert.Equal("No users found", await _bench.Text("$top5coins"));
        _bench.Points.Set("Twitch", "11", "ada", 1234, "Coins");
        _bench.Points.Set("Twitch", "12", "bo", 7, "Coins");
        Assert.Equal("#1) ada - 1,234, #2) bo - 7", await _bench.Text("$top5coins"));
    }

    [Fact]
    public async Task Quotes_carry_their_number_game_and_date()
    {
        _bench.Quotes.Add("Hi $username", game: "Go");
        Assert.Equal("Quote #1: \"Hi $username\" [Go] [03/04/2026]", await _bench.Text("$quote1"));
        _bench.Quotes.Import([new() { Id = 5, Text = "Old" }], replace: true);
        var only = $"Quote #{_bench.Quotes.All().Single().Id}: \"Old\" [03/04/2026]";
        Assert.Equal(only + "|" + only, await _bench.Text("$quotelatest|$quoterandom"));
        Assert.Equal("$quote99", await _bench.Text("$quote99"));
    }

    [Theory]
    [InlineData("2026-03-04T01:00:00Z", "<1 day", "0", "1", "0")]
    [InlineData("2026-03-03T23:00:00Z", "<1 day", "1", "1", "0")]
    [InlineData("2026-02-01T05:06:07Z", "1 month, 3 days", "31", "2", "0")]
    [InlineData("2025-03-04T05:06:07Z", "1 year", "365", "13", "1")]
    [InlineData("2023-12-31T05:06:07Z", "2 years, 2 months, 4 days", "794", "27", "2")]
    public async Task Follow_ages(string date, string age, string days, string months, string years)
    {
        _bench.Twitch.Data[SourceTextQuery.Follow] = new() { ["IsFollowing"] = true, ["FollowedAt"] = DateTimeOffset.Parse(date) };
        Assert.Equal($"{age}|{days}|{months}|{years}|True",
            await _bench.Text("$userfollowage|$userfollowdays|$userfollowmonths|$userfollowyears|$userisfollower"));
    }

    [Fact]
    public async Task Someone_who_does_not_follow_or_subscribe()
    {
        _bench.Twitch.Data[SourceTextQuery.Follow] = new() { ["IsFollowing"] = false };
        _bench.Twitch.Data[SourceTextQuery.Subscription] = new() { ["IsSubscribed"] = false };
        Assert.Equal("Not Following|Not Following|0|0|0|False",
            await _bench.Text("$userfollowage|$userfollowdate|$userfollowdays|$userfollowmonths|$userfollowyears|$userisfollower"));
        Assert.Equal("Not Subscribed|0|False", await _bench.Text("$usersubtier|$usersubmonths|$userissubscriber"));
        // Without an answer nobody is said to be a stranger.
        _bench.Twitch.Data.Clear();
        Assert.Equal("$userfollowage|$usersubtier", await _bench.Text("$userfollowage|$usersubtier"));
    }

    [Fact]
    public async Task Account_and_last_seen_dates_count_calendar_days()
    {
        _bench.Twitch.Data[SourceTextQuery.User] = new() { ["CreatedAt"] = DateTimeOffset.Parse("2026-03-01T23:00:00Z") };
        _bench.Args["createdAt"] = "2001-01-01"; // when the event was made, not the account
        Assert.Equal("2 days|03/01/2026|3", await _bench.Text("$useraccountage|$useraccountdate|$useraccountdays"));
        _bench.Args["platform"] = "Kick";
        Assert.Equal("Unknown|Unknown|0", await _bench.Text("$useraccountage|$useraccountdate|$useraccountdays"));
        _bench.Args["platform"] = "Twitch";
        _bench.Saw("Twitch", "Ada", "11");
        Assert.Equal("<1 day|03/04/2026|0", await _bench.Text("$userlastseenage|$userlastseendate|$userlastseendays"));
    }

    [Fact]
    public async Task A_name_without_a_colour_is_black()
    {
        Assert.Equal("#000000", await _bench.Text("$usercolor"));
        _bench.Args["color"] = "#112233";
        Assert.Equal("#112233 #112233", await _bench.Text("$usercolor $usertwitchcolor"));
    }

    [Fact]
    public async Task Active_people_come_from_every_platform()
    {
        _bench.Saw("Kick", "Kim", "5");
        _bench.Saw("YouTube", "Yan", "6");
        Assert.Equal("2", await _bench.Text("$streamchattercount"));
        Assert.Contains(await _bench.Text("$randomusername"), (string[])["Kim", "Yan"]);
        Assert.Contains(await _bench.Text("$randomuserurl"), (string[])["https://kick.com/Kim", "https://www.youtube.com/channel/6"]);
    }

    [Theory]
    [InlineData("twitch.adBreak")]
    [InlineData("twitch.pollCreated")]
    [InlineData("twitch.watchedChannelUpdate")]
    [InlineData("quotes.added")]
    [InlineData("donations.received")]
    public async Task Another_events_title_and_dates_are_not_the_streams_or_the_viewers(string type)
    {
        _bench.Args["eventType"] = type;
        foreach (var key in (string[])["title", "categoryName", "game", "channelTitle"]) _bench.Args[key] = "wrong";
        foreach (var key in (string[])["startedAt", "createdAt"]) _bench.Args[key] = "2026-03-04T05:00:00Z";
        _bench.Args["isLive"] = false;
        _bench.Twitch.Data[SourceTextQuery.Channel] = new() { ["channelTitle"] = "Mine", ["channelGame"] = "Go", ["Title"] = "Theirs", ["Game"] = "Chess" };
        _bench.Twitch.Data[SourceTextQuery.Stream] = new() { ["isLive"] = true, ["streamStartedAt"] = DateTimeOffset.Parse("2026-03-04T02:00:00Z") };
        Assert.Equal("Mine|Go|Theirs|Chess|3:06|True", await _bench.Text("$streamtitle|$streamgame|$userstreamtitle|$userstreamgame|$streamuptimetotal|$streamislive"));
    }

    [Fact]
    public async Task The_streams_own_event_has_the_newest_title_and_start()
    {
        _bench.Args["eventType"] = "twitch.streamUpdate";
        (_bench.Args["title"], _bench.Args["categoryName"], _bench.Args["categoryId"]) = ("New", "Go", "9");
        Assert.Equal("New Go 9", await _bench.Text("$streamtitle $streamgame $streamgameid"));
        _bench.Args["eventType"] = "twitch.streamOnline";
        _bench.Args["startedAt"] = "2026-03-04T05:05:00Z";
        Assert.Equal("0:01", await _bench.Text("$streamuptimetotal"));
        Assert.Empty(_bench.Twitch.Calls);
    }

    [Theory]
    [InlineData("$count(a1b22,[0-9]+)$", "2")]
    [InlineData("$count(aaaa,aa)$", "2")]
    [InlineData("$count(x,[)$", "$count(x,[)$")]
    [InlineData("$count(a.b.c,$arg1text)$", "2")]
    [InlineData("$datefrom(nonsense)$/$dateto(nonsense)$", "Invalid date/Invalid date")]
    [InlineData("$datefrom(2030-01-01)$/$dateto(2020-01-01)$", "That date is still to come/That date has passed")]
    public async Task Functions(string text, string expected)
    {
        _bench.Args["input0"] = ".";
        Assert.Equal(expected, await _bench.Text(text));
    }

    [Theory]
    [InlineData("$upper(%user% x)$", "ADA X")]
    [InlineData("$replace(%message%,a,b)$!", "$usernbme %user%!")]
    [InlineData("$length(ab)$$username", "2ada")]
    [InlineData("$upper(%message%)$", "$USERNAME %USER%")]
    [InlineData(@"\$upper(x)$ $upper(x", "$upper(x)$ $upper(x")]
    public async Task Cuebots_own_functions_work_when_the_streamer_adds_them_later(string text, string expected)
    {
        _bench.Args["message"] = "$username %user%";
        Assert.Equal(expected, await _bench.Text(text));
    }

    [Fact]
    public async Task A_bracket_after_an_own_counter_named_count_is_only_a_bracket()
    {
        using var fixture = new SourceFixture();
        fixture.Json["Counters"] = new System.Text.Json.Nodes.JsonObject
        {
            ["count"] = new System.Text.Json.Nodes.JsonObject { ["Name"] = "count", ["Amount"] = 2 },
        };
        using var profile = await fixture.ReadAsync();
        var result = new SourceTextConverter(profile).Convert("$count(today) $countdisplay");
        _bench.Globals.Set("count", "1234.5", false);
        Assert.Equal("1234.5(today) 1,234.5", await _bench.Text(result.Text, result.NeedsResolver));
    }

    [Fact]
    public async Task Every_name_that_is_filled_in_has_a_row_on_a_non_English_machine()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        _bench.Saw("Twitch", "Ada", "11");
        _bench.Quotes.Add("Hi");
        _bench.Watch.SetMany([new("twitch", "11", "ada", 725)]);
        _bench.Notes.Set("twitch", "11", "ada", "Gardener", "likes tea");
        foreach (var (key, value) in new Dictionary<string, object?>
        {
            ["message"] = "$username", ["inputCount"] = 3, ["input0"] = "@ada", ["input1"] = "1234", ["input2"] = "a|| |b",
            ["profileImageUrl"] = "pic", ["color"] = "red", ["isModerator"] = true, ["isSubscriber"] = true, ["isVip"] = false, ["cumulativeMonths"] = 8,
            ["durationMonths"] = 2, ["streakMonths"] = 3, ["tier"] = "2000", ["quoteDate"] = "2024-04-03", ["total"] = 7, ["cumulativeTotal"] = 16,
            ["amount"] = "1.25", ["formattedAmount"] = "€1.25", ["obsScene"] = "Scene", ["types"] = "a,b", ["commandName"] = "hug",
            ["targetFound"] = true, ["targetUserName"] = "bo", ["targetUser"] = "Bo", ["targetUserId"] = "222", ["targetProfileImageUrl"] = "portrait",
            ["isAutomatic"] = true, ["isAnonymous"] = false, ["isAchieved"] = true, ["gift.hasVisualEffect"] = false, ["visible"] = true, ["filterEnabled"] = false,
            ["emoteCount"] = 1, ["emoteNames"] = "Kappa", ["messageStripped"] = "plain", ["messageCheermotesStripped"] = "no bits", ["isSharedChat"] = true,
            ["sourceBroadcasterUserName"] = "friend", ["sourceBroadcasterId"] = "9",
            ["outcomeName"] = "Prize $username",
        }) _bench.Args[key] = value;
        _bench.Twitch.Data[SourceTextQuery.User] = new() { ["CreatedAt"] = "2026-03-01" };
        _bench.Twitch.Data[SourceTextQuery.Follow] = new() { ["IsFollowing"] = true, ["FollowedAt"] = "2025-03-04T05:06:07Z" };
        _bench.Twitch.Data[SourceTextQuery.Ads] = new() { ["snoozeCount"] = 2, ["adDuration"] = 60, ["nextAdAt"] = "2026-03-04T05:36:07Z" };
        _bench.Twitch.Data[SourceTextQuery.Channel] = new()
        {
            ["channelTitle"] = "Chess", ["channelGame"] = "Board", ["channelGameId"] = "12", ["channelTags"] = "news", ["Game"] = "Go", ["Title"] = "Hello",
        };
        _bench.Twitch.Data[SourceTextQuery.Stream] = new() { ["isLive"] = true, ["IsLive"] = true, ["viewerCount"] = 25, ["streamStartedAt"] = "2026-03-03T02:01:58Z" };
        _bench.Twitch.Data[SourceTextQuery.Followers] = new() { ["followerCount"] = 10 };
        _bench.Twitch.Data[SourceTextQuery.Subscribers] = new() { ["subscriberCount"] = 4, ["subPoints"] = 6 };
        _bench.YouTube.Data[SourceTextQuery.Stream] = new() { ["broadcastId"] = "yt1" };
        var expected = new Dictionary<string, string>
        {
            ["lookupusername"] = "bo", ["lookupdisplayname"] = "Bo", ["lookupid"] = "222", ["lookupavatarurl"] = "portrait",
            ["outcomename"] = "Prize $username",
            ["lookupsuccess"] = "True", ["amountnumberdigits"] = "100", ["streamcurrentscene"] = "Scene",
            ["useraccountage"] = "3 days", ["userinchat"] = "True", ["userlastseenage"] = "<1 day",
            ["adnextduration"] = "60", ["adsnoozecount"] = "2", ["twitchadsnoozecount"] = "2", ["twitchadnextduration"] = "60",
            ["subsgiftedlifetimeamount"] = "16",
            ["date"] = "03/04/2026", ["dateday"] = "04", ["datemonth"] = "03", ["datemonthname"] = "March",
            ["datetime"] = "03/04/2026 05:06", ["dateyear"] = "2026", ["dayoftheweek"] = "Wednesday", ["dayoftheweekname"] = "Wednesday",
            ["time"] = "05:06", ["timedigits"] = "0506", ["timehour"] = "05", ["timeminute"] = "06", ["timesecond"] = "07",
            ["allargs"] = "@ada 1234 a|| |b", ["argcount"] = "3", ["argdelimitedcount"] = "3", ["message"] = "$username",
            ["donationamount"] = "€1.25", ["donationamountnumberdigits"] = "125",
            ["quotedatetime"] = "04/03/2024", ["quotetotal"] = "1", ["quoterandom"] = "Quote #1: \"Hi\" [03/04/2026]", ["quotelatest"] = "Quote #1: \"Hi\" [03/04/2026]",
            ["streamingplatform"] = "Twitch", ["streamchattercount"] = "1", ["streamfollowercount"] = "10", ["streamgame"] = "Board",
            ["streamgamename"] = "Board", ["streamgameid"] = "12", ["streamislive"] = "True", ["streamstartdate"] = "03/03/2026",
            ["streamstartdatetime"] = "03/03/2026 02:01", ["streamstarttime"] = "02:01", ["streamsubscribercount"] = "4",
            ["streamsubscriberpoints"] = "6", ["streamtitle"] = "Chess", ["streamtwitchtags"] = "news", ["streamuptimehours"] = "27",
            ["streamuptimeminutes"] = "04", ["streamuptimeseconds"] = "09", ["streamuptimetotal"] = "27:04", ["streamviewercount"] = "25",
            ["subsgiftedamount"] = "7", ["twitchsubcount"] = "4", ["twitchsubpoints"] = "6",
            ["useraccountdate"] = "03/01/2026", ["useraccountdays"] = "3", ["useravatar"] = "pic", ["usercolor"] = "red",
            ["userfollowage"] = "1 year", ["userfollowdate"] = "03/04/2025", ["userfollowdays"] = "365", ["userfollowmonths"] = "13",
            ["userid"] = "11", ["usertitle"] = "Gardener", ["userfollowyears"] = "1", ["userisfollower"] = "True", ["userismod"] = "True", ["userissubscriber"] = "True",
            ["userisvip"] = "False", ["userkickid"] = "$userkickid", ["userlastseendate"] = "03/04/2026", ["userlastseendays"] = "0",
            ["userlastseenprecise"] = "03/04/2026 05:06:07", ["userstreamgame"] = "Go", ["userstreamgamename"] = "Go",
            ["userstreamislive"] = "True", ["userstreamtitle"] = "Hello", ["usersubdurationmonths"] = "2", ["usersubmonths"] = "8",
            ["usersubplan"] = "Tier 2", ["usersubstreak"] = "3", ["usersubtier"] = "Tier 2", ["usertotalchatmessagessent"] = "1",
            ["adisautomatic"] = "True", ["isanonymous"] = "False", ["goalachieved"] = "True", ["gifthasvisualeffect"] = "False",
            ["adnexttime"] = "05:36", ["twitchadnexttime"] = "05:36", ["adnextminutes"] = "30", ["twitchadnextminutes"] = "30",
            ["messageemotecount"] = "1", ["messageemotes"] = "Kappa", ["messagenoemotes"] = "plain", ["messagenocheermotes"] = "no bits",
            ["messageissharedchat"] = "true", ["messageinmychannel"] = "false", ["messagesourcechannel"] = "friend", ["messagesourcechannelid"] = "9",
            ["obssourcevisible"] = "True", ["obsfiltervisible"] = "False", ["suspicioususertypes"] = "a, b", ["commandname"] = "hug", ["streamyoutubeid"] = "yt1",
            ["gamequeuetotal"] = "0", ["usergamequeueposition"] = "not in the queue",
            ["usertime"] = "12 Hours & 5 Mins", ["userhours"] = "12", ["usermins"] = "5", ["userisregular"] = "False",
            ["usertwitchcolor"] = "red", ["usertwitchid"] = "11", ["userurl"] = "https://www.twitch.tv/ada", ["useryoutubeid"] = "$useryoutubeid",
        };
        Assert.Equal(TextCodes.Runtime.Concat(TextCodes.Clock).Order(), expected.Keys.Order());
        foreach (var (name, value) in expected)
        {
            var converted = new SourceTextConverter().Convert("$" + name);
            Assert.True(converted.NeedsResolver, name);
            Assert.Equal(name + "=" + value, name + "=" + await _bench.Text(converted.Text));
        }
    }

    [Fact]
    public void Everything_the_report_promises_has_an_answer_and_the_lists_do_not_overlap()
    {
        string[][] lists = [[.. TextCodes.Variables.Keys], [.. TextCodes.Clock], [.. TextCodes.Runtime], [.. TextCodes.Missing], [.. TextCodes.Events]];
        Assert.Equal(lists.Sum(l => l.Length), lists.SelectMany(l => l).Distinct().Count());
        Assert.Equal((94, 13, 108, 211, 44), (lists[0].Length, lists[1].Length, lists[2].Length, lists[3].Length, lists[4].Length));
    }
}
