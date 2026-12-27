using System.Diagnostics;
using Cuebot.Core.Actions;
using Cuebot.Core.Actions.Preview;
using static Cuebot.Tests.Engine.EngineHarness;

namespace Cuebot.Tests.Engine;

/// <summary>"Preview effects" (F8): what it works out, what it calls unavailable, and what it leaves alone.</summary>
public sealed class ActionPreviewTests : IDisposable
{
    private readonly EngineHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static SubActionDefinition Step(string type, params (string Key, string Value)[] parameters)
    {
        var step = new SubActionDefinition { Type = type };
        foreach (var (k, v) in parameters) step.Parameters[k] = v;
        return step;
    }

    private static SubActionDefinition With(SubActionDefinition step, string branch, params SubActionDefinition[] steps)
    {
        step.Branch(branch).AddRange(steps);
        return step;
    }

    private static SubActionDefinition Say(string message) => Step("twitch.sendMessage", ("message", message));
    private static SubActionDefinition Set(string name, string value) => Step("core.setArgument", ("name", name), ("value", value));
    private static SubActionDefinition If(string left, string op, string right) => Step("core.if", ("left", left), ("operator", op), ("right", right));
    private static SubActionDefinition Unknown() => Step("someone.elses", ("anything", "x"));

    private ActionPreview Preview(SubActionDefinition[] steps, params (string Key, object? Value)[] args) =>
        Preview(new ActionDefinition { Name = "Test", SubActions = [.. steps] }, args);

    private ActionPreview Preview(ActionDefinition action, params (string Key, object? Value)[] args) =>
        ActionPreviewer.Run(PreviewRequests.Create(action, _h.Profile.Snapshot.Actions, _h.Globals, args.ToDictionary(a => a.Key, a => a.Value)));

    private static string[] Texts(ActionPreview preview) => preview.Steps.Where(s => s.State == PreviewState.Planned).Select(s => s.Text).ToArray();

    private const string Sent = "Send to Twitch chat: ";

    [Fact]
    public void A_chat_message_is_shown_with_its_variables_and_nothing_is_run()
    {
        var p = Preview([Say("Hi %user%, %missing% $upper(%user%)$ 50%")], ("user", "Ann"));
        var step = Assert.Single(p.Steps);
        Assert.Equal((PreviewState.Planned, Sent + "\"Hi Ann, %missing% ANN 50%\"", false), (step.State, step.Text, step.MayRun));
        Assert.Null(p.Problem);
        Assert.Empty(_h.History.Entries);
        Assert.Empty(_h.Completed);
    }

    [Fact]
    public void Old_codes_of_an_imported_action_are_marked_and_its_signs_read_as_in_a_run()
    {
        const string text = @"Hi %user% and $targetusername! 50% \%off\% $userid $upper(x)$";
        var p = Preview(new ActionDefinition { Name = "Test", SourceText = true, SubActions = [Say(text.Replace("$userid ", ""))] }, ("user", "$username"));
        Assert.Equal(Sent + "\"Hi $username and [$targetusername: an old code that only a run can fill in]! 50% %off% X\"", Assert.Single(p.Steps).Text);
        Assert.Equal(Sent + "\"" + @"Hi Ann and $targetusername! 50% \%off\% $userid X" + "\"", Assert.Single(Preview([Say(text)], ("user", "Ann")).Steps).Text);
    }

    [Fact]
    public void If_takes_the_branch_a_run_would_take()
    {
        var step = With(With(If("%n%", "at least", "10"), "True", Say("big")), "False", Say("small"));
        Assert.Equal([Sent + "\"big\""], Texts(Preview([step], ("n", 12))));
        var small = Preview([step], ("n", 3));
        Assert.Equal([Sent + "\"small\""], Texts(small));
        Assert.Equal("False", small.Steps[0].Branch);
    }

    [Theory]
    [InlineData("All", "a", "b", "False")]
    [InlineData("All", "a", "a", "True")]
    [InlineData("Any", "a", "b", "True")]
    [InlineData("None", "a", "b", "False")]
    [InlineData("Exactly one", "a", "b", "True")]
    [InlineData("Exactly one", "a", "a", "False")]
    public void Combined_conditions_follow_the_real_rules(string combine, string second, string other, string branch)
    {
        var step = Step("core.if", ("left", "x"), ("operator", "equals"), ("right", "x"), ("combine", combine),
            ("left2", second), ("operator2", "equals"), ("right2", other));
        Assert.Equal(branch, Preview([step]).Steps[0].Branch);
    }

    [Fact]
    public void A_condition_on_something_unavailable_shows_both_ways_and_does_not_guess()
    {
        var step = With(With(If("%followed%", "equals", "true"), "True", Set("who", "fan"), Say("a")), "False", Set("who", "guest"), Say("b"));
        var p = Preview([Unknown(), step, Say("Hi %who%")]);
        Assert.Equal(PreviewState.NotPreviewed, p.Steps[0].State);
        Assert.Null(p.Steps[1].Branch);
        Assert.Equal(["True", "False"], p.Steps.Where(s => s.Type == "core.setArgument").Select(s => s.Choice));
        Assert.All(p.Steps.Skip(1), s => Assert.True(s.MayRun));
        Assert.Equal(Sent + "\"Hi [%who%: depends on which way the action goes]\"", Texts(p)[^1]);
    }

    [Fact]
    public void One_true_condition_is_enough_for_Any_whatever_the_unavailable_one_is()
    {
        var step = Step("core.if", ("left", "%random%"), ("operator", "equals"), ("right", "5"), ("combine", "Any"),
            ("left2", "x"), ("operator2", "equals"), ("right2", "x"));
        Assert.Equal("True", Preview([step]).Steps[0].Branch);
        step.Parameters["combine"] = "All";
        Assert.Null(Preview([step]).Steps[0].Branch);
    }

    [Fact]
    public void Everything_is_unavailable_after_an_unknown_step()
    {
        var p = Preview([Set("a", "1"), Unknown(), Say("%a% %user% ~g~ $math(%a%+1)$ %date%")], ("user", "Ann"));
        var text = Texts(p).Single();
        Assert.DoesNotContain("Ann", text);
        Assert.Equal(5, text.Split("[%").Length + text.Split("[~").Length - 2);   // every one, and the %a% in the sum
        Assert.Contains("set by a step that is not previewed", text);
        Assert.True(p.HasUnpreviewed);
    }

    [Fact]
    public void Steps_known_to_leave_variables_alone_do_not_hide_them()
    {
        var p = Preview([Step("core.log", ("message", "secret")), Say("Hi %user%")], ("user", "Ann"));
        Assert.Equal((PreviewState.NotPreviewed, ""), (p.Steps[0].State, p.Steps[0].Text));
        Assert.Equal([Sent + "\"Hi Ann\""], Texts(p));
        Assert.False(p.Steps[1].MayRun);
        Assert.DoesNotContain(_h.Log.Recent(), e => e.Message.Contains("secret"));
    }

    [Fact]
    public void Globals_are_read_from_a_snapshot_and_never_written()
    {
        _h.Globals.Set("count", "5", persist: false);
        _h.Globals.Set("other", "o", persist: false);
        var changes = 0;
        _h.Globals.VariableChanged += _ => changes++;
        var p = Preview([
            Step("core.getGlobal", ("name", "count"), ("destination", "c")), Say("%c% ~other~"),
            Step("core.setGlobal", ("name", "count"), ("mode", "Increment"), ("storeIn", "now")), Say("~count% %now% ~count~ ~other~")]);
        Assert.Equal(Sent + "\"5 o\"", Texts(p)[0]);
        Assert.Equal(Sent + "\"~count% [%now%: set by a step that is not previewed] [~count~: set by a step that is not previewed] o\"", Texts(p)[1]);
        Assert.Equal(["count", "other"], p.GlobalsRead);
        Assert.Equal((0, "5"), (changes, _h.Globals.Get("count")));
    }

    [Fact]
    public void Randomness_is_shown_as_one_of_and_nothing_is_picked()
    {
        var group = With(Step("core.group", ("name", "Dice"), ("random", "true")), "Steps", Set("x", "1"), Set("x", "2"), Say("c"));
        group.Branches["Steps"][0].Weight = 2;
        var p = Preview([group, Step("core.randomNumber", ("min", "1"), ("max", "6"), ("name", "roll")), Say("%x% %roll% %random:1-9% $pick(a,b)$ %guid%")]);
        Assert.Equal(["One of 3, chance 50%", "One of 3, chance 25%", "One of 3, chance 25%"], p.Steps.Where(s => s.Depth == 1).Select(s => s.Choice));
        Assert.Equal("Dice", p.Steps[0].Name);
        Assert.Contains(p.Steps, s => s.Text == "%roll% = one of 1 to 6");
        Assert.Equal(Sent + "\"[%x%: depends on which way the action goes] [%roll%: one of 1 to 6] [%random:1-9%: one of 1 to 9] [one of: a / b] [%guid%: random]\"", Texts(p)[^1]);
        Assert.False(p.Steps[^1].MayRun);
    }

    [Fact]
    public void A_random_action_shows_every_candidate()
    {
        var action = new ActionDefinition { RandomAction = true, SubActions = [Say("a"), Say("b"), Say("never")] };
        action.SubActions[2].Weight = 0;
        var p = Preview(action);
        Assert.Equal([Sent + "\"a\"", Sent + "\"b\""], Texts(p));
        Assert.Equal("Its chance is 0", p.Steps.Single(s => s.State == PreviewState.Skipped).Note);
    }

    [Fact]
    public void A_delay_is_shown_and_not_waited_for()
    {
        var watch = Stopwatch.StartNew();
        var p = Preview([Step("core.delay", ("milliseconds", "60000")), Say("%delayMs%"), Step("core.delay", ("random", "true")), Say("%delayMs%")]);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10));
        Assert.Equal("Wait 60 s", p.Steps[0].Text);
        Assert.Equal("Wait between 1 s and 2 s", p.Steps[2].Text);
        Assert.Equal([Sent + "\"60000\"", Sent + "\"[%delayMs%: one of 1000 to 2000]\""], Texts(p));
    }

    [Fact]
    public void Switch_takes_the_first_case_that_matches()
    {
        var step = Step("core.switch", ("input", "%tier%"), ("cases", "1000|Prime\n2000\n3000"));
        With(With(With(step, "1000|Prime", Say("one")), "2000", Say("two")), "Default", Say("none"));
        Assert.Equal([Sent + "\"two\"", Sent + "\"2000\""], Texts(Preview([step, Say("%switchCase%")], ("tier", "2000"))));
        Assert.Equal([Sent + "\"none\""], Texts(Preview([step], ("tier", "x"))));
        Assert.Equal([Sent + "\"one\"", Sent + "\"two\"", Sent + "\"none\""], Texts(Preview([Unknown(), step])));
    }

    [Fact]
    public void A_loop_is_followed_round_by_round_with_break_and_continue()
    {
        var body = new[]
        {
            With(If("%loopIteration%", "equals", "1"), "True", Step("core.loopContinue")),
            With(If("%loopIteration%", "equals", "3"), "True", Step("core.loopBreak")),
            Say("%loopIteration%"),
        };
        var p = Preview([With(Step("core.while", ("left", "%loopIteration%"), ("operator", "less than"), ("right", "10")), "Body", body), Say("after")]);
        Assert.Equal([Sent + "\"0\"", Sent + "\"2\"", Sent + "\"after\""], Texts(p));
        Assert.Equal("goes round 4 times", p.Steps[0].Rounds);
        Assert.DoesNotContain(p.Steps, s => s.MayRun);
    }

    [Fact]
    public void An_endless_loop_ends_at_the_cap_and_what_it_changes_is_unavailable()
    {
        var loop = With(Step("core.while", ("left", "1"), ("operator", "equals"), ("right", "1"), ("maxIterations", "0")), "Body", Set("n", "$math(%n%+1)$"));
        var p = Preview([loop, Say("%n% %user%")], ("n", 0L), ("user", "Ann"));
        Assert.Null(p.Problem);
        Assert.Equal($"goes round {PreviewLimits.Rounds} times or more", p.Steps[0].Rounds);
        Assert.Equal(Sent + "\"[%n%: depends on how often the loop goes round] Ann\"", Texts(p).Single());
    }

    [Fact]
    public void A_loop_with_an_unavailable_condition_is_shown_once()
    {
        var loop = With(Step("core.while", ("left", "%random%"), ("operator", "less than"), ("right", "50")), "Body", Say("%x%"), Set("x", "changed"));
        var p = Preview([loop, Say("%x%")], ("x", "before"));
        Assert.Equal(2, Texts(p).Length);
        Assert.All(Texts(p), t => Assert.Contains("[%x%: depends on how often the loop goes round]", t));
        Assert.Equal("goes round any number of times", p.Steps[0].Rounds);
    }

    [Fact]
    public void Lanes_get_their_own_variables_and_are_merged_in_order()
    {
        var parallel = With(With(Step("core.parallel"), "Lane 1", Set("a", "1"), Set("both", "one")), "Lane 2", Say("%a%"), Set("both", "two"));
        var p = Preview([parallel, Say("%a% %both%")], ("a", "old"));
        Assert.Equal([Sent + "\"old\"", Sent + "\"1 two\""], Texts(p));
        Assert.Equal([1, 1, 2, 2], p.Steps.Where(s => s.Depth == 1).Select(s => s.Lane!.Value));
    }

    [Fact]
    public void A_global_one_lane_may_change_is_unavailable_in_the_others()
    {
        _h.Globals.Set("g", "x", persist: false);
        var parallel = With(With(Step("core.parallel"), "Lane 1", Say("~g~")), "Lane 2", Step("core.setGlobal", ("name", "g"), ("value", "y")));
        Assert.Equal(Sent + "\"[~g~: set by a step that is not previewed]\"", Texts(Preview([parallel])).Single());
    }

    [Fact]
    public void Stop_ends_the_preview_and_the_rest_is_not_reached()
    {
        var p = Preview([Step("core.stop"), Say("never")]);
        Assert.Equal("Stops the action", p.Steps[0].Note);
        Assert.Equal((PreviewState.Skipped, "Not reached"), (p.Steps[1].State, p.Steps[1].Note));
        var maybe = Preview([With(If("%random%", "equals", "1"), "True", Step("core.stop")), Say("maybe")]);
        Assert.True(maybe.Steps[^1].MayRun);
    }

    [Fact]
    public void Run_action_is_followed_only_when_all_of_its_steps_can_be()
    {
        _h.Add("Child", Say("from %user%"), Set("x", "child"), Step("core.stop"));
        var p = Preview([Step("core.runAction", ("action", "child")), Say("%x%")], ("user", "Ann"), ("x", "mine"));
        Assert.Equal([Sent + "\"from Ann\"", Sent + "\"mine\""], Texts(p));
        Assert.False(p.Steps[^1].MayRun);

        _h.Add("Code", Say("x"), Step("code.csharp", ("code", "bad")));
        var blocked = Preview([Step("core.runAction", ("action", "Code")), Say("%x% ~g~")], ("x", "mine"));
        Assert.Equal(PreviewState.NotPreviewed, blocked.Steps[0].State);
        Assert.Equal([Sent + "\"mine [~g~: set by a step that is not previewed]\""], Texts(blocked));

        var missing = Preview([Step("core.runAction", ("action", "Gone")), Say("x")]);
        Assert.Equal((PreviewState.WouldFail, "No action named 'Gone'"), (missing.Steps[0].State, missing.Steps[0].Note));
        Assert.Empty(Texts(missing));
    }

    [Fact]
    public void An_action_that_runs_itself_ends_at_the_engines_limit()
    {
        var self = _h.Add("Self", Step("core.runAction", ("action", "Self")));
        var p = Preview(self);
        Assert.Contains(p.Steps, s => s.State == PreviewState.WouldFail && s.Note!.Contains("maximum nesting depth"));
    }

    [Fact]
    public void Settings_that_make_a_step_fail_are_reported()
    {
        Assert.Equal("Scene is required.", Preview([Step("obs.setScene")]).Steps[0].Note);
        Assert.Equal("Degrees must be a number (got 'x').", Preview([Step("obs.rotateSource", ("scene", "s"), ("source", "c"), ("degrees", "x"))]).Steps[0].Note);
        Assert.Equal(PreviewState.WouldFail, Preview([If("a", "matches regex", "(")]).Steps[0].State);
        Assert.Equal("Argument name is empty", Preview([Set("", "x")]).Steps[0].Note);
    }

    [Fact]
    public void Effects_in_OBS_come_from_the_settings_alone()
    {
        var p = Preview([
            Step("obs.setScene", ("scene", "%s%")),
            Step("obs.setSourceVisibility", ("scene", "Main"), ("source", "Cam"), ("state", "hidden"), ("connection", "Two")),
            Step("obs.setFilterState", ("source", "Cam"), ("filter", "Blur"))], ("s", "BRB"));
        Assert.Equal(["OBS: switch to scene \"BRB\"", "OBS: set source \"Cam\" in scene \"Main\" to \"Hidden\", connection \"Two\"",
            "OBS: set filter \"Blur\" of \"Cam\" to \"Toggle\""], Texts(p));
    }

    [Fact]
    public void A_search_pattern_sets_the_same_variables_as_a_run()
    {
        var step = With(If("%message%", "matches regex", "!give (?<who>\\w+)"), "True", Say("%who% %match[1]%"));
        Assert.Equal([Sent + "\"Bob Bob\""], Texts(Preview([step], ("message", "!give Bob"))));
        var slow = Preview([If(new string('a', 40) + "!", "matches regex", "^(a+)+$")]);
        Assert.Null(slow.Steps[0].Branch);   // too slow to tell, so not guessed
    }

    [Fact]
    public void What_only_a_run_has_is_unavailable_and_a_mods_step_is_marked()
    {
        var step = Set("x", "1");
        step.EditedBy = Guid.NewGuid();
        var p = Preview([step, Say("%runId% %actionName% %isTest% %__modInfluence%")]);
        Assert.Equal([Sent + "\"[%runId%: only a real run has one] Test false true\""], Texts(p));
    }

    private sealed class Loud
    {
        public int Shown;

        public override string ToString()
        {
            Shown++;
            throw new InvalidOperationException("shown");
        }
    }

    [Fact]
    public void Odd_values_are_unavailable_and_their_code_is_not_run()
    {
        var loud = new Loud();
        var p = Preview([Say("%x%")], ("x", loud));
        Assert.Equal([Sent + "\"[%x%: not a plain value]\""], Texts(p));
        Assert.Equal(0, loud.Shown);
    }

    [Fact]
    public void Caps_cancellation_and_broken_definitions_end_the_preview_quietly()
    {
        // Doubling text, huge formats, deep nesting, many branches.
        var grow = With(Step("core.while", ("left", "1"), ("operator", "equals"), ("right", "1")), "Body", Set("t", "%t%%t%"));
        Assert.Null(Preview([grow, Say("%t%")], ("t", "abcdefghij")).Problem);
        Assert.Contains("too long", Texts(Preview([Say("%n:N999999999%")], ("n", 1))).Single());
        Assert.Contains("too long", Texts(Preview([Say("$replace(%t%,a,%t%)$")], ("t", new string('a', 5000)))).Single());

        var deep = Say("x");
        for (var i = 0; i < 500; i++) deep = With(Step("core.group"), "Steps", deep);
        Assert.Contains("too deep", Preview([deep]).Problem);

        var wide = Enumerable.Range(0, 5000).Select(_ => Say("x")).ToArray();
        var capped = Preview(wide);
        Assert.Equal(PreviewLimits.Steps, capped.Steps.Count);
        Assert.Contains("at most", capped.Problem);
        Assert.Equal(PreviewLimits.Work - PreviewLimits.Steps, capped.Omitted);

        var bushy = If("%random%", "equals", "1");
        for (var i = 0; i < 14; i++) bushy = With(With(If("%random%", "equals", "1"), "True", bushy), "False", bushy);
        var watch = Stopwatch.StartNew();
        Assert.Contains("ends here", Preview([bushy]).Problem);
        Assert.True(watch.Elapsed < PreviewLimits.Time + TimeSpan.FromSeconds(10));

        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var request = PreviewRequests.Create(new ActionDefinition { SubActions = [Say("x")] }, _h.Profile.Snapshot.Actions, _h.Globals, new Dictionary<string, object?>());
        Assert.Equal("The preview was cancelled.", ActionPreviewer.Run(request, cancelled.Token).Problem);

        var broken = new ActionDefinition { SubActions = [null!] };
        var odd = ActionPreviewer.Run(new PreviewRequest { Action = broken });
        Assert.Contains("went wrong", odd.Problem);
    }

    /// <summary>The oracle: whenever a preview says it is certain, a real run does exactly that.</summary>
    [Fact]
    public async Task A_certain_preview_matches_the_real_run()
    {
        var random = new Random(7);
        for (var round = 0; round < 60; round++)
        {
            var action = _h.Add($"R{round}", Steps(random, 0));
            var request = PreviewRequests.Create(action, _h.Profile.Snapshot.Actions, _h.Globals, new Dictionary<string, object?> { ["a"] = 1L, ["b"] = "x" });
            var preview = ActionPreviewer.Run(request);
            Assert.Null(preview.Problem);
            await _h.Engine.RunAsync(action, new Dictionary<string, object?> { ["a"] = 1L, ["b"] = "x" });
            var real = _h.History.Entries.First(e => e.ActionName == $"R{round}").Steps.Where(s => s.Type == "core.setArgument" && s.State == ActionStepState.Ok).Select(s => s.StepId);
            var entry = _h.History.Entries.First(e => e.ActionName == $"R{round}");
            if (preview.Omitted > 0 || entry.OmittedSteps > 0) continue;
            Assert.Equal(real, preview.Steps.Where(s => s.Type == "core.setArgument" && s.State == PreviewState.Shown).Select(s => s.StepId));
            Assert.DoesNotContain(preview.Steps, s => s.MayRun);
            Assert.Equal(entry.Steps.Where(s => s.State == ActionStepState.Skipped).Select(s => s.StepId),
                preview.Steps.Where(s => s.State == PreviewState.Skipped).Select(s => s.StepId));

            // The final variables, as text.
            var names = entry.ArgsAfterRun!.Keys.Where(k => k.Length == 1).Order().ToArray();
            var shown = ActionPreviewer.Run(PreviewRequests.Create(new ActionDefinition { Name = "S", SubActions =
                [.. action.SubActions.Where(s => s.Enabled), Say(string.Join(",", names.Select(n => $"{n}=%{n}%")))] }, _h.Profile.Snapshot.Actions, _h.Globals,
                new Dictionary<string, object?> { ["a"] = 1L, ["b"] = "x" }));
            if (shown.Steps.LastOrDefault(s => s.Type == "twitch.sendMessage") is { State: PreviewState.Planned } last)
                Assert.Equal(Sent + "\"" + string.Join(",", names.Select(n => $"{n}={VariableResolver.Format(entry.ArgsAfterRun[n])}")) + "\"", last.Text);
        }
    }

    private static SubActionDefinition[] Steps(Random random, int depth) => Enumerable.Range(0, random.Next(1, 4)).Select(_ => One(random, depth)).ToArray();

    private static SubActionDefinition One(Random random, int depth)
    {
        var names = new[] { "a", "b", "c", "d" };
        string Name() => names[random.Next(names.Length)];
        SubActionDefinition step;
        switch (depth > 2 ? 0 : random.Next(9))
        {
            case 1:
                step = With(With(If($"%{Name()}%", random.Next(2) == 0 ? "equals" : "greater than", random.Next(4).ToString()), "True", Steps(random, depth + 1)), "False", Steps(random, depth + 1));
                break;
            case 2:
                step = With(Step("core.while", ("left", "%loopIteration%"), ("operator", "less than"), ("right", random.Next(1, 4).ToString())), "Body", Steps(random, depth + 1));
                break;
            case 3:
                step = With(Step("core.group"), "Steps", Steps(random, depth + 1));
                break;
            case 4:
                step = With(With(Step("core.switch", ("input", $"%{Name()}%"), ("cases", "1\n2|x")), "1", Steps(random, depth + 1)), "Default", Steps(random, depth + 1));
                break;
            case 5:
                step = random.Next(3) switch { 0 => Step("core.stop"), 1 => Step("core.loopBreak"), _ => Step("core.loopContinue") };
                if (random.Next(2) == 0) step = With(If($"%{Name()}%", "equals", "2"), "True", step);
                break;
            case 6:
                step = Step("core.getInput", ("input", $"%{Name()}% two"));
                break;
            default:
                step = Step("core.setArgument", ("name", Name()), ("value", random.Next(3) == 0 ? $"%{Name()}%" : random.Next(4).ToString()), ("autoType", "true"));
                break;
        }
        if (random.Next(10) == 0) step.Enabled = false;
        return step;
    }
}
