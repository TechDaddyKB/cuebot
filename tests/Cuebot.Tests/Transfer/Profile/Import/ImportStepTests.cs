using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Tests.Commands;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>One step after the other: what it becomes, and that it then does the same.</summary>
public sealed class ImportStepTests : IAsyncLifetime
{
    private readonly ImportWorld _w = new();

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => _w.DisposeAsync().AsTask();

    private ImportHost H => _w.Host;

    private static JsonObject Count(string amount = "1", int mode = 0, string name = "wins") =>
        Step("CounterActionModel", 8, new() { ["CounterName"] = name, ["ActionType"] = mode, ["Amount"] = amount });

    private static JsonObject If(int compare, string one, string two, string three = "", int combine = 0, params JsonNode[] steps) => Step("ConditionalActionModel", 17, new()
    {
        ["Operator"] = combine, ["Clauses"] = new JsonArray(new JsonObject { ["ComparisionType"] = compare, ["Value1"] = one, ["Value2"] = two, ["Value3"] = three }),
        ["Actions"] = new JsonArray(steps),
    });

    private static JsonObject Command(int mode, string? id = null, JsonObject? fields = null)
    {
        var step = Step("CommandActionModel", 20, new() { ["ActionType"] = mode, ["CommandID"] = id });
        foreach (var (key, value) in fields ?? []) step[key] = value?.DeepClone();
        return step;
    }

    /// <summary>Imports one command with these steps and returns its Cuebot steps.</summary>
    private async Task<List<SubActionDefinition>> StepsAsync(params JsonNode[] steps)
    {
        _w.AddChat("Test", "test", new JsonArray(steps));
        await _w.ImportAsync();
        return H.Action("Test").SubActions;
    }

    /// <summary>Approves and runs it, and returns the counter.</summary>
    private async Task<long> RunAsync(params (string Key, object? Value)[] args)
    {
        H.Edit(p => p.Actions.ForEach(a =>
        {
            a.Enabled = true;
            StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
        }));
        await H.Get<ActionEngine>().RunAsync(H.Action("Test"), Chat.Message("!test", extra: args.ToDictionary(a => a.Key, a => a.Value)).Args);
        return Convert.ToInt64(H.Globals.GetValue("wins"));
    }

    private static void AssertPlaceholder(SubActionDefinition step) =>
        Assert.True(!step.Enabled && TransferReferences.Walk([step]).Any(s => s.Parameters.GetValueOrDefault(BundleImporter.PlaceholderMarkerKey) == SourceStepTranslators.PlaceholderSource), step.Type);

    [Fact]
    public async Task Chat_messages_go_where_the_viewer_wrote()
    {
        var steps = await StepsAsync(Say("Hello"), Step("ChatActionModel", 1, new() { ["ChatText"] = "Me", ["SendAsStreamer"] = true }),
            Step("ChatActionModel", 1, new() { ["ChatText"] = "psst", ["IsWhisper"] = true, ["WhisperUserName"] = "bob" }), Say(""));
        Assert.Equal(("chat.send", "Hello", "true"), (steps[0].Type, steps[0].Parameters["message"], steps[0].Parameters["sameAsTrigger"]));
        Assert.Equal("core.switch", steps[1].Type);
        Assert.Equal("Broadcaster", steps[1].Branches["Twitch"].Single().Parameters["sendAs"]);
        Assert.Equal("false", steps[1].Branches["YouTube"].Single().Parameters["useBot"]);
        Assert.Equal(("twitch.sendWhisper", "bob", "psst"), (steps[2].Type, steps[2].Parameters["user"], steps[2].Parameters["message"]));
        Assert.Equal("core.comment", steps[3].Type);   // it did nothing before either
    }

    [Theory]
    [InlineData("2", "2000")]
    [InlineData("0.25", "250")]
    [InlineData("2 + 1", "$math(round((2 + 1)*1000))$")]
    [InlineData("0", null)]
    [InlineData("soon", "?")]
    [InlineData("99999999", "?")]
    public async Task Waits_are_milliseconds(string amount, string? expected)
    {
        var step = (await StepsAsync(Step("WaitActionModel", 7, new() { ["Amount"] = amount }))).Single();
        if (expected == "?") AssertPlaceholder(step);
        else if (expected is null) Assert.Equal(("core.comment", true), (step.Type, step.Enabled));
        else Assert.Equal(("core.delay", expected), (step.Type, step.Parameters["milliseconds"]));
    }

    [Theory]
    [InlineData("3", 0, 10)]
    [InlineData("-3", 0, 4)]
    [InlineData("3", 1, 0)]
    [InlineData("3", 2, 3)]
    [InlineData("$bitsamount", 0, 12)]
    public async Task Counters_count(string amount, int mode, long expected)
    {
        await StepsAsync(Count(amount, mode));
        Assert.Equal(expected, await RunAsync(("bits", 5)));
    }

    [Fact]
    public async Task A_step_never_touches_a_variable_that_is_not_the_imports_own()
    {
        H.Globals.SetValue("wins", 100L, persist: true);
        var steps = await StepsAsync(Count(), Count("1.5"), Count(name: "gone"),
            Step("SpecialIdentifierActionModel", 12, new() { ["SpecialIdentifierName"] = "wins", ["ReplacementText"] = "1", ["MakeGloballyUsable"] = true }));
        Assert.Equal("wins2", steps[0].Parameters["name"]);
        Assert.Equal(("wins2", "1.5"), (steps[1].Parameters["name"], steps[1].Parameters["value"]));
        Assert.Equal("core.comment", steps[2].Type);
        Assert.Equal("wins3", steps[3].Parameters["name"]);
        Assert.Equal(100, await RunAsync());
    }

    [Theory]
    [InlineData("3", 10)]
    [InlineData("$bitsamount", 11)]
    [InlineData("$userdisplayname", 7)]
    [InlineData("0", null)]
    [InlineData("99999", null)]
    public async Task Repeats_run_as_often_as_they_say(string amount, int? expected)
    {
        var steps = await StepsAsync(Step("RepeatActionModel", 40, new() { ["Amount"] = amount, ["Actions"] = new JsonArray(Count()) }));
        if (expected is null) AssertPlaceholder(steps.Single());
        Assert.Equal(expected ?? 7, await RunAsync(("bits", 4), ("user", "many")));
    }

    [Fact]
    public async Task Random_memory_only_applies_when_duplicates_are_forbidden()
    {
        var steps = await StepsAsync(Step("RandomActionModel", 37, new()
        {
            ["Amount"] = "1", ["PersistNoDuplicates"] = true, ["NoDuplicates"] = false,
            ["Actions"] = new JsonArray(Count(), Count()),
        }));
        Assert.False(steps.Single().Parameters.ContainsKey("noRepeat"));
    }

    [Fact]
    public async Task Groups_and_random_picks_run_what_is_in_them()
    {
        var steps = await StepsAsync(
            Step("GroupActionModel", 39, new() { ["Name"] = "Both", ["Actions"] = new JsonArray(Count(), Count()) }),
            Step("RandomActionModel", 37, new() { ["Amount"] = "1", ["Actions"] = new JsonArray(Count("10"), Count("10")) }),
            Step("RandomActionModel", 37, new() { ["Amount"] = "2", ["Actions"] = new JsonArray(Count("100"), Count("100")) }),
            Step("RandomActionModel", 37, new() { ["Amount"] = "2", ["NoDuplicates"] = true, ["Actions"] = new JsonArray(Count("1000"), Count("1000")) }));
        Assert.Equal("Both", steps[0].Parameters["name"]);
        Assert.Equal("true", steps[1].Parameters["random"]);
        AssertPlaceholder(steps[3]);
        Assert.Equal(7 + 2 + 10 + 200, await RunAsync());
    }

    [Theory]
    [InlineData(0, "$bitsamount", "5", "", true)]
    [InlineData(1, "$bitsamount", "5", "", false)]
    [InlineData(2, "$bitsamount", "4", "", true)]
    [InlineData(3, "$bitsamount", "5", "", true)]
    [InlineData(4, "$bitsamount", "5", "", false)]
    [InlineData(5, "$bitsamount", "5", "", true)]
    [InlineData(6, "Hello", "ell", "", true)]
    [InlineData(7, "Hello", "ell", "", false)]
    [InlineData(8, "$bitsamount", "1", "5", true)]
    [InlineData(8, "$bitsamount", "6", "9", false)]
    [InlineData(9, "$bitsamount", "", "", true)]
    [InlineData(10, "$bitsamount", "", "", false)]
    [InlineData(11, "$bitsamount", "^[0-9]$", "", true)]
    [InlineData(12, "$bitsamount", "4|5", "", true)]
    [InlineData(13, "$bitsamount", "4|5", "", false)]
    public async Task Conditions_compare_as_before(int compare, string one, string two, string three, bool met)
    {
        await StepsAsync(If(compare, one, two, three, 0, Count()));
        Assert.Equal(met ? 8 : 7, await RunAsync(("bits", "5")));
    }

    [Theory]
    [InlineData(0, 6, 6, true)]
    [InlineData(0, 6, 5, false)]
    [InlineData(1, 6, 0, false)]
    [InlineData(1, 6, 1, true)]
    [InlineData(2, 3, 1, true)]
    [InlineData(2, 3, 2, false)]
    [InlineData(2, 9, 1, null)]
    public async Task Several_conditions_are_combined(int combine, int count, int right, bool? met)
    {
        var step = If(0, "", "", "", combine, Count());
        step["Clauses"] = new JsonArray([.. Enumerable.Range(0, count).Select(i => (JsonNode)new JsonObject { ["ComparisionType"] = 0, ["Value1"] = "a", ["Value2"] = i >= count - right ? "A" : "b" })]);
        var steps = await StepsAsync(step);
        if (met is null) AssertPlaceholder(steps.Single());
        Assert.Equal(met == true ? 8 : 7, await RunAsync());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public async Task A_condition_can_repeat_while_it_is_true(int clauses)
    {
        var step = If(4, "$wins", "12", "", 0, Count());
        step["RepeatWhileTrue"] = true;
        if (clauses == 2) step["Clauses"]!.AsArray().Add(new JsonObject { ["ComparisionType"] = 0, ["Value1"] = "a", ["Value2"] = "a" });
        await StepsAsync(step);
        Assert.Equal(12, await RunAsync());
    }

    [Fact]
    public async Task Own_text_codes_are_variables()
    {
        var steps = await StepsAsync(
            Step("SpecialIdentifierActionModel", 12, new() { ["SpecialIdentifierName"] = "my total", ["ReplacementText"] = "2 + 3", ["ShouldProcessMath"] = true }),
            Count("$mytotal"),
            Step("SpecialIdentifierActionModel", 12, new() { ["SpecialIdentifierName"] = "shared", ["ReplacementText"] = "$userdisplayname ~ran~", ["MakeGloballyUsable"] = true }));
        Assert.Equal(("core.setArgument", "mytotal"), (steps[0].Type, steps[0].Parameters["name"]));
        Assert.Equal(12, await RunAsync(("user", "%userId%")));
        Assert.False(H.Globals.IsPersisted("shared"));
        Assert.StartsWith("%userId% ", H.Globals.Get("shared"), StringComparison.Ordinal);   // what a viewer is called is not filled in again
    }

    [Fact]
    public async Task Steps_about_commands_reach_the_imported_ones()
    {
        var target = _w.AddChat("Target", "target", [Count("$arg1text")], fields: new() { ["GroupName"] = "Fun" });
        var game = _w.Source.AddCommand("ActionGroupCommandModel", 4, new() { ["Name"] = "Plain" }, []);
        var steps = await StepsAsync(
            Command(0, target, new() { ["Arguments"] = "30 x", ["WaitForCommandToFinish"] = true }),
            Command(0, target, new() { ["IgnoreUsageRequirements"] = true }),
            Command(1, target), Command(2, game), Command(8, target),
            Command(3, fields: new() { ["CommandGroupName"] = "Fun" }), Command(5), Command(6), Command(7), Command(9),
            Command(10, target, new() { ["Arguments"] = "20" }), Command(10, target), Command(10, game), Command(11),
            Command(0, Guid.NewGuid().ToString()), Command(0));

        Assert.Equal(("core.runAction", "Target", "30 x", "true", "true"), (steps[0].Type, steps[0].Parameters["action"], steps[0].Parameters["input"], steps[0].Parameters["wait"], steps[0].Parameters[CommandRunCheck.Setting]));
        Assert.Equal(("false", "true", false, false), (steps[1].Parameters["wait"], steps[1].Parameters["useQueue"], steps[1].Parameters.ContainsKey("input"), steps[1].Parameters.ContainsKey(CommandRunCheck.Setting)));
        Assert.Equal(["commands.setState", "core.setActionState"], steps[2].Branches["Steps"].Select(s => s.Type));
        Assert.Equal(H.Command("Target").Id.ToString("D"), steps[2].Branches["Steps"][0].Parameters["command"]);
        Assert.Equal(("core.setActionState", "Plain", "Enable"), (steps[3].Type, steps[3].Parameters["action"], steps[3].Parameters["state"]));
        Assert.Equal(["commands.setGroupState", "core.setActionGroupState"], steps[5].Branches["Steps"].Select(s => s.Type));
        Assert.Equal(["core.setActionQueuePause", "core.setActionQueuePause", "core.stop"], new[] { steps[7], steps[8], steps[9] }.Select(s => s.Type));
        Assert.Equal(("commands.setCooldown", "20"), (steps[10].Type, steps[10].Parameters["seconds"]));
        Assert.Equal("commands.setCooldown", steps[11].Type);
        Assert.Equal(("core.cancelRuns", CancelRunsSubAction.AllActions, "false"), (steps[6].Type, steps[6].Parameters["target"], steps[6].Parameters["keepThisRun"]));
        Assert.Equal(StepRisk.ShowCritical, StepRiskCatalog.ForStep(steps[6].Type));
        Assert.True(StepApproval.IsLocked(H.Action("Test")));
        Assert.Equal("core.setActionQueuePause", steps[13].Type);
        foreach (var index in new[] { 12, 14, 15 }) AssertPlaceholder(steps[index]);
    }

    [Fact]
    public async Task A_command_run_with_words_gets_them()
    {
        var target = _w.AddChat("Target", "target", [Count("$arg1text")]);
        await StepsAsync(Command(0, target, new() { ["Arguments"] = "30 x", ["WaitForCommandToFinish"] = true, ["IgnoreUsageRequirements"] = true }));
        Assert.Equal(37, await RunAsync());
    }

    [Fact]
    public async Task A_step_Cuebot_does_not_know_stays_visible_and_never_runs()
    {
        var steps = await StepsAsync(
            Step("DiscordActionModel", 14, new() { ["Name"] = "Tell them", ["MessageText"] = "F5 & <b>", ["ShouldMuteDeafen"] = true, ["Token"] = "abc" }),
            Step("FutureActionModel", 901, new() { ["Actions"] = new JsonArray(Count()) }),
            Count());
        AssertPlaceholder(steps[0]);
        var note = steps[0].Parameters;
        Assert.Contains("Tell them", note["text"]);
        using var kept = JsonDocument.Parse(note["sourceJson"]);
        Assert.Equal("F5 & <b>", kept.RootElement.GetProperty("MessageText").GetString());
        Assert.True(kept.RootElement.GetProperty("ShouldMuteDeafen").GetBoolean());
        Assert.DoesNotContain("abc", note["sourceJson"]);
        AssertPlaceholder(steps[1]);
        Assert.Equal(8, await RunAsync());

        // Not even when it is switched on.
        H.Edit(p =>
        {
            foreach (var step in TransferReferences.Walk(p.Actions.Single(a => a.Name == "Test").SubActions).Where(s => s.Parameters.ContainsKey(BundleImporter.PlaceholderMarkerKey))) step.Enabled = true;
        });
        Assert.Equal(9, await RunAsync());
    }

    [Fact]
    public async Task A_step_that_was_off_stays_off()
    {
        var off = Count();
        off["Enabled"] = false;
        Assert.False((await StepsAsync(off)).Single().Enabled);
        Assert.Equal(7, await RunAsync());
    }

    [Fact]
    public async Task Very_long_settings_are_cut_between_fields()
    {
        var fields = new JsonObject();
        foreach (var name in new[] { "MessageText", "EmbedTitle", "EmbedDescription", "ChannelID" }) fields[name] = new string('x', 10_000);
        var json = (await StepsAsync(Step("DiscordActionModel", 14, fields))).Single().Parameters["sourceJson"];
        Assert.InRange(json.Length, 20_000, 32 * 1024);
        JsonDocument.Parse(json).Dispose();
    }

    // ---- what other parts plug in ----

    private sealed class Upper : ISourceTextConverter
    {
        public SourceTextResult Convert(string text) => new(text.ToUpperInvariant(), text.Contains('$'), text.Contains("$odd") ? ["odd"] : []);
    }

    private sealed class Input : ISourceStepTranslator
    {
        public IReadOnlyCollection<string> Kinds { get; } = ["InputActionModel", "WaitActionModel"];
        public StepTranslation Translate(SourceStep step, SourceStepContext context) =>
            StepTranslation.Of(context.Make("core.comment", ("text", context.Text("a"))), context.Make("core.comment", ("text", "b")));
    }

    [Fact]
    public async Task An_imported_cycle_stops_at_the_engine_limit()
    {
        JsonObject Call(string target) => Command(0, target, new() { ["WaitForCommandToFinish"] = true, ["IgnoreUsageRequirements"] = true });
        var a = Guid.NewGuid().ToString();
        var b = _w.AddChat("Other", "other", [Call(a)]);
        _w.AddChat("Test", "test", [Call(b)], id: a);
        await _w.ImportAsync();
        await RunAsync();
        var runs = H.Get<ActionEngine>().History.Entries;
        Assert.Equal(ActionEngine.MaxDepth + 1, runs.Count);
        Assert.All(runs, run => Assert.Equal(ActionRunState.Failed, run.State));
    }

    [Fact]
    public async Task Failed_step_ends_only_its_own_branch_inside_nested_conditions()
    {
        var fail = Step("WaitActionModel", 7, new() { ["Amount"] = "1" });
        var inner = If(0, "a", "b", "", 1, fail, Count("100"));
        inner["Clauses"]!.AsArray().Add(new JsonObject { ["ComparisionType"] = 0, ["Value1"] = "a", ["Value2"] = "a" });
        var outer = If(0, "1", "1", "", 0, inner, Count("10"));
        outer["Clauses"]!.AsArray().Add(new JsonObject { ["ComparisionType"] = 0, ["Value1"] = "b", ["Value2"] = "b" });
        await StepsAsync(outer, Count());
        H.Edit(p => TransferReferences.Walk(p.Actions.Single().SubActions).Single(s => s.Type == "core.delay").Type = "test.missing");
        Assert.Equal(18, await RunAsync());
    }

    [Fact]
    public async Task A_converter_and_more_translators_can_be_registered()
    {
        await using var w = new ImportWorld(s => s.AddSingleton<ISourceTextConverter, Upper>().AddSingleton<ISourceStepTranslator, Input>());
        w.AddChat("Codes", "codes", [Say("hi $user"), Say("$odd"), Step("WaitActionModel", 7)]);
        w.AddChat("Plain", "plain", [Say("hi")]);
        var plan = (await w.ImportAsync()).Plan;
        var action = w.Host.Action("Codes");
        Assert.Equal((true, "HI $USER"), (action.SourceText, action.SubActions[0].Parameters["message"]));
        Assert.Equal(["A", "b"], action.SubActions[2].Branches["Steps"].Select(s => s.Parameters["text"]));   // the last registered one wins
        Assert.Contains(plan.Items.Single(i => i.Name == "Codes").KeptOff, n => n.Contains("$odd"));
        Assert.Null(w.Host.Action("Plain").SourceText);
        Assert.Equal("HI", w.Host.Action("Plain").SubActions[0].Parameters["message"]);
    }
}
