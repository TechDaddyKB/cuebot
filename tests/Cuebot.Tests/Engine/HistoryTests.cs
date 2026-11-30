using Cuebot.Core.Actions;
using static Cuebot.Tests.Engine.EngineHarness;

namespace Cuebot.Tests.Engine;

public class HistoryTests : IDisposable
{
    private readonly EngineHarness _h = new(historyCapacity: 3);

    [Fact]
    public async Task Completed_run_records_queue_times_and_variable_snapshots()
    {
        _h.AddQueue("Q", blocking: false);
        var action = _h.Add("A", x => x.Queue = "Q", SetArg("added", "yes"), Record("x"));
        var changes = new List<(ActionHistoryChange, ActionRunState?)>();
        _h.History.Changed += (c, e) => changes.Add((c, e?.State));

        Assert.True(await _h.Run(action, new Dictionary<string, object?> { ["user"] = "Alice" }));

        var entry = Assert.Single(_h.History.Entries);
        Assert.Equal(ActionRunState.Completed, entry.State);
        Assert.Equal("A", entry.ActionName);
        Assert.Equal(action.Id, entry.ActionId);
        Assert.Equal("Q", entry.Queue);
        Assert.Equal("Manual", entry.Source);
        Assert.True(entry.QueuedAt <= entry.StartedAt && entry.StartedAt <= entry.CompletedAt);
        Assert.NotNull(entry.Duration);
        Assert.Equal("Alice", entry.ArgsWhenQueued["user"]);
        Assert.False(entry.ArgsWhenQueued.ContainsKey("added"));
        Assert.Equal("yes", entry.ArgsAfterRun!["added"]);
        Assert.Equal(entry.RunId.ToString(), entry.ArgsWhenQueued["runId"]);
        Assert.Equal(
            [(ActionHistoryChange.Added, ActionRunState.Pending), (ActionHistoryChange.Updated, ActionRunState.Running),
             (ActionHistoryChange.Updated, ActionRunState.Completed)],
            changes);
    }

    [Fact]
    public async Task Failed_runs_keep_the_error_and_run_completed_still_fires()
    {
        var action = _h.Add("Broken", Throw());
        Assert.False(await _h.Run(action));
        var entry = _h.History.Entries.Single();
        Assert.Equal(ActionRunState.Failed, entry.State);
        Assert.Equal("Throw: boom", entry.Error);

        var record = Assert.Single(_h.Completed);
        Assert.False(record.Success);
        Assert.Equal(entry.RunId, record.RunId);
        Assert.Equal(ActionRunState.Failed, record.State);
        Assert.Equal(QueueService.DefaultQueue, record.Queue);
    }

    [Fact]
    public async Task History_is_bounded_but_never_drops_pending_runs()
    {
        var action = _h.Add("A", Record("x"));
        var held = _h.Add("Held", x => x.Queue = "Paused", Record("held"));
        _h.Queues.Pause("Paused");
        var pending = _h.Run(held);
        var removed = 0;
        _h.History.Changed += (c, _) => { if (c == ActionHistoryChange.Removed) removed++; };

        for (var i = 0; i < 5; i++) await _h.Run(action);

        Assert.Equal(4, _h.History.Entries.Count); // 3 finished + 1 pending
        Assert.Equal(2, removed);
        Assert.Single(_h.History.Pending);
        _h.History.Clear();
        Assert.Single(_h.History.Entries);

        _h.Queues.Resume("Paused");
        await pending;
    }

    [Fact]
    public async Task Requeue_replays_the_original_arguments()
    {
        var action = _h.Add("A", SetArg("user", "changed"), Record("%user% %actionName%"));
        await _h.Run(action, new Dictionary<string, object?> { ["user"] = "Alice" });
        var first = _h.History.Entries.Single();

        Assert.True(await _h.Engine.RequeueAsync(first.RunId));
        var replay = _h.History.Entries.First();
        Assert.NotEqual(first.RunId, replay.RunId);
        Assert.Equal("Requeue", replay.Source);
        Assert.Equal("Alice", replay.ArgsWhenQueued["user"]);
        Assert.Equal(replay.RunId.ToString(), replay.ArgsWhenQueued["runId"]);
        Assert.Equal(["changed A", "changed A"], _h.Calls);
    }

    [Fact]
    public async Task Requeue_of_an_unknown_run_or_deleted_action_fails()
    {
        Assert.False(await _h.Engine.RequeueAsync(Guid.NewGuid()));

        var action = _h.Add("Gone", Record("x"));
        await _h.Run(action);
        _h.Profile.Profile.Actions.Clear();
        _h.Profile.NotifyChanged();
        Assert.False(await _h.Engine.RequeueAsync(_h.History.Entries.Single().RunId));
    }

    [Fact]
    public async Task Requeue_never_runs_another_action_that_took_the_name()
    {
        var deleted = _h.Add("A", Record("A %user%"));
        var other = _h.Add("B", Record("B %user%"));
        await _h.Run(deleted, new Dictionary<string, object?> { ["user"] = "Alice" });
        var run = _h.History.Entries.Single().RunId;
        _h.Profile.Profile.Actions.RemoveAll(a => a.Id == deleted.Id);
        _h.Profile.Profile.Actions.Single(a => a.Id == other.Id).Name = "A";
        _h.Profile.NotifyChanged();

        Assert.Equal(RequeueState.ActionGone, _h.Engine.CheckRequeue(run).State);
        Assert.False(await _h.Engine.RequeueAsync(run));
        Assert.Equal(["A Alice"], _h.Calls);

        // Only an action the user picks runs, with that run's variables.
        Assert.True(await _h.Engine.RequeueAsAsync(run, other.Id));
        Assert.Equal(["A Alice", "B Alice"], _h.Calls);
        Assert.False(await _h.Engine.RequeueAsAsync(run, deleted.Id));
        Assert.False(await _h.Engine.RequeueAsAsync(Guid.NewGuid(), other.Id));
        Assert.Equal(RequeueState.UnknownRun, _h.Engine.CheckRequeue(Guid.NewGuid()).State);
    }

    [Fact]
    public async Task A_run_knows_whether_its_action_changed_since()
    {
        var action = _h.Add("A", Record("old"));
        await _h.Run(action);
        var run = _h.History.Entries.Single();
        Assert.NotEqual("", run.DefinitionHash);
        Assert.Equal(RequeueState.Ready, _h.Engine.CheckRequeue(run.RunId).State);

        // What a run does not depend on is no change.
        var live = _h.Profile.Profile.Actions.Single();
        live.Name = "Renamed";
        live.Group = "Group";
        live.Triggers.Clear();
        live.SubActions[0].Layout = new NodeLayout(1, 2);
        live.SubActions[0].Branch("True");
        _h.Profile.NotifyChanged();
        Assert.Equal(RequeueState.Ready, _h.Engine.CheckRequeue(run.RunId).State);

        live.SubActions[0].Parameters["text"] = "new";
        _h.Profile.NotifyChanged();
        var check = _h.Engine.CheckRequeue(run.RunId);
        Assert.Equal(RequeueState.Changed, check.State);
        Assert.NotEqual(run.DefinitionHash, check.CurrentHash);
        Assert.Equal("Renamed", check.Action!.Name);
    }

    [Fact]
    public void Every_part_of_a_definition_that_changes_a_run_changes_the_hash()
    {
        static ActionDefinition Make()
        {
            var step = Step("test.x", ("a", "1"), ("b", "2"));
            step.Branch("True").Add(Step("test.y"));
            return new ActionDefinition { SubActions = [step, Step("test.z")] };
        }
        var hash = ActionDefinitionHash.Of(Make());
        Assert.Equal(hash, ActionDefinitionHash.Of(Make()));   // step ids differ, and that is all
        Action<ActionDefinition>[] edits =
        [
            a => a.RandomAction = true,
            a => a.ConcurrentSubActions = true,
            a => a.SubActions.Reverse(),
            a => a.SubActions.RemoveAt(1),
            a => a.SubActions[0].Enabled = false,
            a => a.SubActions[0].Weight = 2,
            a => a.SubActions[0].Type = "test.w",
            a => a.SubActions[0].EditedBy = Guid.NewGuid(),
            a => a.SubActions[0].Parameters["b"] = "3",
            a => a.SubActions[0].Branches["True"][0].Parameters["c"] = "1",
            a => a.SubActions[0].Branches = new() { ["False"] = a.SubActions[0].Branches["True"] },
        ];
        foreach (var edit in edits)
        {
            var changed = Make();
            edit(changed);
            Assert.NotEqual(hash, ActionDefinitionHash.Of(changed));
        }
    }

    public static TheoryData<string, SubActionDefinition?> Damaged => new()
    {
        { "type", new SubActionDefinition { Type = null! } },
        { "parameters", new SubActionDefinition { Type = "test.x", Parameters = null! } },
        { "branches", new SubActionDefinition { Type = "test.x", Branches = null! } },
        { "branch", new SubActionDefinition { Type = "test.x", Branches = new() { ["True"] = null! } } },
        { "step", null },
    };

    [Theory]
    [MemberData(nameof(Damaged))]
    public async Task A_hand_edited_definition_still_runs_and_skips_as_before(string part, SubActionDefinition? step)
    {
        Assert.NotEqual("", ActionDefinitionHash.Of(new ActionDefinition { SubActions = [step!] }));
        if (step is null) return;   // an engine that meets one ends the run with an error, hash or not
        step.Enabled = false;   // skipped, so nothing about it matters
        var action = new ActionDefinition { Name = part, SubActions = [step, Record("ran")] };
        Assert.True(await _h.Engine.RunAsync(action));
        Assert.Contains("ran", _h.Calls);
    }

    [Fact]
    public void Hashing_never_throws_and_what_has_no_hash_is_never_called_unchanged()
    {
        Assert.Equal("", ActionDefinitionHash.Of(null!));
        Assert.NotEqual("", ActionDefinitionHash.Of(new ActionDefinition { SubActions = null! }));
        Assert.NotEqual(ActionDefinitionHash.Of(new ActionDefinition { SubActions = [new SubActionDefinition { Type = null! }] }),
            ActionDefinitionHash.Of(new ActionDefinition { SubActions = [new SubActionDefinition { Type = "" }] }));
        var action = _h.Add("A", Record("x"));
        var id = Guid.NewGuid();
        _h.History.Add(new ActionRunEntry { RunId = id, ActionId = action.Id, ActionName = "A", Queue = "Default", Source = "Test", DefinitionHash = "" });
        Assert.Equal(RequeueState.Changed, _h.Engine.CheckRequeue(id).State);
    }

    [Fact]
    public async Task Nested_runs_are_recorded_with_their_depth()
    {
        _h.Add("Child", Record("child"));
        var parent = _h.Add("Parent", Step("core.runAction", ("action", "Child")));
        await _h.Run(parent);
        var child = _h.History.Entries.Single(e => e.ActionName == "Child");
        Assert.Equal(1, child.Depth);
        Assert.Equal(ActionRunState.Completed, child.State);
        Assert.Equal(0, _h.History.Entries.Single(e => e.ActionName == "Parent").Depth);
    }

    public void Dispose() => _h.Dispose();
}
