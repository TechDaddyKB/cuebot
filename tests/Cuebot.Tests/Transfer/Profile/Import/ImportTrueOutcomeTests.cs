using System.Text.Json.Nodes;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>The report that is saved and shown has the plan's own decision about every item, not a promise of its own.</summary>
public sealed class ImportTrueOutcomeTests
{
    private static MoveItem Line(ProfileImportPlan plan, string name) => plan.Report.Items.Single(i => i.Name == name);

    private static SourceId Command(string id) => new(SourceSection.Commands, id);

    /// <summary>The text file, the web page and the anonymous counts.</summary>
    private static void Prints(ProfileImportPlan plan, string name, MoveOutcome outcome, string why)
    {
        var title = MoveTexts.Title(outcome);
        var text = MoveReportText.Text(plan.Report);
        Assert.Contains($"- {name} [{title}]", text, StringComparison.Ordinal);
        Assert.Contains($"    * {why}", text, StringComparison.Ordinal);
        Assert.Contains($"<strong>{name}</strong>: {title}", MoveReportText.Html(plan.Report), StringComparison.Ordinal);
        Assert.Contains($"  {title}: ", MoveReportText.Anonymous(plan.Report), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_command_that_was_left_out_is_not_promised()
    {
        await using var w = new ImportWorld();
        var hello = w.AddChat("Hello", "hello", [ImportWorld.Say("hi")]);
        var source = await w.ReadAsync();
        var plan = w.Host.Import.Planner.Plan(source);
        Assert.Equal(MoveOutcome.Ready, Line(plan, "Hello").Outcome);

        var without = await w.Host.Import.Planner.PlanAgainAsync(plan, new() { Leave = new HashSet<SourceId> { Command(hello) } });

        Assert.Equal(ProfileImportStatus.Skipped, without.Items.Single(i => i.Name == "Hello").Status);
        Prints(without, "Hello", MoveOutcome.StaysOff, "You left it out.");
        Assert.Equal(0, without.Report.Commands(MoveOutcome.Ready));
        // Taking it again makes the report new once more.
        Assert.Equal(MoveOutcome.Ready, Line(await w.Host.Import.Planner.PlanAgainAsync(without, new()), "Hello").Outcome);
        Assert.DoesNotContain(w.Host.Profile.Snapshot.Actions, a => a.Name == "Hello");
    }

    [Fact]
    public async Task What_a_left_out_item_would_have_needed_is_not_asked_for()
    {
        await using var w = new ImportWorld();
        var sound = w.AddChat("Horn", "horn", [SourceFixture.Step("SoundActionModel", 3, new() { ["FilePath"] = "/nowhere/horn.mp3", ["ActionType"] = 0, ["VolumeScale"] = 100 })]);
        var all = w.Host.Import.Planner.Plan(await w.ReadAsync());
        Assert.Contains(all.Tasks, t => t.Items.Contains("Horn"));

        var plan = w.Host.Import.Planner.Plan(all.Profile, all.Report, new() { Leave = new HashSet<SourceId> { Command(sound) } });

        Assert.Equal(["You left it out."], Line(plan, "Horn").Reasons.Select(r => r.Text));
        Assert.DoesNotContain(plan.Tasks, t => t.Items.Contains("Horn"));
        Assert.Equal(0, plan.Report.NotAccountedFor);
    }

    [Fact]
    public async Task What_was_deleted_or_changed_in_Cuebot_is_not_promised()
    {
        await using var w = new ImportWorld();
        w.AddChat("Hello", "hello", [ImportWorld.Say("hi")]);
        w.AddChat("Bye", "bye", [ImportWorld.Say("bye")]);
        await w.ImportAsync();
        w.Host.Edit(p => p.Actions.RemoveAll(a => a.Name == "Hello"));
        w.Host.Edit(p => p.Actions.Single(a => a.Name == "Bye").SubActions[0].Parameters["message"] = "see you");

        var plan = (await w.ImportAsync()).Plan;

        Assert.Equal(ProfileImportStatus.YouDeleted, plan.Items.Single(i => i.Name == "Hello").Status);
        Prints(plan, "Hello", MoveOutcome.StaysOff, "You deleted it in Cuebot, so it stays away.");
        Prints(plan, "Bye", MoveOutcome.Differs, "You changed it in Cuebot, so it stays as it is.");
        Assert.All(plan.Items.Where(i => i.Name is "Hello" or "Bye"), i => Assert.Equal((Line(plan, i.Name).Outcome, Line(plan, i.Name).Reasons), (i.Outcome, i.Reasons)));
    }

    [Fact]
    public async Task Rules_that_were_never_set_are_not_explained()
    {
        await using var w = new ImportWorld();
        w.AddChat("Hello", "hello", [ImportWorld.Say("hi")],
        [
            ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 0, ["IndividualAmount"] = 0 }),
            ImportWorld.Rule("ArgumentsRequirementModel", new() { ["Items"] = new JsonArray() }),
            ImportWorld.Rule("ThresholdRequirementModel", new() { ["Amount"] = 0, ["TimeSpan"] = 0 }),
            ImportWorld.Rule("SettingsRequirementModel", new() { ["DeleteChatMessageWhenRun"] = false, ["ShowOnChatContextMenu"] = false }),
        ]);
        w.AddChat("Bye", "bye", [ImportWorld.Say("bye")], [ImportWorld.Rule("ThresholdRequirementModel", new() { ["Amount"] = 5, ["TimeSpan"] = 30 })]);
        var plan = (await w.ImportAsync()).Plan;
        Assert.DoesNotContain(Line(plan, "Hello").Reasons, r => r.Where.Contains("Rule", StringComparison.Ordinal));
        Assert.Contains(Line(plan, "Bye").Reasons, r => r.Where.Contains("Rule", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("PatreonBenefitID", "5", "Patreon")]
    [InlineData("TrovoCustomRole", "Knight", "role")]
    [InlineData("YouTubeMembershipLevelID", "level-7", "YouTube membership level")]
    [InlineData("StreamingPlatform", 5, "platform")]
    [InlineData("UserRole", 1000, "role")]
    public async Task A_command_for_people_Cuebot_cannot_check_says_so_and_stays_off(string field, object value, string about)
    {
        await using var w = new ImportWorld();
        var rule = new JsonObject { ["UserRole"] = field == "YouTubeMembershipLevelID" ? 600 : 100 };
        rule[field] = JsonValue.Create(value);
        w.AddChat("Hello", "hello", [ImportWorld.Say("hi")], [ImportWorld.Rule("RoleRequirementModel", rule)]);
        var source = await w.ReadAsync();
        // The report without a plan says the same.
        var before = MoveReportBuilder.Build(source).Items.Single(i => i.Name == "Hello");

        var plan = (await w.ImportAsync()).Plan;

        Assert.Contains(w.Host.Command("Hello").ExtraRules!.Requirements!, r => r.Kind == RequirementKind.Unsupported);
        var item = plan.Items.Single(i => i.Name == "Hello");
        var why = Assert.Single(item.KeptOff);
        Assert.Contains(about, why, StringComparison.Ordinal);
        Assert.EndsWith("stays off.", why, StringComparison.Ordinal);
        foreach (var line in new[] { before, Line(plan, "Hello") })
        {
            Assert.Equal(MoveOutcome.StaysOff, line.Outcome);
            Assert.Contains(line.Reasons, r => r.Text == why);
            Assert.DoesNotContain(line.Reasons, r => r.Outcome == MoveOutcome.Differs && !r.IsLeftBehind);
        }
        Prints(plan, "Hello", MoveOutcome.StaysOff, $"Rule (Role): {why}");
        // What it was limited to did not come over, and that is told by name.
        Assert.Contains(Line(plan, "Hello").Reasons, r => r.IsLeftBehind && r.Text.Contains(SourceDetails.Label("RoleRequirementModel", field), StringComparison.Ordinal));
        if (value is string secret && secret.Length > 1) Assert.DoesNotContain(secret, MoveReportText.Text(plan.Report), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Every_reason_to_stay_off_is_in_the_report()
    {
        await using var w = new ImportWorld();
        w.AddChat("Take", "take", [ImportWorld.Say("hi")], [ImportWorld.Rule("InventoryRequirementModel", new() { ["InventoryID"] = SourceFixture.Bag, ["ItemID"] = SourceFixture.Apple, ["Amount"] = 2 })]);
        w.AddChat("Price", "price", [ImportWorld.Say("hi")], [ImportWorld.Rule("CurrencyRequirementModel", new() { ["CurrencyID"] = "c0000000-0000-4000-8000-0000000000ff", ["RequirementType"] = 0, ["MinAmount"] = 5 })]);
        w.AddChat("Rank", "rank", [ImportWorld.Say("hi")], [ImportWorld.Rule("RankRequirementModel", new() { ["RankSystemID"] = SourceFixture.Coins, ["RankName"] = "Gone", ["MatchType"] = 0 })]);
        w.AddChat("Crowd", "crowd", [ImportWorld.Say("hi")], [ImportWorld.Rule("ThresholdRequirementModel", new() { ["Amount"] = 3 }), ImportWorld.Rule("ThresholdRequirementModel", new() { ["Amount"] = 4 })]);

        var plan = (await w.ImportAsync()).Plan;

        foreach (var name in new[] { "Take", "Price", "Rank", "Crowd" })
        {
            var item = plan.Items.Single(i => i.Name == name);
            var line = Line(plan, name);
            Assert.NotEmpty(item.KeptOff);
            Assert.All(item.KeptOff, why => Assert.Contains(line.Reasons, r => r.Text.Contains(why, StringComparison.Ordinal)));
            Assert.Equal((MoveOutcome.StaysOff, MoveOutcome.StaysOff), (line.Outcome, item.Outcome));
        }
    }

    [Fact]
    public async Task The_report_stays_the_same_object_while_nothing_changes()
    {
        await using var w = new ImportWorld();
        var hello = w.AddChat("Hello", "hello", [ImportWorld.Say("hi")]);
        var plan = w.Host.Import.Planner.Plan(await w.ReadAsync(), options: new() { Leave = new HashSet<SourceId> { Command(hello) } });
        Assert.Same(plan.Report, w.Host.Import.Planner.Plan(plan.Profile, plan.Report, plan.Options).Report);
        Assert.NotSame(plan.Report, w.Host.Import.Planner.Plan(plan.Profile, plan.Report, new()).Report);
    }
}
