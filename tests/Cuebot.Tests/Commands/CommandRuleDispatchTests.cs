using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Tests.Commands;

public sealed class CommandRuleDispatchTests : IDisposable
{
    private readonly AppLog _log = new();
    private readonly TestClock _clock = new();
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
        var bus = new EventBus(_log);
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
        var requirements = new CommandRequirements(_points, _clock, readiness: _gate);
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

    [Fact]
    public async Task Clearing_a_pending_run_refunds_even_without_the_failure_option()
    {
        Target();
        _engine.Queues.Pause(null);
        var refunded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _points.Changed += c => { if (c.Reason == "refund") refunded.TrySetResult(); };
        Send();
        Assert.Equal(6, Balance);
        Assert.Equal(1, _engine.Queues.Clear(null));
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
