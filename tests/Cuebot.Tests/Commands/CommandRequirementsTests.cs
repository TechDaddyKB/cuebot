using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Tests.Commands;

public sealed class CommandRequirementsTests : IDisposable
{
    private readonly AppLog _log = new();
    private readonly TestClock _clock = new();
    private readonly UserVariables _vars;
    private readonly PointsService _points;
    private readonly AccountLinks _links;
    private readonly CommandRequirements _service;
    private readonly CommandDefinition _command = new() { Commands = ["!play"], ExtraRules = new() { Requirements = [] } };
    private List<CommandRequirement> Rules => _command.ExtraRules!.Requirements!;

    public CommandRequirementsTests()
    {
        _vars = new(null, _log, _clock);
        _links = new(null, _log, _clock);
        _points = new(_vars, null, new EventBus(_log), _log, time: _clock, links: _links);
        _service = new(_points, _clock, links: _links, ranks: _points);
        _points.AddCurrency("stars");
        _points.Set("Twitch", "1", "alice", 10);
    }

    private CommandAdmission Admit(string words = "", string id = "1", ChatRoles roles = ChatRoles.None,
        string platform = "Twitch", CommandDefinition? command = null) =>
        _service.CheckAndCharge(command ?? _command, Chat.Message("!play", userId: id, platform: platform, roles: roles).Args,
            new("!play", words, words == "" ? [] : words.Split(' ')));

    private long Points(string id = "1", string? currency = null) => _points.Get("Twitch", id, currency);

    [Fact]
    public void Repeated_costs_and_two_currencies_are_committed_together_or_not_at_all()
    {
        _command.UserCooldownSeconds = 15;
        Rules.Add(new() { Kind = RequirementKind.Cooldown, Seconds = 10 });
        Rules.Add(new() { Kind = RequirementKind.Cost, Amount = 6 });
        Rules.Add(new() { Kind = RequirementKind.Cost, Amount = 5, Currency = "point" });
        Rules.Add(new() { Kind = RequirementKind.Cost, Amount = 1, Currency = "stars" });
        var changes = new List<PointsChange>();
        _points.Changed += changes.Add;
        Assert.Equal(2, Admit().Failure!.Index);
        Rules[2].Amount = 4;
        Assert.Equal(3, Admit().Failure!.Index);
        Assert.Empty(changes);
        Assert.Equal(10, Points());
        _points.Set("Twitch", "1", "alice", 3, "stars");
        var admission = Admit();
        Assert.True(admission.Allowed);
        Assert.Equal((0L, 2L), (Points(), Points(currency: "stars")));
        Assert.Equal(15, Admit().Failure!.Remaining.TotalSeconds);
        admission.Refund();
        admission.Refund();
        Assert.Equal((10L, 3L), (Points(), Points(currency: "stars")));
        Assert.True(Admit().Allowed);
    }

    [Fact]
    public void Repeated_costs_notify_once_per_wallet_using_the_balance_at_refund_time()
    {
        Rules.Add(new() { Kind = RequirementKind.Cost, Amount = 4 });
        Rules.Add(new() { Kind = RequirementKind.Cost, Amount = 6, Currency = "point" });
        var changes = new List<PointsChange>();
        _points.Changed += changes.Add;
        var paid = Admit();
        var spend = Assert.Single(changes);
        Assert.Equal((10L, 0L), (spend.OldPoints, spend.NewPoints));
        _points.Add("Twitch", "1", "alice", 3);
        changes.Clear();
        paid.Refund();
        var refund = Assert.Single(changes);
        Assert.Equal((3L, 13L), (refund.OldPoints, refund.NewPoints));
    }

    [Fact]
    public async Task Concurrent_commands_cannot_spend_a_balance_twice()
    {
        _points.Set("Twitch", "1", "alice", 10, "stars");
        Rules.Add(new() { Kind = RequirementKind.Cost, Amount = 6, Currency = "stars" });
        Rules.Add(new() { Kind = RequirementKind.Cost, Amount = 7 });
        var commands = Enumerable.Range(0, 20).Select(_ => new CommandDefinition { ExtraRules = _command.ExtraRules }).ToArray();
        var results = await Task.WhenAll(commands.Select(c => Task.Run(() => Admit(command: c))));
        Assert.Single(results, r => r.Allowed);
        Assert.Equal((3L, 4L), (Points(), Points(currency: "stars")));
    }

    [Fact]
    public void Exact_held_roles_ignore_role_order_and_even_the_broadcaster_must_pass()
    {
        Rules.Add(new() { Kind = RequirementKind.Roles, Groups = [BuiltInGroups.Subscribers, BuiltInGroups.Moderators] });
        Assert.False(Admit(roles: ChatRoles.Vip).Allowed);
        Assert.False(Admit(roles: ChatRoles.Broadcaster).Allowed);
        Assert.True(Admit(roles: ChatRoles.Subscriber | ChatRoles.Vip).Allowed);
        Assert.True(Admit(roles: ChatRoles.Moderator).Allowed);
    }

    [Fact]
    public void Inputs_are_positional_typed_and_optional_only_when_absent()
    {
        Rules.Add(new() { Kind = RequirementKind.Argument, Name = "who", Input = CommandInput.Viewer });
        Rules.Add(new() { Kind = RequirementKind.Argument, Name = "howMany", Input = CommandInput.WholeNumber });
        Rules.Add(new() { Kind = RequirementKind.Argument, Name = "note" });
        Rules.Add(new() { Kind = RequirementKind.Argument, Name = "size", Input = CommandInput.Decimal, Optional = true });
        Assert.False(Admit("unknown 2 ok").Allowed);
        Assert.False(Admit("@bob 1.5 ok").Allowed);
        Assert.False(Admit("@bob 2 ok bad").Allowed);
        Assert.True(Admit("@bob 2 ok").Allowed);
        var inputs = Assert.Single(Admit("@bob 2 %user% 1.25 extra").Runs).Inputs;
        Assert.Equal(("@bob", 2, "%user%", 1.25m), (inputs["who"], inputs["howMany"], inputs["note"], inputs["size"]));
    }

    [Fact]
    public void Balance_only_never_debits_and_variable_costs_accept_inclusive_bounds()
    {
        Rules.Add(new() { Kind = RequirementKind.Balance, Amount = 10 });
        Rules.Add(new() { Kind = RequirementKind.Cost, Amount = 2, Maximum = 5, Cost = CommandCost.Range });
        Assert.False(Admit("1").Allowed);
        Assert.False(Admit("-4").Allowed);
        Assert.False(Admit("6").Allowed);
        Assert.False(Admit("oops").Allowed);
        var paid = Admit("@bob 5");
        Assert.Equal(5, Points());
        Assert.Equal(0, Admit().Failure!.Index);
        paid.Refund();
        Admit().Refund();
        Rules[1].Cost = CommandCost.Minimum;
        Rules[1].Word = 2;
        Assert.False(Admit("6").Allowed);
        Assert.True(Admit("2 7").Allowed);
        Assert.Equal(3, Points());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Viewer_target_uses_latest_amount_expires_after_boundary_and_charges_everyone(bool each)
    {
        _points.Set("Twitch", "2", "bob", 7);
        Rules.Add(new() { Kind = RequirementKind.Viewers, Amount = 2, Seconds = 5, RunForEachViewer = each });
        Rules.Add(new() { Kind = RequirementKind.Cost, Amount = 1, Cost = CommandCost.Minimum });
        Assert.True(Admit("3").Waiting);
        _clock.Advance(6);
        Assert.True(Admit("4", "2").Waiting);
        Assert.True(Admit("2", "2").Waiting);
        Assert.Equal((10L, 7L), (Points(), Points("2")));
        _clock.Advance(5);
        var group = Admit("5");
        Assert.Equal(each ? new[] { "2", "1" } : ["1"], group.Runs.Select(r => r.Id));
        Assert.Equal((5L, 5L), (Points(), Points("2")));
        group.Refund();
        Assert.Equal((10L, 7L), (Points(), Points("2")));
        Assert.True(Admit("2").Waiting);
    }

    [Fact]
    public void Failed_late_check_never_joins_and_first_viewer_is_checked_again_at_charge_time()
    {
        _points.Set("Twitch", "2", "bob", 7);
        Rules.Add(new() { Kind = RequirementKind.Viewers, Amount = 2, Seconds = 15 });
        Rules.Add(new() { Kind = RequirementKind.Cost, Amount = 5 });
        Rules.Add(new() { Kind = RequirementKind.Argument, Input = CommandInput.WholeNumber, Name = "n" });
        Assert.False(Admit("oops").Waiting);
        Assert.True(Admit("3", "2").Waiting);
        _points.Remove("Twitch", "2", "bob", 4);
        Assert.True(Admit("1").Waiting);
        Assert.Equal((10L, 3L), (Points(), Points("2")));
    }

    [Fact]
    public async Task A_follower_who_joined_stays_when_the_platforms_answer_has_expired()
    {
        using var status = new ViewerStatusCache([new Follows()], time: _clock);
        var service = new CommandRequirements(_points, _clock, status: status);
        Rules.Add(new() { Kind = RequirementKind.Roles, Groups = [BuiltInGroups.Followers] });
        Rules.Add(new() { Kind = RequirementKind.Viewers, Amount = 2 });
        await status.RefreshAsync("Twitch", "1", true, false);
        Assert.True(Join("1").Waiting);
        _clock.Advance(3600);
        Assert.NotNull(Join("1").Failure);
        await status.RefreshAsync("Twitch", "2", true, false);
        Assert.True(Join("2").Allowed);

        CommandAdmission Join(string id) => service.CheckAndCharge(_command, Chat.Message("!play", userId: id).Args, new("!play", "", []));
    }

    private sealed class Follows : IViewerStatusSource
    {
        public string Platform => "Twitch";
        public Task<bool> IsFollowerAsync(string userId, CancellationToken ct) => Task.FromResult(true);
        public Task<int> SubTierAsync(string userId, CancellationToken ct) => Task.FromResult(0);
    }

    [Fact]
    public void Linked_accounts_count_once_share_group_timers_and_get_exact_refunds()
    {
        _points.Set("Kick", "9", "fox", 6);
        _links.Link(new("Twitch", "1", "alice"), new("Kick", "9", "fox"));
        Rules.Add(new() { Kind = RequirementKind.Viewers, Amount = 2, Seconds = 10 });
        Assert.True(Admit().Waiting);
        Assert.True(Admit(id: "9", platform: "Kick").Waiting);
        Rules.Clear();
        Rules.Add(new() { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.PersonInGroup, Name = "games", Seconds = 15 });
        Rules.Add(new() { Kind = RequirementKind.Cost, Amount = 12 });
        var paid = Admit();
        Assert.True(paid.Allowed);
        var other = new CommandDefinition { ExtraRules = _command.ExtraRules };
        Assert.Equal(15, Admit(id: "9", platform: "Kick", command: other).Failure!.Remaining.TotalSeconds);
        _links.Unlink("Kick", "9");
        paid.Refund();
        Assert.Equal((10L, 6L), (Points(), _points.Get("Kick", "9")));
    }

    [Theory]
    [InlineData(RankComparison.AtLeast, false, true, true)]
    [InlineData(RankComparison.Equal, false, true, false)]
    [InlineData(RankComparison.AtMost, true, true, false)]
    public void A_rank_rule_lets_the_right_ranks_in_and_charges_only_them(RankComparison comparison, bool below, bool same, bool above)
    {
        _points.UpdateCurrency("stars", c => c.Ranks = [new("Bronze", 10), new("Silver", 20), new("Gold", 30)]);
        Rules.Add(new() { Kind = RequirementKind.Cost, Amount = 1 });
        Rules.Add(new() { Kind = RequirementKind.Rank, Name = "silver", Currency = "stars", Comparison = comparison });
        foreach (var (stars, allowed) in new[] { (10, below), (25, same), (30, above) })
        {
            _points.Set("Twitch", "1", "alice", 10);
            _points.Set("Twitch", "1", "alice", stars, "stars");
            var admission = Admit();
            Assert.Equal((allowed, allowed ? 9L : 10L), (admission.Allowed, Points()));
            if (!allowed) Assert.Equal(1, admission.Failure!.Index);
            admission.Refund();
            Assert.Equal(10L, Points());
        }
    }

    [Fact]
    public void Missing_features_and_unavailable_currency_refuse_in_order()
    {
        Rules.Add(new() { Kind = RequirementKind.Cost, Currency = "missing", Amount = 3 });
        Rules.Add(new() { Kind = RequirementKind.Rank, Name = "gold" });
        Rules.Add(new() { Kind = RequirementKind.Unsupported, Name = "inventory" });
        Assert.Equal(0, Admit().Failure!.Index);
        Rules[0].Currency = null;
        Assert.Contains("rank", Admit().Failure!.Reason);
        Rules.RemoveAt(1);
        Assert.Contains("inventory", Admit().Failure!.Reason);
        Assert.Equal(10, Points());
    }

    public void Dispose()
    {
        _points.Dispose();
        _vars.Dispose();
        _log.Dispose();
    }
}
