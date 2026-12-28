using System.Text.Json.Nodes;
using Cuebot.Core.Quotes;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class OutcomeReviewTests
{
    private const string Private = "private-value-4829";

    private static void CheckPrivacy(ProfileImportPlan plan)
    {
        Assert.Equal(0, plan.Report.NotAccountedFor);
        foreach (var text in new[] { MoveReportText.Text(plan.Report), MoveReportText.Html(plan.Report), MoveReportText.Anonymous(plan.Report) })
            Assert.DoesNotContain(Private, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_new_read_of_the_same_profile_cannot_reuse_the_old_report()
    {
        await using var w = new ImportWorld();
        var id = w.AddChat("Original", "hello", [ImportWorld.Say(Private)]);
        var planner = w.Host.Import.Planner;
        var first = planner.Plan(await w.ReadAsync());
        var saved = MoveReportText.Text(first.Report);
        w.Change(id, c => c["Name"] = "Replacement");
        var next = planner.Plan(await w.ReadAsync(), first.Report);
        Assert.Contains("Original", saved, StringComparison.Ordinal);
        Assert.Contains(next.Items, i => i.Name == "Replacement");
        Assert.DoesNotContain("Original", MoveReportText.Text(next.Report), StringComparison.Ordinal);
        await w.Host.Import.ApplyAsync(next);
        Assert.Equal("Replacement", w.Host.Action("Replacement").Name);
        CheckPrivacy(next);
    }

    [Fact]
    public async Task A_deleted_action_has_no_notes_to_review()
    {
        await using var w = new ImportWorld();
        var id = w.AddChat("Broken", "broken", [SourceFixture.Step("FutureActionModel", 901)]);
        var first = (await w.ImportAsync()).Plan;
        Assert.Contains(first.Tasks, t => t.Items.Contains("Broken"));
        w.Host.Edit(p => p.Actions.RemoveAll(a => a.Name == "Broken"));
        var again = (await w.ImportAsync()).Plan;
        Assert.Equal(ProfileImportStatus.YouDeleted, again.Items.Single(i => i.Name == "Broken").Status);
        Assert.DoesNotContain(again.Tasks, t => t.Items.Contains("Broken"));
        var restore = await w.Host.Import.Planner.PlanAgainAsync(again, new() { TakeBackupVersion = new HashSet<SourceId> { new(SourceSection.Commands, id) } });
        Assert.Contains(restore.Tasks, t => t.Items.Contains("Broken"));
    }

    [Fact]
    public async Task Duplicate_quote_numbers_leave_the_first_readable_quote_intact()
    {
        await using var w = new ImportWorld();
        w.Source.Quotes.AddRange([(1, Private, null, null), (2, " ", Private, null), (3, null, Private, null)]);
        w.Source.Write();
        using (var db = w.Source.Connect())
            SourceFixture.Run(db, "CREATE TABLE Q AS SELECT * FROM Quotes; INSERT INTO Q VALUES (1, 'Second', NULL, NULL); DROP TABLE Quotes; ALTER TABLE Q RENAME TO Quotes;");
        using var source = await w.Source.Reader().ReadAsync(w.Source.SettingsPath);
        var plan = (await w.Host.ImportAsync(source)).Plan;
        CheckPrivacy(plan);
        Assert.Equal(Private, w.Host.Get<QuoteStore>().Get(1)?.Text);
        Assert.Equal(4, plan.Items.Where(i => i.Source.Section == SourceSection.Quotes && i.Source.Key == "").Sum(i => i.Count));
        Assert.Contains(plan.Report.Items, i => i.Name == "Quotes with a number used twice" && i.Count == 1 && i.Outcome == MoveOutcome.StaysOff);
        Assert.False((await w.Host.ImportAsync(source)).Plan.HasChanges);
        await w.Host.Import.UndoAsync();
        Assert.Empty(w.Host.Get<QuoteStore>().All());
    }

    [Fact]
    public async Task Multiple_blockers_are_named_without_disclosing_their_values()
    {
        await using var w = new ImportWorld();
        w.AddChat("Double", "double", [ImportWorld.Say(Private)], [
            ImportWorld.Rule("RoleRequirementModel", new() { ["StreamingPlatform"] = 5, ["PatreonBenefitID"] = Private, ["UserRole"] = 600 }),
            ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 2, ["GroupName"] = "" }),
            ImportWorld.Rule("ArgumentsRequirementModel", new() { ["Items"] = new JsonArray(new JsonObject { ["Type"] = 99, ["Name"] = Private }) }),
            ImportWorld.Rule("UnknownRequirementModel", new() { ["Data"] = Private })]);
        var plan = (await w.ImportAsync()).Plan;
        CheckPrivacy(plan);
        var item = plan.Items.Single(i => i.Name == "Double");
        var line = plan.Report.Items.Single(i => i.Name == item.Name);
        Assert.Equal((MoveOutcome.StaysOff, MoveOutcome.StaysOff), (item.Outcome, line.Outcome));
        foreach (var text in new[] { "platform", "Patreon", "cooldown", "words", "does not know" })
            Assert.Contains(line.Reasons, r => r.Text.Contains(text, StringComparison.Ordinal));
        Assert.All(item.KeptOff, why => Assert.Contains(line.Reasons, r => r.Text.Contains(why, StringComparison.Ordinal)));
        Assert.False(w.Host.Command("Double").Enabled);
    }

    [Fact]
    public async Task Duplicate_command_ids_have_independent_choices_and_counts()
    {
        await using var w = new ImportWorld();
        var first = w.AddChat("First", "first", [ImportWorld.Say(Private)]);
        var second = w.AddChat("Second", "second", [ImportWorld.Say(Private)]);
        w.Change(second, c => c["ID"] = first);
        var start = w.Host.Import.Planner.Plan(await w.ReadAsync());
        var saved = MoveReportText.Text(start.Report);
        var choice = start.Items.Single(i => i.Name == "Second").Source;
        var plan = await w.Host.Import.Planner.PlanAgainAsync(start, new() { Leave = new HashSet<SourceId> { choice } });
        CheckPrivacy(plan);
        var text = MoveReportText.Text(plan.Report);
        Assert.DoesNotContain("You left it out.", saved, StringComparison.Ordinal);
        Assert.Contains("You left it out.", text, StringComparison.Ordinal);
        Assert.Equal(1, plan.Report.Commands(MoveOutcome.StaysOff));
        Assert.Contains("  Stays off: 1", MoveReportText.Anonymous(plan.Report), StringComparison.Ordinal);
        await w.Host.Import.ApplyAsync(plan);
        Assert.Contains(w.Host.Profile.Snapshot.Actions, a => a.Name == "First");
        Assert.DoesNotContain(w.Host.Profile.Snapshot.Actions, a => a.Name == "Second");
        Assert.DoesNotContain("All of them are kept.", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Several_incomplete_accounts_are_counted_after_switching_too()
    {
        await using var w = new ViewerWorld();
        var id = w.Add("Twitch:11", 20, 30, name: Private);
        var row = w.Source.Viewers[0];
        var data = JsonNode.Parse((string)row.Data!)!;
        data["PlatformData"]!["Kick"] = new JsonObject { ["Platform"] = 7, ["DisplayName"] = Private };
        data["PlatformData"]!["Trovo"] = new JsonObject { ["Platform"] = 5, ["Roles"] = new JsonArray(800) };
        data["PlatformData"]!["YouTube"] = new JsonObject { ["Platform"] = 3, ["FollowDate"] = ViewerWorld.Ago(7) };
        w.Source.Viewers[0] = row with { Data = data.ToJsonString() };
        var before = await w.PlanAsync();
        var applied = (await w.ImportAsync()).Plan;
        var repeat = (await w.ImportAsync()).Plan;
        Assert.False(repeat.HasChanges);
        w.Viewers.SetSwitched(true);
        w.Change(id, 75, 80);
        var skipped = (await w.ImportAsync()).Plan;
        Assert.Equal((20, 30), (w.Own("twitch", "11"), w.Minutes("twitch", "11")));
        Assert.Equal((80, 0), (skipped.Viewers!.Minutes.Source, skipped.Viewers.Minutes.Written));
        foreach (var plan in new[] { before, applied, repeat, skipped })
        {
            CheckPrivacy(plan);
            const string note = "3 accounts without ID or name could not be used.";
            Assert.Contains(note, MoveReportText.Text(plan.Report), StringComparison.Ordinal);
            Assert.Contains(note, MoveReportText.Html(plan.Report), StringComparison.Ordinal);
        }
        await w.Host.Import.UndoAsync();
        Assert.Empty(w.Watch.ExactMinutes());
    }

    [Fact]
    public async Task Invalid_price_rank_tier_and_cooldown_have_concrete_reasons()
    {
        await using var w = new ImportWorld();
        w.Source.Json["Currency"]![SourceFixture.Coins]!["Ranks"] = new JsonArray(new JsonObject { ["Name"] = "Bud", ["Amount"] = 10 });
        w.AddChat("Price", "price", [ImportWorld.Say(Private)], [ImportWorld.Rule("CurrencyRequirementModel", new() { ["CurrencyID"] = SourceFixture.Coins, ["RequirementType"] = 2, ["MinAmount"] = 25, ["MaxAmount"] = 5 })]);
        w.AddChat("Rank", "rank", [ImportWorld.Say(Private)], [ImportWorld.Rule("RankRequirementModel", new() { ["RankSystemID"] = SourceFixture.Coins, ["RankName"] = "Bud", ["MatchType"] = 99 })]);
        w.AddChat("Tier", "tier", [ImportWorld.Say(Private)], [ImportWorld.Rule("RoleRequirementModel", new() { ["UserRole"] = 600, ["SubscriberTier"] = 99 })]);
        w.AddChat("Cooldown", "cooldown", [ImportWorld.Say(Private)], [ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 99 })]);
        var plan = (await w.ImportAsync()).Plan;
        CheckPrivacy(plan);
        foreach (var name in new[] { "Price", "Rank", "Tier", "Cooldown" })
        {
            var why = Assert.Single(plan.Items.Single(i => i.Name == name).KeptOff);
            Assert.Contains(name, why, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(why, MoveReportText.Text(plan.Report), StringComparison.Ordinal);
            Assert.False(w.Host.Command(name).Enabled);
        }
        Assert.Equal(4, plan.Report.Commands(MoveOutcome.StaysOff));
    }

    [Fact]
    public async Task A_refused_quote_needs_no_date_choice()
    {
        await using var w = new ImportWorld();
        w.Host.Get<QuoteStore>().Add("Mine");
        w.Source.Quotes.Add((1, Private, null, "01/02/2024 10:00:00 +01:00"));
        var plan = (await w.ImportAsync()).Plan;
        Assert.Equal("Mine", w.Host.Get<QuoteStore>().Get(1)?.Text);
        Assert.Equal(1, plan.Report.Count(MoveGroup.Quotes, MoveOutcome.StaysOff));
        Assert.Equal(0, plan.Questions.UnclearQuoteDates);
        Assert.DoesNotContain(plan.Tasks, t => t.Text == QuoteRules.Question);
        Assert.DoesNotContain(QuoteRules.Question, MoveReportText.Text(plan.Report), StringComparison.Ordinal);
        CheckPrivacy(plan);
    }

    [Fact]
    public async Task A_rule_only_in_a_rejected_backup_cannot_block_the_local_command()
    {
        await using var w = new ImportWorld();
        var id = w.AddChat("Local", "local", [ImportWorld.Say("hi")]);
        await w.ImportAsync();
        w.Host.Edit(p => p.Actions.Single(a => a.Name == "Local").SubActions[0].Parameters["message"] = "local edit");
        w.Change(id, c => c["Requirements"]!["Requirements"] = new JsonArray(ImportWorld.Rule("RoleRequirementModel",
            new() { ["UserRole"] = 100, ["PatreonBenefitID"] = Private })));
        var plan = (await w.ImportAsync()).Plan;
        CheckPrivacy(plan);
        var item = plan.Items.Single(i => i.Name == "Local");
        Assert.Equal(ProfileImportStatus.YouChanged, item.Status);
        Assert.Equal("local edit", w.Host.Action("Local").SubActions[0].Parameters["message"]);
        Assert.Equal(MoveOutcome.Differs, plan.Report.Items.Single(i => i.Name == item.Name).Outcome);
        Assert.Equal(MoveOutcome.Differs, item.Outcome);
        Assert.Empty(item.KeptOff);
        var take = await w.Host.Import.Planner.PlanAgainAsync(plan, new() { TakeBackupVersion = new HashSet<SourceId> { item.Source } });
        Assert.Equal(MoveOutcome.StaysOff, take.Report.Items.Single(i => i.Name == item.Name).Outcome);
        Assert.Contains("Patreon", MoveReportText.Text(take.Report), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Leaving_every_quote_out_keeps_local_numbering()
    {
        await using var w = new ImportWorld();
        w.Source.Quotes.Add((8, Private, null, "01/02/2024 10:00:00 +01:00"));
        var source = await w.ReadAsync();
        var plan = (await w.Host.ImportAsync(source, new() { Leave = source.Quotes.Select(q => q.Id).ToHashSet() })).Plan;
        Assert.Equal(1, plan.Report.Count(MoveGroup.Quotes, MoveOutcome.StaysOff));
        Assert.False(w.Host.Get<QuoteStore>().State().FromHighest);
        Assert.Equal(0, plan.Questions.UnclearQuoteDates);
        Assert.DoesNotContain(QuoteRules.Question, MoveReportText.Text(plan.Report), StringComparison.Ordinal);
    }
}
