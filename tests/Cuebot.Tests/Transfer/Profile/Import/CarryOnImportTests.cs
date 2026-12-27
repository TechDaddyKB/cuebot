using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Tests.Commands;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Which steps of an import carry on after an expected miss, over every row of the table.</summary>
public sealed class CarryOnMarkTests(ServiceStepWorld world) : IClassFixture<ServiceStepWorld>
{
    [Fact]
    public void Every_listed_step_is_marked_and_no_other()
    {
        var steps = ServiceStepWorld.All.SelectMany(r => TransferReferences.Walk([world.Step(r.Name)])).ToList();
        Assert.All(steps, s => Assert.Equal(CarryOnSteps.Types.Contains(s.Type), s.AfterMiss is not null));
        // Local, speech and overlay translators also have their own tables.
        Assert.Equal(["chat.moderate", "goals.addPoints", "kick.getUserInfo", "overlays.layer", "points.add", "points.remove", "points.transfer", "speech.speak",
            "subathon.addTime", "subathon.control", "twitch.addModerator", "twitch.getUserInfo", "twitch.removeModerator", "youtube.addModerator", "youtube.getChannelInfo", "youtube.removeModerator"], CarryOnSteps.Types.Except(steps.Select(s => s.Type)).Order(StringComparer.Ordinal));
        Assert.Contains(steps, s => s is { Type: "spotify.addToQueue", AfterMiss: null });
        Assert.Contains(steps, s => s is { Type: "warudo.webSocketMessage", AfterMiss: null });
        Assert.Contains(steps, s => s is { Type: "core.writeFile", AfterMiss: null });
    }

    [Theory]
    [InlineData("OBS 0", "NextStep")]                             // alone: the next step of the source runs
    [InlineData("OBS 2", "EndList -- NextStep")]                  // not connected: no file is written
    [InlineData("Streamlabs Desktop 2", "EndList -- NextStep")]
    [InlineData("OBS 1 on the scene of now", "EndList NextStep")]
    [InlineData("Twitch 5", "EndList NextStep")]                  // no clip: no message about one
    [InlineData("Discord 0 with files", "NextStep NextStep")]     // each file stands on its own
    public void Steps_that_need_the_one_before_are_skipped_with_it(string name, string expected)
    {
        var step = world.Step(name);
        var steps = step.Type == "core.group" ? step.Branches.Values.Single() : [step];
        Assert.Equal(expected, string.Join(' ', steps.Select(s => s.AfterMiss?.ToString() ?? "--")));
    }

    [Fact]
    public void A_step_inside_a_platform_switch_is_marked_too() =>
        Assert.Equal(AfterMiss.NextStep, Assert.Single(world.Step("Twitch 3").Branches["Twitch"]).AfterMiss);
}

/// <summary>Imported actions run on when a program is closed, as in the other bot.</summary>
public sealed class CarryOnImportTests : IAsyncLifetime
{
    private readonly ImportWorld _w = new(s =>
    {
        foreach (var type in new[] { "obs.getCurrentScene", "obs.setSourceVisibility", "twitch.createClip", "twitch.sendMessage" }) s.AddSingleton<ISubActionHandler>(new Closed(type));
    });
    private readonly string _file = Path.Combine(Path.GetTempPath(), $"cuebot-carry-on-{Guid.NewGuid():N}.txt");

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _w.DisposeAsync();
        File.Delete(_file);
    }

    private ImportHost H => _w.Host;

    /// <summary>A step whose program is not running.</summary>
    private sealed class Closed(string type) : ISubActionHandler
    {
        public string TypeId => type;
        public string Category => "Test";
        public string DisplayName => type;
        public IReadOnlyList<ParameterDescriptor> Parameters { get; } = [];
        public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues parameters, CancellationToken ct) =>
            throw new InvalidOperationException("It is not connected.").AsMiss(StepMiss.NotConnected);
    }

    private static JsonObject Count() => Step("CounterActionModel", 8, new() { ["CounterName"] = "wins", ["ActionType"] = 0, ["Amount"] = "1" });

    private JsonObject SceneText() => Step("StreamingSoftwareActionModel", 18, new()
    {
        ["StreamingSoftwareType"] = 1, ["ActionType"] = 2, ["ItemName"] = "Words", ["ParentName"] = "Game", ["Visible"] = true, ["SourceText"] = "Hi", ["SourceTextFilePath"] = _file,
    });

    private async Task<ActionRunEntry> ImportAndRunAsync(Action<SubActionDefinition>? edit = null)
    {
        await _w.ImportAsync();
        H.Edit(p => p.Actions.ForEach(a =>
        {
            foreach (var step in TransferReferences.Walk(a.SubActions)) edit?.Invoke(step);
            a.Enabled = true;
            StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
        }));
        var engine = H.Get<ActionEngine>();
        await engine.RunAsync(H.Action("Test"), Chat.Message("!test").Args);
        return engine.History.Entries.First(e => e.ActionName == "Test");
    }

    [Fact]
    public async Task With_the_program_closed_no_file_is_written_and_the_next_steps_run()
    {
        var clip = Step("TwitchActionModel", 25, new() { ["ActionType"] = 5, ["ShowInfoInChat"] = true });
        _w.AddChat("Test", "test", new JsonArray(SceneText(), Count(), Step("GroupActionModel", 39, new() { ["Actions"] = new JsonArray(clip, Count()) }), Count()));

        var run = await ImportAndRunAsync();

        Assert.False(File.Exists(_file));
        Assert.Equal(10L, Convert.ToInt64(H.Globals.GetValue("wins")));
        Assert.Equal(ActionRunState.Failed, run.State);
        Assert.Equal(2, run.Steps.Count(s => s is { State: ActionStepState.Failed, Note: "Carried on" }));
        Assert.DoesNotContain(run.Steps, s => s.Type == "twitch.sendMessage" && s.State != ActionStepState.Skipped);
    }

    [Fact]
    public async Task Without_the_mark_the_list_ends_at_the_step()
    {
        _w.AddChat("Test", "test", new JsonArray(Step("StreamingSoftwareActionModel", 18, new()
        {
            ["StreamingSoftwareType"] = 1, ["ActionType"] = 1, ["ItemName"] = "Cam", ["ParentName"] = "Game", ["Visible"] = true,
        }), Count()));
        await ImportAndRunAsync(s => s.AfterMiss = null);
        Assert.Equal(7L, Convert.ToInt64(H.Globals.GetValue("wins")));
    }

    [Fact]
    public async Task The_mark_is_saved_and_the_report_tells_it_in_one_line()
    {
        _w.AddChat("Test", "test", new JsonArray(SceneText(), Count()));
        _w.AddChat("More", "more", new JsonArray(SceneText(), SceneText()));
        var plan = H.Import.Planner.Plan(await _w.ReadAsync());
        Assert.Single(plan.Report.Notes, n => n.Contains("Carried on", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Items, i => i.Notes.Any(n => n.Contains("Carried on", StringComparison.Ordinal)));
        Assert.Equal(1, MoveReportText.Text(plan.Report).Split("Carried on").Length - 1);

        await H.Import.ApplyAsync(plan);
        H.Save();
        await _w.RestartAsync();
        Assert.Equal(["EndList", "", "NextStep"], H.Action("Test").SubActions[0].Branches.Values.Single().Select(s => s.AfterMiss?.ToString() ?? ""));
        Assert.Contains("\"afterMiss\"", JsonSerializer.Serialize(H.Action("Test"), Json.Options), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task An_import_without_steps_says_nothing_about_it()
    {
        _w.AddChat("Empty", "empty", []);
        Assert.DoesNotContain(H.Import.Planner.Plan(await _w.ReadAsync()).Report.Notes, n => n.Contains("Carried on", StringComparison.Ordinal));
    }
}
