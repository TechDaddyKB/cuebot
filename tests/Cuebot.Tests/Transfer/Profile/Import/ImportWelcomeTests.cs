using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Steps that pause and resume the welcome command on its own.</summary>
public sealed class ImportWelcomeTests : IAsyncLifetime
{
    private const string Queue = "Welcome commands (imported)";
    private readonly ImportWorld _w = new();

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => _w.DisposeAsync().AsTask();

    private ImportHost H => _w.Host;

    private void AddWelcome(string name = "Welcome", bool unlocked = false) =>
        _w.Source.AddCommand("EventCommandModel", 2, new() { ["Name"] = name, ["Unlocked"] = unlocked, ["EventType"] = 59 }, [SourceFixture.Step("SpecialIdentifierActionModel", 12,
            new() { ["SpecialIdentifierName"] = "output", ["ReplacementText"] = "welcomed", ["MakeGloballyUsable"] = true })]);

    private void AddStep(string name, int mode) =>
        _w.AddChat(name, name.ToLowerInvariant(), [SourceFixture.Step("CommandActionModel", 20, new() { ["ActionType"] = mode })]);

    private ActionEngine Enable()
    {
        H.Edit(p => p.Actions.ForEach(a =>
        {
            a.Enabled = true;
            StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
        }));
        return H.Get<ActionEngine>();
    }

    [Fact]
    public async Task The_welcome_command_waits_in_its_own_queue_while_it_is_paused()
    {
        AddWelcome();
        AddStep("Stop", 11);
        AddStep("Go", 12);
        var source = await _w.ReadAsync();
        var report = MoveReportBuilder.Build(source);
        var plan = (await H.ImportAsync(source)).Plan;

        Assert.Equal(Queue, H.Action("Welcome").Queue);
        Assert.True(Assert.Single(H.Profile.Snapshot.Queues, q => q.Name == Queue).Blocking);
        foreach (var (name, state) in new[] { ("Stop", "Pause"), ("Go", "Resume") })
        {
            var step = Assert.Single(H.Action(name).SubActions);
            Assert.Equal(("core.setActionQueuePause", Queue, state), (step.Type, step.Parameters["queue"], step.Parameters["state"]));
        }
        var line = report.Items.Single(i => i.Name == "Welcome");
        Assert.Contains(line.Reasons, r => r is { Outcome: MoveOutcome.Differs, Text: QueueImport.WelcomeNote });
        Assert.Contains(QueueImport.WelcomeNote, plan.Items.Single(i => i.Name == "Welcome").Notes);

        var engine = Enable();
        Assert.True(await engine.RunAsync(H.Action("Stop")));
        var welcome = engine.RunAsync(H.Action("Welcome"));
        Assert.Equal(1, engine.Queues.GetPendingCount(Queue));
        Assert.False(welcome.IsCompleted);

        Assert.True(await engine.RunAsync(H.Action("Go")));
        Assert.True(await welcome);
        Assert.Equal("welcomed", H.Globals.Get("output"));
    }

    [Fact]
    public async Task Without_such_a_step_the_welcome_command_waits_where_it_did()
    {
        AddWelcome();
        AddStep("Everything", 6);
        await _w.ImportAsync();
        Assert.DoesNotContain(H.Profile.Snapshot.Queues, q => q.Name == Queue);
        Assert.NotEqual(Queue, H.Action("Welcome").Queue);
    }

    [Fact]
    public async Task A_renamed_welcome_queue_keeps_its_name_when_the_backup_comes_over_again()
    {
        AddWelcome();
        AddStep("Stop", 11);
        await _w.ImportAsync();
        Assert.False((await _w.ImportAsync()).Plan.HasChanges);
        H.Edit(p =>
        {
            p.Queues.Single(q => q.Name == Queue).Name = "Hello";
            p.Actions.Single(a => a.Name == "Welcome").Queue = "Hello";
        });
        AddStep("Later", 11);
        await _w.ImportAsync();
        Assert.Equal("Hello", Assert.Single(H.Action("Later").SubActions).Parameters["queue"]);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Mixed_welcomes_keep_the_blocking_queue_in_either_order(bool unlockedFirst)
    {
        AddWelcome("First", unlockedFirst);
        AddWelcome("Second", !unlockedFirst);
        AddStep("Stop", 11);
        AddStep("Resume", 7);
        await _w.ImportAsync();
        var engine = Enable();
        Assert.True(engine.Queues.IsBlocking(Queue));
        Assert.True(await engine.RunAsync(H.Action("Stop")));
        var first = engine.RunAsync(H.Action("First"));
        var second = engine.RunAsync(H.Action("Second"));
        Assert.Equal(2, engine.Queues.GetPendingCount(Queue));
        Assert.True(await engine.RunAsync(H.Action("Resume")));
        Assert.True(await first);
        Assert.True(await second);
        Assert.True(await engine.RunAsync(H.Action("Stop")));
        H.Save();
        await _w.RestartAsync();
        Assert.False(Enable().Queues.IsPaused(Queue));
        Assert.Equal(Queue, H.Action("Second").Queue);
    }
}
