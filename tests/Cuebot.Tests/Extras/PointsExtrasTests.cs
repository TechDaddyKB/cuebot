using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Extras;

/// <summary>Extra amounts for groups while watching, and how recently someone has to have chatted.</summary>
public sealed class PointsExtrasTests : IDisposable
{
    private readonly AppLog _log = new();
    private readonly EventBus _bus;
    private readonly TestClock _clock = new();
    private readonly UserVariables _vars;
    private readonly UserRegistry _users;
    private readonly GroupStore _groups;
    private readonly Followers _source = new();
    private readonly ViewerStatusCache _status;
    private readonly PointsService _points;

    private readonly Xunit.Abstractions.ITestOutputHelper _output;

    public PointsExtrasTests(Xunit.Abstractions.ITestOutputHelper output)
    {
        _output = output;
        _bus = new EventBus(_log);
        _vars = new UserVariables(null, _log, _clock);
        _users = new UserRegistry(null, _bus, _log, _clock);
        _groups = new GroupStore(null, _log);
        _status = new ViewerStatusCache([_source], time: _clock);
        _points = new PointsService(_vars, null, _bus, _log, _users, [], _clock, _groups, status: () => _status);
        _points.UpdateSettings(s => { s.OnlyWhileLive = false; s.MessageAmount = 0; s.PresentAmount = 10; });
    }

    public void Dispose()
    {
        _points.Dispose();
        _users.Dispose();
        _status.Dispose();
        _vars.Dispose();
        _log.Dispose();
    }

    private sealed class Followers : IViewerStatusSource
    {
        public string Platform => "Twitch";
        public HashSet<string> Ids { get; } = [];
        public int Calls;
        public Task<bool> IsFollowerAsync(string userId, CancellationToken ct)
        {
            Interlocked.Increment(ref Calls);
            return userId == "broken" ? throw new InvalidOperationException("no scope") : Task.FromResult(Ids.Contains(userId));
        }
        public Task<int> SubTierAsync(string userId, CancellationToken ct) => Task.FromResult(0);
    }

    private void Say(string id, ChatRoles roles = ChatRoles.None, string platform = "Twitch") =>
        _bus.Publish(Chat.Message("hi", "v" + id, id, platform, roles));

    private async Task PayAsync()
    {
        _points.Tick(_clock.Now);   // arms the first payout
        _clock.Advance(60);
        _points.Tick(_clock.Now);
        await _points.LookupsDone;
    }

    private long Balance(string id, string platform = "Twitch") => _points.Get(platform, id);

    [Fact]
    public async Task Only_the_highest_matching_extra_is_added_and_never_multiplied()
    {
        _points.UpdateSettings(s =>
        {
            s.GroupExtras = new() { ["regulars"] = 2, ["@Subscribers"] = 5, ["@Moderators"] = 3 };
            s.SubscriberMultiplier = 2;
        });
        _groups.AddUser("Regulars", "Twitch", "2", "v2", createGroup: true);
        _groups.AddUser("Regulars", "Twitch", "3", "v3");
        Say("1");
        Say("2");
        Say("3", ChatRoles.Subscriber | ChatRoles.Moderator);
        Say("4", ChatRoles.Broadcaster);
        await PayAsync();
        Assert.Equal((10L, 12L, 25L, 13L), (Balance("1"), Balance("2"), Balance("3"), Balance("4")));
    }

    [Fact]
    public async Task Members_of_a_left_out_group_earn_nothing_by_themselves()
    {
        _groups.AddUser("Quiet", "Twitch", "2", "v2", createGroup: true);
        _points.UpdateSettings(s => s.MessageAmount = 1);
        Assert.DoesNotContain("ignoredGroups", System.Text.Json.JsonSerializer.Serialize(_points.Settings, Cuebot.Core.Storage.Json.Options), StringComparison.OrdinalIgnoreCase);   // files of before stay the same
        _points.UpdateSettings(s => s.IgnoredGroups = ["quiet"]);
        Say("1");
        Say("2");
        await PayAsync();
        Assert.Equal((11L, 0L), (Balance("1"), Balance("2")));
        _points.Add("Twitch", "2", "v2", 5);   // by hand still works
        Assert.Equal(["1"], _points.Leaderboard().Select(e => e.UserId));
        Assert.Equal(0, _points.Rank("Twitch", "2"));
        // A viewer can still spend their own balance in a game.
        Assert.True(_points.TrySpend("Twitch", "2", "v2", 3, out var left));
        Assert.Equal(2, left);
        Assert.False(_points.TrySpend("Twitch", "2", "v2", 3, out _));
        _points.UpdateSettings(s => s.IgnoredGroups = null);
        Assert.Equal(2, _points.Leaderboard().Count);
    }

    [Fact]
    public async Task Nothing_is_earned_while_an_import_writes()
    {
        _points.UpdateSettings(s => s.MessageAmount = 1);
        using (_points.HoldEarning([_points.Settings.VariableName]))
        {
            Say("1");
            await PayAsync();
            Assert.Equal(0, Balance("1"));
        }
        await PayAsync();
        Assert.InRange(Balance("1"), 10, 21);
    }

    [Fact]
    public async Task Extras_can_be_all_that_watching_pays_and_do_not_touch_other_earning()
    {
        _points.UpdateSettings(s => { s.PresentAmount = 0; s.MessageAmount = 1; s.GroupExtras = new() { ["@VIPs"] = 4 }; });
        Say("1");
        Say("2", ChatRoles.Vip);
        await PayAsync();
        Assert.Equal((1L, 5L), (Balance("1"), Balance("2")));
    }

    [Fact]
    public async Task Followers_are_looked_up_before_their_payout_and_paid_once()
    {
        _points.UpdateSettings(s => s.GroupExtras = new() { ["@Followers"] = 5, ["@Subscribers"] = 8 });
        _source.Ids.Add("1");
        Say("1");
        Say("2");
        Say("3", ChatRoles.Subscriber);   // the higher extra is known already, so nobody is asked
        Say("broken");
        Say("k", platform: "Kick");       // Kick cannot be asked
        var changes = new List<PointsChange>();
        _points.Changed += c => { lock (changes) changes.Add(c); };
        await PayAsync();
        Assert.Equal((15L, 10L, 18L, 10L, 10L), (Balance("1"), Balance("2"), Balance("3"), Balance("broken"), Balance("k", "Kick")));
        Assert.Equal((5, 3), (changes.Count, _source.Calls));
    }

    [Fact]
    public async Task A_group_you_made_with_a_built_in_name_keeps_its_meaning()
    {
        _points.UpdateSettings(s => s.GroupExtras = new() { ["@VIPs"] = 5 });
        _groups.AddUser("@VIPs", "Twitch", "1", "v1", createGroup: true);
        Say("1");
        Say("2", ChatRoles.Vip);
        await PayAsync();
        Assert.Equal((15L, 10L), (Balance("1"), Balance("2")));
    }

    [Theory]
    [InlineData(0, true, true)]
    [InlineData(3, true, false)]
    [InlineData(20, true, true)]
    public async Task Watching_pays_who_chatted_recently_enough_for_this_currency(int minutes, bool first, bool second)
    {
        _points.UpdateSettings(s => s.ActiveMinutes = minutes);
        Say("2");
        _clock.Advance(5 * 60);
        Say("1");
        await PayAsync();
        Assert.Equal((first ? 10L : 0, second ? 10L : 0), (Balance("1"), Balance("2")));
    }

    [Fact]
    public async Task A_longer_time_reaches_further_back_than_the_users_page()
    {
        _points.UpdateSettings(s => s.ActiveMinutes = 60);
        _points.AddCurrency("gems");
        _points.UpdateCurrency("gems", c => { c.OnlyWhileLive = false; c.MessageAmount = 0; });
        Say("1");
        _clock.Advance(30 * 60);
        await PayAsync();
        Assert.Equal((10L, 0L), (Balance("1"), _points.Get("Twitch", "1", "gems")));
    }

    [Fact]
    public async Task A_large_extra_stops_at_the_cap_instead_of_wrapping_to_zero()
    {
        _points.UpdateSettings(s => { s.MaxBalance = 100; s.GroupExtras = new() { ["@VIPs"] = long.MaxValue }; });
        Say("1", ChatRoles.Vip);
        _points.Set("Twitch", "1", "v1", 50);
        await PayAsync();
        Assert.Equal(100, Balance("1"));
    }

    [Fact]
    public async Task Removed_groups_and_offline_viewers_stop_getting_extras()
    {
        _points.UpdateSettings(s => s.GroupExtras = new() { ["team"] = 5 });
        _groups.AddUser("team", "Twitch", "1", "v1", createGroup: true);
        Say("1");
        await PayAsync();
        Assert.Equal(15, Balance("1"));
        _groups.Remove("team");
        await PayAsync();
        Assert.Equal(25, Balance("1"));
        _points.UpdateSettings(s => s.OnlyWhileLive = true);
        await PayAsync();
        Assert.Equal(25, Balance("1"));
    }

    [Fact]
    public void Measure_a_tick_with_a_hundred_thousand_active_viewers()
    {
        if (Environment.GetEnvironmentVariable("CUEBOT_POINTS_BENCHMARK") != "1") return;
        _points.UpdateSettings(s =>
        {
            s.Ranks = [new("New", 0), new("Gold", 100)];
            s.GroupExtras = new() { ["@VIPs"] = 4 };
        });
        for (var i = 1; i <= 100_000; i++) Say(i.ToString(System.Globalization.CultureInfo.InvariantCulture), ChatRoles.Vip);
        _points.Tick(_clock.Now);
        _clock.Advance(60);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        _points.Tick(_clock.Now);
        _output.WriteLine($"Tick: {timer.Elapsed.TotalMilliseconds:F1} ms");
        Assert.Equal(14, Balance("100000"));
        timer.Restart();
        Assert.Equal(1, _points.Rank("twitch", "50000"));
        _output.WriteLine($"Place: {timer.Elapsed.TotalMilliseconds:F1} ms");
        timer.Restart();
        for (var i = 0; i < 10000; i++) _points.GetRank("twitch", "50000");
        _output.WriteLine($"10,000 named ranks: {timer.Elapsed.TotalMilliseconds:F1} ms");
    }

    [Fact]
    public async Task Extras_have_names_and_amounts_above_zero()
    {
        _points.UpdateSettings(s => s.GroupExtras = new() { [" "] = 5, ["a"] = 0, ["b"] = -3, [" c "] = 4 });
        Assert.Equal(("c", 4L), (Assert.Single(_points.Settings.GroupExtras!).Key, _points.Settings.GroupExtras!["c"]));
        await PayAsync();
    }
}
