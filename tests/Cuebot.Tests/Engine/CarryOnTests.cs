using System.Text.Json;
using Cuebot.Core.Actions;
using Cuebot.Core.Actions.Preview;
using Cuebot.Core.Storage;
using static Cuebot.Tests.Engine.EngineHarness;

namespace Cuebot.Tests.Engine;

/// <summary>"Carry on after a failed step": a failure ends its own list of steps only, and the run never looks fine.</summary>
public sealed class CarryOnTests : IDisposable
{
    private readonly EngineHarness _h = new();

    public void Dispose() => _h.Dispose();

    private ActionDefinition Add(string name, params SubActionDefinition[] steps) => _h.Add(name, a => a.ContinueAfterFailure = true, steps);

    private async Task<ActionRunEntry> FailsAfter(ActionDefinition action, params string[] calls)
    {
        Assert.False(await _h.Run(action));
        Assert.Equal(calls, _h.Calls);
        var entry = _h.History.Entries.First(e => e.ActionId == action.Id);
        Assert.Equal(ActionRunState.Failed, entry.State);
        Assert.Contains("boom", entry.Error);
        Assert.Contains(entry.Steps, s => s.State == ActionStepState.Failed && s.Error!.Contains("boom"));
        Assert.False(_h.Completed.Last().Success);
        return entry;
    }

    [Fact]
    public async Task It_is_off_by_default_and_then_a_failure_ends_everything()
    {
        var action = _h.Add("Plain", Group(Throw(), Record("rest")), Record("after"));
        Assert.False(action.ContinueAfterFailure);
        Assert.DoesNotContain("continueAfterFailure", JsonSerializer.Serialize(action, Json.Options), StringComparison.OrdinalIgnoreCase);
        await FailsAfter(action);
        Assert.Equal("Throw: boom", _h.History.Entries[0].Error);
    }

    [Fact]
    public async Task A_group_ends_and_the_list_around_it_goes_on()
    {
        var entry = await FailsAfter(Add("Nested", Group(Record("a"), Group(Throw(), Record("inner rest")), Record("b")), Record("c")), "a", "b", "c");
        Assert.Contains(entry.Steps, s => s is { State: ActionStepState.Skipped, Note: "Not reached" });
        Assert.Equal("Throw: boom (carried on)", entry.Error);
        Assert.Contains(_h.Log.Recent(), l => l.Message.Contains("'Nested'") && l.Level == Core.Logging.LogLevel.Error);
    }

    [Fact]
    public Task The_actions_own_list_ends_at_the_failure() => FailsAfter(Add("Top", Record("a"), Throw(), Record("b")), "a");

    [Fact]
    public Task A_branch_ends_and_the_steps_after_the_condition_run() =>
        FailsAfter(Add("If", If("1", "equals", "1", [Throw(), Record("no")]), Record("after")), "after");

    [Fact]
    public async Task Each_round_of_a_loop_is_its_own_list()
    {
        var entry = await FailsAfter(Add("Loop", While("%loopIteration%", "less than", "3", Record("round"), Throw(), Record("no")), Record("after")),
            "round", "round", "round", "after");
        Assert.Equal("Throw: boom (carried on; 3 failures in all)", entry.Error);
    }

    [Fact]
    public Task A_random_pick_that_fails_ends_only_the_group() => FailsAfter(Add("Random", Group(random: true, Throw()), Record("after")), "after");

    [Fact]
    public async Task A_random_action_whose_pick_fails_is_a_failed_run()
    {
        await FailsAfter(_h.Add("Random action", a => { a.ContinueAfterFailure = true; a.RandomAction = true; }, Throw()));
    }

    [Fact]
    public async Task Lanes_are_lists_of_their_own()
    {
        Assert.False(await _h.Run(Add("Lanes", Parallel([Throw(), Record("no")], [Record("other lane")]), Record("after"))));
        Assert.Equal(["other lane", "after"], _h.Calls);
    }

    [Fact]
    public async Task Steps_that_start_together_are_one_list()
    {
        await FailsAfter(_h.Add("Together", a => { a.ContinueAfterFailure = true; a.ConcurrentSubActions = true; }, Throw(), Gate("never")));
    }

    [Fact]
    public async Task A_called_action_that_fails_ends_the_callers_list_only()
    {
        _h.Add("Child", Record("child"), Throw());
        var parent = Add("Parent", Group(Step("core.runAction", ("action", "Child")), Record("no")), Record("after"));
        await FailsAfterChild(parent);
    }

    [Fact]
    public async Task A_waiting_caller_continues_but_reports_a_carried_failure_for_refunds()
    {
        Add("Child", Group(Throw()), Record("child"));
        var parent = _h.Add("Parent", Step("core.runAction", ("action", "Child")), Record("after"));
        Assert.False(await _h.Run(parent));
        Assert.Equal(["child", "after"], _h.Calls);
        Assert.Equal(2, _h.Completed.Count);
        Assert.All(_h.Completed, r => Assert.Equal(ActionRunState.Failed, r.State));
        Assert.Equal(ActionRunState.Failed, _h.History.Entries.Single(e => e.ActionName == "Child").State);
    }

    [Fact]
    public async Task A_failure_in_a_child_nobody_waits_for_belongs_only_to_the_child()
    {
        Add("Child", Group(Throw()), Record("child"));
        var parent = Add("Parent", Step("core.runAction", ("action", "Child"), ("wait", "false")), Record("after"));
        Assert.True(await _h.Run(parent));
        await Until(() => _h.Completed.Count == 2);
        Assert.Equal(ActionRunState.Failed, _h.Completed.Single(r => r.ActionName == "Child").State);
        Assert.Equal(ActionRunState.Completed, _h.Completed.Single(r => r.ActionName == "Parent").State);
    }

    [Fact]
    public async Task An_expired_deadline_stops_even_the_outer_list()
    {
        _h.Gates.Get("deadline").SetException(new TimeoutException("deadline reached"));
        Assert.False(await _h.Run(Add("Slow", Group(Gate("deadline")), Record("no"))));
        Assert.Empty(_h.Calls);
        Assert.Equal(ActionRunState.Failed, Assert.Single(_h.Completed).State);
        Assert.Contains("deadline reached", Assert.Single(_h.History.Entries).Error);
    }

    [Fact]
    public Task Stop_after_a_failed_branch_still_ends_the_action_and_keeps_the_failure() =>
        FailsAfter(Add("Stops", Group(Throw(), Stop()), Record("after"), Stop(), Record("no")), "after");

    private async Task FailsAfterChild(ActionDefinition parent)
    {
        Assert.False(await _h.Run(parent));
        Assert.Equal(["child", "after"], _h.Calls);
        Assert.All(_h.History.Entries, e => Assert.Equal(ActionRunState.Failed, e.State));
    }

    [Fact]
    public async Task Stop_still_ends_the_whole_action_and_is_no_failure()
    {
        Assert.True(await _h.Run(Add("Stops", Group(Group(Stop(), Record("no"))), Record("no"))));
        Assert.Empty(_h.Calls);
        Assert.Equal(ActionRunState.Completed, _h.History.Entries[0].State);
    }

    [Fact]
    public async Task Loop_break_and_continue_work_as_ever()
    {
        Assert.True(await _h.Run(Add("Loops", While("%loopIteration%", "less than", "3", If("%loopIteration%", "equals", "1", [Break()]), Continue(), Record("no")), Record("after"))));
        Assert.Equal(["after"], _h.Calls);
    }

    [Fact]
    public async Task Cancelling_ends_the_whole_run_as_cancelled()
    {
        var run = _h.Run(Add("Waits", Group(Group(Gate("g"))), Record("no")));
        await Until(() => _h.Gates.Inside == 1);
        Assert.True(_h.Engine.Cancel(_h.History.Entries[0].RunId));
        Assert.False(await run);
        Assert.Empty(_h.Calls);
        Assert.Equal(ActionRunState.Cancelled, _h.History.Entries[0].State);
    }

    [Fact]
    public async Task A_cancel_after_a_failure_that_was_carried_on_is_still_a_cancel()
    {
        var run = _h.Run(Add("Waits", Group(Throw()), Gate("g"), Record("no")));
        await Until(() => _h.Gates.Inside == 1);
        _h.Engine.Cancel(_h.History.Entries[0].RunId);
        Assert.False(await run);
        Assert.Equal((ActionRunState.Cancelled, "cancelled"), (_h.History.Entries[0].State, _h.History.Entries[0].Error));
    }

    [Fact]
    public async Task Actions_that_run_each_other_without_end_still_stop_at_the_limit()
    {
        var self = Add("Self", Group(Step("core.runAction", ("action", "Self"))), Group(Step("core.runAction", ("action", "Self"))));
        Assert.False(await _h.Run(self));
        Assert.Equal(ActionEngine.MaxDepth + 1, _h.History.Entries.Count);   // not twice as many on every level
    }

    [Fact]
    public void The_preview_shows_the_steps_that_would_still_run()
    {
        SubActionDefinition[] steps = [Group(Step("core.runAction", ("action", "Gone")), Record("no")), Step("twitch.sendMessage", ("message", "after"))];
        ActionPreview Preview(bool carryOn) => ActionPreviewer.Run(PreviewRequests.Create(
            new ActionDefinition { Name = "P", SubActions = [.. steps], ContinueAfterFailure = carryOn }, [], _h.Globals, new Dictionary<string, object?>()));
        Assert.Contains(Preview(true).Steps, s => s is { State: PreviewState.Planned, MayRun: false });
        Assert.DoesNotContain(Preview(false).Steps, s => s.State == PreviewState.Planned);
    }

    [Fact]
    public void Switching_it_changes_what_a_run_does()
    {
        var action = new ActionDefinition { SubActions = [Throw()] };
        var before = ActionDefinitionHash.Of(action);
        action.ContinueAfterFailure = true;
        Assert.NotEqual(before, ActionDefinitionHash.Of(action));
        Assert.True(Json.Clone(action).ContinueAfterFailure);
    }
}
