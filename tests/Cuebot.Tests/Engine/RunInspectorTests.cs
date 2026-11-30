using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using static Cuebot.Tests.Engine.EngineHarness;

namespace Cuebot.Tests.Engine;

/// <summary>The step list kept for each run.</summary>
public sealed class RunInspectorTests : IDisposable
{
    private readonly EngineHarness _h = new();

    public void Dispose() => _h.Dispose();

    private async Task<IReadOnlyList<ActionStepRun>> StepsOf(ActionDefinition action)
    {
        await _h.Run(action).WaitAsync(TestTimeout);
        return _h.History.Entries.Single(e => e.ActionId == action.Id).Steps;
    }

    private static string Show(ActionStepRun s) => $"{new string(' ', s.Depth)}{s.Name} {s.State}";

    [Fact]
    public async Task Steps_are_listed_with_state_duration_error_and_the_steps_never_reached()
    {
        var off = Record("off");
        off.Enabled = false;
        var bad = Throw();
        var steps = await StepsOf(_h.Add("A", Record("one"), off, bad, Record("four")));

        Assert.Equal(["Record Ok", "Record Skipped", "Throw Failed", "Record Skipped"], steps.Select(Show));
        Assert.Equal(["Turned off", "Not reached"], steps.Where(s => s.State == ActionStepState.Skipped).Select(s => s.Note));
        Assert.Equal(bad.Id, steps[2].StepId);
        Assert.Equal("Throw: boom", steps[2].Error);
        Assert.NotNull(steps[0].Duration);
        Assert.Equal([1, 2, 3, 4], steps.Select(s => s.Number));
    }

    [Fact]
    public async Task Branches_and_nesting_are_recorded()
    {
        var steps = await StepsOf(_h.Add("A", If("1", "equals", "2", whenTrue: [Record("no")], whenFalse: [Group(Record("yes"))]), Record("after")));

        Assert.Equal(["If Ok", " Group Ok", "  Record Ok", "Record Ok"], steps.Select(Show));
        Assert.Equal("False", steps[0].Branch);
        Assert.Null(steps[1].Branch);   // a group has only one branch: no choice
        Assert.Equal([null, 1, 2, null], steps.Select(s => s.ParentNumber));
    }

    [Fact]
    public async Task A_failing_step_inside_containers_fails_them_with_the_same_error()
    {
        var steps = await StepsOf(_h.Add("A", Group(Group(Throw()))));
        Assert.All(steps, s => Assert.Equal((ActionStepState.Failed, "Throw: boom"), (s.State, s.Error)));
        Assert.Equal([0, 1, 2], steps.Select(s => s.Depth));
    }

    [Fact]
    public async Task A_step_that_stops_the_action_says_so()
    {
        var steps = await StepsOf(_h.Add("A", Group(Stop(), Record("inner")), Record("outer")));
        Assert.Equal(["Group Ok", " Stop action Ok", " Record Skipped", "Record Skipped"], steps.Select(Show));
        Assert.Equal("Stopped the action", steps[1].Note);
    }

    [Fact]
    public async Task An_unknown_step_type_is_a_failed_step()
    {
        var steps = await StepsOf(_h.Add("A", Step("gone.module")));
        Assert.Equal("gone.module Failed", Show(Assert.Single(steps)));
    }

    [Fact]
    public async Task Parallel_lanes_are_told_apart_and_a_cancelled_lane_is_cancelled()
    {
        var steps = await StepsOf(_h.Add("A", Parallel([Record("a"), Gate("forever"), Record("never")], [Throw()]), Record("after")));

        var parallel = steps[0];
        Assert.Equal(ActionStepState.Failed, parallel.State);
        var lanes = steps.Where(s => s.ParentNumber == parallel.Number).ToArray();
        Assert.All(lanes, s => Assert.Equal(1, s.Depth));
        // Whether lane 1 got as far as its first steps is a race; what it did not finish is cancelled or skipped, never left running.
        Assert.All(lanes.Where(s => s.Lane == 1), s => Assert.NotEqual(ActionStepState.Running, s.State));
        Assert.DoesNotContain(lanes, s => s.Lane == 1 && s.State == ActionStepState.Failed);
        Assert.Equal((2, "Throw Failed"), (Assert.Single(lanes, s => s.Lane == 2).Lane, $"{lanes.Single(s => s.Lane == 2).Name} {lanes.Single(s => s.Lane == 2).State}"));
        Assert.Equal("Record Skipped", Show(steps[^1]));
    }

    [Fact]
    public async Task Steps_after_a_lane_belong_to_no_lane()
    {
        var action = _h.Add("A", Parallel([Gate("g1"), Group(Record("in"))], [Gate("g2")]), Record("after"));
        var run = _h.Run(action);
        await Until(() => _h.Gates.Inside == 2);
        var live = _h.History.Entries.Single().Steps;
        Assert.Equal(2, live.Count(s => s.Name == "Gate" && s.State == ActionStepState.Running));   // a running run can be read
        _h.Gates.ReleaseAll();
        await run;

        var steps = _h.History.Entries.Single().Steps;
        Assert.Equal([1, 2], steps.Where(s => s.Name == "Gate").Select(s => s.Lane).Order());
        var group = steps.Single(s => s.Name == "Group");
        var inner = steps.Single(s => s.ParentNumber == group.Number);
        Assert.Equal(1, inner.Lane);
        Assert.Null(steps[^1].Lane);
        Assert.Equal(0, steps[^1].Depth);
    }

    [Fact]
    public async Task Concurrent_actions_list_their_steps_as_lanes()
    {
        var steps = await StepsOf(_h.Add("A", a => a.ConcurrentSubActions = true, Record("a"), Record("b")));
        Assert.Equal([1, 2], steps.Select(s => s.Lane).Order());
        Assert.All(steps, s => Assert.Equal(ActionStepState.Ok, s.State));
    }

    [Fact]
    public async Task A_nested_action_has_its_own_steps_and_names_its_parent_run()
    {
        var child = _h.Add("Child", Record("in child"), Throw());
        var parent = _h.Add("Parent", Record("in parent"), Group(Step("core.runAction", ("action", "Child"))), Record("never"));
        await _h.Run(parent).WaitAsync(TestTimeout);

        var parentRun = _h.History.Entries.Single(e => e.ActionId == parent.Id);
        var childRun = _h.History.Entries.Single(e => e.ActionId == child.Id);
        Assert.Equal(["Record Ok", "Group Failed", " Run action Failed", "Record Skipped"], parentRun.Steps.Select(Show));
        Assert.Equal(["Record Ok", "Throw Failed"], childRun.Steps.Select(Show));
        Assert.Equal(parentRun.RunId, childRun.ParentRunId);
        Assert.Null(parentRun.ParentRunId);
        Assert.Equal([childRun.RunId], parentRun.Steps[2].ChildRuns);
    }

    [Fact]
    public async Task Nested_actions_in_parallel_lanes_belong_to_the_step_that_started_them()
    {
        var one = _h.Add("One", Gate("o"), Record("1"));
        var two = _h.Add("Two", Gate("t"), Record("2"));
        var parent = _h.Add("Parent", Parallel([Step("core.runAction", ("action", "One"))], [Step("core.runAction", ("action", "Two"))]));
        var run = _h.Run(parent);
        await Until(() => _h.Gates.Inside == 2);
        _h.Gates.ReleaseAll();
        await run;

        var steps = _h.History.Entries.Single(e => e.ActionId == parent.Id).Steps;
        Guid ChildOf(int lane) => Assert.Single(steps.Single(s => s.Lane == lane).ChildRuns);
        Assert.Equal(one.Id, _h.History.Find(ChildOf(1))!.ActionId);
        Assert.Equal(two.Id, _h.History.Find(ChildOf(2))!.ActionId);
        Assert.Equal(3, steps.Count);   // the children's steps are in their own runs
    }

    [Fact]
    public async Task A_cancelled_run_marks_the_step_it_stopped_at()
    {
        var action = _h.Add("A", Gate("g"), Record("never"));
        var run = _h.Run(action);
        await Until(() => _h.Gates.Inside == 1);
        _h.Engine.Cancel(_h.History.Entries.Single().RunId);
        Assert.False(await run.WaitAsync(TestTimeout));
        Assert.Equal(["Gate Cancelled", "Record Skipped"], _h.History.Entries.Single().Steps.Select(Show));
    }

    [Fact]
    public async Task A_long_loop_keeps_the_start_the_end_and_the_failure()
    {
        var loop = While("%loopIteration%", "less than", "300", Record("x"));
        var action = _h.Add("Loop", Record("first"), loop, Throw());
        await _h.Run(action).WaitAsync(TestTimeout);
        var entry = _h.History.Entries.Single();
        var steps = entry.Steps;

        Assert.Equal(ActionRunEntry.MaxSteps, steps.Count);
        Assert.True(entry.OmittedSteps > 0);
        Assert.Equal(1, steps[0].Number);
        Assert.Equal(300, steps[1].Iterations);
        Assert.Equal("Throw Failed", Show(steps[^1]));
        Assert.Equal(steps.Count, steps.Select(s => s.Number).Distinct().Count());
        Assert.Equal(steps[^1].Number, steps.Count + entry.OmittedSteps);
    }

    [Fact]
    public async Task A_loop_counts_its_rounds_and_continue_does_not_flood_the_list()
    {
        var loop = While("%i%", "equals", "0", SetArg("i", "1"), Continue(), Record("rest"));
        var steps = await StepsOf(_h.Add("Loop", SetArg("i", "0"), loop));
        Assert.DoesNotContain(steps, s => s.State == ActionStepState.Skipped);
        Assert.Equal(1, steps[1].Iterations);
    }

    [Fact]
    public async Task Dropped_history_drops_its_steps_and_excluded_runs_keep_none()
    {
        using var h = new EngineHarness(historyCapacity: 2);
        var action = h.Add("A", Record("x"));
        for (var i = 0; i < 5; i++) await h.Run(action);
        Assert.Equal(2, h.History.Entries.Count);
        Assert.All(h.History.Entries, e => Assert.Single(e.Steps));

        var excluded = h.Add("B", a => a.ExcludeFromHistory = true, Record("y"));
        Assert.True(await h.Run(excluded));
        Assert.DoesNotContain(h.History.Entries, e => e.ActionId == excluded.Id);
    }

    [Fact]
    public void Errors_are_cut_and_a_step_costs_little()
    {
        var trace = new RunTrace();
        var definition = Record("x");
        var entry = trace.Start(null, null, definition, "Record");
        trace.End(entry, ActionStepState.Failed, new string('e', 5000));
        Assert.Equal(500, trace.Snapshot()[0].Error!.Length);

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 10_000; i++) trace.End(trace.Start(null, null, definition, "Record"), ActionStepState.Ok);
        var each = (GC.GetAllocatedBytesForCurrentThread() - before) / 10_000;
        Assert.True(each < 300, $"{each} bytes per step");
        Assert.Equal(RunTrace.MaxSteps, trace.Snapshot().Count);
    }
}
