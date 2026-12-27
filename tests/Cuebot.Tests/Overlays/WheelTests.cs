using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Wheels;
using Cuebot.Core.Users;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Overlays;

public sealed class WheelTests : IDisposable
{
    private readonly AppPaths _paths = new(Directory.CreateTempSubdirectory().FullName);
    private readonly AppLog _log = new();
    private readonly Clock _time = new();
    private readonly ElementStore _elements;
    private readonly EventBus _bus;
    private readonly ProfileService _profile;
    private readonly ActionEngine _engine;
    private readonly Guid _id;
    private readonly ViewerRef _actor = new("Twitch", "123", "%prize%");
    private readonly Queue<int> _draws = new([0, 9999, 0]);
    private readonly List<BotEvent> _events = [];
    private WheelService _service;

    public WheelTests()
    {
        _elements = new(null, _log);
        _id = _elements.Add(new() { Name = "Test", Settings = new() { ["builtIn"] = "wheel" } }).Id;
        _bus = new(_log);
        _bus.Subscribe(e => _events.Add(e));
        _profile = new(null, _log);
        _engine = new(_bus, _profile, new Registry([], [new EventTriggerType("wheel.result", "Overlays", "Result", "wheel.result")]), new(null, _log), _log);
        _engine.Start();
        _service = Open();
    }

    private WheelService Open() => new(_paths, _log, _elements, _bus, new(_log), () => _engine, _time, _ => _draws.Dequeue());

    private void Restart()
    {
        _service.Dispose();
        _service = Open();
        _service.Start();
    }

    [Fact]
    public void Chances_are_exact_and_zero_never_wins()
    {
        Assert.False(File.Exists(_paths.File("wheel-spins.json")));
        int[] odds = [0, 3334, 3333, 3333];
        Assert.Equal([1, 1, 2, 2, 3, 3], new[] { 0, 3333, 3334, 6666, 6667, 9999 }.Select(d => Wheel.Pick(odds, d)));
        Assert.Throws<InvalidOperationException>(() => new Wheel([new("A", 40, "#ffffff"), new("B", 50, "#ffffff")]).Validate());
        Assert.Equal(1000, Wheel.Sample().Simulate().Sum());
        Assert.Empty(_events);
    }

    [Fact]
    public void Deadline_survives_restart_and_only_one_action_runs_even_if_it_listens_for_results()
    {
        var action = new ActionDefinition { Name = "Award", Triggers = [new() { Type = "wheel.result" }] };
        _profile.Profile.Actions.Add(action);
        _profile.NotifyChanged();
        var runs = new List<ActionRunStart>();
        _engine.RunStarted += runs.Add;
        _service.Save(_id, "Test", Wheel.Sample() with { Fallback = action.Id });
        var id = _service.SpinWheel(_id, _actor).Id;
        _time.Advance(3);
        Restart();
        var snapshot = _service.Snapshot(_id);
        Assert.Equal(3000, (double)snapshot["remaining"]!);
        Assert.DoesNotContain(action.Id.ToString(), snapshot.ToJsonString());
        Assert.DoesNotContain(_actor.UserName, snapshot.ToJsonString());
        Assert.Empty(runs);
        _time.Advance(3);
        Restart();
        _time.Advance(5);
        var run = Assert.Single(runs);
        Assert.Equal(id.ToString(), run.Args["spinId"]);
        Assert.Equal("%prize%", run.Args["user"]);
        Assert.Equal("Dance", run.Args["prize"]);
        Assert.Single(_events);
        Assert.Equal(2, _draws.Count);
        Assert.DoesNotContain(_actor.UserName, File.ReadAllText(_paths.File("wheel-spins.json")));
    }

    [Theory]
    [InlineData("removed")]
    [InlineData("locked")]
    [InlineData("approved late")]
    public async Task The_prize_must_be_ready_at_both_ends_of_the_spin_and_cannot_redirect_to_the_fallback(string change)
    {
        var prize = new ActionDefinition { Name = "First prize" };
        var fallback = new ActionDefinition { Name = "Consolation" };
        if (change == "approved late") prize.Review = new() { FromProfile = true };
        _profile.Profile.Actions.AddRange([prize, fallback]);
        _profile.NotifyChanged();
        var runs = new List<ActionRunStart>();
        _engine.RunStarted += runs.Add;
        _service.Save(_id, "Test", new([new("A", 100, "#123456", Action: prize.Id), new("B", 0, "#abcdef")], Fallback: fallback.Id));
        var ticket = _service.SpinWheel(_id, _actor);
        if (change == "removed") _profile.Profile.Actions.Remove(prize);
        else if (change == "locked") prize.Review = new() { FromProfile = true };
        else prize.Review!.Approved = true;
        _profile.NotifyChanged();
        _time.Advance(10);
        Assert.Equal("A", (await ticket.Completion)!.Prize);
        Assert.Single(_events);
        Assert.Empty(runs);
    }

    [Fact]
    public async Task Two_spinners_use_changed_chances_then_a_positive_win_resets_them()
    {
        _service.Save(_id, "Test", new([new("A", 60, "#112233", -10), new("B", 40, "#abcdef", 10)]));
        var a = _service.SpinWheel(_id, _actor);
        var b = _service.SpinWheel(_id, new("Twitch", "2", "Bea"));
        Assert.Throws<InvalidOperationException>(() => _service.Save(_id, "Test", Wheel.Sample()));
        _time.Advance(6);
        Assert.Equal(60, (await a.Completion)!.Chance);
        Assert.False(b.Completion.IsCompleted);
        Assert.Equal([50m, 50m], _service.Status(_id).Chances);
        _time.Advance(8);
        var second = await b.Completion;
        Assert.Equal(("B", 50m, "Bea"), (second!.Prize, second.Chance, second.Actor.UserName));
        _time.Advance(3);
        Assert.Equal([60m, 40m], _service.Status(_id).Chances);
        _service.SpinWheel(_id, _actor);
        _time.Advance(8);
        Restart();
        Assert.Equal([50m, 50m], _service.Status(_id).Chances);
        _service.ResetOdds(_id);
        Assert.Equal([60m, 40m], _service.Status(_id).Chances);
    }

    [Fact]
    public async Task Invalid_adjustment_pauses_without_losing_the_prize_or_waiting_spin()
    {
        _service.Save(_id, "Test", new([new("A", 5, "#112233", -10), new("B", 95, "#abcdef", 10)]));
        var a = _service.SpinWheel(_id, _actor);
        var b = _service.SpinWheel(_id, _actor);
        _time.Advance(10);
        Assert.Equal("A", (await a.Completion)!.Prize);
        Assert.True(_service.Status(_id).NeedsReset);
        Assert.Throws<InvalidOperationException>(() => _service.SpinWheel(_id, _actor));
        _service.ResetOdds(_id);
        _time.Advance(6);
        Assert.Equal("B", (await b.Completion)!.Prize);
    }

    [Fact]
    public async Task Queue_is_bounded_and_forgetting_removes_the_actor_without_cancelling_the_winner()
    {
        var a = _service.SpinWheel(_id, _actor);
        var waiting = Enumerable.Range(0, WheelService.Limit).Select(_ => _service.SpinWheel(_id, _actor)).ToList();
        Assert.Throws<InvalidOperationException>(() => _service.SpinWheel(_id, _actor));
        Assert.Equal(26, _service.Export([_actor])!.AsArray().Count);
        Assert.Equal(1, _service.Forget(v => v == _actor));
        Assert.Null(_service.Export([_actor]));
        Assert.Equal(25, _service.CancelPending(_id));
        Assert.All(waiting, w => Assert.True(w.Completion.IsCompletedSuccessfully));
        _time.Advance(6);
        Assert.Empty((await a.Completion)!.Actor.UserName);
        Assert.Single(_events);
    }

    [Fact]
    public async Task Wait_step_only_returns_a_result_after_the_deadline()
    {
        var run = SubActionHarness.RunAsync(new WheelStep(_service, "wheel.spin", "Spin"), new() { ["wheel"] = "Test", ["wait"] = "true" });
        Assert.False(run.IsCompleted);
        _time.Advance(6);
        Assert.Equal("Dance", (await run).Args["prize"]);
    }

    private (ActionDefinition Action, List<ActionRunStart> Runs) Prize(bool enabled = true)
    {
        var action = new ActionDefinition { Name = "Award", Enabled = enabled };
        _profile.Profile.Actions.Add(action);
        _profile.NotifyChanged();
        var runs = new List<ActionRunStart>();
        _engine.RunStarted += runs.Add;
        _service.Save(_id, "Test", Wheel.Sample() with { Fallback = action.Id });
        return (action, runs);
    }

    [Fact]
    public void A_prize_whose_action_never_started_is_named_after_a_restart_and_can_be_given_once()
    {
        var (_, runs) = Prize();
        _engine.Queues.Pause(null);
        var spin = _service.SpinWheel(_id, _actor).Id;
        _time.Advance(6);
        Assert.Empty(_service.Status(_id).Checks);   // still in line, so there is nothing to ask yet
        Restart();
        _engine.Queues.Clear(null);
        _engine.Queues.Resume(null);
        var check = Assert.Single(_service.Status(_id).Checks);
        Assert.Equal((spin, "Dance", _actor.UserName), (check.Result.Id, check.Result.Prize, check.Result.Actor.UserName));
        Assert.Contains(_log.Recent(), e => e.Level == LogLevel.Warning && e.Message.Contains("give them again or tick them off", StringComparison.Ordinal));
        Assert.DoesNotContain(_log.Recent(), e => e.Message.Contains(_actor.UserName, StringComparison.Ordinal));
        Assert.Empty(runs);
        Assert.NotNull(_service.Export([_actor]));
        _service.GiveAgain(_id, spin);
        Assert.Equal(spin.ToString(), Assert.Single(runs).Args["spinId"]);
        Assert.Equal("%prize%", runs[0].Args["user"]);
        Assert.Throws<InvalidOperationException>(() => _service.GiveAgain(_id, spin));
        Assert.Empty(_service.Status(_id).Checks);
        Restart();
        Assert.Empty(_service.Status(_id).Checks);
        Assert.Null(_service.Export([_actor]));
        Assert.Single(_events, e => e.Type == WheelService.ResultEvent);
    }

    [Fact]
    public void A_prize_with_a_switched_off_action_waits_for_the_streamer_and_forgetting_the_viewer_removes_it()
    {
        var (action, runs) = Prize(enabled: false);
        var spin = _service.SpinWheel(_id, _actor).Id;
        _service.SpinWheel(_id, new("Twitch", "2", "Bea"));
        _time.Advance(20);
        Assert.Equal(2, _service.Status(_id).Checks.Count);
        Assert.Throws<InvalidOperationException>(() => _service.GiveAgain(_id, spin));
        Assert.Equal(1, _service.Forget(v => v == _actor));
        Assert.DoesNotContain(_actor.UserName, File.ReadAllText(_paths.File("wheel-spins.json")));
        var other = Assert.Single(_service.Status(_id).Checks).Result.Id;
        Assert.False(Assert.Single(_service.Holdings("twitch")).WorthKeeping);
        _service.Save(_id, "Test", Wheel.Sample());   // an edited wheel still owes what was won before
        Assert.Single(_service.Status(_id).Checks);
        _service.TickOff(_id, other);
        Assert.Empty(_service.Status(_id).Checks);
        Assert.Empty(runs);
        Assert.False(action.Enabled);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_clock_that_was_set_back_never_holds_up_the_line(bool restart)
    {
        var first = _service.SpinWheel(_id, _actor);
        _service.SpinWheel(_id, _actor);
        _time.SetBack(TimeSpan.FromDays(1));
        if (restart) Restart();
        Assert.InRange((double)_service.Snapshot(_id)["remaining"]!, 1, 6000);
        _time.Advance(6);
        Assert.Single(_events);
        if (!restart) Assert.Equal("Dance", (await first.Completion)!.Prize);
        _time.Advance(8);
        Assert.Equal(2, _events.Count);
        Assert.False(_service.IsOpen);
    }

    [Fact]
    public async Task Deleting_a_wheel_ends_its_line_but_the_spin_on_screen_still_gives_its_prize()
    {
        var (_, runs) = Prize();
        var spinning = _service.SpinWheel(_id, _actor);
        var waiting = _service.SpinWheel(_id, _actor);
        Assert.True(_service.IsOpen);
        _elements.Delete(_id);
        Assert.True(waiting.Completion.IsCompletedSuccessfully);
        Assert.Null(await waiting.Completion);
        Assert.True(_service.IsOpen);
        _time.Advance(20);
        Assert.True(spinning.Completion.IsCompletedSuccessfully);
        Assert.Equal("Dance", (await spinning.Completion)!.Prize);
        Assert.Single(runs);
        Assert.False(_service.IsOpen);
        Assert.Empty(_service.Holdings("twitch"));
        Assert.Equal("{}", File.ReadAllText(_paths.File("wheel-spins.json")).Trim());
    }

    [Fact]
    public void Deleting_a_wheel_with_a_prize_to_check_says_which()
    {
        Prize(enabled: false);
        var spin = _service.SpinWheel(_id, _actor).Id;
        _time.Advance(20);
        _elements.Delete(_id);
        Assert.Contains(_log.Recent(), e => e.Level == LogLevel.Warning && e.Message.Contains("still to check", StringComparison.Ordinal)
            && e.Message.Contains(spin.ToString(), StringComparison.Ordinal));
    }

    [Fact]
    public void A_result_that_cannot_be_saved_runs_nothing_until_it_is()
    {
        var (_, runs) = Prize();
        _service.SpinWheel(_id, _actor);
        var blocker = Directory.CreateDirectory(_paths.File("wheel-spins.json.tmp"));
        _time.Advance(7);
        Assert.Throws<UnauthorizedAccessException>(() => _service.SpinWheel(_id, _actor));
        Assert.Empty(runs);
        Assert.Empty(_events);
        blocker.Delete();
        _time.Advance(20);
        Assert.Single(runs);
        Assert.Single(_events);
        Assert.False(_service.IsOpen);
    }

    public void Dispose()
    {
        _service.Dispose();
        _engine.Dispose();
        _profile.Dispose();
        _elements.Dispose();
        _log.Dispose();
        Directory.Delete(_paths.Root, true);
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.UnixEpoch.AddYears(50);
        private readonly List<Alarm> _alarms = [];
        public override DateTimeOffset GetUtcNow() => _now;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var alarm = new Alarm(this, () => callback(state));
            alarm.Change(dueTime, period);
            _alarms.Add(alarm);
            return alarm;
        }

        public void SetBack(TimeSpan time)
        {
            _now -= time;
            foreach (var alarm in _alarms.Where(a => a.Due != DateTimeOffset.MaxValue)) alarm.Move(-time);   // timers count on
        }

        public void Advance(int seconds)
        {
            var end = _now.AddSeconds(seconds);
            while (_alarms.Where(a => a.Due <= end).MinBy(a => a.Due) is { } alarm)
            {
                _now = alarm.Due;
                alarm.Dispose();
                alarm.Fire();
            }
            _now = end;
        }

        private sealed class Alarm(Clock clock, Action fire) : ITimer
        {
            public Action Fire => fire;
            public DateTimeOffset Due { get; private set; }
            public void Move(TimeSpan by) => Due += by;
            public bool Change(TimeSpan dueTime, TimeSpan period)
            {
                Due = dueTime == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : clock._now + dueTime;
                return true;
            }
            public void Dispose() => Due = DateTimeOffset.MaxValue;
            public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
        }
    }
}
