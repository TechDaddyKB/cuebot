using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Tests.ChatExtras;

namespace Cuebot.Tests;

public sealed partial class TimerGroupTests
{
    [Fact]
    public async Task Ordered_groups_skip_disabled_deleted_and_empty_items()
    {
        using var h = new Harness();
        var disabled = new ActionDefinition { Name = "Disabled", Enabled = false };
        h.Profile.Profile.Actions.Add(disabled);
        var group = h.Group("first", "removed", "last");
        group.Members.Insert(1, new TimerGroupMember { Message = "disabled", Enabled = false });
        group.Members.Insert(2, new TimerGroupMember { ActionId = disabled.Id });
        group.Members.Insert(3, new TimerGroupMember { ActionId = Guid.NewGuid() });
        h.Group();
        h.Profile.NotifyChanged();

        await h.Tick();
        await h.Tick(9);
        Assert.Empty(h.Twitch.Messages);
        await h.Tick(1);
        group.Members.RemoveAt(0);
        group.Members.RemoveAll(m => m.Message == "removed");
        h.Profile.NotifyChanged();
        await h.Tick(3600);
        await h.Tick(); // a long gap can cause one turn
        await h.Tick(10);
        Assert.Equal(["first", "last", "last"], h.Twitch.Messages);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Rotation_survives_restart_in_order_and_when_shuffled(bool shuffle)
    {
        using var root = new TempDir();
        var paths = new AppPaths(root.Path);
        string first;
        using (var h = new Harness(paths))
        {
            var group = h.Group("a", "b", "c");
            group.Shuffle = shuffle;
            h.Profile.NotifyChanged();
            await h.Tick();
            await h.Tick(10);
            first = Assert.Single(h.Twitch.Messages);
        }
        using var restarted = new Harness(paths);
        await restarted.Tick();
        await restarted.Tick(9);
        Assert.Empty(restarted.Twitch.Messages);
        await restarted.Tick(1);
        await restarted.Tick(10);
        Assert.Equal(3, restarted.Twitch.Messages.Append(first).Distinct().Count());
        if (!shuffle) Assert.Equal(["b", "c"], restarted.Twitch.Messages);
        await restarted.Tick(10);
        await restarted.Tick(10);
        await restarted.Tick(10);
        Assert.Equal(3, restarted.Twitch.Messages.Skip(2).Distinct().Count());
        Assert.NotEqual(restarted.Twitch.Messages[1], restarted.Twitch.Messages[2]);
    }

    [Fact]
    public async Task Group_gates_count_chat_independently_and_send_only_to_selected_platforms()
    {
        using var h = new Harness();
        var group = h.Group("%user% ~secret~", "next");
        group.MinChatLines = 2;
        group.OnlyWhileLive = true;
        group.Platforms = ["Kick"];
        var other = h.Group("other");
        other.Platforms = ["Twitch"];
        h.Profile.NotifyChanged();
        h.Twitch.IsLive = true;
        h.ChatLine();

        await h.Tick();
        await h.Tick(10);
        Assert.Equal(["other"], h.Twitch.Messages);
        Assert.Empty(h.Kick.Messages);

        h.ChatLine();
        await h.Tick(10);
        Assert.Empty(h.Kick.Messages);
        h.Kick.IsLive = true;
        await h.Tick(10);
        Assert.Equal(["%user% ~secret~"], h.Kick.Messages);
        await h.Tick(10);
        h.ChatLine();
        await h.Tick(10);
        Assert.Single(h.Kick.Messages);
        h.ChatLine();
        await h.Tick(10);
        Assert.Equal(["%user% ~secret~", "next"], h.Kick.Messages);
    }

    [Fact]
    public async Task Master_and_group_switches_gate_turns_without_changing_ordinary_timers()
    {
        using var h = new Harness();
        h.Group("first", "second");
        h.Profile.Profile.Timers.Add(new TimerDefinition { Name = "Independent", IntervalSeconds = 1 });
        h.Profile.Profile.TimerGroupsPaused = true;
        h.Profile.NotifyChanged();
        var legacyFires = 0;
        using var listener = h.Bus.Subscribe(e => { if (e.Type == TimerService.EventType) legacyFires++; });

        h.Timers.Tick();
        h.Clock.Advance(10);
        h.Timers.Tick();
        Assert.Equal(1, legacyFires);
        Assert.False(h.Timers.TryRunNextGroup("Default"));

        h.Profile.Profile.TimerGroupsPaused = false;
        h.Profile.NotifyChanged();
        Assert.True(await h.Timers.SetGroupEnabledAsync(" default ", _ => false));
        await h.Tick(20);
        Assert.False(h.Timers.TryRunNextGroup("Default"));
        Assert.Empty(h.Twitch.Messages);

        Assert.True(await h.Timers.SetGroupEnabledAsync("Default", on => !on));
        await h.Tick();
        await h.Tick(10);
        Assert.Equal(["first"], h.Twitch.Messages);
        Assert.False(await h.Timers.SetGroupEnabledAsync("Missing", _ => true));
    }

    [Fact]
    public async Task Long_action_waits_for_completion_and_wall_clock_jumps_never_catch_up()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var h = new Harness(new HoldStep(entered, finish));
        var action = new ActionDefinition { Name = "Hold", SubActions = [new() { Type = "test.hold" }] };
        var group = h.Group("after");
        group.Members.Insert(0, new TimerGroupMember { ActionId = action.Id });
        h.Profile.Profile.Actions.Add(action);
        h.Profile.NotifyChanged();

        await h.Tick();
        h.Clock.Wall += TimeSpan.FromDays(2);
        await h.Tick();
        Assert.False(entered.Task.IsCompleted);
        h.Clock.Wall -= TimeSpan.FromDays(5);
        var running = h.Tick(10);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            await h.Tick(1000);
            Assert.False(h.Timers.TryRunNextGroup(group.Name));
            Assert.Empty(h.Twitch.Messages);
        }
        finally
        {
            finish.TrySetResult();
        }
        await running;
        await h.Tick(9);
        Assert.Empty(h.Twitch.Messages);
        await h.Tick(1);
        Assert.Equal(["after"], h.Twitch.Messages);
    }

    [Fact]
    public async Task Failed_action_is_a_skipped_turn_and_group_chat_step_uses_group_platforms()
    {
        using var h = new Harness(new FailStep());
        var refused = new ActionDefinition { Name = "Fails", SubActions = [new() { Type = "test.fail" }] };
        var post = new ActionDefinition
        {
            Name = "Post", SubActions = [new() { Type = "chat.send", Parameters = { ["message"] = "From %timerGroupName%" } }],
        };
        h.Profile.Profile.Actions.AddRange([refused, post]);
        var group = h.Group();
        group.MinChatLines = 1;
        group.Platforms = ["Kick"];
        group.Members.AddRange([new() { ActionId = refused.Id }, new() { ActionId = post.Id }]);
        h.Profile.NotifyChanged();
        h.ChatLine();

        await h.Tick();
        await h.Tick(10);
        Assert.Empty(h.Kick.Messages);
        await h.Tick(10);
        Assert.Equal(["From Default"], h.Kick.Messages);
        Assert.Empty(h.Twitch.Messages);
    }

    [Fact]
    public async Task Timer_group_steps_toggle_the_group_and_request_a_turn_before_its_interval()
    {
        using var h = new Harness();
        h.Group("early");
        var runNext = new SubActionDefinition { Type = "timers.runNextInGroup", Parameters = { ["group"] = "Default" } };
        var state = new SubActionDefinition
        {
            Type = "timers.setGroupState", Parameters = { ["group"] = "Default", ["state"] = "Disable" },
        };
        var action = new ActionDefinition { Name = "Control group", SubActions = [state, runNext] };

        Assert.True(await h.Engine.RunAsync(action));
        Assert.False(h.Profile.Snapshot.TimerGroups[0].Enabled);
        Assert.Empty(h.Twitch.Messages);

        state.Parameters["state"] = "Toggle";
        Assert.True(await h.Engine.RunAsync(action));
        Assert.True(h.Profile.Snapshot.TimerGroups[0].Enabled);
        Assert.Equal("early", await h.Twitch.FirstMessage.Task.WaitAsync(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void A_profile_without_groups_keeps_the_existing_json_shape()
    {
        const string legacy = """
            {"version":1,"actions":[],"timers":[{"name":"Regular","intervalSeconds":60}],"queues":[]}
            """;
        var profile = System.Text.Json.JsonSerializer.Deserialize<BotProfile>(legacy, Json.Options)!;
        var roundTrip = System.Text.Json.JsonSerializer.Serialize(profile, Json.Options);
        Assert.DoesNotContain("timerGroups", roundTrip);
        Assert.Equal(60, Assert.Single(profile.Timers).IntervalSeconds);
    }

    private sealed class Clock : TimeProvider
    {
        private long _elapsed;
        public DateTimeOffset Wall { get; set; } = DateTimeOffset.UnixEpoch;
        public override DateTimeOffset GetUtcNow() => Wall;
        public override long GetTimestamp() => _elapsed;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;

        public void Advance(int seconds)
        {
            var delta = TimeSpan.FromSeconds(seconds);
            Wall += delta;
            _elapsed += delta.Ticks;
        }
    }

    private sealed class Sender(string platform) : IChatSender, IStreamLiveStatus
    {
        public string Platform { get; } = platform;
        public bool CanSend => true;
        public bool? IsLive { get; set; }
        public List<string> Messages { get; } = [];
        public TaskCompletionSource<string> FirstMessage { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task SendAsync(string text, CancellationToken ct = default)
        {
            lock (Messages) Messages.Add(text);
            FirstMessage.TrySetResult(text);
            return Task.CompletedTask;
        }
    }

    private sealed class HoldStep(TaskCompletionSource entered, TaskCompletionSource finish) : ISubActionHandler
    {
        public string TypeId => "test.hold";
        public string Category => "Tests";
        public string DisplayName => "Hold";
        public IReadOnlyList<ParameterDescriptor> Parameters => [];
        public async Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
        {
            entered.TrySetResult();
            await finish.Task.WaitAsync(ct);
            return SubActionResult.Next;
        }
    }

    private sealed class FailStep : ISubActionHandler
    {
        public string TypeId => "test.fail";
        public string Category => "Tests";
        public string DisplayName => "Fail";
        public IReadOnlyList<ParameterDescriptor> Parameters => [];
        public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct) =>
            throw new InvalidOperationException("Test failure");
    }

    private sealed class Harness : IDisposable
    {
        private readonly AppLog _log = new();
        private readonly GlobalVariables _globals;
        private readonly ChatHub _chat;
        private readonly ActionEngine _engine;
        public readonly ProfileService Profile;
        public readonly EventBus Bus;
        public readonly Clock Clock = new();
        public readonly Sender Twitch = new("Twitch");
        public readonly Sender Kick = new("Kick");
        public readonly TimerService Timers;
        public ActionEngine Engine => _engine;

        public Harness(AppPaths? paths = null, params ISubActionHandler[] steps)
        {
            Profile = new ProfileService(paths, _log);
            Bus = new EventBus(_log);
            _globals = new GlobalVariables(null, _log);
            _chat = new ChatHub(Bus, _log, [], [Twitch, Kick]);
            Timers = new TimerService(Profile, Bus, Clock, log: _log, random: new Random(21),
                live: new StreamLiveState(() => [Twitch, Kick]), engine: () => _engine!, chat: () => _chat, paths: paths);
            var registry = new Registry(
            [
                new SendChatToPlatformsSubAction(_chat),
                new SetTimerGroupStateSubAction(Timers, Profile),
                new RunNextTimerGroupSubAction(Timers, Profile),
                .. steps,
            ], []);
            _engine = new ActionEngine(Bus, Profile, registry, _globals, _log);
        }

        public Harness(ISubActionHandler step) : this(null, step) { }

        public TimerGroupDefinition Group(params string[] messages)
        {
            var group = new TimerGroupDefinition
            {
                IntervalSeconds = 10, Members = messages.Select(m => new TimerGroupMember { Message = m }).ToList(),
            };
            (Profile.Profile.TimerGroups ??= []).Add(group);
            Profile.NotifyChanged();
            return group;
        }

        public Task Tick(int seconds = 0)
        {
            Clock.Advance(seconds);
            return Timers.TickGroupsAsync();
        }

        /// <summary>What Twitch got so far, safe to read while a turn still runs.</summary>
        public string[] Messages()
        {
            lock (Twitch.Messages) return Twitch.Messages.ToArray();
        }

        public void ChatLine(string? flag = null)
        {
            var args = new Dictionary<string, object?>();
            if (flag is not null) args[flag] = true;
            Bus.Publish(new BotEvent(ChatHub.MessageEvent, args));
        }

        public void Dispose()
        {
            Timers.Dispose();
            _engine.Dispose();
            _chat.Dispose();
            _globals.Dispose();
            Profile.Dispose();
            _log.Dispose();
        }
    }
}
