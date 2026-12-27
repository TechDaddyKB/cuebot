using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Tests.Commands;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ImportBoundaryTests
{
    [Fact]
    public async Task Import_and_undo_leave_a_Streamer_bot_pack_with_the_same_names_intact()
    {
        await using var w = new ImportWorld();
        var transfer = w.Host.Get<TransferService>();
        await transfer.ApplyAsync(transfer.Preview("""
            {"data":{
                "actions":[{"name":"HELLO","group":"Chat","subActions":[{"type":"Delay","delay":500}]}],
                "commands":[{"name":"HELLO","command":"!HELLO"}],
                "queues":[{"name":"Chat commands (imported)"}]
            }}
            """));
        var before = w.Host.State();
        var action = w.Host.Action("HELLO");
        var command = w.Host.Command("HELLO");
        w.AddChat("Hello", "hello", [Say("Hi")], fields: new() { ["GroupName"] = "chat" });
        await w.ImportAsync();
        Assert.NotEqual(action.Id, w.Host.Action("Hello (2)").Id);
        Assert.NotEqual(command.Id, w.Host.Command("Hello (2)").Id);
        Assert.NotEqual("Chat", w.Host.Action("Hello (2)").Group, StringComparer.OrdinalIgnoreCase);
        await w.Host.Import.UndoAsync();
        Assert.Equal(before, w.Host.State());
    }

    [Fact]
    public async Task A_plan_belongs_to_the_Cuebot_profile_that_made_it()
    {
        await using var w = new ImportWorld();
        var profile = "first";
        w.Host.Import.ActiveProfile = () => (profile, false);
        var plan = w.Host.Import.Planner.Plan(await w.ReadAsync());
        profile = "second";
        await Assert.ThrowsAsync<ImportProfileChangedException>(() => w.Host.Import.ApplyAsync(plan));
        Assert.False(w.Host.Globals.Contains("wins"));
    }

    [Fact]
    public async Task A_second_source_with_the_same_ids_never_takes_over_existing_groups_or_items()
    {
        await using var w = new ImportWorld();
        var host = w.Host;
        w.AddChat("Hi", "hello", [Step("CommandActionModel", 20, new() { ["ActionType"] = 3, ["CommandGroupName"] = "fun" })],
            fields: new() { ["GroupName"] = "Fun" });
        w.Source.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Tip" }, [Say("Water")]);
        host.Edit(p =>
        {
            p.Actions.Add(new() { Name = "HI", Group = "FUN" });
            p.Queues.Add(new() { Name = "CHAT COMMANDS (IMPORTED)" });
            p.TimerGroups = [new() { Name = "TIMERS" }];
        });
        host.Commands.Save(new() { Name = "hi", Group = "fUn", Commands = ["!HELLO"] });
        host.Globals.Set("WINS", "mine", persist: true);
        var before = host.State();
        await w.ImportAsync();
        var first = host.Action("Hi (2)");
        Assert.NotEqual("FUN", first.Group, StringComparer.OrdinalIgnoreCase);
        Assert.Equal(first.Group, host.Command("Hi (2)").Group);
        Assert.All(first.SubActions.Single().Branches["Steps"], step => Assert.Equal(first.Group, step.Parameters["group"]));
        Assert.Equal("Chat commands (imported) (2)", first.Queue);
        Assert.Contains(host.Profile.Snapshot.TimerGroups, t => t.Name == "Timers (2)");
        Assert.Equal("mine", host.Globals.Get("wins"));
        var after = host.State();
        w.Source.Json["ID"] = Guid.NewGuid().ToString();
        await w.ImportAsync();
        Assert.NotEqual(first.Group, host.Action("Hi (3)").Group, StringComparer.OrdinalIgnoreCase);
        Assert.False((await w.ImportAsync()).Plan.HasChanges);
        await host.Import.UndoAsync();
        Assert.Equal(after, host.State());
        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task Replacing_only_the_rules_requires_approval_again_even_after_undo_and_export()
    {
        await using var w = new ImportWorld();
        var host = w.Host;
        var id = w.AddChat("Hello", "hello", [Say("Hi")]);
        var original = await w.ReadAsync();
        await host.ImportAsync(original);
        host.Edit(p =>
        {
            var action = p.Actions.Single();
            action.Enabled = true;
            StepApproval.Approve(action, []);
        });
        w.Change(id, c => c["Triggers"] = new JsonArray("different"));
        await w.ImportAsync();
        Check();
        await host.Import.UndoAsync();
        Check();
        var transfer = host.Get<TransferService>();
        var text = transfer.ExportString(new() { ActionIds = { host.Action("Hello").Id } });
        var other = w.Open("other").Get<TransferService>();
        var copy = Assert.Single(BundleImporter.Resolve(other.Preview(text), TransferTarget.Empty).Actions);
        Assert.True(StepApproval.IsLocked(copy));
        Assert.False(copy.Enabled);
        Assert.False((await host.ImportAsync(original)).Plan.HasChanges);

        void Check()
        {
            Assert.True(StepApproval.IsLocked(host.Action("Hello")));
            Assert.False(host.Action("Hello").Enabled);
        }
    }

    [Fact]
    public async Task No_chat_text_can_start_rules_without_words()
    {
        await using var w = new ImportWorld();
        w.Source.AddCommand("ActionGroupCommandModel", 4, new()
        {
            ["Name"] = "Only inside",
            ["Requirements"] = new JsonObject { ["Requirements"] = new JsonArray(Rule("CooldownRequirementModel", new() { ["Type"] = 0, ["IndividualAmount"] = 9 })) },
        }, [Say("x")]);
        await w.ImportAsync();
        var rule = w.Host.Command("Only inside");
        Assert.True(rule.Enabled);
        Assert.False(rule.Include);
        w.Host.Edit(p => p.Actions.Single().Enabled = true);
        var engine = w.Host.Get<ActionEngine>();
        engine.Start();
        foreach (var text in new[] { "", " ", "!", "!Only inside", rule.Name, rule.Id.ToString(), "anything" })
            Assert.Empty(w.Host.Get<CommandService>().Handle(Chat.Message(text)));
        Assert.Empty(engine.History.Entries);
    }

    [Theory]
    [InlineData(false, "!say hello  there", " there")]
    [InlineData(true, "some SAY HELLO  there", "there")]
    [InlineData(true, "some say hello! there", null)]
    public async Task Phrases_keep_their_boundaries_and_arguments(bool anywhere, string text, string? input)
    {
        await using var w = new ImportWorld();
        w.AddChat("Hi", "", [Say("Hi")], fields: new() { ["Triggers"] = new JsonArray("say hello"), ["Wildcards"] = anywhere });
        await w.ImportAsync();
        Assert.Equal(input, CommandCandidate.Choose(null, w.Host.Command("Hi"), text)?.Match.Input);
    }
}
