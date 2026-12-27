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
        private DateTimeOffset _now = DateTimeOffset.UnixEpoch;
        private readonly List<Alarm> _alarms = [];
        public override DateTimeOffset GetUtcNow() => _now;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var alarm = new Alarm(this, () => callback(state));
            alarm.Change(dueTime, period);
            _alarms.Add(alarm);
            return alarm;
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
