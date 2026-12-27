using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Points;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Variables;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Users.WatchTime;

/// <summary>Regulars as a group, and the steps and trigger.</summary>
public sealed class WatchTimeUseTests : IDisposable
{
    private readonly WatchTimeHarness _h = new(settings: s => s.RegularHours = 1);
    private static readonly Dictionary<string, object?> Ann = new() { ["platform"] = "Twitch", ["userId"] = "1", ["user"] = "Ann", ["userName"] = "ann" };

    public WatchTimeUseTests() => _h.Watch.SetMany([new("twitch", "1", "ann", 725), new("twitch", "2", "bob", 59)]);
    public void Dispose() => _h.Dispose();

    private Task<SubActionHarness.Result> Run(ISubActionHandler step, Dictionary<string, string> p, Dictionary<string, object?>? args = null) =>
        SubActionHarness.RunAsync(step, p, args ?? Ann);

    // ---- commands ----

    /// <summary>Which of the two viewers may use a command that is the broadcaster's otherwise.</summary>
    private object?[] Allowed(Action<CommandDefinition> set)
    {
        var store = new CommandStore(null, _h.Log);
        var command = new CommandDefinition { Name = "play", Commands = ["!play"], MinimumRole = ChatPermission.Broadcaster };
        set(command);
        store.Save(command);
        var used = new EventRecorder(_h.Bus, "command.triggered");
        using var service = new CommandService(store, _h.Groups, _h.Bus, _h.Log, _h.Clock, watch: _h.Watch);
        foreach (var id in new[] { "1", "2" }) _h.Bus.Publish(Tests.Commands.Chat.Message("!play", "x", id));
        return used.Events.Select(e => e.Args["userId"]).ToArray();
    }

    [Fact]
    public void A_command_can_be_for_regulars_or_keep_them_out()
    {
        Assert.Equal(["1"], Allowed(c => c.AllowedGroups = ["@Regulars"]));
        Assert.Equal(["2"], Allowed(c => (c.MinimumRole, c.DeniedGroups) = (ChatPermission.Everyone, ["@regulars"])));
        Assert.Contains("@Regulars", BuiltInGroups.All);
    }

    [Fact]
    public void An_own_group_with_that_name_keeps_its_meaning()
    {
        _h.Groups.AddUser("@Regulars", "Twitch", "2", "bob", createGroup: true);
        Assert.Equal(["2"], Allowed(c => c.AllowedGroups = ["@Regulars"]));
        Assert.Equal((false, true), (Passes("1"), Passes("2")));
    }

    [Fact]
    public void A_regular_has_no_other_role()
    {
        foreach (var group in new[] { "@Moderators", "@VIPs", "@Subscribers" }) Assert.Empty(Allowed(c => c.AllowedGroups = [group]));
        Assert.Empty(Allowed(c => c.MinimumRole = ChatPermission.Moderator));
        Assert.Empty(Allowed(c => c.MinimumRole = ChatPermission.Subscriber));
    }

    private bool Passes(string id) => new CommandRequirements(groups: _h.Groups, watch: _h.Watch).CheckAndCharge(
        new CommandDefinition { ExtraRules = new() { Requirements = [new() { Kind = RequirementKind.Roles, Groups = ["@Regulars"] }] } },
        Tests.Commands.Chat.Message("!play", "x", id).Args, new("!play", "", [])).Allowed;

    [Fact]
    public void An_extra_rule_can_ask_for_regulars() => Assert.Equal((true, false), (Passes("1"), Passes("2")));

    // ---- points and groups ----

    [Fact]
    public void Regulars_can_get_extra_points_for_watching()
    {
        using var vars = new UserVariables(null, _h.Log, _h.Clock);
        using var points = new PointsService(vars, null, _h.Bus, _h.Log, _h.Users, [], _h.Clock, _h.Groups, watch: _h.Watch);
        points.UpdateSettings(s => (s.OnlyWhileLive, s.MessageAmount, s.PresentAmount, s.PresentIntervalMinutes, s.GroupExtras) = (false, 0, 10, 5, new() { ["@Regulars"] = 3 }));
        _h.Chat("1");
        _h.Chat("2");
        points.Tick(_h.Clock.Now);
        _h.Clock.Run(TimeSpan.FromMinutes(5));
        points.Tick(_h.Clock.Now);
        Assert.Equal((13L, 10L), (points.Get("twitch", "1"), points.Get("twitch", "2")));
    }

    [Fact]
    public void Watch_time_and_a_group_named_Regulars_pay_separately()
    {
        _h.Groups.AddUser("Regulars", "Twitch", "2", "bob", createGroup: true);
        Assert.Equal(["2"], Allowed(c => c.AllowedGroups = ["Regulars"]));
        Assert.Equal(["1"], Allowed(c => c.AllowedGroups = ["@Regulars"]));
        using var vars = new UserVariables(null, _h.Log, _h.Clock);
        using var points = new PointsService(vars, null, _h.Bus, _h.Log, _h.Users, [], _h.Clock, _h.Groups, watch: _h.Watch);
        points.UpdateSettings(s =>
        {
            (s.OnlyWhileLive, s.MessageAmount, s.PresentAmount, s.PresentIntervalMinutes) = (false, 0, 10, 1);
            s.GroupExtras = new() { ["@Regulars"] = 3, ["Regulars"] = 4 };
            s.GroupMultipliers = new() { ["@regulars"] = 2, ["Regulars"] = 3 };
        });
        _h.Chat("1");
        _h.Chat("2");
        points.Tick(_h.Clock.Now);
        _h.Clock.Run(TimeSpan.FromMinutes(1));
        points.Tick(_h.Clock.Now);
        Assert.Equal((23L, 34L), (points.Get("twitch", "1"), points.Get("twitch", "2")));
        _h.Groups.AddUser("@Regulars", "Twitch", "2", "bob", createGroup: true);
        Assert.Equal(1, points.Multiplier("twitch", "1"));
    }

    [Theory]
    [InlineData("1", "", "@Regulars", true)]
    [InlineData("", "ann", "@regulars", true)]
    [InlineData("2", "", "@Regulars", false)]
    [InlineData("1", "", "Regulars", false)]
    public async Task The_group_step_knows_regulars(string id, string name, string group, bool expected)
    {
        var step = new UserInGroupSubAction(_h.Groups, _h.Watch);
        var result = await Run(step, new() { ["group"] = group, ["platform"] = "twitch", ["userId"] = id, ["user"] = name });
        Assert.Equal(expected, result.Args["inGroup"]);
        Assert.Contains("@Regulars", step.Parameters[0].Suggestions!());
    }

    // ---- steps ----

    [Fact]
    public async Task Gets_the_time_of_whoever_started_the_action_or_of_a_name()
    {
        var args = (await Run(new GetWatchTimeSubAction(_h.Watch), [])).Args;
        Assert.Equal((725L, 12L, 5L, "12 hours 5 minutes", true, 0L, 1, "ann"), (args["watchMinutes"], args["watchHours"], args["watchMinutesLeft"],
            args["watchTime"], args["isRegular"], args["minutesToRegular"], args["watchPlace"], args["watchUser"]));
        args = (await Run(new GetWatchTimeSubAction(_h.Watch), new() { ["userName"] = "@Bob" })).Args;
        Assert.Equal((59L, false, 1L, 2, "2"), (args["watchMinutes"], args["isRegular"], args["minutesToRegular"], args["watchPlace"], args["watchUserId"]));
        Assert.False((await Run(new GetWatchTimeSubAction(_h.Watch), new() { ["userName"] = "nobody" })).Success);
    }

    [Fact]
    public async Task A_shared_name_cannot_choose_whose_time_to_change()
    {
        _h.Chat("3", "Ann");
        var set = new SetWatchTimeSubAction(_h.Watch);
        Assert.False((await Run(set, new() { ["userName"] = "ann", ["minutes"] = "90" })).Success);
        Assert.Equal((725L, 0L), (_h.Of("1"), _h.Of("3")));
        _h.Chat("1", "ann");
        Assert.Null(_h.Watch.FindUserId("twitch", "ann"));
        Assert.True((await Run(set, new() { ["userId"] = "3", ["minutes"] = "90" })).Success);
        Assert.Equal((725L, 90L), (_h.Of("1"), _h.Of("3")));
    }

    [Fact]
    public async Task Extreme_amounts_do_not_wrap_or_pay_an_unknown_name()
    {
        var add = new AddWatchTimeSubAction(_h.Watch);
        foreach (var bad in new[] { "", "1.5", "1e999", "9223372036854775808" })
            Assert.False((await Run(add, new() { ["minutes"] = bad })).Success);
        Assert.False((await Run(add, new() { ["userName"] = "nobody", ["minutes"] = "60" })).Success);
        Assert.Equal(725L, _h.Of("1"));
        Assert.Equal(1_000_000_000L, (await Run(add, new() { ["minutes"] = "9223372036854775807" })).Args["watchMinutes"]);
        Assert.Equal(0L, (await Run(add, new() { ["minutes"] = "-9223372036854775808" })).Args["watchMinutes"]);
    }

    [Fact]
    public async Task Adds_and_sets_and_makes_a_regular()
    {
        Assert.Equal(60L, (await Run(new AddWatchTimeSubAction(_h.Watch), new() { ["userName"] = "bob", ["minutes"] = "1" })).Args["watchMinutes"]);
        Assert.Equal("bob", Assert.Single(_h.Regulars.Events).Args["user"]);
        Assert.Equal(30L, (await Run(new SetWatchTimeSubAction(_h.Watch), new() { ["userName"] = "bob", ["minutes"] = "30" })).Args["watchMinutes"]);
        Assert.False((await Run(new SetWatchTimeSubAction(_h.Watch), new() { ["minutes"] = "-1" })).Success);
        Assert.False((await Run(new AddWatchTimeSubAction(_h.Watch), new() { ["minutes"] = "lots" })).Success);
        Assert.Equal((725, 30), (_h.Of("1"), _h.Of("2")));
    }

    [Fact]
    public async Task Builds_a_leaderboard_and_resets()
    {
        var args = (await Run(new WatchTimeLeaderboardSubAction(_h.Watch), [])).Args;
        Assert.Equal(("1. ann (12 hours 5 minutes), 2. bob (59 minutes)", 2, "bob", 59L), (args["leaderboard"], args["leaderboardCount"], args["leaderboard2User"], args["leaderboard2Minutes"]));
        args = (await Run(new WatchTimeLeaderboardSubAction(_h.Watch), new() { ["offset"] = "1" })).Args;
        Assert.Equal("2. bob (59 minutes)", args["leaderboard"]);
        Assert.Equal(0, (await Run(new ResetWatchTimeSubAction(_h.Watch), new() { ["platform"] = "kick" })).Args["watchTimeReset"]);
        Assert.Equal(2, (await Run(new ResetWatchTimeSubAction(_h.Watch), [])).Args["watchTimeReset"]);
        Assert.Equal(0, _h.Of("1"));
    }

    [Fact]
    public void The_trigger_can_look_at_one_platform()
    {
        _h.Watch.Add("twitch", "2", "bob", 1);
        var trigger = Assert.Single(new WatchTimeTriggers(new ChatHub(_h.Bus, _h.Log, [], [])).GetTriggers());
        var e = Assert.Single(_h.Regulars.Events);
        Assert.Equal((true, true, false), (Matches("All"), Matches("Twitch"), Matches("Kick")));

        bool Matches(string platform) => trigger.Matches(e, new TriggerDefinition(),
            new ParameterValues(new Dictionary<string, string> { ["platform"] = platform }), new Dictionary<string, object?>());
    }
}
