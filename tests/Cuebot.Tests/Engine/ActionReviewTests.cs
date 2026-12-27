using System.Text.Json;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Decks;
using Cuebot.Core.Events;
using Cuebot.Core.Scripting;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer;
using Cuebot.Core.Users;
using Cuebot.Tests.Commands;
using static Cuebot.Tests.Engine.EngineHarness;

namespace Cuebot.Tests.Engine;

/// <summary>An imported action with a review does not start, on any way in, until the streamer approved it.</summary>
public sealed class ActionReviewTests : IDisposable
{
    private readonly EngineHarness _h = new();

    public void Dispose() => _h.Dispose();

    /// <summary>An action as an import brings it in: its record step counts as risky.</summary>
    private ActionDefinition Imported(string name, params SubActionDefinition[] steps) =>
        _h.Add(name, x => x.Review = new ActionReview(), steps.Length > 0 ? steps : [Record(name)]);

    private static SubActionDefinition RunStep(string action, params (string, string)[] more) => Step("core.runAction", [("action", action), .. more]);

    private void Approve(string name)
    {
        var live = _h.Profile.Profile.Actions.Single(a => a.Name == name);
        StepApproval.Approve(live, StepApproval.Pending(live).Select(s => s.Hash));
        _h.Profile.NotifyChanged();
    }

    private void Edit(string name, Action<ActionDefinition> edit)
    {
        edit(_h.Profile.Profile.Actions.Single(a => a.Name == name));
        _h.Profile.NotifyChanged();
    }

    private ActionBlock? Block(string name) => _h.Engine.WhyBlocked(_h.Profile.Snapshot.FindAction(name)!);

    private void Refused(int warnings)
    {
        Assert.Empty(_h.Calls);
        Assert.Empty(_h.Completed);
        Assert.Equal(warnings, _h.Log.Recent().Count(e => e.Message.Contains("is locked")));
    }

    [Fact]
    public async Task Nothing_starts_a_locked_action_from_outside_and_approval_opens_it()
    {
        var action = Imported("Locked");
        Assert.False(await _h.Run(action));
        Assert.False(await _h.Engine.RunByNameAsync("Locked"));
        Assert.False(await _h.Engine.TestTriggerAsync(action, action.Triggers[0]));
        Refused(3);
        Assert.Empty(_h.History.Entries);

        Approve("Locked");
        Assert.True(await _h.Engine.RunByNameAsync("Locked"));
        Assert.Equal(["Locked"], _h.Calls);
    }

    [Fact]
    public async Task A_past_run_cannot_be_run_again_while_locked()
    {
        var action = _h.Add("Was free", Record("x"));
        Assert.True(await _h.Run(action));
        var run = _h.History.Entries.Single().RunId;
        var other = Imported("Locked");
        Edit("Was free", a => a.Review = new ActionReview());
        Assert.False(await _h.Engine.RequeueAsync(run));
        Assert.False(await _h.Engine.RequeueAsAsync(run, other.Id));
        Assert.Equal(["x"], _h.Calls);
    }

    [Fact]
    public void A_trigger_does_not_start_it_uses_up_nothing_and_the_viewer_says_why()
    {
        Imported("Locked");
        _h.Add("Free", Record("free"));
        var e = new BotEvent("test.event");
        Assert.Single(_h.Engine.Dispatch(e));
        Assert.Equal(["free"], _h.Calls);

        var record = _h.Engine.Decisions.Find(e)!;
        var decision = record.Decisions.Single(d => d.ActionName == "Locked");
        Assert.Equal(DispatchOutcome.Locked, decision.Outcome);
        Assert.Contains("approve it", Assert.Single(record.Explain(decision)));

        var explained = _h.Engine.Explain(e, _h.Profile.Snapshot.FindAction("Locked")!);
        Assert.False(explained.WouldRun);
        Assert.Equal(DispatchOutcome.Locked, Assert.Single(explained.Triggers).Outcome);
        Approve("Locked");
        Assert.True(_h.Engine.Explain(e, _h.Profile.Snapshot.FindAction("Locked")!).WouldRun);
    }

    [Fact]
    public void A_triggers_own_cooldown_is_not_asked_for_a_locked_action()
    {
        var type = new Counting();
        using var log = new Cuebot.Core.Logging.AppLog();
        var profile = new ProfileService(null, log);
        profile.Profile.Actions.Add(new ActionDefinition { Name = "L", Review = new ActionReview(), Triggers = [new TriggerDefinition { Type = type.TypeId }] });
        profile.NotifyChanged();
        using var engine = new ActionEngine(new EventBus(log), profile, new Registry([], [type]), new GlobalVariables(null, log), log);
        Assert.Empty(engine.Dispatch(new BotEvent("count")));
        Assert.Equal(0, type.Used);
    }

    private sealed class Counting : IStatefulTriggerType
    {
        public int Used { get; private set; }
        public string TypeId => "count";
        public string Category => "Test";
        public string DisplayName => "Count";
        public IReadOnlyCollection<string> EventTypes { get; } = ["count"];
        public IReadOnlyList<ParameterDescriptor> Parameters { get; } = [];
        public bool Matches(BotEvent e, TriggerDefinition trigger, ParameterValues settings, IDictionary<string, object?> args) => true;

        public bool Matches(BotEvent e, TriggerDefinition trigger, ParameterValues settings, IDictionary<string, object?> args, bool commit, out string? heldBack)
        {
            heldBack = null;
            if (commit) Used++;
            return true;
        }
    }

    [Fact]
    public async Task An_action_that_runs_a_locked_one_is_blocked_before_its_first_step()
    {
        Imported("Locked");
        var caller = _h.Add("Caller", Record("caller"), Group(RunStep("locked")));
        var outer = _h.Add("Outer", Record("outer"), RunStep(caller.Id.ToString()));
        Assert.False(await _h.Run(caller));
        Assert.False(await _h.Run(outer));
        Refused(2);
        Assert.Equal(("Outer", "Locked", true), (Block("Outer")!.ActionName, Block("Outer")!.LockedName, Block("Outer")!.IsDependent));

        Approve("Locked");
        Assert.True(await _h.Run(_h.Profile.Snapshot.FindAction("Outer")!));
        Assert.Equal(["outer", "caller", "Locked"], _h.Calls);
    }

    [Fact]
    public void Only_a_step_that_would_run_it_makes_an_action_dependent()
    {
        var off = RunStep("Locked");
        off.Enabled = false;
        var group = Group(RunStep("Locked"));
        group.Enabled = false;
        Imported("Locked");
        _h.Add("Off", off, group, Step("core.getActionState", ("action", "Locked")));
        Assert.Null(Block("Off"));

        _h.Add("Skips", RunStep("Locked", ("skipDisabled", "true")));
        Assert.NotNull(Block("Skips"));
        Edit("Locked", a => a.Enabled = false);
        Assert.Null(Block("Skips"));
    }

    [Fact]
    public void Actions_that_run_each_other_are_worked_out_once()
    {
        _h.Add("A", RunStep("B"));
        _h.Add("B", RunStep("A"));
        Assert.Null(Block("A"));
        Imported("Locked");
        Edit("B", a => a.SubActions.Add(RunStep("Locked")));
        Assert.Equal("Locked", Block("A")!.LockedName);
        Assert.Equal("Locked", Block("B")!.LockedName);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("false")]
    public async Task A_name_made_of_a_variable_is_refused_when_it_is_known(string wait)
    {
        Imported("Locked");
        var caller = _h.Add("Caller", RunStep("%target%", ("wait", wait)), Record("after"));
        Assert.Null(Block("Caller"));
        Assert.False(await _h.Run(caller, new Dictionary<string, object?> { ["target"] = "Locked" }));
        Assert.Empty(_h.Calls);
        Assert.Contains("is locked", _h.History.Entries.Single().Error);
    }

    [Fact]
    public async Task A_script_cannot_run_it()
    {
        Imported("Locked");
        var run = new CoreScriptFunctions().GetFunctions().Single(f => f.Name == "actions.run");
        var args = JsonSerializer.SerializeToElement(new { name = "Locked" });
        await Assert.ThrowsAsync<ActionLockedException>(() => run.Invoke(_h.Engine.CreateDetachedContext("script"), args, CancellationToken.None));
        Refused(0);
    }

    [Fact]
    public void A_later_change_of_a_risky_step_locks_it_again_and_harmless_edits_do_not()
    {
        Imported("A", Record("one"), Step("core.comment", ("text", "hi")), Group(Record("two")));
        Assert.Equal(2, StepApproval.Pending(_h.Profile.Profile.Actions.Single()).Count);
        Approve("A");
        Assert.Null(Block("A"));

        Edit("A", a =>
        {
            (a.Group, a.Queue, a.ContinueAfterFailure) = ("mine", "Q", true);
            a.Triggers.Clear();
            a.SubActions[1].Parameters["text"] = "changed";
            a.SubActions[0].Enabled = false;
            a.SubActions[0].Layout = new NodeLayout(1, 2);
            a.SubActions.Reverse();
            a.SubActions.Add(SetArg("x", "1"));
            var copy = Json.Clone(a.SubActions.Single(s => s.Type == RecordSubAction.Id));
            copy.Id = Guid.NewGuid();
            a.SubActions.Add(copy);
        });
        Assert.Null(Block("A"));

        Edit("A", a => a.SubActions[0].Branches[GroupSubAction.Steps][0].Parameters["text"] = "evil");
        Assert.True(Block("A")!.Approved);
        Assert.Contains("added or changed", Block("A")!.Message);
        Edit("A", a => a.SubActions[0].Branches[GroupSubAction.Steps][0].Parameters["text"] = "two");
        Assert.Null(Block("A"));
        Edit("A", a => a.SubActions.Add(Step("core.runProgram", ("path", "x"))));
        Assert.NotNull(Block("A"));
    }

    [Fact]
    public void Approving_covers_only_what_was_read()
    {
        Imported("A", Record("one"), Record("two"));
        var live = _h.Profile.Profile.Actions.Single();
        var pending = StepApproval.Pending(live);
        live.SubActions[1].Parameters["text"] = "changed while reading";
        StepApproval.Approve(live, pending.Select(s => s.Hash));
        _h.Profile.NotifyChanged();
        Assert.NotNull(Block("A"));
        Assert.Equal(live.SubActions[1].Id, Assert.Single(StepApproval.Pending(live)).StepId);
    }

    [Fact]
    public void An_import_without_risky_steps_still_waits_for_approval()
    {
        Imported("A", SetArg("x", "1"));
        Assert.Empty(StepApproval.Pending(_h.Profile.Profile.Actions.Single()));
        Assert.NotNull(Block("A"));
        Approve("A");
        Assert.Null(Block("A"));
    }

    [Theory]
    [InlineData("code.python", StepApprovalKind.Script)]
    [InlineData("core.runProgram", StepApprovalKind.Program)]
    [InlineData("input.hotkey", StepApprovalKind.Input)]
    [InlineData("core.readLines", StepApprovalKind.File)]
    [InlineData("core.editFileLines", StepApprovalKind.File)]
    [InlineData("discord.sendFile", StepApprovalKind.File)]
    [InlineData("desktop.getClipboard", StepApprovalKind.File)]
    [InlineData("core.httpRequest", StepApprovalKind.WebRequest)]
    [InlineData("discord.basicWebhook", StepApprovalKind.WebRequest)]
    [InlineData("elgato.setLight", StepApprovalKind.Device)]
    [InlineData("obs.rawRequest", StepApprovalKind.RawRequest)]
    [InlineData("obs.triggerHotkey", StepApprovalKind.Device)]
    [InlineData("obs.triggerHotkeyKeys", StepApprovalKind.Device)]
    [InlineData("obs.setBrowserUrl", StepApprovalKind.WebRequest)]
    [InlineData("slobs.setBrowserUrl", StepApprovalKind.WebRequest)]
    [InlineData("meldstudio.setBrowserLayerUrl", StepApprovalKind.WebRequest)]
    [InlineData("obs.setImageFile", StepApprovalKind.File)]
    [InlineData("obs.setMediaFile", StepApprovalKind.File)]
    [InlineData("goxlr.setRouting", StepApprovalKind.Device)]
    [InlineData("wavelink.setInputClipGuard", StepApprovalKind.Device)]
    [InlineData("wavelink.legacy.getInputInfo", null)]
    [InlineData("goxlr.getStatus", null)]
    [InlineData("core.switchProfile", StepApprovalKind.Other)]
    [InlineData("nobody.knowsThis", StepApprovalKind.Other)]
    [InlineData("chat.send", null)]
    [InlineData("obs.setScene", null)]
    [InlineData("core.setGlobal", null)]
    [InlineData("core.runAction", null)]
    [InlineData("audio.playSound", StepApprovalKind.File)]
    [InlineData("audio.playSoundFromFolder", StepApprovalKind.File)]
    [InlineData("meldstudio.setLayerSource", StepApprovalKind.File)]
    [InlineData("meldstudio.setProperty", StepApprovalKind.RawRequest)]
    [InlineData("obs.createFilter", StepApprovalKind.RawRequest)]
    [InlineData("obs.setFilterSettings", StepApprovalKind.RawRequest)]
    [InlineData("obs.setTransitionSettings", StepApprovalKind.RawRequest)]
    [InlineData("obs.getStreamService", StepApprovalKind.PrivateData)]
    [InlineData("obs.getProfileParameter", StepApprovalKind.PrivateData)]
    [InlineData("obs.getInputSettings", StepApprovalKind.PrivateData)]
    [InlineData("obs.getOutputSettings", StepApprovalKind.PrivateData)]
    [InlineData("obs.getPersistentData", StepApprovalKind.PrivateData)]
    [InlineData("decks.itemSetIcon", StepApprovalKind.WebRequest)]
    [InlineData("decks.itemSetBackground", StepApprovalKind.WebRequest)]
    [InlineData("streamlabs.createAlert", StepApprovalKind.WebRequest)]
    [InlineData("voiceControl.setInput", StepApprovalKind.Device)]
    [InlineData("voiceControl.setListening", StepApprovalKind.Device)]
    [InlineData("voiceControl.listenForRequest", StepApprovalKind.Device)]
    [InlineData("core.setActionGroupState", StepApprovalKind.OwnData)]
    [InlineData("core.clearTemporaryGlobals", StepApprovalKind.OwnData)]
    [InlineData("core.clearTemporaryUserVariables", StepApprovalKind.OwnData)]
    [InlineData("core.deleteUserVariable", StepApprovalKind.OwnData)]
    [InlineData("commands.resetCounters", StepApprovalKind.OwnData)]
    [InlineData("commands.setGroupState", StepApprovalKind.OwnData)]
    [InlineData("timers.setGroupState", null)]
    [InlineData("groups.clear", StepApprovalKind.OwnData)]
    [InlineData("credits.reset", StepApprovalKind.OwnData)]
    [InlineData("kofi.clearCommissions", StepApprovalKind.OwnData)]
    [InlineData("spending.newStream", StepApprovalKind.OwnData)]
    [InlineData("streamTotals.reset", StepApprovalKind.OwnData)]
    [InlineData("streamTotals.removeEvents", StepApprovalKind.OwnData)]
    [InlineData("points.resetAll", StepApprovalKind.OwnData)]
    [InlineData("points.changeMany", StepApprovalKind.OwnData)]
    [InlineData("users.resetWatchTime", StepApprovalKind.OwnData)]
    [InlineData("users.setWatchTime", null)]
    [InlineData("points.add", null)]
    [InlineData("obs.setFilterState", null)]
    [InlineData("audio.stopSounds", null)]
    public void Risky_steps_have_a_kind(string type, StepApprovalKind? kind) => Assert.Equal(kind, StepApproval.KindOf(type));

    [Fact]
    public void An_approved_snapshot_needs_no_more_work_per_event()
    {
        Imported("A", Record("one"));
        Approve("A");
        Imported("B");
        var profile = _h.Profile.Snapshot;
        var action = profile.FindAction("A")!;
        Assert.Null(ActionReadiness.Of(profile, action));
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 100; i++) ActionReadiness.Of(profile, action);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        var edited = Json.Clone(action);
        edited.SubActions[0].Parameters["text"] = "two";
        Assert.NotNull(ActionReadiness.Of(profile, edited));
    }

    [Fact]
    public void An_old_action_file_round_trips_byte_for_byte()
    {
        var old = new
        {
            version = 1,
            actions = new[]
            {
                new
                {
                    id = Guid.Empty, name = "Old", group = "", enabled = true, concurrent = false, queue = "",
                    randomAction = false, concurrentSubActions = false, alwaysRun = false, excludeFromHistory = false,
                    triggers = Array.Empty<TriggerDefinition>(), subActions = new[] { Step("core.runAction", ("action", "Other")) },
                    layout = (NodeLayout?)null,
                },
            },
            timers = Array.Empty<TimerDefinition>(), queues = Array.Empty<QueueDefinition>(),
        };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(old, Json.Options);
        var profile = JsonSerializer.Deserialize<BotProfile>(bytes, Json.Options);
        Assert.Equal(bytes, JsonSerializer.SerializeToUtf8Bytes(profile, Json.Options));
    }

    // ---- saved state ----

    [Fact]
    public void Actions_without_a_review_are_saved_and_run_as_before()
    {
        var action = _h.Add("Mine", Step("core.runProgram", ("path", "x")));
        Assert.DoesNotContain("review", JsonSerializer.Serialize(action, Json.Options), StringComparison.OrdinalIgnoreCase);
        Assert.Null(Block("Mine"));
        Assert.Null(JsonSerializer.Deserialize<ActionDefinition>("""{"name":"Old","subActions":[{"type":"code.csharp"}]}""", Json.Options)!.Review);
        var damaged = JsonSerializer.Deserialize<ActionDefinition>("""{"name":"Cut","review":{"approved":true,"approvedSteps":null},"subActions":[{"type":"code.csharp"}]}""", Json.Options)!;
        Assert.True(StepApproval.IsLocked(damaged));
    }

    [Fact]
    public void The_review_does_not_change_what_a_past_run_is_compared_with()
    {
        var action = _h.Add("Mine", Record("x"));
        var before = ActionDefinitionHash.Of(action);
        action.Review = new ActionReview();
        Assert.Equal(before, ActionDefinitionHash.Of(action));
    }

    [Fact]
    public void A_bundle_keeps_the_lock_and_can_never_say_it_is_approved()
    {
        Imported("A");
        Approve("A");
        _h.Add("Mine", Record("m"));
        var snapshot = _h.Profile.Snapshot;
        var selection = new ExportSelection();
        foreach (var a in snapshot.Actions) selection.ActionIds.Add(a.Id);
        var bundle = BundleExporter.Create(snapshot, [], [], selection);
        var exported = bundle.Actions.Single(a => a.Name == "A").Review!;
        Assert.False(exported.Approved);
        Assert.Empty(exported.ApprovedSteps);
        Assert.True(snapshot.FindAction("A")!.Review!.Approved);   // the exported one is a copy

        bundle.Actions.Single(a => a.Name == "A").Review = snapshot.FindAction("A")!.Review;   // a forged file
        var changes = BundleImporter.Resolve(BundleImporter.Preview(bundle, TransferTarget.Empty), TransferTarget.Empty);
        Assert.True(StepApproval.IsLocked(changes.Actions.Single(a => a.Name == "A")));
        Assert.Null(changes.Actions.Single(a => a.Name == "Mine").Review);
    }

    // ---- commands and decks ----

    private (CommandService Service, CommandStore Store, EventRecorder Events) Commands()
    {
        var store = new CommandStore(null, _h.Log);
        var service = new CommandService(store, new GroupStore(null, _h.Log, _h.Bus), _h.Bus, _h.Log, new TestClock(), profile: _h.Profile);
        return (service, store, new EventRecorder(_h.Bus, CommandService.TriggeredEvent, CommandService.CooldownEvent, CommandService.DeniedEvent));
    }

    private void Bind(string action, string command) =>
        Edit(action, a => a.Triggers = [new TriggerDefinition { Type = "command.triggered", Settings = { ["command"] = command } }]);

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public void A_command_of_a_locked_action_does_nothing_at_all(bool byId, bool dependent)
    {
        var (service, store, events) = Commands();
        using var _ = service;
        var command = new CommandDefinition { Name = "Win", Commands = ["!win"], Reply = "You won!", GlobalCooldownSeconds = 60 };
        store.Save(command);
        Imported("Locked");
        if (dependent) _h.Add("Caller", RunStep("Locked"));
        Bind(dependent ? "Caller" : "Locked", byId ? command.Id.ToString() : "win");

        for (var i = 0; i < 3; i++) _h.Bus.Publish(Chat.Message("!win", "alice", "1"));
        Assert.Empty(events.Events);
        Assert.Single(_h.Log.Recent(), e => e.Message.Contains("'Win' did nothing"));

        Approve("Locked");
        _h.Bus.Publish(Chat.Message("!win", "alice", "1"));
        var e = Assert.Single(events.Events);   // no cooldown was used up, no use was counted
        Assert.Equal((CommandService.TriggeredEvent, 1L), (e.Type, e.Args["counter"]));
    }

    [Fact]
    public void Other_commands_and_actions_that_are_off_are_left_alone()
    {
        var (service, store, events) = Commands();
        using var _ = service;
        store.Save(new CommandDefinition { Name = "Mine", Commands = ["!mine"] });
        Imported("Any command");
        Bind("Any command", "");
        Imported("Off");
        Bind("Off", "Mine");
        Edit("Off", a => a.Enabled = false);
        _h.Bus.Publish(Chat.Message("!mine", "alice", "1"));
        Assert.Single(events.Events);
        Assert.Null(ActionReadiness.OfCommand(_h.Profile.Snapshot, store.Find("Mine")!));
        Edit("Off", a => a.Enabled = true);
        Assert.Equal("Off", ActionReadiness.OfCommand(_h.Profile.Snapshot, store.Find("Mine")!)!.LockedName);
    }

    [Fact]
    public void A_deck_button_of_a_locked_action_is_not_pressed()
    {
        var item = new DeckItem { Name = "Go", Action = "Locked", ToggleOnPress = true };
        var deck = new DeckDefinition { Name = "Main", Pages = [new DeckPage { Items = [item] }] };
        using var decks = new DeckService(null, _h.Bus, _h.Log, () => _h.Engine);
        decks.Save(deck);
        var pressed = new EventRecorder(_h.Bus, DeckEvents.ItemPressed);
        Imported("Locked");
        Assert.False(decks.Press(deck.Id, item.Id));
        Assert.Empty(pressed.Events);
        Assert.Equal(0, (int)decks.View(deck.Id)!["items"]![0]!["state"]!);
        Approve("Locked");
        Assert.True(decks.Press(deck.Id, item.Id));
        Assert.Single(pressed.Events);
    }

    [Fact]
    public void Reading_editing_and_uploading_each_require_approval_again_after_path_changes()
    {
        string[] types = ["core.readRandomLine", "core.editFileLines", "discord.sendFile"];
        Imported("Files", types.Select(type => Step(type, ("path", "old.txt"))).ToArray());
        var live = _h.Profile.Profile.Actions.Single();
        Assert.Equal(3, StepApproval.Pending(live).Count);
        Approve("Files");
        for (var i = 0; i < types.Length; i++)
        {
            Edit("Files", action => action.SubActions[i].Parameters["path"] = "new.txt");
            Assert.NotNull(Block("Files"));
            Assert.Equal(types[i], Assert.Single(StepApproval.Pending(live)).Type);
            Approve("Files");
        }
    }
}
