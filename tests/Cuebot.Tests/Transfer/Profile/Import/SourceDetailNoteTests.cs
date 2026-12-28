using System.Text.Json.Nodes;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>What stays behind is named once under its item, and the report, the import and the next import agree.</summary>
public sealed class SourceDetailNoteTests : IAsyncDisposable
{
    private readonly ImportWorld _w = new();
    public ValueTask DisposeAsync() => _w.DisposeAsync();

    private async Task<ProfileImportPlan> PlanAsync(MoveReport? report = null) => _w.Host.Import.Planner.Plan(await _w.ReadAsync(), report);

    private static ProfileImportItem Item(ProfileImportPlan plan, string name) => plan.Items.Single(i => i.Name == name);

    private static JsonObject Embedded(string id) => Step("CommandActionModel", 20, new() { ["ActionType"] = 0, ["CommandID"] = id, ["CommandGroupName"] = "Old" });

    [Fact]
    public async Task Preview_result_next_import_and_undo_agree_about_details()
    {
        var other = _w.AddChat("Other", "other", [ImportWorld.Say("hi")]);
        _w.AddChat("Caller", "caller", [Embedded(other), Embedded(other)]);
        const string note = "Not brought over: command group name.";

        var plan = await PlanAsync();
        var line = plan.Report.Items.Single(i => i.Name == "Caller");
        var reason = Assert.Single(line.Reasons, r => r.IsLeftBehind);   // the same in both steps, so it is said once
        Assert.Equal((MoveOutcome.Differs, note), (reason.Outcome, reason.Text));
        Assert.Contains("1", reason.Where, StringComparison.Ordinal);
        Assert.Contains("2", reason.Where, StringComparison.Ordinal);
        Assert.DoesNotContain(plan.Report.Items.Single(i => i.Name == "Other").Reasons, r => r.IsLeftBehind);
        Assert.Equal(2, plan.Report.LeftBehindCount);
        Assert.Contains(note, MoveReportText.Text(plan.Report), StringComparison.Ordinal);
        Assert.Contains("Details that do not come over: 2", MoveReportText.Anonymous(plan.Report), StringComparison.Ordinal);

        var before = _w.Host.State();
        var done = await _w.Host.Import.ApplyAsync(plan);
        var said = Assert.Single(Item(plan, "Caller").Notes, n => n.Contains(note, StringComparison.Ordinal));
        Assert.Equal(Item(plan, "Caller").Notes, Item(done.Plan, "Caller").Notes);

        var again = await PlanAsync();
        Assert.Equal(ProfileImportStatus.Unchanged, Item(again, "Caller").Status);
        Assert.Contains(said, Item(again, "Caller").Notes);
        Assert.False(again.HasChanges);

        await _w.Host.Import.UndoAsync();
        Assert.Equal(before, _w.Host.State());
        Assert.Contains(said, Item(await PlanAsync(), "Caller").Notes);
    }

    [Fact]
    public async Task A_report_made_without_a_plan_is_made_again_with_the_details()
    {
        _w.AddChat("Caller", "caller", [Embedded(_w.AddChat("Other", "other", [ImportWorld.Say("hi")]))]);
        var alone = MoveReportBuilder.Build(await _w.ReadAsync());
        Assert.Equal(0, alone.LeftBehindCount);
        Assert.DoesNotContain(alone.Items, i => i.Reasons.Any(r => r.IsLeftBehind));

        var plan = await PlanAsync(alone);
        Assert.Equal(1, plan.Report.LeftBehindCount);
        // The report of a plan is kept: nothing about it can have changed.
        Assert.Same(plan.Report, _w.Host.Import.Planner.Plan(plan.Profile, plan.Report).Report);
    }

    [Fact]
    public async Task Unused_groups_stay_behind_and_used_ones_come_with_their_commands()
    {
        _w.AddChat("One", "one", [ImportWorld.Say("hi")], [ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 2, ["GroupName"] = "shared" })], fields: new() { ["GroupName"] = "used" });
        _w.Source.Json["CommandGroups"] = new JsonObject
        {
            ["used"] = new JsonObject { ["Name"] = "used", ["TimerInterval"] = 5 },
            ["lonely"] = new JsonObject { ["Name"] = "lonely", ["TimerInterval"] = 0 },
        };
        _w.Source.Json["CooldownGroupAmounts"] = new JsonObject { ["shared"] = 30, ["forgotten"] = 45 };

        var plan = await PlanAsync();
        Assert.Contains(GroupUse.UnusedTime, plan.Report.Items.Single(i => i.Name == "used").Reasons.Select(r => r.Text));
        Assert.Contains(GroupUse.EmptyGroup, plan.Report.Items.Single(i => i.Name == "lonely").Reasons.Select(r => r.Text));
        Assert.Contains(GroupUse.EmptyCooldown, plan.Report.Items.Single(i => i.Name == "forgotten").Reasons.Select(r => r.Text));
        Assert.Equal((ProfileImportStatus.Inside, GroupUse.CooldownComes), (Item(plan, "shared").Status, Item(plan, "shared").Why));
        Assert.Equal((ProfileImportStatus.Inside, $"{GroupUse.GroupComes} {GroupUse.UnusedTime}"), (Item(plan, "used").Status, Item(plan, "used").Why));
        Assert.Equal((ProfileImportStatus.Skipped, GroupUse.EmptyGroup), (Item(plan, "lonely").Status, Item(plan, "lonely").Why));
        Assert.Equal((ProfileImportStatus.Skipped, GroupUse.EmptyCooldown), (Item(plan, "forgotten").Status, Item(plan, "forgotten").Why));
    }

    [Fact]
    public async Task A_disabled_condition_still_lists_what_its_child_steps_leave_behind()
    {
        var other = _w.AddChat("Other", "other", [ImportWorld.Say("hi")]);
        var parent = Step("ConditionalActionModel", 17, new()
        {
            ["Enabled"] = false, ["Operator"] = 0,
            ["Clauses"] = new JsonArray(new JsonObject { ["ComparisionType"] = 0, ["Value1"] = "a", ["Value2"] = "b" }),
            ["Actions"] = new JsonArray(Embedded(other)),
        });
        _w.AddChat("Caller", "caller", [parent]);
        var plan = await PlanAsync();
        Assert.Contains(Item(plan, "Caller").Reasons, r => r.IsLeftBehind && r.Text.Contains("command group name", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_setting_that_every_command_overrides_has_no_destination()
    {
        _w.Source.Json["DeleteChatCommandsWhenRun"] = true;
        _w.AddChat("One", "one", [ImportWorld.Say("hi")], [ImportWorld.Rule("SettingsRequirementModel", new() { ["DontDeleteChatMessageWhenRun"] = true })]);
        var plan = await PlanAsync();
        Assert.Contains(plan.Items, i => i.Group == MoveGroup.Settings && i.Kind == "Setting" && i.Name != "Settings you did not use" && i.Status == ProfileImportStatus.Skipped);
        Assert.DoesNotContain(plan.Tasks, task => task.Text == DeleteMessageRule.Review);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_shared_wait_without_a_duration_is_not_reported_as_imported(bool saved)
    {
        _w.AddChat("One", "one", [ImportWorld.Say("hi")], [ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 2, ["GroupName"] = "shared" })]);
        if (saved) _w.Source.Json["CooldownGroupAmounts"] = new JsonObject { ["shared"] = 0 };
        var plan = (await _w.ImportAsync()).Plan;
        Assert.Null(_w.Host.Command("One").ExtraRules?.Requirements);
        Assert.Contains(Item(plan, "One").Reasons, r => r.Text.Contains("no shared wait", StringComparison.Ordinal));
        if (saved) Assert.Equal(ProfileImportStatus.Skipped, Item(plan, "shared").Status);
    }

    [Fact]
    public async Task Waits_whose_names_only_differ_in_case_do_not_both_claim_their_time_moved()
    {
        _w.Source.Json["CooldownGroupAmounts"] = new JsonObject { ["songs"] = 15, ["SONGS"] = 45 };
        foreach (var (name, group) in new[] { ("Play", "songs"), ("Skip", "SONGS") })
            _w.AddChat(name, name, [ImportWorld.Say("hi")], [ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 2, ["GroupName"] = group })]);
        var plan = (await _w.ImportAsync()).Plan;
        foreach (var name in new[] { "Play", "Skip" })
        {
            Assert.Equal(15, _w.Host.Command(name).ExtraRules!.Requirements!.Single().Seconds);
            Assert.Contains(Item(plan, name).Reasons, r => r.Outcome == MoveOutcome.NeedsALook && r.Text.Contains("first", StringComparison.Ordinal));
        }
        Assert.Equal(ProfileImportStatus.Inside, Item(plan, "songs").Status);
        Assert.Equal(ProfileImportStatus.Skipped, Item(plan, "SONGS").Status);
        Assert.Contains("first", Item(plan, "SONGS").Why, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_negative_duration_cannot_promise_a_wait()
    {
        _w.AddChat("Play", "play", [ImportWorld.Say("hi")], [ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 0, ["IndividualAmount"] = -10 })]);
        var plan = (await _w.ImportAsync()).Plan;
        Assert.Null(_w.Host.Command("Play").ExtraRules?.Requirements);
        Assert.Contains(Item(plan, "Play").Reasons, r => r.Outcome == MoveOutcome.NeedsALook && r.Text.Contains("no wait", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_timer_and_its_schedule_can_be_left_out_separately(bool omitGroup)
    {
        _w.Source.Json["CommandGroups"] = new JsonObject { ["own"] = new JsonObject { ["Name"] = "own", ["TimerInterval"] = 5 } };
        _w.Source.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Clock", ["GroupName"] = "own", ["Platform"] = 3 }, [ImportWorld.Say("hi")]);
        var first = await PlanAsync();
        var leave = Item(first, omitGroup ? "own" : "Clock").Source;
        var plan = (await _w.Host.ImportAsync(first.Profile, new() { Leave = new HashSet<SourceId> { leave } })).Plan;
        Assert.Empty(_w.Host.Profile.Snapshot.TimerGroups);
        if (omitGroup) Assert.Contains(Item(plan, "Clock").Reasons, r => r.Text.Contains("timer group", StringComparison.Ordinal));
        else Assert.Equal(ProfileImportStatus.Skipped, Item(plan, "own").Status);
    }

    [Fact]
    public async Task Leaving_the_only_command_out_leaves_its_group_and_shared_cooldown_out()
    {
        _w.AddChat("One", "one", [ImportWorld.Say("hi")], [ImportWorld.Rule("SettingsRequirementModel"), ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 2, ["GroupName"] = "shared" })], fields: new() { ["GroupName"] = "used" });
        _w.Source.Json["CommandGroups"] = new JsonObject { ["used"] = new JsonObject { ["Name"] = "used" } };
        _w.Source.Json["CooldownGroupAmounts"] = new JsonObject { ["shared"] = 30 };
        _w.Source.Json["DeleteChatCommandsWhenRun"] = true;
        _w.Source.Json["IncludeUsernameWithRequirementErrors"] = true;
        var first = await PlanAsync();
        var plan = _w.Host.Import.Planner.Plan(first.Profile, first.Report, new() { Leave = new HashSet<SourceId> { Item(first, "One").Source } });
        Assert.Equal(ProfileImportStatus.Skipped, Item(plan, "One").Status);
        Assert.DoesNotContain(plan.Tasks, task => task.Text == DeleteMessageRule.Review);
        Assert.DoesNotContain(plan.Items, i => i.Group == MoveGroup.Settings && i.Status == ProfileImportStatus.Inside);
        foreach (var name in new[] { "used", "shared" })
        {
            Assert.Equal(ProfileImportStatus.Skipped, Item(plan, name).Status);
            Assert.Contains(plan.Report.Items.Single(i => i.Name == name).Reasons, r => r.Text == Item(plan, name).Why);
        }
    }

    [Fact]
    public async Task An_unused_custom_command_does_not_bring_its_group_or_cooldown()
    {
        _w.Source.AddCommand("CustomCommandModel", 0, new()
        {
            ["Name"] = "No start", ["GroupName"] = "Unused",
            ["Requirements"] = new JsonObject { ["Requirements"] = new JsonArray(ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 2, ["GroupName"] = "Unused time" })) },
        }, [ImportWorld.Say("hi")]);
        _w.Source.Json["CommandGroups"] = new JsonObject { ["Unused"] = new JsonObject { ["Name"] = "Unused" } };
        _w.Source.Json["CooldownGroupAmounts"] = new JsonObject { ["Unused time"] = 30 };
        var plan = await PlanAsync();
        foreach (var name in new[] { "No start", "Unused", "Unused time" })
        {
            Assert.Equal(ProfileImportStatus.Skipped, Item(plan, name).Status);
            Assert.Contains(plan.Report.Items.Single(i => i.Name == name).Reasons, r => r.Text == Item(plan, name).Why);
        }
    }

    [Fact]
    public async Task A_label_names_unused_display_options_but_never_the_private_map_keys_or_values()
    {
        const string marker = "PrivateMarker";
        var display = new JsonObject
        {
            ["IsEnabled"] = true, ["Type"] = 2, ["Format"] = "{Username}", ["CounterName"] = marker,
            [marker + "Future"] = false,
        };
        _w.Source.Json["OverlayWidgetsV3"] = new JsonArray(new JsonObject
        {
            ["Name"] = "Latest", ["IsEnabled"] = true,
            ["Item"] = new JsonObject { ["$type"] = "OverlayLabelV3Model", ["Type"] = 9, ["ID"] = Bag, ["Displays"] = new JsonObject { [marker] = display } },
        });
        var plan = await PlanAsync();
        Assert.Contains(Item(plan, "Latest").Reasons, r => r.IsLeftBehind && r.Text.Contains("counter name", StringComparison.Ordinal));
        Assert.True(plan.Report.UnknownCount > 0);
        foreach (var text in new[] { MoveReportText.Text(plan.Report), MoveReportText.Html(plan.Report), MoveReportText.Anonymous(plan.Report) })
            Assert.DoesNotContain(marker, text, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("$topbagtotalusername")]
    [InlineData("$topbaguniqueusername")]
    [InlineData("$topbagappleusername")]
    [InlineData("$topbagusername")]
    [InlineData("$userbagapple")]
    public async Task Codes_about_an_inventory_say_that_inventories_stay_behind(string code)
    {
        _w.Source.Json["Inventory"]![Bag]!["SpecialIdentifier"] = "bag";
        _w.AddChat("Ask", "ask", [ImportWorld.Say("It is " + code + "!")]);
        var item = (await PlanAsync()).Report.Items.Single(i => i.Name == "Ask");
        Assert.Contains(item.Reasons, r => r.Text == MoveReportBuilder.InventoryCode);
        Assert.DoesNotContain(item.TextCodes, c => c.Status == TextCodeStatus.Unknown);
    }

    [Theory]
    [InlineData("$topcoinsusername")]
    [InlineData("$topzebratotalusername")]
    public async Task Codes_about_something_else_do_not(string code)
    {
        _w.Source.Json["Inventory"]![Bag]!["SpecialIdentifier"] = "bag";
        _w.AddChat("Ask", "ask", [ImportWorld.Say("It is " + code + "!")]);
        Assert.DoesNotContain((await PlanAsync()).Report.Items.Single(i => i.Name == "Ask").Reasons, r => r.Text == MoveReportBuilder.InventoryCode);
    }
}
