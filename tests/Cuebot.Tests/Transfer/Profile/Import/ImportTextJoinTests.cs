using Cuebot.Core.Transfer.Profile.Reports;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ImportTextJoinTests
{
    [Fact]
    public async Task Imported_names_follow_writes_and_local_names_end_at_the_command_boundary()
    {
        await using var world = new ImportWorld();
        world.Host.Globals.Set("wins", "mine", persist: true);
        world.Host.Globals.Set("color", "blue", persist: true);
        world.AddChat("Set", "set", [
            Step("SpecialIdentifierActionModel", 12, new() { ["SpecialIdentifierName"] = "color", ["MakeGloballyUsable"] = true, ["ReplacementText"] = "red" }),
            Step("SpecialIdentifierActionModel", 12, new() { ["SpecialIdentifierName"] = "local", ["ReplacementText"] = "$username" }),
            Say("$color $wins $winsdisplay $local")]);
        world.AddChat("Read", "read", [Say("$local $wins $color")]);
        var plan = (await world.ImportAsync()).Plan;
        var steps = world.Host.Action("Set").SubActions;
        Assert.Equal("color2", steps[0].Parameters["name"]);
        Assert.Equal("%userName%", steps[1].Parameters["value"]);
        Assert.Equal("~color2~ ~wins2~ ~wins2:#,0.##~ %local%", steps[2].Parameters["message"]);
        Assert.Empty(plan.Items.Single(i => i.Name == "Set").KeptOff);
        Assert.Contains(plan.Items.Single(i => i.Name == "Read").KeptOff, r => r.Contains("$local"));
        Assert.Contains(plan.Report.Items.Single(i => i.Name == "Read").TextCodes, c => c.Name == "local" && c.Status == TextCodeStatus.Unknown);
        Assert.False(world.Host.Action("Read").Enabled);
        world.Host.Globals.Set("color2", "red", persist: false);
        Assert.False((await world.ImportAsync()).Plan.HasChanges);
        Assert.False(world.Host.Globals.Contains("wins3"));
        world.Host.Globals.Set("color2", "mine as well", persist: true);
        var updated = world.Host.Import.Planner.Plan(await world.ReadAsync());
        Assert.Contains(updated.Items.Single(i => i.Name == "Set").Notes, n => n.Contains("color3"));
    }

    [Fact]
    public async Task Unused_fields_and_disabled_steps_do_not_block_a_command()
    {
        await using var world = new ImportWorld();
        world.AddChat("Plain", "plain", [
            Step("ChatActionModel", 1, new() { ["ChatText"] = "literal %user%", ["WhisperUserName"] = "$odd" }),
            Step("ChatActionModel", 1, new() { ["ChatText"] = "$odd", ["Enabled"] = false })]);
        var plan = (await world.ImportAsync()).Plan;
        Assert.Empty(plan.Items.Single(i => i.Name == "Plain").KeptOff);
        Assert.Empty(plan.Report.Items.Single(i => i.Name == "Plain").TextCodes);
        Assert.True(world.Host.Action("Plain").SourceText);
    }
}
