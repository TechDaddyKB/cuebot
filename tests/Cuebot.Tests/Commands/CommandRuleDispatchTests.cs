using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays.Wheels;
using Cuebot.Core.Points;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Tests.Commands;

public sealed class CommandRuleDispatchTests : IDisposable
{
    private readonly AppLog _log = new();
    private readonly TestClock _clock = new();
    private readonly EventBus _bus;
    private readonly CommandStore _store;
    private readonly GroupStore _groups;
    private readonly ProfileService _profile;
    private readonly GlobalVariables _globals;
    private readonly UserVariables _vars;
    private readonly PointsService _points;
    private readonly CommandService _service;
    private readonly ActionEngine _engine;
    private readonly CommandReplier _replier;
    private readonly ChatHub _hub;
    private readonly Sender _sender = new();
    private readonly Gate _gate = new();
    private readonly CommandDefinition _command = new()
    {
        Name = "Play", Commands = ["!play"], ExtraRules = new()
        {
            Requirements =
            [
                new() { Kind = RequirementKind.Cost, Amount = 4 },
                new() { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.Person, Seconds = 5 },
            ],
        },
    };

    public CommandRuleDispatchTests()
    {
        var bus = _bus = new EventBus(_log);
        _store = new(null, _log);
        _groups = new(null, _log);
        _profile = new(null, _log);
        _globals = new(null, _log);
        _vars = new(null, _log);
        _points = new(_vars, null, bus, _log, time: _clock);
        _points.Set("Twitch", "1", "alice", 10);
        _engine = new(bus, _profile, new Registry([], [], [new CommandTriggers(_store)]), _globals, _log);
        _engine.Start();
        _hub = new(bus, _log, [], [_sender]);
        _replier = new(_store, _hub, bus, _log);
        var requirements = new CommandRequirements(_points, _clock, ranks: _points, readiness: _gate);
        _service = new(_store, _groups, bus, _log, _clock, requirements: () => requirements, engine: () => _engine);
        _store.Save(_command);
    }

    private void Target(bool fail = false)
    {
        _profile.Profile.Actions.Add(new()
        {
            Name = "Play", Triggers = [new() { Type = CommandService.TriggeredEvent, Settings = { ["command"] = "Play" } }],
            SubActions = fail ? [new() { Type = "test.missing" }] : [],
        });
        _profile.NotifyChanged();
    }

    private long Balance => _points.Get("Twitch", "1");
    private IReadOnlyList<BotEvent> Send(string text = "!play") => _service.Handle(Chat.Message(text));

    [Fact]
    public void A_rank_rule_gives_the_action_and_the_refusal_the_viewers_rank()
    {
        _points.UpdateCurrency(null, c => c.Ranks = [new("Bronze", 5), new("Gold", 50)]);
        _command.ExtraRules!.Requirements!.Insert(0, new() { Kind = RequirementKind.Rank, Name = "Gold", FailureReply = "Still %rankName%, %pointsToNextRank% to %nextRankName%." });
        _store.Save(_command);
        Target();
        var refused = Assert.Single(Send());
        Assert.Equal((CommandService.DeniedEvent, "Bronze", 40L), (refused.Type, refused.Args["rankName"], refused.Args["pointsToNextRank"]));
        Assert.Equal("Still %rankName%, %pointsToNextRank% to %nextRankName%.", refused.FailureReply);
        Assert.Equal(10, Balance);
        _points.Set("Twitch", "1", "alice", 60);
        var run = Assert.Single(Send());
        Assert.Equal((CommandService.TriggeredEvent, "Gold", "", 0L), (run.Type, run.Args["rankName"], run.Args["nextRankName"], run.Args["pointsToNextRank"]));
        Assert.Equal(56, Balance);
    }

    [Fact]
    public void Missing_or_locked_target_never_charges_or_starts_cooldowns()
    {
        Assert.Equal(CommandService.DeniedEvent, Assert.Single(Send()).Type);
        Target();
        _gate.Ready = false;
        Send();
        Assert.Equal(10, Balance);
        Assert.Equal(0, _store.GetCounter(_command.Id));
        _gate.Ready = true;
        Assert.Equal(CommandService.TriggeredEvent, Assert.Single(Send()).Type);
        Assert.Equal(6, Balance);
        Assert.Equal(CommandService.CooldownEvent, Assert.Single(Send()).Type);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Clearing_a_pending_run_refunds_even_without_the_failure_option(bool cancelAll)
    {
        Target();
        _engine.Queues.Pause(null);
        var refunded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _points.Changed += c => { if (c.Reason == "refund") refunded.TrySetResult(); };
        Send();
        Assert.Equal(6, Balance);
        Assert.Equal(1, cancelAll ? _engine.CancelAllRuns() : _engine.Queues.Clear(null));
        await refunded.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(10, Balance);
        _engine.Queues.Resume(null);
        Assert.Equal(CommandService.TriggeredEvent, Assert.Single(Send()).Type);
    }

    [Theory]
    [InlineData(false, 6)]
    [InlineData(true, 10)]
    public void Later_errors_refund_only_when_requested(bool refund, int expected)
    {
        Target(fail: true);
        _command.ExtraRules!.RefundOnFailure = refund;
        _store.Save(_command);
        Send();
        Assert.Equal(expected, Balance);
    }

    [Fact]
    public void Custom_failures_are_throttled_and_viewer_text_is_never_expanded_again()
    {
        _command.ExtraRules!.Requirements!.Add(new()
        {
            Kind = RequirementKind.Argument, Name = "phrase", FailureReply = "Please add a word.",
        });
        _command.ExtraRules.Feedback = new() { MentionViewer = true, Seconds = 8 };
        _command.Reply = "You said %phrase%";
        _store.Save(_command);
        Send();
        Send();
        _clock.Advance(8);
        Send();
        Assert.Equal(10, Balance);
        Send("!play %user%");
        Assert.Equal(["@alice: Please add a word.", "@alice: Please add a word.", "You said %user%"], _sender.Sent);
        Assert.Equal(6, Balance);
    }

    private void Rules(params List<CommandRequirement> rules)
    {
        _command.ExtraRules!.Requirements = rules;
        _store.Save(_command);
    }

    private static readonly CommandRequirement Pair = new() { Kind = RequirementKind.Viewers, Amount = 2, RunForEachViewer = true };

    private async Task Settled(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }

    [Fact]
    public async Task A_viewer_whose_own_run_never_started_gets_the_points_back()
    {
        _points.Set("Twitch", "2", "bob", 10);
        Rules(Pair, new() { Kind = RequirementKind.Cost, Amount = 4 });
        Target();
        _engine.RunCompleted += _ => _engine.Queues.Pause(null);
        Send();
        _service.Handle(Chat.Message("!play", "bob", "2"));
        await Settled(() => _engine.Queues.GetPendingCount(null) == 1);
        Assert.Equal(1, _engine.Queues.Clear(null));
        await Settled(() => _points.Get("Twitch", "2") == 10);
        Assert.Equal(6, Balance);
    }

    [Fact]
    public async Task A_later_failure_refunds_only_the_viewer_whose_run_failed()
    {
        _points.Set("Twitch", "2", "bob", 10);
        _command.ExtraRules!.RefundOnFailure = true;
        Rules(Pair, new() { Kind = RequirementKind.Cost, Amount = 4 });
        Target();
        _engine.RunCompleted += _ =>
        {
            _profile.Profile.Actions[0].SubActions = [new() { Type = "test.missing" }];
            _profile.NotifyChanged();
        };
        Send();
        _service.Handle(Chat.Message("!play", "bob", "2"));
        await Settled(() => _points.Get("Twitch", "2") == 10);
        Assert.Equal(6, Balance);
    }

    [Fact]
    public void Closing_with_a_run_still_waiting_gives_the_points_back_before_the_file_is_saved()
    {
        Target();
        _engine.Queues.Pause(null);
        Send();
        Assert.Equal(6, Balance);
        _service.Dispose();
        Assert.Equal(10, Balance);
    }

    [Fact]
    public void One_of_two_actions_failing_counts_as_a_later_failure()
    {
        Target();
        Target(fail: true);
        Send();
        Assert.Equal(6, Balance);
        _command.ExtraRules!.RefundOnFailure = true;
        _store.Save(_command);
        _clock.Advance(5);
        Send();
        Assert.Equal(6, Balance);
    }

    [Fact]
    public void People_waiting_for_more_viewers_are_told_how_many_are_missing()
    {
        var events = new EventRecorder(_bus, CommandService.DeniedEvent);
        Rules(new CommandRequirement { Kind = RequirementKind.Viewers, Amount = 3 });
        _command.Reply = "Dance!";
        _store.Save(_command);
        Send();
        _service.Handle(Chat.Message("!play", "bob", "2"));
        _clock.Advance(10);
        _service.Handle(Chat.Message("!play", "bob", "2"));
        Rules(new CommandRequirement { Kind = RequirementKind.Viewers, Amount = 2, FailureReply = "Who joins %user%?" });
        _clock.Advance(10);
        Send();
        Assert.Equal(["This needs 2 more viewers.", "This needs 1 more viewer.", "Who joins alice?"], _sender.Sent);
        Assert.Empty(events.Events);
    }

    [Fact]
    public void Own_replies_fill_in_variables_once_and_viewer_text_never_becomes_a_chat_command()
    {
        _command.Reply = "Go";
        _command.ExtraRules!.Feedback = new() { MentionViewer = true };
        Rules(new CommandRequirement { Kind = RequirementKind.Cooldown, Seconds = 30, FailureReply = "wait %remaining% s" });
        Send();
        _service.Handle(Chat.Message("!play", "%message%"));
        _command.ExtraRules.Feedback = null;
        Rules(new CommandRequirement { Kind = RequirementKind.Argument, Name = "n", Input = CommandInput.WholeNumber, FailureReply = "%input0%%rawInput%" });
        Send("!play /ban bob");
        Rules(new CommandRequirement { Kind = RequirementKind.Argument, Name = "n", FailureReply = "/me shrugs" });
        _clock.Advance(10);
        Send();
        Assert.Equal(["Go", "@%message%: wait 30 s", "/me shrugs"], _sender.Sent);
    }

    [Fact]
    public void Staying_quiet_still_lets_your_own_action_answer()
    {
        _command.ExtraRules!.Feedback = new() { Scope = CommandErrorScope.Silent };
        Rules(new CommandRequirement { Kind = RequirementKind.Cost, Amount = 40 });
        Target();
        Assert.Equal(CommandService.DeniedEvent, Assert.Single(Send()).Type);
        Assert.Empty(Send());
        Assert.Empty(_sender.Sent);
    }

    [Fact]
    public void Ordinary_waits_report_the_same_variables_with_extra_rules()
    {
        _command.GlobalCooldownSeconds = 5;
        _command.UserCooldownSeconds = 20;
        _command.Reply = "Go";
        Rules();
        Send();
        var args = Assert.Single(Send()).Args;
        Assert.Equal(("User", 20, 5, 20, 20), ((string)args["cooldownType"]!, args["remaining"], args["globalCooldownLeft"],
            args["userCooldownLeft"], args["cooldownLeft"]));
    }

    [Fact]
    public async Task A_rejected_wheel_spin_returns_the_charge_and_wait_even_without_refund_on_failure()
    {
        using var dir = new TempDir();
        await using var services = new ServiceCollection().AddCuebotCore(new AppPaths(dir.Path)).BuildServiceProvider();
        var points = services.GetRequiredService<PointsService>();
        points.Set("Twitch", "1", "alice", 10);
        var profile = services.GetRequiredService<ProfileService>();
        profile.Profile.Actions.Add(new()
        {
            Name = "Try wheel", ContinueAfterFailure = true,
            Triggers = [new() { Type = CommandService.TriggeredEvent, Settings = { ["command"] = "Play" } }],
            SubActions = [new() { Type = "wheel.spin", Parameters = { ["wheel"] = "Friday" } }],
        });
        profile.NotifyChanged();
        services.GetRequiredService<ActionEngine>().Start();
        services.GetRequiredService<CommandStore>().Save(_command);
        var commands = services.GetRequiredService<CommandService>();
        var refunded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        points.Changed += c => { if (c.Reason == "refund") refunded.TrySetResult(); };
        commands.Handle(Chat.Message("!play"));
        await refunded.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(10, points.Get("Twitch", "1"));
        var wheel = services.GetRequiredService<Core.Overlays.ElementStore>().Add(new() { Name = "Friday", Settings = new() { ["builtIn"] = "wheel" } });
        Assert.Equal(CommandService.TriggeredEvent, Assert.Single(commands.Handle(Chat.Message("!play"))).Type);
        Assert.Equal(6, points.Get("Twitch", "1"));
        Assert.True(services.GetRequiredService<Core.Overlays.Wheels.WheelService>().Status(wheel.Id).Spinning);
    }

    [Theory]
    [InlineData("second refused", 6)]
    [InlineData("later step fails", 6)]
    [InlineData("cancelled", 10)]
    [InlineData("cancelled after the run", 10)]
    [InlineData("cancelled after a nested run", 10)]
    [InlineData("cancelled, price stays", 6)]
    [InlineData("cancelled after the run, price stays", 6)]
    [InlineData("on screen", 6)]
    [InlineData("run stopped", 6)]
    [InlineData("nested refused", 10)]
    public async Task A_paid_command_gets_either_its_spin_or_its_points_never_both(string what, long balance)
    {
        using var dir = new TempDir();
        await using var services = new ServiceCollection().AddCuebotCore(new AppPaths(dir.Path)).BuildServiceProvider();
        var points = services.GetRequiredService<PointsService>();
        points.Set("Twitch", "1", "alice", 10);
        var wheel = services.GetRequiredService<Core.Overlays.ElementStore>().Add(new() { Name = "Friday", Settings = new()
        {
            ["builtIn"] = "wheel", ["wheel"] = (Wheel.Sample() with { Refund = !what.EndsWith("price stays", StringComparison.Ordinal) }).Settings(),
        } }).Id;
        var wheels = services.GetRequiredService<Core.Overlays.Wheels.WheelService>();
        SubActionDefinition Spin(bool wait = false) => new() { Type = "wheel.spin", Parameters = { ["wheel"] = "Friday", ["wait"] = wait ? "true" : "false" } };
        var action = new ActionDefinition
        {
            Name = "Try wheel", Triggers = [new() { Type = CommandService.TriggeredEvent, Settings = { ["command"] = "Play" } }],
        };
        var inner = new ActionDefinition { Name = "Inner", ContinueAfterFailure = true, SubActions = [Spin()] };
        var turns = what switch { "second refused" => WheelService.Limit, "nested refused" => WheelService.Limit + 1, "on screen" => 0, _ => 1 };
        for (var i = 0; i < turns; i++) wheels.SpinWheel(wheel, new("Twitch", "9", "Bo"));
        action.SubActions = what switch
        {
            "second refused" => [Spin(), Spin()],
            "later step fails" => [Spin(), new() { Type = "test.missing" }],
            "nested refused" or "cancelled after a nested run" => [new() { Type = "core.runAction", Parameters = { ["action"] = "Inner" } }],
            "cancelled" or "cancelled, price stays" or "run stopped" => [Spin(wait: true)],
            _ => [Spin()],
        };
        var profile = services.GetRequiredService<ProfileService>();
        profile.Profile.Actions.AddRange([action, inner]);
        profile.NotifyChanged();
        var engine = services.GetRequiredService<ActionEngine>();
        engine.Start();
        _command.ExtraRules!.RefundOnFailure = what is "later step fails" or "run stopped";
        services.GetRequiredService<CommandStore>().Save(_command);
        var ended = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refunded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.RunCompleted += r => { if (r.ActionName == action.Name) ended.TrySetResult(); };
        points.Changed += c => { if (c.Reason == "refund") refunded.TrySetResult(); };
        using var commands = services.GetRequiredService<CommandService>();
        commands.Handle(Chat.Message("!play"));
        Assert.True(points.Get("Twitch", "1") == 6 || balance == 10);
        var later = what.Contains("after", StringComparison.Ordinal);
        if (later) await ended.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (later) Assert.Equal(6, points.Get("Twitch", "1"));   // still in line
        if (what.StartsWith("cancelled", StringComparison.Ordinal)) Assert.Equal(1, wheels.CancelPending(wheel));
        if (what == "on screen") Assert.Equal(0, wheels.CancelPending(wheel));
        if (what == "run stopped") engine.CancelRuns(action.Id);
        await ended.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (balance == 10) await refunded.Task.WaitAsync(TimeSpan.FromSeconds(5));
        commands.Dispose();   // waits for the receipts
        Assert.Equal(balance, points.Get("Twitch", "1"));
        Assert.Equal(what.StartsWith("cancelled", StringComparison.Ordinal) || what == "on screen" ? 0 : balance == 10 ? turns - 1 : turns, wheels.Status(wheel).Waiting);
    }

    [Theory]
    [InlineData(true, 10)]
    [InlineData(false, 6)]
    public async Task A_step_that_pays_for_another_command_gets_the_price_back_when_its_waiting_spin_is_cancelled(bool refund, long balance)
    {
        using var dir = new TempDir();
        await using var services = new ServiceCollection().AddCuebotCore(new AppPaths(dir.Path)).BuildServiceProvider();
        var points = services.GetRequiredService<PointsService>();
        points.Set("Twitch", "1", "alice", 10);
        var wheel = services.GetRequiredService<Core.Overlays.ElementStore>().Add(new() { Name = "Friday", Settings = new()
        {
            ["builtIn"] = "wheel", ["wheel"] = (Wheel.Sample() with { Refund = refund }).Settings(),
        } }).Id;
        var wheels = services.GetRequiredService<WheelService>();
        wheels.SpinWheel(wheel, new("Twitch", "9", "Bo"));
        services.GetRequiredService<CommandStore>().Save(_command);
        var inner = new ActionDefinition
        {
            Name = "Spin", Triggers = [new() { Type = CommandService.TriggeredEvent, Settings = { ["command"] = "Play" } }],
            SubActions = [new() { Type = "wheel.spin", Parameters = { ["wheel"] = "Friday" } }],
        };
        var outer = new ActionDefinition
        {
            Name = "Outer", SubActions = [new() { Type = "core.runAction", Parameters = { ["action"] = "Spin", ["checkRules"] = "true" } }],
        };
        var profile = services.GetRequiredService<ProfileService>();
        profile.Profile.Actions.AddRange([inner, outer]);
        profile.NotifyChanged();
        var refunded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        points.Changed += c => { if (c.Reason == "refund") refunded.TrySetResult(); };
        Assert.True(await services.GetRequiredService<ActionEngine>().RunAsync(outer, Chat.Message("!other").Args).WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal((6L, 1), (points.Get("Twitch", "1"), wheels.Status(wheel).Waiting));
        Assert.Equal(1, wheels.CancelPending(wheel));
        if (refund) await refunded.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal(balance, points.Get("Twitch", "1"));
    }

    [Fact]
    public async Task App_registration_shares_admission_and_uses_the_review_hook()
    {
        using var dir = new TempDir();
        await using var services = new ServiceCollection().AddCuebotCore(new AppPaths(dir.Path))
            .AddSingleton<ICommandActionReadiness>(_gate).BuildServiceProvider();
        var requirements = services.GetRequiredService<CommandRequirements>();
        var commands = services.GetRequiredService<CommandService>();
        Assert.Same(commands.Cooldowns, requirements.Cooldowns);
        _gate.Ready = false;
        var check = requirements.CheckAndCharge(_command, Chat.Message("!play").Args, new("!play", "", []), new ActionDefinition());
        Assert.Contains("ready", check.Failure!.Reason);
    }

    /// <summary>With the app's own registration: the review lock and the prices work together.</summary>
    [Theory]
    [InlineData("Play", false, 0)]   // made for this command: nothing at all happens
    [InlineData("", false, 0)]       // listens to every command, and nothing else answers this one
    [InlineData("", true, 1)]        // listens to every command: the unlocked action runs, and is paid for once
    public async Task A_locked_action_costs_nothing_and_holds_back_only_its_own_command(string command, bool other, int runs)
    {
        using var dir = new TempDir();
        await using var services = new ServiceCollection().AddCuebotCore(new AppPaths(dir.Path)).BuildServiceProvider();
        var points = services.GetRequiredService<PointsService>();
        points.Set("Twitch", "1", "alice", 10);
        var profile = services.GetRequiredService<ProfileService>();
        profile.Profile.Actions.Clear();
        var locked = new ActionDefinition { Name = "Locked", Review = new ActionReview(), Triggers = [Trigger(command)] };
        profile.Profile.Actions.Add(locked);
        if (other) profile.Profile.Actions.Add(new() { Name = "Other", Triggers = [Trigger("Play")] });
        profile.NotifyChanged();
        var engine = services.GetRequiredService<ActionEngine>();
        var ran = new List<string>();
        engine.RunCompleted += r => { if (r.StartedAt.HasValue) lock (ran) ran.Add(r.ActionName); };
        engine.Start();
        var store = services.GetRequiredService<CommandStore>();
        store.Save(_command);
        var service = services.GetRequiredService<CommandService>();

        service.Handle(Chat.Message("!play"));
        Assert.Equal(10 - 4 * runs, points.Get("Twitch", "1"));
        Assert.Equal(runs, store.GetCounter(_command.Id));
        await Until(() => { lock (ran) return ran.Count == runs; });
        Assert.DoesNotContain("Locked", ran);
        if (runs > 0) return;

        locked.Review = null;   // approved: no cooldown was used up meanwhile
        profile.NotifyChanged();
        service.Handle(Chat.Message("!play"));
        Assert.Equal(6, points.Get("Twitch", "1"));

        static TriggerDefinition Trigger(string command) =>
            new() { Type = CommandService.TriggeredEvent, Settings = { ["command"] = command } };

        static async Task Until(Func<bool> done)
        {
            for (var i = 0; i < 500 && !done(); i++) await Task.Delay(10);
            Assert.True(done());
        }
    }

    [Fact]
    public async Task Points_of_a_waiting_run_are_in_the_file_after_a_restart()
    {
        using var dir = new TempDir();
        var paths = new AppPaths(dir.Path);
        await using (var services = new ServiceCollection().AddCuebotCore(paths).BuildServiceProvider())
        {
            var points = services.GetRequiredService<PointsService>();
            points.Set("Twitch", "1", "alice", 10);
            var profile = services.GetRequiredService<ProfileService>();
            profile.Profile.Actions.Add(new() { Triggers = [new() { Type = CommandService.TriggeredEvent }] });
            profile.NotifyChanged();
            var engine = services.GetRequiredService<ActionEngine>();
            engine.Start();
            engine.Queues.Pause(null);
            services.GetRequiredService<CommandStore>().Save(_command);
            services.GetRequiredService<CommandService>().Handle(Chat.Message("!play"));
            Assert.Equal(6, points.Get("Twitch", "1"));
        }
        using var saved = new UserVariables(paths, _log);
        Assert.Equal(10, PointsService.ToLong(saved.Get("Twitch", "1", "points")));
    }

    private sealed class Gate : ICommandActionReadiness
    {
        public bool Ready { get; set; } = true;
        public bool CanStart(ActionDefinition action) => Ready;
    }

    private sealed class Sender : IChatSender
    {
        public string Platform => "Twitch";
        public bool CanSend => true;
        public List<string> Sent { get; } = [];
        public Task SendAsync(string text, CancellationToken ct = default)
        {
            Sent.Add(text);
            return Task.CompletedTask;
        }
    }

    public void Dispose()
    {
        _service.Dispose();
        _replier.Dispose();
        _hub.Dispose();
        _engine.Dispose();
        _points.Dispose();
        _vars.Dispose();
        _globals.Dispose();
        _profile.Dispose();
        _groups.Dispose();
        _store.Dispose();
        _log.Dispose();
    }
}
