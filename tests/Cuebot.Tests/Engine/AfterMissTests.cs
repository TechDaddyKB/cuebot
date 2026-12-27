using System.Text.Json;
using Cuebot.Core.Actions;
using Cuebot.Core.Actions.Preview;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using static Cuebot.Tests.Engine.EngineHarness;

namespace Cuebot.Tests.Engine;

/// <summary>The mark an import puts on steps the other bot went on after: only an expected miss is carried on after.</summary>
public sealed class AfterMissTests : IDisposable
{
    private readonly EngineHarness _h = new(extra: [.. Failing.Types.Select(t => new Failing(t))]);

    public void Dispose() => _h.Dispose();

    /// <summary>Fails in the way its setting says, under the name of a real step.</summary>
    private sealed class Failing(string type) : ISubActionHandler
    {
        public static readonly string[] Types = ["test.miss", "twitch.getUserInfo", "kick.getUserInfo", "obs.getCurrentScene", "youtube.getChannelInfo", "twitch.createClip"];

        public string TypeId => type;
        public string Category => "Test";
        public string DisplayName => "Look";
        public IReadOnlyList<ParameterDescriptor> Parameters { get; } = [new("how", "How")];

        public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct) => throw (p["how"] switch
        {
            "failure" => new InvalidOperationException("gone"),
            "timeout" => new TimeoutException("gone").AsMiss(StepMiss.NotConnected),
            "timeout inside" => new InvalidOperationException("gone", new TimeoutException()).AsMiss(StepMiss.NotConnected),
            "cancel" => new OperationCanceledException("gone").AsMiss(StepMiss.NotConnected),
            "inside" => new InvalidOperationException("gone", new InvalidOperationException().AsMiss(StepMiss.NotConnected)),
            _ => new InvalidOperationException("gone").AsMiss(Enum.Parse<StepMiss>(p["how"])),
        });
    }

    private static SubActionDefinition Miss(AfterMiss? after = AfterMiss.NextStep, string how = nameof(StepMiss.TargetNotFound), string type = "test.miss")
    {
        var step = Step(type, ("how", how));
        step.AfterMiss = after;
        return step;
    }

    private async Task<ActionRunEntry> Run(ActionDefinition action, string[] calls, Dictionary<string, object?>? args = null)
    {
        Assert.False(await _h.Run(action, args));
        Assert.Equal(calls, _h.Calls);
        var entry = _h.History.Entries.First(e => e.ActionId == action.Id);
        Assert.False(_h.Completed.Last().Success);
        return entry;
    }

    [Theory]
    [InlineData(StepMiss.NotConnected), InlineData(StepMiss.TargetNotFound), InlineData(StepMiss.InputFileMissing)]
    public async Task A_marked_step_that_misses_lets_the_next_one_run_but_the_run_is_no_success(StepMiss miss)
    {
        var entry = await Run(_h.Add("Marked", Record("a"), Miss(how: miss.ToString()), Record("b")), ["a", "b"]);
        Assert.Equal((ActionRunState.Failed, "Look: gone (carried on)"), (entry.State, entry.Error));
        Assert.Contains(entry.Steps, s => s is { State: ActionStepState.Failed, Error: "Look: gone", Note: "Carried on" });
        var line = Assert.Single(_h.Log.Recent(), l => l.Level >= LogLevel.Warning);
        Assert.Equal((LogLevel.Warning, "'Marked' carries on after a step that could not do its work. Look: gone"), (line.Level, line.Message));
    }

    [Theory]
    [InlineData(StepMiss.NotConnected), InlineData(StepMiss.TargetNotFound), InlineData(StepMiss.InputFileMissing)]
    public async Task Without_the_mark_a_miss_ends_the_action_as_ever(StepMiss miss)
    {
        var entry = await Run(_h.Add("Plain", Record("a"), Miss(null, miss.ToString()), Record("b")), ["a"]);
        Assert.Equal((ActionRunState.Failed, "Look: gone"), (entry.State, entry.Error));
        Assert.Contains(entry.Steps, s => s is { State: ActionStepState.Skipped, Note: "Not reached" });
        Assert.Contains(_h.Log.Recent(), l => l.Level == LogLevel.Error && l.Message.Contains("'Plain' failed"));
    }

    [Theory]
    [InlineData("failure"), InlineData("timeout"), InlineData("timeout inside"), InlineData("inside")]
    public async Task Any_other_error_is_never_carried_on_after(string how)
    {
        var entry = await Run(_h.Add("Fails", Miss(how: how), Record("no")), []);
        Assert.Equal((ActionRunState.Failed, "Look: gone"), (entry.State, entry.Error));
    }

    [Fact]
    public async Task A_cancelled_step_is_never_carried_on_after() =>
        Assert.Equal(ActionRunState.Cancelled, (await Run(_h.Add("Cancelled", Miss(how: "cancel"), Record("no")), [])).State);

    [Fact]
    public async Task Stop_ends_the_action_and_the_miss_before_it_stays_known()
    {
        var entry = await Run(_h.Add("Stops", Miss(), Stop(), Record("no")), []);
        Assert.Equal((ActionRunState.Failed, "Look: gone (carried on)"), (entry.State, entry.Error));
    }

    [Fact]
    public async Task Steps_that_need_it_are_skipped_and_the_list_around_it_goes_on()
    {
        var entry = await Run(_h.Add("Group", a => a.ContinueAfterFailure = true, Group(Miss(AfterMiss.EndList), Record("needs it"), Record("this too")), Record("after")), ["after"]);
        Assert.Equal(2, entry.Steps.Count(s => s is { State: ActionStepState.Skipped, Note: "Needs the step before it, which could not do its work" }));
        Assert.Equal("Look: gone (carried on)", entry.Error);
        Assert.Contains(entry.Steps, s => s is { Name: "Group", State: ActionStepState.Ok });
    }

    [Fact]
    public async Task Groups_in_groups_end_only_the_innermost_list()
    {
        await Run(_h.Add("Nested", Group(Record("a"), Group(Miss(AfterMiss.EndList), Record("no")), Record("b")), If("1", "equals", "1", [Miss(), Record("c")]), Record("d")), ["a", "b", "c", "d"]);
    }

    [Fact]
    public async Task A_loop_says_it_once_in_the_log_and_counts_every_time()
    {
        var entry = await Run(_h.Add("Loop", While("%loopIteration%", "less than", "3", Miss(), Record("round"))), ["round", "round", "round"]);
        Assert.Equal("Look: gone (carried on; 3 failures in all)", entry.Error);
        Assert.Single(_h.Log.Recent(), l => l.Level >= LogLevel.Warning);
    }

    [Fact]
    public async Task Steps_that_run_at_the_same_time_are_not_cancelled()
    {
        var run = _h.Run(_h.Add("Together", a => a.ConcurrentSubActions = true, Miss(AfterMiss.EndList), Gate("late"), Record("other")));
        await Until(() => _h.Gates.Inside == 1 && _h.Log.Recent().Any(l => l.Message.Contains("carries on")));
        _h.Gates.Open("late");
        Assert.False(await run);
        Assert.Equal(["other"], _h.Calls);
        Assert.Contains(_h.History.Entries[0].Steps, s => s.Type == GateSubAction.Id && s.State == ActionStepState.Ok);
    }

    [Fact]
    public async Task A_random_pick_that_misses_is_no_end_of_the_list_around_it() =>
        await Run(_h.Add("Random", Group(random: true, Miss(AfterMiss.EndList)), Record("after")), ["after"]);

    [Fact]
    public async Task An_action_that_calls_it_goes_on_and_is_no_success_either()
    {
        _h.Add("Child", Miss(), Record("child"));
        var entry = await Run(_h.Add("Parent", Step("core.runAction", ("action", "Child")), Record("after")), ["child", "after"]);
        Assert.Equal(ActionRunState.Failed, entry.State);
    }

    [Fact]
    public async Task What_an_earlier_lookup_found_is_forgotten()
    {
        var found = Step("core.setArgument", ("name", "targetFound"), ("value", "true"));
        var picture = Step("core.setArgument", ("name", "picture"), ("value", "%targetProfilePicture%"));
        var entry = await Run(_h.Add("Lookup", Group(Miss(AfterMiss.EndList, type: "kick.getUserInfo"), picture, found), Record("%targetFound%")), ["false"],
            new() { ["targetUserName"] = "old", ["targetTitle"] = "old", ["targetFound"] = "true", ["picture"] = "old", ["user"] = "stays" });
        Assert.False(entry.ArgsAfterRun!.ContainsKey("targetUserName") || entry.ArgsAfterRun.ContainsKey("targetTitle") || entry.ArgsAfterRun.ContainsKey("picture"));
        Assert.Equal("stays", entry.ArgsAfterRun["user"]);
    }

    [Theory]
    [InlineData("twitch.getUserInfo", "targetUserId"), InlineData("obs.getCurrentScene", "obsScene"), InlineData("youtube.getChannelInfo", "channelTitle")]
    public async Task Every_kind_of_lookup_forgets_its_own_results_also_among_steps_at_the_same_time(string type, string name)
    {
        var action = _h.Add("Lookup", a => a.ConcurrentSubActions = true, Miss(type: type), Record("x"));
        Assert.False((await Run(action, ["x"], new() { [name] = "old" })).ArgsAfterRun!.ContainsKey(name));
    }

    [Fact]
    public async Task A_missing_channel_clears_the_viewer_in_the_skipped_lookup_branch()
    {
        var assign = Step("core.setArgument", ("name", "targetUserName"), ("value", "%channelTitle%"));
        var lookup = Group(Miss(AfterMiss.EndList, type: "youtube.getChannelInfo"), If("1", "equals", "1", [assign]));
        var run = await Run(_h.Add("Lookup", lookup, Record("after")), ["after"], new() { ["targetUserName"] = "old" });
        Assert.False(run.ArgsAfterRun!.ContainsKey("targetUserName"));
    }

    [Fact]
    public async Task Other_steps_only_say_that_they_did_not_work()
    {
        var entry = await Run(_h.Add("Clip", Miss(type: "twitch.createClip")), [], new() { ["createClipSuccess"] = true, ["user"] = "stays" });
        Assert.Equal((false, "stays"), (entry.ArgsAfterRun!["createClipSuccess"], entry.ArgsAfterRun["user"]));
    }

    [Fact]
    public async Task A_skipped_step_cannot_take_away_the_mark_of_a_mods_change()
    {
        var clear = Step("core.setArgument", ("name", ModInfluence.ArgName), ("value", ""));
        var entry = await Run(_h.Add("Mod", Miss(AfterMiss.EndList, type: "obs.getCurrentScene"), clear), [], new() { [ModInfluence.ArgName] = true });
        Assert.True(entry.ArgsAfterRun![ModInfluence.ArgName] is true);
    }

    [Fact]
    public void It_is_saved_only_when_set_and_changes_what_a_run_does()
    {
        var action = new ActionDefinition { SubActions = [Group(Miss(null))] };
        Assert.DoesNotContain("afterMiss", JsonSerializer.Serialize(action, Json.Options), StringComparison.OrdinalIgnoreCase);
        var hashes = new HashSet<string> { ActionDefinitionHash.Of(action) };
        foreach (var after in Enum.GetValues<AfterMiss>())
        {
            action.SubActions[0].Branches.Values.Single()[0].AfterMiss = after;
            Assert.True(hashes.Add(ActionDefinitionHash.Of(action)));
            Assert.Equal(after, Json.Clone(action).SubActions[0].Branches.Values.Single()[0].AfterMiss);
        }
    }

    /// <summary>Taken before the mark existed: actions without it keep their hash, and with it their approval and history.</summary>
    [Fact]
    public void The_hash_of_an_action_without_it_is_the_one_from_before()
    {
        var action = new ActionDefinition { SubActions = [Step("core.log", ("message", "hello"))] };
        Assert.Equal(HashBefore, ActionDefinitionHash.Of(action));
    }

    private const string HashBefore = "b27f44485baadaa3d374bc82ced80e224f175c718d4b0d4401a0fdbc6f374327";

    [Fact]
    public void The_preview_says_so_and_shows_the_steps_after_it()
    {
        ActionPreview Preview(AfterMiss? after)
        {
            var send = Step("twitch.sendMessage", ("message", "hello"));
            send.AfterMiss = after;
            return ActionPreviewer.Run(PreviewRequests.Create(new ActionDefinition { Name = "P", SubActions = [Group(send), Step("core.log", ("message", "after"))] }, [], _h.Globals, new Dictionary<string, object?>()));
        }
        const string text = "If its target is not there, the action carries on.";
        Assert.Contains(Preview(AfterMiss.NextStep).Steps, s => s.State == PreviewState.Planned && s.Note?.EndsWith(text, StringComparison.Ordinal) == true);
        Assert.DoesNotContain(Preview(null).Steps, s => s.Note?.Contains(text, StringComparison.Ordinal) == true);
        Assert.Equal(Preview(null).Steps.Select(s => (s.Text, s.State)), Preview(AfterMiss.NextStep).Steps.Select(s => (s.Text, s.State)));
    }
}
