using System.Globalization;
using System.Text.Json;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Chat;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Quotes;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Tests.Variables;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class SourceTextRunTests : IDisposable
{
    private const string Viewer = "$targetuser %user% $randomnumber100 ~secret~ $math(3)$ $count(xx,x)$";
    private readonly AppLog _log = new();
    private readonly ProfileService _profile;
    private readonly GlobalVariables _globals;
    private readonly UserRegistry _users;
    private readonly UserVariables _variables;
    private readonly QuoteStore _quotes;
    private readonly ChatHub _chat;
    private readonly PointsService _points;
    private readonly ActionEngine _engine;
    private readonly Provider _provider = new();
    private readonly ActionRunContext _context;
    private int _created;

    private sealed class Adapter : IChatEventAdapter
    {
        public string Platform => "Twitch";
        public ChatMessage? ToChatMessage(BotEvent e) => e.Type == "fake" ? new(Platform, "1", "Ada", "11", Viewer, e.Time) : null;
        public FeedItem? ToFeedItem(BotEvent e) => null;
    }

    private sealed class Provider : ISourceTextProvider
    {
        public string Platform => "Twitch";
        public List<(SourceTextQuery Query, string User)> Calls { get; } = [];
        public Task<IReadOnlyDictionary<string, object?>> ReadAsync(SourceTextQuery query, string user, CancellationToken ct)
        {
            Assert.True(ct.CanBeCanceled);
            Calls.Add((query, user));
            if (query == SourceTextQuery.Followers) throw new InvalidOperationException();
            Dictionary<string, object?> values = query switch
            {
                SourceTextQuery.Accounts => new() { ["broadcastUserName"] = "host" },
                SourceTextQuery.User => new() { ["userName"] = "lee", ["userId"] = "88", ["user"] = "Lee" },
                SourceTextQuery.Channel when user == "" => new() { ["channelTitle"] = Viewer, ["channelGame"] = "Chess" },
                SourceTextQuery.Channel => new() { ["Game"] = "Go" },
                _ => [],
            };
            return Task.FromResult<IReadOnlyDictionary<string, object?>>(values);
        }
    }

    public SourceTextRunTests()
    {
        var env = TestEnv.Create();
        var bus = new EventBus(_log);
        _profile = new(null, _log);
        _globals = new(null, _log, env);
        _globals.Set("secret", "never", false);
        _chat = new(bus, _log, [new Adapter()], []);
        _users = new(null, bus, _log, env.Clock);
        bus.Publish(new BotEvent("fake"));
        _variables = new(null, _log, env.Clock);
        _points = new(_variables, null, bus, _log);
        _points.AddCurrency("Coins");
        _points.UpdateCurrency("Coins", c => c.Thresholds = [500, 2000]);
        _points.Set("Twitch", "11", "ada", 1234, "Coins");
        _quotes = new(null, _log, time: env.Clock);
        _quotes.Add(Viewer);
        var registry = new Registry([new SetArgumentSubAction(), new RunActionSubAction(_profile)], []);
        _engine = new(bus, _profile, registry, _globals, _log, textServices: () =>
        {
            _created++;
            return new(_users, _points, _quotes, _chat, Providers: [_provider]);
        });
        _context = new(new() { SourceText = true }, new(StringComparer.OrdinalIgnoreCase)
        {
            ["cumulativeTotal"] = 16, ["snoozeCount"] = 2, ["adDuration"] = 60,
            ["user"] = "Ada", ["userName"] = "ada", ["userId"] = "11", ["platform"] = "Twitch", ["message"] = Viewer,
            ["inputCount"] = 3, ["input0"] = "@ada", ["input1"] = "1234", ["input2"] = "a|| |b",
            ["profileImageUrl"] = "pic", ["color"] = "red", ["createdAt"] = "2026-03-01", ["followedAt"] = "2025-03-04T05:06:07Z",
            ["isModerator"] = true, ["isSubscriber"] = false, ["isVip"] = true, ["cumulativeMonths"] = 8, ["monthsSubscribed"] = 6,
            ["durationMonths"] = 2, ["streakMonths"] = 3, ["tier"] = "2000", ["game"] = "Go", ["title"] = "Hello",
            ["isLive"] = true, ["channelTitle"] = "Chess", ["categoryName"] = "Board", ["categoryId"] = "12", ["channelTags"] = "news",
            ["viewerCount"] = 25, ["followerCount"] = 10, ["subscriberCount"] = 4, ["subPoints"] = 6, ["quoteDate"] = "2024-04-03",
            ["streamStartedAt"] = "2026-03-03T02:01:58Z", ["total"] = 7, ["amount"] = "1.25", ["formattedAmount"] = "€1.25",
        }, _engine, _globals, _log, 0);
    }

    public void Dispose()
    {
        _engine.Dispose();
        _quotes.Dispose();
        _points.Dispose();
        _variables.Dispose();
        _users.Dispose();
        _chat.Dispose();
        _globals.Dispose();
        _profile.Dispose();
    }

    [Fact]
    public void Every_direct_binding_gets_its_own_variable_and_values_stay_literal()
    {
        var converter = new SourceTextConverter();
        foreach (var (name, key) in TextCodes.Variables)
        {
            var converted = converter.Convert("$" + name);
            Assert.Equal("%" + key + "%", converted.Text);
            Assert.False(converted.NeedsResolver);
            if (key != "crlf") _context.Args[key] = Viewer;
            Assert.Equal(key == "crlf" ? "\r\n" : Viewer, _context.Resolve(converted.Text));
        }
    }

    [Fact]
    public void All_runtime_names_have_a_test_row_on_a_non_English_machine()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
        _context.Args["targetFound"] = true;
        _context.Args["targetUserName"] = "bo";
        _context.Args["targetUser"] = "Bo";
        _context.Args["targetUserId"] = "222";
        _context.Args["targetProfileImageUrl"] = "portrait";
        _context.Args["obsScene"] = "Scene";
        var expected = new Dictionary<string, string>
        {
            ["lookupusername"] = "bo", ["lookupdisplayname"] = "Bo", ["lookupid"] = "222", ["lookupavatarurl"] = "portrait",
            ["lookupsuccess"] = "true", ["amountnumberdigits"] = "100", ["streamcurrentscene"] = "Scene",
            ["useraccountage"] = "3 days, 5 hours, 6 minutes, 7 seconds", ["userinchat"] = "true", ["userlastseenage"] = "0 seconds",
            ["adnextduration"] = "60", ["adsnoozecount"] = "2", ["twitchadsnoozecount"] = "2", ["twitchadnextduration"] = "60",
            ["subsgiftedlifetimeamount"] = "16",
            ["date"] = "03/04/2026", ["dateday"] = "04", ["datemonth"] = "03", ["datemonthname"] = "March",
            ["datetime"] = "03/04/2026 05:06", ["dateyear"] = "2026", ["dayoftheweek"] = "Wednesday", ["dayoftheweekname"] = "Wednesday",
            ["time"] = "05:06", ["timedigits"] = "0506", ["timehour"] = "05", ["timeminute"] = "06", ["timesecond"] = "07",
            ["allargs"] = "@ada 1234 a|| |b", ["argcount"] = "3", ["argdelimitedcount"] = "3", ["message"] = Viewer,
            ["lastmessage"] = Viewer, ["donationamount"] = "€1.25", ["donationamountnumberdigits"] = "125",
            ["quotedatetime"] = "04/03/2024", ["quotetotal"] = "1", ["quoterandom"] = Viewer, ["quotelatest"] = Viewer,
            ["streamingplatform"] = "Twitch", ["streamchattercount"] = "1", ["streamfollowercount"] = "10", ["streamgame"] = "Board",
            ["streamgamename"] = "Board", ["streamgameid"] = "12", ["streamislive"] = "true", ["streamstartdate"] = "03/03/2026",
            ["streamstartdatetime"] = "03/03/2026 02:01", ["streamstarttime"] = "02:01", ["streamsubscribercount"] = "4",
            ["streamsubscriberpoints"] = "6", ["streamtitle"] = "Chess", ["streamtwitchtags"] = "news", ["streamuptimehours"] = "27",
            ["streamuptimeminutes"] = "04", ["streamuptimeseconds"] = "09", ["streamuptimetotal"] = "27:04", ["streamviewercount"] = "25",
            ["subsgiftedamount"] = "7", ["twitchsubcount"] = "4", ["twitchsubpoints"] = "6",
            ["useraccountdate"] = "03/01/2026", ["useraccountdays"] = "3", ["useravatar"] = "pic", ["usercolor"] = "red",
            ["userfollowage"] = "1 year", ["userfollowdate"] = "03/04/2025", ["userfollowdays"] = "365", ["userfollowmonths"] = "12",
            ["userfollowyears"] = "1", ["userisfollower"] = "true", ["userismod"] = "true", ["userissubscriber"] = "false",
            ["userisvip"] = "true", ["userkickid"] = "$userkickid", ["userlastseendate"] = "03/04/2026", ["userlastseendays"] = "0",
            ["userlastseenprecise"] = "03/04/2026 05:06:07", ["userstreamgame"] = "Go", ["userstreamgamename"] = "Go",
            ["userstreamislive"] = "true", ["userstreamtitle"] = "Hello", ["usersubdurationmonths"] = "2", ["usersubmonths"] = "8",
            ["usersubplan"] = "Tier 2", ["usersubstreak"] = "3", ["usersubtier"] = "Tier 2", ["usertotalchatmessagessent"] = "1",
            ["usertwitchcolor"] = "red", ["usertwitchid"] = "11", ["userurl"] = "https://www.twitch.tv/ada", ["useryoutubeid"] = "$useryoutubeid",
        };
        Assert.Equal(TextCodes.Runtime.Concat(TextCodes.Clock).Order(), expected.Keys.Order());
        foreach (var (name, value) in expected)
        {
            var converted = new SourceTextConverter().Convert("$" + name);
            Assert.True(converted.NeedsResolver, name);
            Assert.Equal(name + "=" + value, name + "=" + _context.Resolve(converted.Text));
        }
    }

    [Theory]
    [InlineData("$arg1text/$arg2numberdisplay/$arg2:99text/$arg4:9text", "@ada/1,234/1234 a|| |b/")]
    [InlineData("$argdelimited2text/$argdelimited3text/$arg4text/$arg3:1text", "/b/$arg4text/$arg3:1text")]
    [InlineData("$randomnumber5:5/$randomnumber0/$unicode937/$unicode65x", "5/1/Ω/Ax")]
    [InlineData("$targetusername/$targetuserdisplayname/$arg1username/$arg2username", "Ada/Ada/Ada/$arg2username")]
    [InlineData("$randomusername/$randomuserdisplayname/$randomsubscriberusername", "Ada/Ada/$randomsubscriberusername")]
    [InlineData("$usercoins/$usercoinsdisplay/$usercoinsposition/$usercoinsnext/$usercoinsnextdisplay", "1234/1,234/1/2000/2,000")]
    [InlineData("$usercoinsrank/$usercoinsnextrank/$top10coins", "$usercoinsrank/$usercoinsnextrank/1. ada (1,234)")]
    [InlineData("$count(aaaa,aa)$ $urldecode(a%20b+c)$", "2 a b c")]
    [InlineData("$datefrom(2025-03-04 05:06:07)$ / $dateto(2026-03-05 05:06:07)$", "1 year / 1 day")]
    [InlineData("$datefrom(2031-12-01)$ $dateto(bad)$", "$datefrom(2031-12-01)$ $dateto(bad)$")]
    [InlineData("$math(+2*$arg2text+0.5)$/$math(randomrange(3,4))$", "2468.5/3")]
    [InlineData("$math(1/0)$ $math(System.Exit(0))$", "0 0")]
    [InlineData("$quote1", Viewer)]
    public void Families(string text, string expected) => Assert.Equal(expected, _context.Resolve(text));

    [Fact]
    public void The_original_punctuation_stays_literal_even_next_to_a_generated_variable()
    {
        var source = @"\$username $$username %user% %$username% ~secret~ $math(2)$ $parse(secret)$ $targetusername";
        var result = new SourceTextConverter().Convert(source);
        Assert.Equal(@"\ada $ada %user% %ada% ~secret~ $math(2)$ $parse(secret)$ Ada", _context.Resolve(result.Text));
        Assert.Equal("0", _context.Resolve("$count($message,~secret~)$"));
    }

    [Fact]
    public void A_variable_can_supply_a_number_but_no_part_of_a_formula()
    {
        _context.Args["input0"] = "1+7";
        Assert.Equal("0", _context.Resolve("$math(2*$arg1text)$"));
        _context.Args["input0"] = "99)$ $randomnumber1";
        Assert.Equal("0", _context.Resolve("$math(2*$arg1text)$"));
        _globals.Set("note", Viewer, false);
        Assert.Equal(Viewer, _context.Resolve("~note~"));
        Assert.Equal("$targetuser %user%", _context.Resolve("$urldecode(%24targetuser+%25user%25)$"));
    }

    [Fact]
    public void One_draw_per_field_and_bounded_work()
    {
        var pair = _context.Resolve("$randomnumber100000:$randomnumber100000").Split(':');
        Assert.Equal(pair[0], pair[1]);
        Assert.NotEqual(pair[0], _context.Resolve("$randomnumber100000"));
        Assert.Throws<InvalidOperationException>(() => _context.Resolve("$message" + new string('x', 65536)));
        Assert.Equal("0", _context.Resolve("$math(" + new string('1', 1100) + ")$"));
    }

    [Fact]
    public void A_preset_target_wins_and_only_target_falls_back()
    {
        _context.Args["input0"] = "nobody";
        Assert.Equal("ada/$arg1username", _context.Resolve("$targetusername/$arg1username"));
        _context.Args["targetUserName"] = "eve";
        Assert.Equal("eve", _context.Resolve("$targetusername"));
        _context.Args["targetFound"] = false;
        Assert.Equal("/false", _context.Resolve("$lookupusername/$lookupsuccess"));
        _context.Args["hasNoTarget"] = true;
        Assert.Equal("$targetusername", _context.Resolve("$targetusername"));
        _context.Args["isLive"] = false;
        Assert.Equal("$streamuptimetotal", _context.Resolve("$streamuptimetotal"));
    }

    private static SubActionDefinition Set(string name, string value) =>
        new() { Type = "core.setArgument", Parameters = { ["name"] = name, ["value"] = value } };

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task Nested_runs_use_their_own_marker_and_cannot_expand_viewer_data(bool parent, bool child)
    {
        _profile.Profile.Actions.Add(new() { Name = "child", SourceText = child, SubActions = [Set("answer", "%passed%/$randomnumber1/$count(xx,x)$")] });
        _profile.NotifyChanged();
        var action = new ActionDefinition
        {
            SourceText = parent, SubActions = [Set("saved", parent ? "$message" : "%message%"),
                new() { Type = "core.runAction", Parameters = { ["action"] = "child", ["arguments"] = "passed=%saved%" } }],
        };
        string? answer = null;
        _engine.RunCompleted += run => { if (run.ActionName == "child") answer = run.Arguments?["answer"] as string; };
        Assert.True(await _engine.RunAsync(action, _context.Args));
        Assert.Equal(Viewer + (child ? "/1/2" : "/$randomnumber1/$count(xx,x)$"), answer);
    }

    [Fact]
    public async Task Platform_events_without_chat_arguments_can_read_their_own_channel()
    {
        var action = new ActionDefinition
        {
            SourceText = true, ConcurrentSubActions = true,
            SubActions = [Set("a", "$streamtitle/$streamingplatform/$arg1text"), Set("b", "$streamgame/$top10coins/$randomusername")],
        };
        IReadOnlyDictionary<string, object?>? final = null;
        _engine.RunCompleted += run => final = run.Arguments;
        Assert.True(await _engine.RunAsync(action, new Dictionary<string, object?> { ["eventType"] = "twitch.raid", ["input0"] = Viewer }));
        Assert.Equal(Viewer + "/Twitch/" + Viewer, final!["a"]);
        Assert.Equal("Chess/1. ada (1,234)/Ada", final["b"]);
        Assert.Single(_provider.Calls);
    }

    [Fact]
    public async Task Provider_requests_are_lazy_shared_and_do_not_write_arguments()
    {
        var action = new ActionDefinition { SourceText = true, SubActions = [Set("saved", "$message")] };
        var args = new Dictionary<string, object?> { ["platform"] = "Twitch", ["input0"] = "@lee", ["inputCount"] = 1, ["message"] = "$streamtitle" };
        Assert.True(await _engine.RunAsync(action, args));
        Assert.Empty(_provider.Calls);
        action.SubActions.Add(Set("more", "$streamtitle/$streamgame/$targetusername/$targetuserstreamgame/$streamerusername"));
        action.SubActions.Add(Set("again", "$streamtitle/$streamfollowercount/$latestfollowerusername"));
        IReadOnlyDictionary<string, object?>? final = null;
        _engine.RunCompleted += run => final = run.Arguments;
        Assert.True(await _engine.RunAsync(action, args));
        Assert.Equal(Viewer + "/Chess/lee/Go/host", final!["more"]);
        Assert.Equal(Viewer + "/$streamfollowercount/$latestfollowerusername", final["again"]);
        Assert.False(final.ContainsKey("channelTitle"));
        Assert.Equal(5, _provider.Calls.Count);
        Assert.Equal(_provider.Calls.Distinct(), _provider.Calls);
    }

    [Fact]
    public void Unmarked_text_adds_no_allocations_to_native_resolution()
    {
        var plain = _engine.CreateDetachedContext("native", _context.Args);
        const string text = "Hi %user%, $randomnumber1";
        long Bytes(bool direct)
        {
            var start = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1000; i++)
                _ = direct ? VariableResolver.Resolve(text, plain.Args, _globals.Get) : plain.Resolve(text);
            return GC.GetAllocatedBytesForCurrentThread() - start;
        }
        Bytes(true);
        Bytes(false);
        Assert.Equal(Bytes(true), Bytes(false));
    }

    [Fact]
    public async Task Default_skips_the_resolver_entirely_and_keeps_saved_files_unchanged()
    {
        var action = new ActionDefinition { SubActions = [Set("answer", "$streamtitle $count(xx,x)$")] };
        Assert.DoesNotContain("SourceText", JsonSerializer.Serialize(action), StringComparison.Ordinal);
        var hash = ActionDefinitionHash.Of(action);
        var before = _created;
        Assert.True(await _engine.RunAsync(action));
        action.SourceText = false;
        Assert.True(await _engine.RunAsync(action));
        Assert.Equal(before, _created);
        Assert.Empty(_provider.Calls);
        Assert.Equal(hash, ActionDefinitionHash.Of(action));
        action.SourceText = true;
        Assert.NotEqual(hash, ActionDefinitionHash.Of(action));
    }
}
