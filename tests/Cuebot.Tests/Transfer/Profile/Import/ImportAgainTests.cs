using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>What the ledger is for: the same backup again, a newer one, and what the streamer did in between.</summary>
public sealed class ImportAgainTests : IAsyncLifetime
{
    private readonly ImportWorld _w = new();
    private readonly string _hello, _timer;

    public ImportAgainTests()
    {
        _hello = _w.AddChat("Hello", "hello hi", [Say("Hello there")]);
        _timer = _w.Source.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Tip" }, [Say("Drink water")]);
    }

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => _w.DisposeAsync().AsTask();

    private ImportHost H => _w.Host;

    private static string Text(object value) => JsonSerializer.Serialize(value, Json.Options);

    private static ProfileImportItem Item(ProfileImportPlan plan, string name) => plan.Items.Single(i => i.Name == name);

    private async Task<ProfileImportPlan> PlanAsync(ProfileImportOptions? options = null) => H.Import.Planner.Plan(await _w.ReadAsync(), options: options);

    [Fact]
    public async Task Planning_changes_nothing()
    {
        var before = H.State();
        var plan = await PlanAsync();
        Assert.True(plan.HasChanges);
        Assert.Equal(before, H.State());
        H.Save();
        Assert.DoesNotContain(Directory.GetFiles(H.Folder), f => Path.GetFileName(f).StartsWith("import-", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Everything_comes_in_off_and_to_be_approved()
    {
        var result = await _w.ImportAsync();

        Assert.Equal(ProfileImportStatus.New, Item(result.Plan, "Hello").Status);
        var action = H.Action("Hello");
        Assert.False(action.Enabled);
        Assert.True(StepApproval.IsLocked(action));
        Assert.True(action.ContinueAfterFailure);
        Assert.Null(action.SourceText);
        var command = H.Command("Hello");
        Assert.False(command.Enabled);
        Assert.Equal(["!hello", "!hi"], command.Commands);
        Assert.Equal(command.Id.ToString("D"), Assert.Single(action.Triggers).Settings["command"]);
        Assert.False(Assert.Single(H.Profile.Snapshot.TimerGroups).Enabled);
        Assert.Equal(7L, H.Globals.GetValue("wins"));
        Assert.True(H.Globals.IsPersisted("wins"));
        Assert.Contains(H.Import.ToDo, t => t.Kind == MoveTaskKind.Review);
    }

    [Fact]
    public async Task The_same_backup_again_changes_nothing_also_after_a_restart()
    {
        await _w.ImportAsync();
        var before = H.State();
        await _w.RestartAsync();
        Assert.Equal(before, H.State());

        var ledger = File.ReadAllText(Path.Combine(H.Folder, ImportLedger.FileName));
        var again = await _w.ImportAsync();

        Assert.False(again.Plan.HasChanges);
        Assert.Equal(ProfileImportStatus.Unchanged, Item(again.Plan, "Hello").Status);
        Assert.Equal(0, again.Plan.Count(ProfileImportStatus.New) + again.Plan.Count(ProfileImportStatus.Changed));
        Assert.Equal(before, H.State());
        Assert.Equal(ledger, File.ReadAllText(Path.Combine(H.Folder, ImportLedger.FileName)));
        Assert.NotNull(H.Import.PreviewUndo());   // the first import can still be taken back
    }

    [Fact]
    public async Task Using_an_item_is_not_editing_it()
    {
        await _w.ImportAsync();
        H.Edit(p =>
        {
            foreach (var action in p.Actions.Where(a => a.Review is not null))
            {
                StepApproval.Approve(action, StepApproval.Pending(action).Select(s => s.Hash));
                action.Enabled = true;
            }
            p.TimerGroups!.ForEach(g => g.Enabled = true);
        });
        H.Commands.SetEnabled(H.Command("Hello").Id, true);
        Assert.False((await PlanAsync()).HasChanges);

        _w.Change(_hello, c => c["Actions"] = new JsonArray(Say("New words")));
        var result = await _w.ImportAsync();

        // A changed action needs approval and must be switched on again.
        Assert.Equal(ProfileImportStatus.Changed, Item(result.Plan, "Hello").Status);
        var action = H.Action("Hello");
        Assert.False(action.Enabled);
        Assert.True(StepApproval.IsLocked(action));
        Assert.Equal("New words", action.SubActions[0].Parameters["message"]);
        Assert.True(H.Command("Hello").Enabled);
        Assert.False(StepApproval.IsLocked(H.Action("Tip")));
    }

    [Fact]
    public async Task A_newer_backup_updates_only_what_changed()
    {
        await _w.ImportAsync();
        var (id, tip) = (H.Action("Hello").Id, H.Action("Tip"));
        _w.Change(_hello, c => (c["Name"], c["Triggers"]) = ("Welcome", new JsonArray("welcome")));
        _w.Source.Json["Counters"]!["wins"]!["Amount"] = 9;

        var result = await _w.ImportAsync();

        Assert.Equal(2, result.Plan.Count(ProfileImportStatus.Changed));
        Assert.Equal(id, H.Action("Welcome").Id);
        Assert.Equal(["!welcome"], H.Command("Welcome").Commands);
        Assert.Equal(9L, H.Globals.GetValue("wins"));
        Assert.DoesNotContain(H.Profile.Snapshot.Actions, a => a.Name == "Hello");
        Assert.Equal(Text(tip), Text(H.Action("Tip")));
    }

    [Theory]
    [InlineData("action")]
    [InlineData("command")]
    public async Task An_edited_item_is_kept_with_all_its_parts(string part)
    {
        await _w.ImportAsync();
        if (part == "action") H.Edit(p => p.Actions.Single(a => a.Name == "Hello").SubActions[0].Parameters["message"] = "Mine");
        else
        {
            var mine = H.Command("Hello");
            mine.Commands = ["!mine"];
            H.Commands.Save(mine);
        }
        var before = H.State();

        var same = Item(await PlanAsync(), "Hello");
        Assert.Equal((ProfileImportStatus.YouChanged, false), (same.Status, same.BackupIsNewer));

        _w.Change(_hello, c => (c["Triggers"], c["Actions"]) = (new JsonArray("newer"), new JsonArray(Say("Newer"))));
        var result = await _w.ImportAsync();
        var kept = Item(result.Plan, "Hello");
        Assert.Equal((ProfileImportStatus.YouChanged, true), (kept.Status, kept.BackupIsNewer));
        Assert.Contains("You changed it", kept.Why);
        Assert.Equal(before, H.State());

        await _w.ImportAsync(new() { TakeBackupVersion = new HashSet<SourceId> { kept.Source } });
        Assert.Equal(("Newer", "!newer"), (H.Action("Hello").SubActions[0].Parameters["message"], H.Command("Hello").Commands[0]));
        Assert.False((await PlanAsync()).HasChanges);
    }

    [Fact]
    public async Task A_renamed_source_counter_cannot_claim_an_equal_global()
    {
        H.Globals.SetValue("mine", 7L, persist: true);
        await _w.ImportAsync();
        var counter = _w.Source.Json["Counters"]!["wins"]!;
        counter["Name"] = "MINE";
        counter["Amount"] = 99;
        var newer = await _w.ImportAsync();
        Assert.Equal(7L, H.Globals.GetValue("mine"));
        Assert.Equal(99L, H.Globals.GetValue("MINE2"));
    }

    [Fact]
    public async Task Undo_reports_a_deleted_action_and_keeps_its_other_half()
    {
        await _w.ImportAsync();
        H.Edit(p => p.Actions.RemoveAll(a => a.Name == "Hello"));
        Assert.Contains(H.Import.PreviewUndo()!.Kept, k => k.Kind == "actions");
        await H.Import.UndoAsync();
        Assert.NotNull(H.Command("Hello"));
        Assert.Equal(ProfileImportStatus.YouDeleted, Item(await PlanAsync(), "Hello").Status);
    }

    [Fact]
    public async Task A_deleted_item_does_not_come_back_by_itself()
    {
        await _w.ImportAsync();
        H.Edit(p => p.Actions.RemoveAll(a => a.Name == "Hello"));
        H.Globals.Remove("wins");
        _w.Change(_hello, c => c["Triggers"] = new JsonArray("newer"));

        var result = await _w.ImportAsync();

        Assert.Equal((ProfileImportStatus.YouDeleted, ProfileImportStatus.YouDeleted), (Item(result.Plan, "Hello").Status, Item(result.Plan, "wins").Status));
        Assert.DoesNotContain(H.Profile.Snapshot.Actions, a => a.Name == "Hello");
        Assert.False(H.Globals.Contains("wins"));
        Assert.Equal("!hello", H.Command("Hello").Commands[0]);   // the other half of a deleted item is left alone

        await _w.ImportAsync(new() { TakeBackupVersion = new HashSet<SourceId> { Item(result.Plan, "Hello").Source } });
        Assert.False(H.Action("Hello").Enabled);
        Assert.Equal("!newer", H.Command("Hello").Commands[0]);
    }

    [Fact]
    public async Task An_item_can_be_left_out()
    {
        var plan = await PlanAsync();
        var result = await H.ImportAsync(plan.Profile, new() { Leave = new HashSet<SourceId> { Item(plan, "Hello").Source } });
        Assert.Equal(ProfileImportStatus.Skipped, Item(result.Plan, "Hello").Status);
        Assert.DoesNotContain(H.Commands.Snapshot, c => c.Name == "Hello");
        Assert.NotNull(H.Action("Tip"));
        Assert.Equal(ProfileImportStatus.New, Item(await PlanAsync(), "Hello").Status);
    }

    [Fact]
    public async Task A_renamed_target_is_not_an_edit_of_what_runs_it()
    {
        _w.AddChat("Caller", "call", [SourceFixture.Step("CommandActionModel", 20, new() { ["ActionType"] = 0, ["CommandID"] = _hello })]);
        await _w.ImportAsync();
        Assert.Equal("Hello", H.Action("Caller").SubActions[0].Parameters["action"]);

        H.Edit(p =>
        {
            p.Actions.Single(a => a.Name == "Hello").Name = "Greeting";
            p.Actions.Single(a => a.Name == "Caller").SubActions[0].Parameters["action"] = "Greeting";
        });
        var plan = await PlanAsync();
        Assert.Equal((ProfileImportStatus.Unchanged, ProfileImportStatus.YouChanged), (Item(plan, "Caller").Status, Item(plan, "Hello").Status));

        H.Edit(p => p.Actions.RemoveAll(a => a.Name == "Greeting"));
        plan = await PlanAsync();
        Assert.Equal((ProfileImportStatus.Unchanged, ProfileImportStatus.YouDeleted), (Item(plan, "Caller").Status, Item(plan, "Hello").Status));
        Assert.Contains(Item(plan, "Caller").Reasons, r => r.Text.Contains("Check the action it runs", StringComparison.Ordinal));
    }

    [Fact]
    public async Task What_is_in_Cuebot_already_keeps_its_place()
    {
        var own = new CommandDefinition { Name = "Hello", Commands = ["!hi"] };
        H.Commands.Save(own);
        H.Edit(p => p.Actions.Add(new() { Name = "Hello" }));
        H.Globals.Set("wins", "mine", persist: true);

        var result = await _w.ImportAsync();

        Assert.Equal("mine", H.Globals.Get("wins"));
        Assert.Equal(7L, H.Globals.GetValue("wins2"));
        Assert.Contains(Item(result.Plan, "wins").Notes, n => n.Contains("already has a variable"));
        Assert.Equal(["!hi"], H.Command("Hello").Commands);
        var hello = Item(result.Plan, "Hello");
        Assert.Contains(hello.Notes, n => n.Contains("already has an action"));
        Assert.Contains(hello.KeptOff, k => k.Contains("!hi"));   // the same word: it stays off until one of them changes
        Assert.Equal(["!hello", "!hi"], H.Command("Hello (2)").Commands);
        Assert.False(H.Action("Hello (2)").Enabled);
        Assert.DoesNotContain(result.SwitchedOff, i => i.Name == "Hello (2)");
        Assert.Contains(result.SwitchedOff, i => i.Name == "Tip");

        Assert.False((await PlanAsync()).HasChanges);   // the other name is no edit either
    }

    [Fact]
    public async Task Ids_come_from_the_source_so_another_Cuebot_gets_the_same_ones()
    {
        await _w.ImportAsync();
        var other = _w.Open("other");
        await other.ImportAsync(await _w.ReadAsync());
        Assert.Equal(H.Action("Tip").Id, other.Action("Tip").Id);
        Assert.Equal(H.Command("Hello").Id, other.Command("Hello").Id);
        Assert.NotEqual(Guid.Parse(_timer), H.Action("Tip").Id);
    }

    [Fact]
    public async Task Tasks_are_ticked_off_and_stay_so()
    {
        await _w.ImportAsync();
        var task = H.Import.ToDo.First(t => t.Kind == MoveTaskKind.Review);
        Assert.True(H.Import.SetDone(task.Id, true));
        Assert.False(H.Import.SetDone(Guid.NewGuid(), true));
        Assert.False((await PlanAsync()).HasChanges);

        await _w.RestartAsync();
        _w.AddChat("More", "more", [Say("x")]);
        await _w.ImportAsync();
        Assert.True(H.Import.ToDo.Single(t => t.Id == task.Id).Done);
        Assert.True(H.Import.SetDone(task.Id, false));
        Assert.False(H.Import.ToDo.Single(t => t.Id == task.Id).Done);
    }
}
