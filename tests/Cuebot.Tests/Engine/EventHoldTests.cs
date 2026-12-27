using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Tests.Commands;
using static Cuebot.Tests.Engine.EngineHarness;

namespace Cuebot.Tests.Engine;

/// <summary>While an import or undo writes, nothing starts and nothing is lost.</summary>
public sealed class EventHoldTests : IDisposable
{
    private readonly EngineHarness _h = new();

    public void Dispose() => _h.Dispose();

    private static BotEvent Event(string type, object? value = null) => new(type, new Dictionary<string, object?> { ["value"] = value });

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; !done(); i++)
        {
            Assert.True(i < 2000, "It never happened.");
            await Task.Delay(5);
        }
    }

    [Fact]
    public async Task Events_wait_in_their_order_and_are_delivered_when_the_last_hold_ends()
    {
        var seen = new List<string>();
        _h.Bus.Subscribe(e =>
        {
            seen.Add(e.Type);
            if (e.Type == "b") _h.Bus.Publish(Event("inside b"));
        });
        var outer = await _h.Bus.HoldAsync();
        var inner = await _h.Bus.HoldAsync();
        foreach (var type in new[] { "a", "b", "c" }) Assert.True(_h.Bus.TryPublish(Event(type)));
        inner.Dispose();
        inner.Dispose();   // twice is once
        Assert.True(_h.Bus.IsHeld);
        Assert.Empty(seen);
        outer.Dispose();
        Assert.False(_h.Bus.IsHeld);
        Assert.Equal(["a", "b", "inside b", "c"], seen);
        _h.Bus.Publish(Event("d"));
        Assert.Equal("d", seen[^1]);
    }

    [Fact]
    public async Task An_event_that_comes_while_the_others_are_delivered_does_not_overtake_them()
    {
        var seen = new List<string>();
        var hold = await _h.Bus.HoldAsync();
        _h.Bus.Subscribe(e =>
        {
            seen.Add(e.Type);
            if (e.Type != "a") return;
            var other = new Thread(() => _h.Bus.Publish(Event("late")));   // another thread, as the chat is
            other.Start();
            other.Join();
        });
        _h.Bus.Publish(Event("a"));
        _h.Bus.Publish(Event("b"));
        hold.Dispose();
        Assert.Equal(["a", "b", "late"], seen);
    }

    [Fact]
    public async Task A_hold_starts_after_the_event_that_is_being_handled()
    {
        using var inside = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        _h.Bus.Subscribe(_ =>
        {
            inside.Set();
            go.Wait(TestTimeout);
        });
        var publish = Task.Run(() => _h.Bus.Publish(Event("slow")));
        Assert.True(inside.Wait(TestTimeout));
        var hold = _h.Bus.HoldAsync();
        Assert.False(hold.IsCompleted);
        go.Set();
        (await hold.WaitAsync(TestTimeout)).Dispose();
        await publish;
    }

    [Fact]
    public async Task Too_many_events_are_counted_in_the_log_and_not_kept()
    {
        var seen = 0;
        _h.Bus.Subscribe(_ => seen++);
        var hold = await _h.Bus.HoldAsync();
        for (var i = 0; i < EventHold.Most + 3; i++) _h.Bus.Publish(Event("a"));
        hold.Dispose();
        Assert.Equal(EventHold.Most, seen);
        Assert.Contains(_h.Log.Recent(), e => e.Message.StartsWith("3 events came", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_action_waits_before_it_starts_and_before_its_next_step()
    {
        var running = _h.Add("Running", Gate("hold"), Record("second step"));
        var run = _h.Run(running);
        await Until(() => _h.Gates.Inside == 1);
        var hold = await _h.Bus.HoldAsync();
        var next = _h.Run(_h.Add("Next", Record("next")));
        _h.Gates.Open("hold");
        await Until(() => _h.Gates.Inside == 0);
        Assert.False(next.IsCompleted || run.IsCompleted);
        Assert.Empty(_h.Calls);
        hold.Dispose();
        Assert.True(await run.WaitAsync(TestTimeout) && await next.WaitAsync(TestTimeout));
        Assert.Equal(["next", "second step"], _h.Calls.Order());
    }

    [Fact]
    public async Task What_the_import_changed_or_removed_counts_for_an_action_that_waited()
    {
        var gone = _h.Add("Gone", Record("gone"));
        var changed = _h.Add("Changed", Record("old"));
        var waits = _h.Add("Waits", Record("never"));
        using var stop = new CancellationTokenSource();
        var hold = await _h.Bus.HoldAsync();
        Task<bool> first = _h.Run(gone), second = _h.Run(changed), third = _h.Run(waits, ct: stop.Token);
        _h.Profile.Profile.Actions.RemoveAll(a => a.Id == gone.Id);
        _h.Profile.Profile.Actions.Single(a => a.Id == changed.Id).SubActions = [Record("new")];
        _h.Profile.NotifyChanged();
        stop.Cancel();
        Assert.False(await third.WaitAsync(TestTimeout));   // it can be cancelled while it waits
        hold.Dispose();
        Assert.False(await first.WaitAsync(TestTimeout));
        Assert.True(await second.WaitAsync(TestTimeout));
        Assert.Equal(["new"], _h.Calls);
        Assert.Equal(["Changed", "Gone", "Waits"], _h.Completed.Select(r => r.ActionName).Order());
    }

    [Fact]
    public async Task A_timer_that_is_due_fires_after_the_hold()
    {
        var clock = new TestClock();
        _h.Profile.Profile.Timers.Add(new TimerDefinition { Name = "Tip", IntervalSeconds = 10 });
        _h.Profile.NotifyChanged();
        var fired = 0;
        _h.Bus.Subscribe(_ => fired++);
        using var timers = new TimerService(_h.Profile, _h.Bus, clock);
        timers.Tick();
        clock.Advance(11);
        using (await _h.Bus.HoldAsync())
        {
            timers.Tick();
            Assert.Equal(0, fired);
        }
        Assert.Equal(0, fired);
        timers.Tick();
        Assert.Equal(1, fired);
    }

    [Fact]
    public async Task A_second_import_waits_for_a_replayed_event_and_keeps_the_rest_in_order()
    {
        var first = await _h.Bus.HoldAsync();
        Task<IDisposable>? second = null;
        var seen = new List<string>();
        var waited = false;
        _h.Bus.Subscribe(e =>
        {
            seen.Add(e.Type);
            if (e.Type != "a") return;
            second = _h.Bus.HoldAsync();
            waited = !second.IsCompleted;
        });
        _h.Bus.Publish(Event("a"));
        _h.Bus.Publish(Event("b"));
        first.Dispose();
        Assert.Equal(["a"], seen);
        using (await second!.WaitAsync(TestTimeout)) _h.Bus.Publish(Event("c"));
        Assert.Equal(["a", "b", "c"], seen);
        Assert.True(waited);
    }

    [Fact]
    public async Task A_stuck_handler_aborts_the_hold_and_releases_waiters()
    {
        var hold = new EventHold(_h.Log, _ => { }) { LongestHandler = TimeSpan.Zero };
        Assert.True(hold.Enter(Event("running")));
        await Assert.ThrowsAsync<Cuebot.Core.Transfer.ImportFailedException>(() => hold.StartAsync());
        Assert.False(hold.IsOn);
        hold.Leave();
        using var next = await hold.StartAsync();
        Assert.True(hold.IsOn);
    }

    [Fact]
    public async Task Moderation_decides_once_before_chat_waits()
    {
        var checkedCount = 0;
        var seen = new List<string>();
        _h.Bus.Allows = e => { checkedCount++; return e.Type != "blocked"; };
        _h.Bus.Subscribe(e => seen.Add(e.Type));
        using (await _h.Bus.HoldAsync())
        {
            Assert.False(_h.Bus.TryPublish(Event("blocked")));
            Assert.True(_h.Bus.TryPublish(Event("allowed")));
            Assert.Equal(2, checkedCount);
            Assert.Empty(seen);
        }
        Assert.Equal(["allowed"], seen);
        Assert.Equal(2, checkedCount);
    }
}
