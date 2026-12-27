using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Extras;

/// <summary>Named ranks: which one a balance has, the rank up and rank down triggers, and the place on the leaderboard.</summary>
public sealed class PointsRanksTests : IDisposable
{
    private readonly AppLog _log = new();
    private readonly EventBus _bus;
    private readonly TestClock _clock = new();
    private readonly UserVariables _vars;
    private readonly UserRegistry _users;
    private readonly GroupStore _groups;
    private readonly AccountLinks _links;
    private readonly PointsService _points;
    private readonly EventRecorder _up, _down;

    public PointsRanksTests()
    {
        _bus = new EventBus(_log);
        _vars = new UserVariables(null, _log, _clock);
        _users = new UserRegistry(null, _bus, _log, _clock);
        _groups = new GroupStore(null, _log);
        _links = new AccountLinks(null, _log, _clock);
        _points = new PointsService(_vars, null, _bus, _log, _users, [], _clock, _groups, links: _links);
        _points.UpdateCurrency(null, c => c.Ranks = [new("Gold", 1000), new("Bronze", 100), new("Silver", 500)]);
        _up = new EventRecorder(_bus, PointsEvents.RankUp);
        _down = new EventRecorder(_bus, PointsEvents.RankDown);
    }

    public void Dispose()
    {
        _points.Dispose();
        _users.Dispose();
        _vars.Dispose();
        _log.Dispose();
    }

    private string? RankName(long balance)
    {
        _vars.Set("twitch", "q", "q", "points", balance, persist: true);
        return _points.GetRank("twitch", "q").Rank?.Name;
    }

    [Fact]
    public void The_rank_is_the_highest_one_the_balance_reaches()
    {
        Assert.Equal([null, null, "Bronze", "Bronze", "Silver", "Gold", "Gold"],
            new long[] { 0, 99, 100, 499, 500, 1000, long.MaxValue }.Select(RankName));
        _points.Set("twitch", "1", "alice", 450);
        var standing = _points.GetRank("Twitch", "1");
        Assert.Equal(("points", 450L, "Bronze", "Silver", 50L),
            (standing.Currency, standing.Points, standing.Rank!.Name, standing.Next!.Name, standing.ToNext));
        _points.Set("twitch", "1", "alice", 5000);
        Assert.Equal((null, 0L), (_points.GetRank("twitch", "1").Next, _points.GetRank("twitch", "1").ToNext));
    }

    [Fact]
    public void Ranks_and_places_are_right_with_a_hundred_thousand_viewers()
    {
        _vars.SetMany("points", [.. Enumerable.Range(1, 100_000).Select(i => ("twitch", i.ToString(), (string?)$"viewer{i}", (object?)(long)i))], persist: true);

        for (var i = 1; i <= 10_000; i++) Assert.Equal(i >= 1000 ? "Gold" : i >= 500 ? "Silver" : i >= 100 ? "Bronze" : null, _points.GetRank("twitch", i.ToString()).Rank?.Name);
        for (var i = 1; i <= 10_000; i++) _points.Add("twitch", "5", "viewer5", 1);
        Assert.Equal(1, _points.Rank("twitch", "100000"));
        Assert.Equal(3, _up.Events.Count);
    }

    [Fact]
    public void Rank_up_and_rank_down_run_once_with_the_rank_the_viewer_ends_on()
    {
        _points.Add("Twitch", "1", "Alice", 99);
        Assert.Empty(_up.Events);
        _points.Add("Twitch", "1", "Alice", 501);   // passes Bronze and ends on Silver
        var up = Assert.Single(_up.Events).Args;
        Assert.Equal(("twitch", "1", "Alice", "Silver", "", 500L, "Gold", 400L, 600L, 99L, "points"),
            (up["platform"], up["userId"], up["user"], up["rankName"], up["oldRankName"], up["rankAmount"], up["nextRankName"],
                up["pointsToNextRank"], up["points"], up["previousPoints"], up["currency"]));
        _points.Add("Twitch", "1", "Alice", 10);
        Assert.Single(_up.Events);
        Assert.Empty(_down.Events);

        Assert.True(_points.TrySpend("Twitch", "1", "Alice", 600, out _));
        var down = Assert.Single(_down.Events).Args;
        Assert.Equal(("", "Silver", "Bronze", 90L), (down["rankName"], down["oldRankName"], down["nextRankName"], down["pointsToNextRank"]));
        Assert.Single(_up.Events);
    }

    [Fact]
    public async Task Concurrent_changes_publish_in_balance_order_even_if_the_first_listener_is_busy()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _points.Changed += change =>
        {
            if (change.NewPoints != 100) return;
            entered.SetResult();
            release.Task.GetAwaiter().GetResult();
        };
        var first = Task.Run(() => _points.Add("Twitch", "1", "Alice", 100));
        await entered.Task;
        try { _points.Add("Twitch", "1", "Alice", 400); }
        finally { release.SetResult(); }
        await first;
        Assert.Equal(["Bronze", "Silver"], _up.Events.Select(e => e.Args["rankName"]));
    }

    [Fact]
    public void A_variable_listener_that_also_earns_points_cannot_reverse_rank_order()
    {
        _vars.Changed += change =>
        {
            if (change.NewValue is 100L) _points.Add("Twitch", "1", "Alice", 400);
        };
        _points.Add("Twitch", "1", "Alice", 100);
        Assert.Equal(["Bronze", "Silver"], _up.Events.Select(e => e.Args["rankName"]));
    }

    [Fact]
    public void A_rank_reward_can_reach_another_rank_and_stops_at_the_top()
    {
        _points.UpdateSettings(s => s.Ranks = [new("New", 0), new("Bronze", 1), new("Gold", 2)]);
        using var sub = _bus.Subscribe(e =>
        {
            if (e.Type == PointsEvents.RankUp) _points.Add("Twitch", "1", "Alice", 1);
        });
        _points.Add("Twitch", "1", "Alice", 1);
        Assert.Equal(3, _points.Get("Twitch", "1"));
        Assert.Equal(["Bronze", "Gold"], _up.Events.Select(e => e.Args["rankName"]));
    }

    [Fact]
    public void Deleting_one_viewers_points_is_a_real_change()
    {
        _points.Set("Twitch", "1", "Alice", 600);
        _points.Delete("Twitch", "1");
        var down = Assert.Single(_down.Events).Args;
        Assert.Equal(("Alice", "Silver", "", 0L), (down["user"], down["oldRankName"], down["rankName"], down["points"]));
        Assert.False(_points.Delete("Twitch", "1"));
        Assert.Single(_down.Events);
    }

    [Fact]
    public void Changes_for_many_viewers_at_once_move_ranks_quietly()
    {
        foreach (var id in new[] { "1", "2" }) _bus.Publish(Chat.Message("hi", "v" + id, id));
        _groups.AddUser("team", "Twitch", "1", "v1", createGroup: true);
        _points.ChangeMany(PointsBulkChange.Set, 150, presentOnly: false);
        _points.AwardAll(null, 400);
        _points.AwardPresent(null, 500);
        _points.AwardGroup("team", 5000);
        Assert.Equal("Gold", _points.GetRank("Twitch", "1").Rank!.Name);
        _points.ResetAll();
        Assert.Null(_points.GetRank("Twitch", "1").Rank);
        Assert.Empty(_up.Events);
        Assert.Empty(_down.Events);
        // A step for many still says when a threshold is reached, as before.
        _points.UpdateSettings(s => s.Thresholds = [50]);
        var reached = new EventRecorder(_bus, PointsEvents.ThresholdCrossed);
        _points.AwardPresent(null, 60);
        Assert.Equal(2, reached.Events.Count);
    }

    [Fact]
    public void Starting_editing_ranks_and_linking_accounts_announce_nothing()
    {
        _points.Set("Twitch", "1", "Alice", 60);
        _points.Set("Kick", "k", "alice", 60);
        _links.Link(new("twitch", "1", "Alice"), new("kick", "k", "alice"));
        Assert.Equal("Bronze", _points.GetRank("kick", "k").Rank!.Name);
        _points.UpdateCurrency(null, c => c.Ranks = [new("Star", 10)]);
        using var again = new PointsService(_vars, null, _bus, _log, _users);
        Assert.Empty(_up.Events);
        Assert.Empty(_down.Events);
    }

    [Fact]
    public void Linked_accounts_have_one_balance_and_one_rank()
    {
        _links.Link(new("twitch", "1", "Alice"), new("kick", "k", "alice"));
        _points.Add("Twitch", "1", "Alice", 60);
        _points.Add("Kick", "k", "alice", 60);
        Assert.Equal("Bronze", Assert.Single(_up.Events).Args["rankName"]);
        Assert.Equal("Bronze", _points.GetRank("Twitch", "1").Rank!.Name);
        _points.Delete("Kick", "k");
        Assert.Equal((60L, "Bronze"), (Assert.Single(_down.Events).Args["points"], _down.Events[0].Args["oldRankName"]));
    }

    [Fact]
    public void Each_currency_has_its_own_ranks_and_none_means_no_triggers()
    {
        _points.AddCurrency("gems");
        _points.Add("Twitch", "1", "Alice", 5000, currency: "gems");
        Assert.Equal((null, null), (_points.GetRank("Twitch", "1", "gems").Rank, _points.GetRank("Twitch", "1", "gems").Next));
        Assert.Empty(_up.Events);
        _points.UpdateCurrency("gems", c => c.Ranks = [new("Shiny", 6000)]);
        _points.Add("Twitch", "1", "Alice", 1000, currency: "gems");
        Assert.Equal(("Shiny", "gems"), (Assert.Single(_up.Events).Args["rankName"], _up.Events[0].Args["currency"]));
    }

    [Theory]
    [InlineData("Gold", 1, "gold", 2)]
    [InlineData("A", 5, "B", 5)]
    [InlineData("A", -1, "B", 5)]
    [InlineData(" ", 1, "B", 5)]
    public void Ranks_need_their_own_name_and_amount(string name, long amount, string otherName, long otherAmount)
    {
        Assert.Throws<InvalidOperationException>(() =>
            _points.UpdateCurrency(null, c => c.Ranks = [new(name, amount), new(otherName, otherAmount)]));
        Assert.Equal(["Bronze", "Silver", "Gold"], _points.Settings.Ranks!.Select(r => r.Name));
    }

    [Theory]
    [InlineData(RankComparison.AtLeast, false, true, true)]
    [InlineData(RankComparison.Equal, false, true, false)]
    [InlineData(RankComparison.AtMost, true, true, false)]
    public void A_rank_compares_with_the_named_one(RankComparison comparison, bool bronze, bool silver, bool gold)
    {
        ICommandRanks ranks = _points;
        bool? Meets(long balance)
        {
            _vars.Set("twitch", "1", "a", "points", balance, persist: true);
            return ranks.Meets("Twitch", "1", "", "silver", comparison);
        }
        Assert.Equal((bronze, silver, gold), (Meets(100), Meets(999), Meets(1000)));
        Assert.Equal(comparison == RankComparison.AtMost, Meets(0));   // no rank yet
        Assert.Null(ranks.Meets("Twitch", "1", "", "Diamond", comparison));
        Assert.Null(ranks.Meets("Twitch", "1", "gems", "Silver", comparison));
    }

    [Fact]
    public void The_place_matches_the_leaderboard_for_everyone()
    {
        var random = new Random(7);
        for (var i = 0; i < 200; i++)
            _points.Set(i % 3 == 0 ? "kick" : "twitch", i.ToString(System.Globalization.CultureInfo.InvariantCulture), "v" + i, random.Next(40));
        for (var i = 0; i < 60; i += 6) _links.Link(new("kick", $"{i}", "v" + i), new("twitch", $"{i + 1}", "v" + (i + 1)));
        _links.Link(new("youtube", "empty", "StreamElements"), new("twitch", "100", "v100"));   // hides the whole wallet
        _points.UpdateSettings(s => s.IgnoredUsers = ["v7", "v8"]);
        _bus.Publish(Chat.Message("hi", "v10", "10", roles: ChatRoles.Broadcaster));
        var board = _points.Leaderboard(null, 0);
        for (var i = 0; i < 200; i++)
        {
            var (platform, id) = (i % 3 == 0 ? "kick" : "twitch", $"{i}");
            var row = board.FirstOrDefault(e => _points.SameWallet(platform, id, e.Platform, e.UserId));
            Assert.Equal(row?.Rank ?? 0, _points.Rank(platform, id));
        }
        Assert.Equal((0, 0), (_points.Rank("twitch", "100"), _points.Rank("twitch", "nobody")));
    }

    [Fact]
    public void Nothing_new_is_saved_until_it_is_used()
    {
        var untouched = System.Text.Json.JsonSerializer.Serialize(new PointsSettings { Currencies = [new()] }, Json.Options);
        foreach (var name in new[] { "ranks", "groupExtras", "activeMinutes", "reset" })
            Assert.DoesNotContain($"\"{name}\"", untouched);
        _points.UpdateCurrency(null, c => { c.Ranks = []; c.GroupExtras = []; c.Reset = new(); });
        Assert.Equal((null, null, null), (_points.Settings.Ranks, _points.Settings.GroupExtras, _points.Settings.Reset));
        var saved = Json.Clone(new PointsCurrency { Ranks = [new("Gold", 1)] });
        Assert.Equal(new PointsRank("Gold", 1), Assert.Single(saved.Ranks!));
    }
}
