using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Events;
using static Cuebot.Tests.Engine.EngineHarness;

namespace Cuebot.Tests.Engine;

/// <summary>Why an event did or did not start an action: the recorded decisions and the check that runs nothing.</summary>
public sealed class TriggerExplanationTests : IDisposable
{
    private readonly EngineHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static TriggerDefinition Trigger(string type, params (string Key, string Value)[] settings)
    {
        var t = new TriggerDefinition { Type = type };
        foreach (var (k, v) in settings) t.Settings[k] = v;
        return t;
    }

    private static BotEvent Event(string type, params (string Key, object? Value)[] args) =>
        new(type, args.ToDictionary(a => a.Key, a => a.Value));

    private DispatchDecision Only(BotEvent e) => Assert.Single(_h.Engine.Decisions.Find(e)!.Decisions);

    private string Why(BotEvent e) => Assert.Single(_h.Engine.Decisions.Find(e)!.Explain(Only(e)));

    [Fact]
    public async Task A_run_is_recorded_with_its_run_id()
    {
        var action = _h.Add("Hi", Record("hi"));
        var e = Event("test.event");
        await Task.WhenAll(_h.Engine.Dispatch(e));

        var d = Only(e);
        Assert.Equal((DispatchOutcome.Ran, action.Id, "Hi"), (d.Outcome, d.ActionId, d.ActionName));
        Assert.Equal(_h.History.Entries.Single().RunId, d.RunId);
    }

    [Fact]
    public void An_amount_below_the_minimum_names_the_setting_and_both_values()
    {
        _h.AddWithTrigger("Big", Trigger("test.range", ("minAmount", "10"), ("maxAmount", "0")));
        var e = Event("test.range", ("amount", 3));

        Assert.Empty(_h.Engine.Dispatch(e));

        Assert.Equal(DispatchOutcome.Filtered, Only(e).Outcome);
        Assert.Equal("Min is 10, but this event has amount = 3.", Why(e));
    }

    [Fact]
    public void An_amount_above_the_maximum_blames_the_maximum()
    {
        _h.AddWithTrigger("Small", Trigger("test.range", ("minAmount", "1"), ("maxAmount", "5")));
        var e = Event("test.range", ("amount", 9));
        _h.Engine.Dispatch(e);
        Assert.Equal("Max is 5, but this event has amount = 9.", Why(e));
    }

    [Fact]
    public void Every_setting_that_fails_is_named()
    {
        _h.AddWithTrigger("Text", Trigger("test.text", ("contains", "raid"), ("kind", "big"), ("ignoreBot", "true")));
        var e = Event("test.text", ("message", "hello"), ("kind", "small"), ("isBot", true));
        _h.Engine.Dispatch(e);
        Assert.Equal(
        [
            "Message contains is \"raid\", but this event has message = \"hello\".",
            "Kind is \"big\", but this event has kind = \"small\".",
            "Ignore the bot is on, but this event has isBot = true.",
        ], _h.Engine.Decisions.Find(e)!.Explain(Only(e)));
    }

    [Fact]
    public void A_value_the_event_lacks_is_named()
    {
        _h.AddWithTrigger("Text", Trigger("test.text", ("contains", "raid")));
        var e = Event("test.text");
        _h.Engine.Dispatch(e);
        Assert.Equal("Message contains is \"raid\", but this event has no message.", Why(e));
    }

    [Fact]
    public void Turned_off_actions_and_triggers_are_recorded_as_such()
    {
        _h.Add("Off", a => a.Enabled = false, Record("no"));
        _h.Add("Trigger off", a => a.Triggers[0].Enabled = false, Record("no"));
        var e = Event("test.event");
        Assert.Empty(_h.Engine.Dispatch(e));
        Assert.Equal([DispatchOutcome.ActionOff, DispatchOutcome.TriggerOff], _h.Engine.Decisions.Find(e)!.Decisions.Select(d => d.Outcome));
    }

    [Fact]
    public void Only_while_live_is_recorded_and_explained()
    {
        using var h = new EngineHarness(live: new StreamLiveState());
        var action = h.Add("Live", a => { a.Triggers[0].OnlyWhileLive = true; a.Triggers[0].LivePlatforms = ["Twitch"]; }, Record("no"));
        var e = Event("test.event");
        Assert.Empty(h.Engine.Dispatch(e));
        Assert.Equal(DispatchOutcome.NotLive, Assert.Single(h.Engine.Decisions.Find(e)!.Decisions).Outcome);

        var check = Assert.Single(h.Engine.Explain(e, action).Triggers);
        Assert.Equal("It runs only while you are live on Twitch, and you are not.", check.Summary);
    }

    [Fact]
    public async Task The_narrower_range_wins_and_the_other_says_so()
    {
        var any = _h.AddWithTrigger("Any", Trigger("test.range"), Record("any"));
        _h.AddWithTrigger("Exact", Trigger("test.range", ("minAmount", "5"), ("maxAmount", "5")), Record("exact"));
        var e = Event("test.range", ("amount", 5));
        await Task.WhenAll(_h.Engine.Dispatch(e));

        Assert.Equal([DispatchOutcome.LessSpecific, DispatchOutcome.Ran], _h.Engine.Decisions.Find(e)!.Decisions.Select(d => d.Outcome));
        var explained = _h.Engine.Explain(e, any);
        Assert.False(explained.WouldRun);
        Assert.Equal(DispatchOutcome.LessSpecific, Assert.Single(explained.Triggers).Outcome);
        Assert.Equal("A trigger of the same type with a narrower range took this event.", explained.Triggers[0].Summary);
    }

    [Fact]
    public async Task A_second_matching_trigger_is_recorded_as_already_started()
    {
        _h.Add("Twice", a => a.Triggers.Add(new TriggerDefinition { Type = "test.event" }), Record("once"));
        var e = Event("test.event");
        await Task.WhenAll(_h.Engine.Dispatch(e));
        Assert.Equal([DispatchOutcome.Ran, DispatchOutcome.AlreadyStarted], _h.Engine.Decisions.Find(e)!.Decisions.Select(d => d.Outcome));
        Assert.Equal(["once"], _h.Calls);
    }

    [Fact]
    public async Task A_trigger_that_throws_is_recorded_and_the_others_still_run()
    {
        _h.AddWithTrigger("Broken", Trigger("test.broken"), Record("never"));
        _h.Add("Fine", Record("fine"));
        var e = Event("test.event");
        await Task.WhenAll(_h.Engine.Dispatch(e));

        Assert.Equal(["fine"], _h.Calls);
        var record = _h.Engine.Decisions.Find(e)!;
        Assert.Equal([DispatchOutcome.Failed, DispatchOutcome.Ran], record.Decisions.Select(d => d.Outcome));
        Assert.Equal(["Checking its settings failed: the filter broke"], record.Explain(record.Decisions[0]));
        Assert.Contains(_h.Log.Recent(), l => l.Message.Contains("Trigger 'Broken trigger' on 'Broken' failed", StringComparison.Ordinal));
    }

    [Fact]
    public void Explaining_a_trigger_that_throws_reports_it_and_logs_no_error()
    {
        var action = _h.AddWithTrigger("Broken", Trigger("test.broken"));
        var explained = _h.Engine.Explain(Event("test.event"), action);
        Assert.False(explained.WouldRun);
        Assert.Equal("Checking its settings failed: the filter broke", Assert.Single(explained.Triggers).Summary);
        Assert.Empty(_h.Log.Recent());
    }

    [Fact]
    public void A_broken_action_that_is_off_cannot_stop_the_dispatch()
    {
        _h.Profile.Profile.Actions.Add(new ActionDefinition { Name = "Hand-edited", Enabled = false, Triggers = [new TriggerDefinition { Type = null! }] });
        _h.Add("Fine", Record("fine"));
        Assert.Single(_h.Engine.Dispatch(Event("test.event")));
    }

    [Fact]
    public void Another_platforms_event_is_explained_by_platform_and_another_event_by_type()
    {
        var action = _h.Add("Hi");
        var other = Assert.Single(_h.Engine.Explain(Event("kick.raid"), action).Triggers);
        Assert.Equal(DispatchOutcome.WrongEvent, other.Outcome);
        Assert.Equal((TriggerCheckKind.Platform, "It belongs to Test and listens for test.event; this event is kick.raid."),
            (other.Checks[0].Kind, other.Checks[0].Text));
        Assert.Equal("It listens for test.event; this event is test.range.",
            Assert.Single(_h.Engine.Explain(Event("test.range"), action).Triggers).Summary);
        Assert.Null(_h.Engine.Decisions.Find(Event("kick.raid")));
    }

    [Fact]
    public void An_explanation_lists_every_check_even_after_one_failed()
    {
        var action = _h.AddWithTrigger("Off", Trigger("test.range", ("minAmount", "10")));
        _h.Profile.Profile.Actions[0].Enabled = false;
        _h.Profile.NotifyChanged();
        action = _h.Profile.Snapshot.FindAction(action.Id)!;

        var trigger = Assert.Single(_h.Engine.Explain(Event("test.range", ("amount", 3)), action).Triggers);

        Assert.Equal(DispatchOutcome.ActionOff, trigger.Outcome);
        Assert.Equal(["The action is turned off.", "Min is 10, but this event has amount = 3."],
            trigger.Checks.Where(c => c.Passed == false).Select(c => c.Text));
    }

    [Fact]
    public async Task An_explanation_says_what_the_queue_would_do()
    {
        _h.AddQueue("Alerts", blocking: true);
        var action = _h.Add("Alert", a => a.Queue = "Alerts", Gate("g"));
        TriggerCheck Queue() => Assert.Single(_h.Engine.Explain(Event("test.event"), action).Notes);

        Assert.Equal("The queue 'Alerts' would start it at once.", Queue().Text);
        _h.Queues.Pause("Alerts");
        Assert.Equal("It would wait: the queue 'Alerts' is paused.", Queue().Text);
        _h.Queues.Resume("Alerts");
        var run = _h.Run(action);
        await Until(() => _h.Gates.Inside == 1);
        Assert.Equal("It would wait: the queue 'Alerts' runs one action at a time and is busy.", Queue().Text);
        _h.Gates.Open("g");
        await run;

        var plain = _h.Add("Plain", Gate("p"));
        var plainRun = _h.Run(plain);
        await Until(() => _h.Gates.Inside == 1);
        Assert.Equal("It would wait until its current run ends.", Assert.Single(_h.Engine.Explain(Event("test.event"), plain).Notes).Text);
        _h.Gates.Open("p");
        await plainRun;
    }

    [Fact]
    public void Checking_runs_nothing_publishes_nothing_and_records_nothing()
    {
        var action = _h.Add("Hi", Record("hi"));
        var seen = 0;
        using var sub = _h.Bus.Subscribe(_ => seen++);
        _h.Engine.Start();
        var globalsBefore = _h.Globals.All().Count;

        var explained = _h.Engine.ExplainTest(action, action.Triggers[0], new Dictionary<string, object?> { ["value"] = "x" });

        Assert.True(explained.WouldRun);
        Assert.Equal(0, seen);
        Assert.Empty(_h.Calls);
        Assert.Empty(_h.Completed);
        Assert.Empty(_h.History.Entries);
        Assert.Equal(0, _h.Engine.Decisions.Count);
        Assert.Equal(globalsBefore, _h.Globals.All().Count);
        Assert.Equal((0, 0), (_h.Queues.GetState(null).Pending, _h.Queues.GetState(null).Completed));
    }

    [Fact]
    public void Checking_and_dispatching_agree()
    {
        // The same events and triggers through both, with every combination of settings.
        foreach (var min in new[] { "", "0", "5", "10" })
        foreach (var max in new[] { "", "0", "7", "20" })
        foreach (var amount in new object?[] { null, 0, 5, 8, 30 })
        {
            using var h = new EngineHarness();
            var action = h.AddWithTrigger("A", Trigger("test.range", ("minAmount", min), ("maxAmount", max)));
            var e = Event("test.range", ("amount", amount));
            var would = h.Engine.Explain(e, action).WouldRun;
            Assert.Equal(would, h.Engine.Dispatch(e).Count == 1);
        }
    }

    [Fact]
    public void An_event_keeps_a_limited_number_of_decisions_and_the_runs_come_first()
    {
        for (var i = 0; i < DispatchLog.MaxDecisions + 30; i++) _h.AddWithTrigger($"No {i}", Trigger("test.event", ("match", "x")));
        var yes = _h.AddWithTrigger("Yes", Trigger("test.event"));
        var e = Event("test.event");
        Assert.Single(_h.Engine.Dispatch(e));

        var record = _h.Engine.Decisions.Find(e)!;
        Assert.Equal(DispatchLog.MaxDecisions, record.Decisions.Count);
        Assert.Equal(31, record.Omitted);
        Assert.Equal(yes.Id, Assert.Single(record.Decisions, d => d.Outcome == DispatchOutcome.Ran).ActionId);
    }

    [Fact]
    public void The_log_drops_the_oldest_events_and_ignores_events_nothing_listens_for()
    {
        _h.AddWithTrigger("No", Trigger("test.event", ("match", "x")));
        var events = Enumerable.Range(0, DispatchLog.DefaultCapacity + 20).Select(_ => Event("test.event")).ToArray();
        foreach (var e in events)
        {
            _h.Engine.Dispatch(e);
            _h.Engine.Dispatch(Event("nobody.listens"));
        }
        Assert.Equal(DispatchLog.DefaultCapacity, _h.Engine.Decisions.Count);
        Assert.Null(_h.Engine.Decisions.Find(events[0]));
        Assert.True(_h.Engine.Decisions.WasDropped(events[0]));
        Assert.NotNull(_h.Engine.Decisions.Find(events[^1]));
        Assert.False(_h.Engine.Decisions.WasDropped(Event("test.event")));
    }

    [Fact]
    public async Task Dispatching_from_many_threads_keeps_every_record_apart()
    {
        _h.Add("Hi", a => a.Concurrent = true, Record("hi"));
        var events = Enumerable.Range(0, 200).Select(_ => Event("test.event")).ToArray();
        await Task.WhenAll(events.Select(e => Task.Run(() => Task.WhenAll(_h.Engine.Dispatch(e)))));
        Assert.All(events, e => Assert.Equal(DispatchOutcome.Ran, Only(e).Outcome));
        Assert.Equal(200, events.Select(e => Only(e).RunId).Distinct().Count());
    }

    [Fact]
    public void Recording_an_event_costs_little()
    {
        // 200 triggers that do not match one chat message: the record is bounded however many there are.
        var actions = Enumerable.Range(0, 200).Select(i => new ActionDefinition { Name = $"A{i}", Triggers = [Trigger("test.event")] }).ToArray();
        var type = _h.Registry.GetTrigger("test.event")!;
        var log = new DispatchLog();
        void Once()
        {
            var recorder = new DispatchRecorder(new BotEvent("test.event"));
            foreach (var a in actions) recorder.Add(a, a.Triggers[0], type, DispatchOutcome.Filtered, null);
            recorder.SaveTo(log);
        }
        Once();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) Once();
        var each = (GC.GetAllocatedBytesForCurrentThread() - before) / 100;
        Assert.True(each < 4_000, $"{each} bytes per event");
    }

    // ---- Viewer text and time --------------------------------------------------------------------------------------

    /// <summary>A trigger type with a text setting whose filter the test provides.</summary>
    private sealed class TextType(Func<BotEvent, ParameterValues, bool> filter) : ITriggerType
    {
        public string TypeId => "test.probe";
        public string Category => "Test";
        public string DisplayName => "Probe";
        public IReadOnlyCollection<string> EventTypes => ["test.probe"];
        public IReadOnlyList<ParameterDescriptor> Parameters { get; } = [new("pattern", "Pattern"), new("who", "Who")];
        public bool Matches(BotEvent e, TriggerDefinition trigger, ParameterValues settings, IDictionary<string, object?> args) => filter(e, settings);
    }

    [Fact]
    public void Viewer_text_never_becomes_a_setting()
    {
        const string evil = "(a+)+$";
        var asked = new List<string>();
        var type = new TextType((e, s) =>
        {
            asked.Add(s["pattern"]);
            asked.Add(s["who"]);
            return s["pattern"].Length > 0 && System.Text.RegularExpressions.Regex.IsMatch($"{e.Args.GetValueOrDefault("message")}", s["pattern"])
                && Equals(e.Args.GetValueOrDefault("user"), s["who"]);
        });
        var e = Event("test.probe", ("message", evil), ("user", "attacker.*"));
        var lines = FilterProbe.Explain(type, Trigger("test.probe", ("pattern", "^!go"), ("who", "ann")), e);

        Assert.Equal(["Pattern is \"^!go\", but this event has message = \"(a+)+$\".", "Who is \"ann\", but this event has message = \"(a+)+$\" and user = \"attacker.*\"."], lines);
        Assert.DoesNotContain(evil, asked);
        Assert.DoesNotContain("attacker.*", asked);
    }

    [Fact]
    public void A_required_text_is_named_though_the_event_has_another()
    {
        var type = new TextType((e, s) => Equals(e.Args.GetValueOrDefault("user"), s["who"]));
        Assert.Equal(["Who is \"ann\", but this event has user = \"bob\"."],
            FilterProbe.Explain(type, Trigger("test.probe", ("who", "ann")), Event("test.probe", ("user", "bob"))));
        Assert.Equal(["Who is empty, but this event has user = \"bob\"."],
            FilterProbe.Explain(type, Trigger("test.probe"), Event("test.probe", ("user", "bob"))));
    }

    [Fact]
    public void A_slow_filter_is_given_up_on_when_the_time_is_up()
    {
        var asked = 0;
        var type = new TextType((e, s) =>
        {
            asked++;
            _ = (s["pattern"], s["who"], e.Args.GetValueOrDefault("message"));
            Thread.Sleep(20);
            return false;
        });
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var lines = FilterProbe.Explain(type, Trigger("test.probe", ("pattern", "a"), ("who", "b")), Event("test.probe", ("message", "m")),
            new ExplainLimit(TimeSpan.FromMilliseconds(60)));
        Assert.InRange(asked, 1, 5);
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(5));
        Assert.StartsWith("The trigger's settings do not match this event", Assert.Single(lines));
    }

    [Fact]
    public void An_explanation_that_is_no_longer_wanted_stops()
    {
        using var cancel = new CancellationTokenSource();
        var asked = 0;
        var type = new TextType((e, s) =>
        {
            if (++asked == 2) cancel.Cancel();
            return s["pattern"] == "never" && e.Args.ContainsKey("message");
        });
        Assert.Throws<OperationCanceledException>(() => FilterProbe.Explain(type, Trigger("test.probe", ("pattern", "a")), Event("test.probe", ("message", "m")), new ExplainLimit(cancel.Token)));
        Assert.Equal(2, asked);
    }

    [Fact]
    public async Task The_asked_action_is_explained_first_and_on_a_background_thread()
    {
        for (var i = 0; i < 5; i++) _h.AddWithTrigger($"Other {i}", Trigger("test.range"));
        var action = _h.AddWithTrigger("Mine", Trigger("test.range", ("minAmount", "10")));
        var e = Event("test.range", ("amount", 3));

        var late = _h.Engine.Explain(e, action, limit: new ExplainLimit(TimeSpan.Zero));
        Assert.False(late.WouldRun);
        Assert.Contains(late.Notes, n => n.Text.StartsWith("There was no time", StringComparison.Ordinal));

        var explained = await _h.Engine.ExplainAsync(e, action, CancellationToken.None);
        Assert.Equal("Min is 10, but this event has amount = 3.", Assert.Single(explained.Triggers).Summary);
        Assert.Empty(explained.Notes);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _h.Engine.ExplainAsync(e, action, new CancellationToken(true)));
    }

    [Fact]
    public async Task Explaining_does_not_hold_up_the_caller()
    {
        using var go = new ManualResetEventSlim();
        var type = new TextType((_, _) => go.Wait(TimeSpan.FromSeconds(1)));
        var registry = new Registry([], [type]);
        using var engine = new ActionEngine(_h.Bus, _h.Profile, registry, _h.Globals, _h.Log);
        var action = new ActionDefinition { Name = "Slow", Triggers = [Trigger("test.probe")] };
        var explaining = engine.ExplainAsync(Event("test.probe"), action, CancellationToken.None);
        Assert.False(explaining.IsCompleted);
        go.Set();
        Assert.True((await explaining).WouldRun);
    }

    [Fact]
    public void The_cache_of_command_patterns_is_bounded()
    {
        for (var i = 0; i < Cuebot.Core.Commands.CommandMatcher.MaxCachedPatterns + 50; i++)
            Cuebot.Core.Commands.CommandMatcher.Match("hello", $"hello{i}|hello", Cuebot.Core.Commands.CommandMode.Regex, Cuebot.Core.Commands.CommandLocation.Anywhere, false);
        Assert.InRange(Cuebot.Core.Commands.CommandMatcher.CachedPatterns, 1, Cuebot.Core.Commands.CommandMatcher.MaxCachedPatterns);
    }
}
