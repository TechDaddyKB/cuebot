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
