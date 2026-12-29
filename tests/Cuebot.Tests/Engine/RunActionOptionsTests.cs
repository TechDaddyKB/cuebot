using Cuebot.Core.Actions;
using Cuebot.Core.Actions.Preview;
using Cuebot.Core.BuiltIn;
using static Cuebot.Tests.Engine.EngineHarness;

namespace Cuebot.Tests.Engine;

/// <summary>"Run action": values to pass, skipping a target that is off, and the target's queue.</summary>
public sealed class RunActionOptionsTests : IDisposable
{
    private readonly EngineHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static SubActionDefinition RunChild(params (string Key, string Value)[] settings) =>
        Step("core.runAction", [("action", "Child"), .. settings]);

    [Fact]
    public async Task Values_are_filled_in_by_the_caller_and_leave_its_own_variables_alone()
    {
        _h.Add("Child", Record("%prize% %times% %user% %empty%|"));
        var parent = _h.Add("Parent", SetArg("times", "1"),
            RunChild(("arguments", "prize = %item% for ~price~\r\n%times%=3\n\n=no name\nempty")), Record("%times% %prize%"));
        _h.Globals.Set("price", "50", persist: false);

        Assert.True(await _h.Run(parent, new Dictionary<string, object?> { ["item"] = "a hat", ["user"] = "Ann" }));
        Assert.Equal(["a hat for 50 3 Ann |", "1 %prize%"], _h.Calls);
    }

    [Fact]
    public async Task What_a_viewer_typed_is_never_filled_in_again_and_cannot_add_a_value()
    {
        _h.Add("Child", Record("%text%"), Record("%admin%"));
        var parent = _h.Add("Parent", RunChild(("arguments", "text=%message%")));

        Assert.True(await _h.Run(parent, new Dictionary<string, object?> { ["message"] = "%secret% ~g~ $upper(x)$\nadmin=yes", ["secret"] = "s3cret" }));
        Assert.Equal(["%secret% ~g~ $upper(x)$\nadmin=yes", "%admin%"], _h.Calls);
    }

    [Fact]
    public async Task Values_can_not_forge_what_the_engine_keeps_about_a_run()
    {
        _h.Add("Child", SetArg("seen", "%actionName%"));
        var parent = _h.Add("Parent", RunChild(("arguments", $"actionName=Other\n{ModInfluence.ArgName}=false")));
        Assert.True(await _h.Run(parent, new Dictionary<string, object?> { [ModInfluence.ArgName] = true }));
        var child = _h.History.Entries.Single(e => e.ActionName == "Child").ArgsAfterRun!;
        Assert.Equal("Child", child["seen"]);
        Assert.Equal(true, child[ModInfluence.ArgName]);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("false", true)]
    [InlineData("true", false)]
    public async Task An_action_that_is_off_is_skipped_only_when_asked(string? skip, bool runs)
    {
        _h.Add("Child", x => x.Enabled = false, Record("child"));
        var parent = _h.Add("Parent", skip is null ? RunChild() : RunChild(("skipDisabled", skip)), Record("after"));

        Assert.True(await _h.Run(parent));
        Assert.Equal(runs ? ["child", "after"] : ["after"], _h.Calls);
        var step = _h.History.Entries.Single(e => e.ActionName == "Parent").Steps[0];
        Assert.Equal((ActionStepState.Ok, runs ? null : "'Child' is off, so it was not run"), (step.State, step.Note));
    }

    [Fact]
    public async Task Skip_does_not_hide_a_wrong_name_and_an_action_that_is_on_runs()
    {
        _h.Add("Child", Record("child"));
        Assert.True(await _h.Run(_h.Add("Good", RunChild(("skipDisabled", "true")))));
        Assert.False(await _h.Run(_h.Add("Bad", Step("core.runAction", ("action", "Gone"), ("skipDisabled", "true")))));
        Assert.Equal(["child"], _h.Calls);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public async Task Without_waiting_the_target_can_wait_in_its_own_queue(string useQueue)
    {
        _h.AddQueue("Q", blocking: true);
        _h.Queues.Pause("Q");
        _h.Add("Child", x => x.Queue = "Q", Record("child"));
        var parent = _h.Add("Parent", RunChild(("wait", "false"), ("useQueue", useQueue)), Record("after"));

        Assert.True(await _h.Run(parent).WaitAsync(TestTimeout));
        if (useQueue == "true")
        {
            Assert.Equal(["after"], _h.Calls);
            Assert.Equal(1, _h.Queues.GetPendingCount("Q"));
            _h.Queues.Resume("Q");
        }
        await Until(() => _h.Completed.Count == 2);
        Assert.Equal(["after", "child"], _h.Calls.Order());
    }

    [Fact]
    public async Task Waiting_for_a_target_in_the_callers_own_queue_never_locks_up()
    {
        _h.AddQueue("Q", blocking: true);
        _h.Add("Child", x => x.Queue = "Q", Record("child"));
        var parent = _h.Add("Parent", x => x.Queue = "Q", RunChild(("wait", "true"), ("useQueue", "true")), Record("after"));
        Assert.True(await _h.Run(parent).WaitAsync(TestTimeout));
        Assert.Equal(["child", "after"], _h.Calls);
    }

    [Fact]
    public async Task A_target_in_the_callers_own_queue_starts_when_the_caller_is_done()
    {
        _h.AddQueue("Q", blocking: true);
        _h.Add("Child", x => x.Queue = "Q", Record("child"));
        var parent = _h.Add("Parent", x => x.Queue = "Q", RunChild(("wait", "false"), ("useQueue", "true")), Record("after"));
        Assert.True(await _h.Run(parent).WaitAsync(TestTimeout));
        await Until(() => _h.Completed.Count == 2);
        Assert.Equal(["after", "child"], _h.Calls);
    }

    [Fact]
    public async Task A_queued_target_that_is_cleared_away_is_cancelled_not_failed()
    {
        _h.Queues.Pause("Q");
        _h.Add("Child", x => x.Queue = "Q", Record("child"));
        Assert.True(await _h.Run(_h.Add("Parent", RunChild(("wait", "false"), ("useQueue", "true")))));
        Assert.Equal(1, _h.Queues.Clear("Q"));
        await Until(() => _h.Completed.Count == 2);
        Assert.Equal(ActionRunState.Cancelled, _h.Completed.Single(r => r.ActionName == "Child").State);
        Assert.DoesNotContain(_h.Log.Recent(), e => e.Message.Contains("failed"));
    }

    [Fact]
    public async Task A_check_can_hold_the_target_back_before_it_starts()
    {
        var check = new Check();
        var step = new RunActionSubAction(_h.Profile, check);
        _h.Add("Child", x => x.Enabled = false, Record("child"));
        var context = _h.Engine.CreateDetachedContext("Parent", new Dictionary<string, object?> { ["user"] = "Ann" });

        ParameterValues Settings(string skip) => new(new Dictionary<string, string>
            { ["action"] = "Child", ["arguments"] = "x=%user%", ["skipDisabled"] = skip });
        await step.ExecuteAsync(context, Settings("true"), CancellationToken.None);
        Assert.Empty(check.Asked);
        check.Answer = "not enough points";
        Assert.Equal(SubActionResult.Next, await step.ExecuteAsync(context, Settings("false"), CancellationToken.None));
        Assert.Equal(["Child Ann"], check.Asked);
        Assert.Empty(_h.Completed);
        check.Answer = null;
        await step.ExecuteAsync(context, Settings("false"), CancellationToken.None);
        Assert.Equal(["child"], _h.Calls);
    }

    [Fact]
    public async Task A_requirement_check_only_runs_for_an_available_target()
    {
        var check = new Check();
        var step = new RunActionSubAction(_h.Profile, check);
        _h.Add("Child", x => x.Review = new ActionReview(), Record("child"));
        var context = _h.Engine.CreateDetachedContext("Parent");
        var settings = new ParameterValues(new Dictionary<string, string> { ["action"] = "Child", ["arguments"] = "x=one" });
        await Assert.ThrowsAsync<ActionLockedException>(() => step.ExecuteAsync(context, settings, CancellationToken.None));
        Assert.Empty(check.Asked);
        Assert.Empty(_h.Completed);
    }

    [Fact]
    public async Task Two_actions_waiting_for_each_other_on_one_blocking_queue_stop_at_the_depth_limit()
    {
        _h.AddQueue("Q", blocking: true);
        _h.Add("Child", a => a.Queue = "Q", Step("core.runAction", ("action", "Parent"), ("useQueue", "true")));
        var parent = _h.Add("Parent", a => a.Queue = "Q", RunChild(("useQueue", "true")));
        Assert.False(await _h.Run(parent).WaitAsync(TestTimeout));
        Assert.Equal(ActionEngine.MaxDepth + 1, _h.Completed.Count);
        Assert.All(_h.Completed, run => Assert.Equal(ActionRunState.Failed, run.State));
        Assert.Equal(0, _h.Queues.GetPendingCount("Q"));
    }

    private sealed class Check : IRunActionCheck
    {
        public List<string> Asked { get; } = [];
        public string? Answer { get; set; }

        public Task<string?> WhyNotAsync(ActionRunContext context, ActionDefinition target, IReadOnlyDictionary<string, object?> args,
            ParameterValues parameters, CancellationToken ct)
        {
            Asked.Add($"{target.Name} {args["x"]}");
            return Task.FromResult(Answer);
        }
    }

    [Fact]
    public void A_preview_passes_the_values_and_skips_what_is_off()
    {
        _h.Add("Child", x => x.Enabled = false, Step("twitch.sendMessage", ("message", "%prize% for %user%")));
        ActionPreview Preview(params (string, string)[] settings) => ActionPreviewer.Run(PreviewRequests.Create(
            new ActionDefinition { Name = "Parent", SubActions = [RunChild(settings)] }, _h.Profile.Snapshot.Actions, _h.Globals,
            new Dictionary<string, object?> { ["user"] = "Ann" }));

        var passed = Preview(("arguments", "prize=hat of %user%"), ("wait", "false"), ("useQueue", "true"));
        Assert.EndsWith("\"hat of Ann for Ann\"", passed.Steps[1].Text);
        Assert.StartsWith("Starts when its queue lets it", passed.Steps[0].Note);
        var skipped = Assert.Single(Preview(("skipDisabled", "true")).Steps);
        Assert.Equal("It is off, so it is not run", skipped.Note);
    }
}
