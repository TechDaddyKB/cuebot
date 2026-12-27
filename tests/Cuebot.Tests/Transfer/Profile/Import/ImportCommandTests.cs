using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Chat commands: words, who may use them, waiting times, prices, groups, queues.</summary>
public sealed class ImportCommandTests : IAsyncLifetime
{
    private readonly ImportWorld _w = new();

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => _w.DisposeAsync().AsTask();

    private ImportHost H => _w.Host;

    private async Task<(CommandDefinition Command, ProfileImportItem Item)> OneAsync(JsonArray? rules = null, JsonObject? fields = null, string words = "test")
    {
        _w.AddChat("Test", words, [Say("x")], rules, fields: fields);
        var result = await _w.ImportAsync();
        return (H.Command("Test"), result.Plan.Items.Single(i => i.Name == "Test"));
    }

    [Theory]
    [InlineData(true, false, "a b", new[] { "!a", "!b" }, CommandLocation.Start)]
    [InlineData(true, false, "!a A", new[] { "!a" }, CommandLocation.Start)]
    [InlineData(false, false, "a b", new[] { "a", "b" }, CommandLocation.Start)]
    [InlineData(true, true, "a b", new[] { "a", "b" }, CommandLocation.Anywhere)]
    public async Task Words_are_the_ones_viewers_type(bool exclamation, bool wildcards, string words, string[] expected, CommandLocation where)
    {
        var (command, item) = await OneAsync(words: words, fields: new() { ["IncludeExclamation"] = exclamation, ["Wildcards"] = wildcards });
        Assert.Equal(expected, command.Commands);
        Assert.Equal((where, true), (command.Location, command.ExtraRules!.Routing!.ShortestFirst));
        Assert.Empty(item.KeptOff);
    }

    [Theory]
    [InlineData(100, null)]
    [InlineData(300, "@Followers @Regulars @VIPs @Subscribers @Moderators @Broadcasters")]
    [InlineData(400, "@Regulars @VIPs @Subscribers @Moderators @Broadcasters")]
    [InlineData(500, "@VIPs @Subscribers @Moderators @Broadcasters")]
    [InlineData(600, "@Subscribers @Moderators @Broadcasters")]   // a VIP who is no subscriber was not let in
    [InlineData(800, "@Moderators @Broadcasters")]
    [InlineData(900, "@Broadcasters")]
    [InlineData(777, "unsupported")]
    public async Task One_role_means_it_and_everybody_above(int role, string? groups)
    {
        var (command, item) = await OneAsync([Rule("RoleRequirementModel", new() { ["UserRole"] = role })]);
        var rule = command.ExtraRules!.Requirements?.SingleOrDefault();
        if (groups is null) Assert.Null(rule);
        else if (groups == "unsupported") AssertUnsupported(rule, item);
        else Assert.Equal(groups, string.Join(' ', rule!.Groups!));
    }

    [Fact]
    public async Task A_list_of_roles_means_exactly_those()
    {
        var (command, _) = await OneAsync([Rule("RoleRequirementModel", new() { ["UserRole"] = 500, ["UserRoleList"] = new JsonArray(500, 800), ["StreamingPlatform"] = 2 })]);
        Assert.Equal(["@VIPs", "@Moderators"], command.ExtraRules!.Requirements!.Single().Groups);
        Assert.Equal(["Twitch"], command.Sources);
    }

    [Theory]
    [InlineData(2, BuiltInGroups.SubscribersT2)]
    [InlineData(3, BuiltInGroups.SubscribersT3)]
    [InlineData(1, BuiltInGroups.Subscribers)]
    public async Task A_subscriber_tier_is_kept(int tier, string group)
    {
        var (command, _) = await OneAsync([Rule("RoleRequirementModel", new() { ["UserRole"] = 600, ["SubscriberTier"] = tier })]);
        Assert.Equal(group, command.ExtraRules!.Requirements!.Single().Groups![0]);
    }

    [Theory]
    [InlineData(true, 1, false)]
    [InlineData(true, 2, true)]
    [InlineData(false, 4, false)]
    public async Task The_report_and_plan_block_a_tier_that_would_let_more_people_in(bool exact, int tier, bool list)
    {
        _w.Source.Json["ExplicitUserRoleRequirements"] = exact;
        var fields = new JsonObject { ["UserRole"] = 600, ["SubscriberTier"] = tier };
        if (list) fields["UserRoleList"] = new JsonArray(500, 600);
        var (command, item) = await OneAsync([Rule("RoleRequirementModel", fields)]);
        AssertUnsupported(command.ExtraRules!.Requirements!.Single(), item);
        Assert.Contains(item.Reasons, r => r.Outcome == MoveOutcome.NeedsALook && item.KeptOff.Contains(r.Text));
    }

    [Theory]
    [InlineData(0, CommandCooldown.Command, 20, null)]
    [InlineData(1, CommandCooldown.Person, 20, null)]
    [InlineData(2, CommandCooldown.Group, 45, "songs")]
    [InlineData(3, CommandCooldown.PersonInGroup, 45, "songs")]
    public async Task Waiting_times(int type, CommandCooldown kind, int seconds, string? group)
    {
        _w.Source.Json["CooldownGroupAmounts"] = new JsonObject { ["songs"] = 45 };
        var (command, item) = await OneAsync([Rule("CooldownRequirementModel", new() { ["Type"] = type, ["IndividualAmount"] = 20, ["GroupName"] = "songs" })]);
        var rule = command.ExtraRules!.Requirements!.Single();
        Assert.Equal((RequirementKind.Cooldown, kind, seconds, group), (rule.Kind, rule.Cooldown, rule.Seconds, rule.Name));
        Assert.Empty(item.KeptOff);
    }

    private static void AssertUnsupported(CommandRequirement? rule, ProfileImportItem item)
    {
        Assert.Equal(RequirementKind.Unsupported, rule!.Kind);
        Assert.NotEmpty(item.KeptOff);
    }

    [Fact]
    public async Task Shared_waits_do_not_block_an_existing_command_with_the_same_group_name()
    {
        H.Commands.Save(new()
        {
            Name = "Mine", Commands = ["!mine"],
            ExtraRules = new() { Requirements = [new() { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.Group, Name = "SONGS", Seconds = 10 }] },
        });
        _w.Source.Json["CooldownGroupAmounts"] = new JsonObject { ["songs"] = 45 };
        foreach (var word in new[] { "play", "skip" })
            _w.AddChat(word, word, [Say(word)], [Rule("CooldownRequirementModel", new() { ["Type"] = 2, ["GroupName"] = "songs" })]);
        await _w.ImportAsync();
        string? Group(string name) => H.Command(name).ExtraRules!.Requirements!.Single().Name;
        Assert.Equal("SONGS", Group("Mine"));
        Assert.Equal("songs (2)", Group("play"));
        Assert.Equal(Group("play"), Group("skip"));
        Assert.False((await _w.ImportAsync()).Plan.HasChanges);
    }

    [Theory]
    [InlineData("InventoryRequirementModel", "{\"InventoryID\":\"b0000000-0000-4000-8000-000000000001\",\"Amount\":1}")]
    [InlineData("CurrencyRequirementModel", "{\"CurrencyID\":\"c0000000-0000-4000-8000-00000000dead\",\"RequirementType\":0,\"MinAmount\":5}")]
    [InlineData("RankRequirementModel", "{\"RankSystemID\":\"c0000000-0000-4000-8000-000000000001\",\"RankName\":\"Gone\"}")]
    [InlineData("RoleRequirementModel", "{\"UserRole\":100,\"PatreonBenefitID\":\"5\"}")]
    [InlineData("CooldownRequirementModel", "{\"Type\":9}")]
    [InlineData("FutureRequirementModel", "{}")]
    public async Task A_rule_Cuebot_cannot_check_keeps_the_command_off(string type, string fields)
    {
        var (command, item) = await OneAsync([Rule(type, JsonNode.Parse(fields)!.AsObject())]);
        AssertUnsupported(command.ExtraRules!.Requirements!.Single(), item);
        Assert.False(command.Enabled);

        // Also when somebody switches it on and approves it: nobody gets through.
        H.Commands.SetEnabled(command.Id, true);
        H.Edit(p => p.Actions.ForEach(a =>
        {
            a.Enabled = true;
            StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
        }));
        Assert.DoesNotContain(H.Get<CommandService>().Handle(Commands.Chat.Message("!test", roles: Core.Chat.ChatRoles.Broadcaster)), e => e.Type == CommandService.TriggeredEvent);

        // A newer version is switched off again.
        _w.Change(_w.Source.Commands[^1].Id, c => c["Triggers"] = new JsonArray("newer"));
        await _w.ImportAsync();
        Assert.False(H.Command("Test").Enabled);
    }

    private sealed class Links : IImportLinks
    {
        public string? Currency(SourceCurrency currency) => currency.Name == "Coins" ? "" : null;
        public (string Currency, string Rank)? Rank(SourceCurrency system, string rank) => ("ranks", rank);
    }

    [Fact]
    public async Task Unlinked_points_and_ranks_explain_why_the_command_is_blocked()
    {
        await using var w = new ImportWorld(s => s.AddSingleton<IImportLinks, NoImportLinks>());
        w.Source.Json["Currency"]![SourceFixture.Coins]!["Ranks"] = new JsonArray(new JsonObject { ["Name"] = "Bud", ["Amount"] = 1 });
        w.AddChat("Test", "test", rules:
        [
            Rule("CurrencyRequirementModel", new() { ["CurrencyID"] = SourceFixture.Coins, ["RequirementType"] = 0, ["MinAmount"] = 5 }),
            Rule("RankRequirementModel", new() { ["RankSystemID"] = SourceFixture.Coins, ["RankName"] = "Bud", ["MatchType"] = 1 }),
        ]);
        var item = (await w.ImportAsync()).Plan.Items.Single(i => i.Name == "Test");
        Assert.Contains(item.KeptOff, s => s.Contains("could not link the points", StringComparison.Ordinal));
        Assert.Contains(item.KeptOff, s => s.Contains("could not link the rank", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Prices_ranks_viewers_and_words_become_rules_in_order()
    {
        await using var w = new ImportWorld(s => s.AddSingleton<IImportLinks, Links>());
        w.Source.Json["Currency"]![SourceFixture.Coins]!["Ranks"] = new JsonArray(new JsonObject { ["Name"] = "Bud", ["Amount"] = 1 });
        w.AddChat("Test", "test", rules:
        [
            Rule("CurrencyRequirementModel", new() { ["CurrencyID"] = SourceFixture.Coins, ["RequirementType"] = 2, ["MinAmount"] = 5, ["MaxAmount"] = 50 }),
            Rule("RankRequirementModel", new() { ["RankSystemID"] = SourceFixture.Coins, ["RankName"] = "Bud", ["MatchType"] = 1 }),
            Rule("ThresholdRequirementModel", new() { ["Amount"] = 3, ["TimeSpan"] = 60, ["RunForEachUser"] = true }),
            Rule("ArgumentsRequirementModel", new()
            {
                ["Items"] = new JsonArray(new JsonObject { ["Name"] = "how many", ["Type"] = 1 }, new JsonObject { ["Name"] = "howmany", ["Type"] = 3, ["Optional"] = true }),
            }),
        ]);
        var result = await w.ImportAsync();
        var item = result.Plan.Items.Single(i => i.Name == "Test");
        Assert.Empty(item.KeptOff);
        Assert.Contains(item.Reasons, r => r.Outcome == MoveOutcome.Differs && r.Text.Contains("last viewer") && item.Notes.Contains(r.Text));
        var rules = w.Host.Command("Test").ExtraRules!.Requirements!;
        Assert.Equal([RequirementKind.Cost, RequirementKind.Rank, RequirementKind.Viewers, RequirementKind.Argument, RequirementKind.Argument], rules.Select(r => r.Kind));
        Assert.Equal((null, CommandCost.Range, 5L, 50L), (rules[0].Currency, rules[0].Cost, rules[0].Amount, rules[0].Maximum));
        Assert.Equal(("ranks", "Bud", RankComparison.Equal), (rules[1].Currency, rules[1].Name, rules[1].Comparison));
        Assert.Equal((3L, 60, true), (rules[2].Amount, rules[2].Seconds, rules[2].RunForEachViewer));
        Assert.Equal((CommandInput.WholeNumber, false, CommandInput.Text, true), (rules[3].Input, rules[3].Optional, rules[4].Input, rules[4].Optional));
        Assert.NotEqual(rules[3].Name, rules[4].Name);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_command_for_one_viewer_stays_theirs(bool known)
    {
        var owner = Guid.NewGuid().ToString();
        if (known) _w.Source.AddViewer("4242", "ann", id: owner);
        _w.Source.AddCommand("UserOnlyChatCommandModel", 1000, new() { ["Name"] = "Test", ["Triggers"] = new JsonArray("test"), ["IncludeExclamation"] = true, ["UserID"] = owner });
        var item = (await _w.ImportAsync()).Plan.Items.Single(i => i.Name == "Test");
        var routing = H.Command("Test").ExtraRules!.Routing!;
        Assert.Equal(known ? ("Twitch", "4242") : ("", ""), (routing.OwnerPlatform, routing.OwnerId));
        Assert.Equal(known, item.KeptOff.Count == 0);

        H.Commands.SetEnabled(H.Command("Test").Id, true);
        H.Edit(p => p.Actions.ForEach(a =>
        {
            a.Enabled = true;
            StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
        }));
        bool Runs(string user) => H.Get<CommandService>().Handle(Commands.Chat.Message("!test", userId: user)).Any(e => e.Type == CommandService.TriggeredEvent);
        Assert.Equal((false, known), (Runs("1"), Runs("4242")));
    }

    [Fact]
    public async Task Platform_only_rules_are_kept_even_for_a_command_without_words()
    {
        _w.Source.AddCommand("ActionGroupCommandModel", 4, new()
        {
            ["Name"] = "Join",
            ["Requirements"] = new JsonObject { ["Requirements"] = new JsonArray(Rule("RoleRequirementModel", new() { ["UserRole"] = 100, ["StreamingPlatform"] = 2 })) },
        }, [Say("Hello")]);
        await _w.ImportAsync();
        Assert.Equal(["Twitch"], H.Command("Join").Sources);
    }

    [Fact]
    public async Task Rules_of_a_command_nobody_types_are_kept_for_the_steps_that_run_it()
    {
        _w.Source.AddCommand("ActionGroupCommandModel", 4, new()
        {
            ["Name"] = "Steps", ["GroupName"] = "Fun",
            ["Requirements"] = new JsonObject { ["Requirements"] = new JsonArray(Rule("CooldownRequirementModel", new() { ["Type"] = 0, ["IndividualAmount"] = 9 })) },
        }, [Say("x")]);
        var result = await _w.ImportAsync();
        var rules = H.Command("Steps");
        Assert.Equal((0, 9, "Fun", true), (rules.Commands.Count, rules.ExtraRules!.Requirements!.Single().Seconds, rules.Group, rules.Enabled));
        Assert.Equal(rules.Id.ToString("D"), H.Action("Steps").Triggers.Single().Settings["command"]);
        Assert.False(H.Action("Steps").Enabled);
        Assert.DoesNotContain(result.SwitchedOff, i => i.Id == rules.Id);
    }

    [Theory]
    [InlineData(0, false, "Chat commands (imported)", false)]
    [InlineData(3, false, "Commands (imported)", false)]
    [InlineData(4, false, "", true)]
    [InlineData(0, true, "", true)]
    public async Task Commands_wait_for_each_other_as_they_did(int mode, bool unlocked, string queue, bool concurrent)
    {
        _w.Source.Json["CommandServiceLockType"] = mode;
        await OneAsync(fields: new() { ["Unlocked"] = unlocked });
        var action = H.Action("Test");
        Assert.Equal((queue, concurrent), (H.Profile.Snapshot.Queues.Any(q => q.Name == action.Queue && q.Blocking) ? action.Queue : "", action.Concurrent));
    }

    [Fact]
    public async Task The_plan_says_the_same_as_the_report_about_every_command()
    {
        // Nothing keeps these off, and nothing is left out of them.
        _w.AddChat("Fine", "fine", [Say("x"), SourceFixture.Step("WaitActionModel", 7, new() { ["Amount"] = "2" })], [Rule("CooldownRequirementModel", new() { ["Type"] = 0, ["IndividualAmount"] = 5 })]);
        _w.AddChat("Bag", "bag", rules: [Rule("InventoryRequirementModel", new() { ["InventoryID"] = SourceFixture.Bag, ["Amount"] = 1 })]);
        _w.AddChat("Later", "later", [SourceFixture.Step("InputActionModel", 4)]);
        _w.AddChat("Odd", "odd", [SourceFixture.Step("FutureActionModel", 901)]);
        var plan = (await _w.ImportAsync()).Plan;
        foreach (var item in plan.Items.Where(i => i.Source.Section == SourceSection.Commands))
        {
            var works = item.KeptOff.Count == 0 && item.Placeholders.Count == 0;
            var good = item.Outcome is MoveOutcome.Ready or MoveOutcome.Differs;
            Assert.True(good == works, $"{item.Name}: {item.Outcome}, {string.Join(';', item.KeptOff.Concat(item.Placeholders))}");
        }
        Assert.Equal(1, plan.Items.Count(i => i.Source.Section == SourceSection.Commands && i.KeptOff.Count + i.Placeholders.Count == 0));
    }
}
