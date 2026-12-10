using Cuebot.App.ViewModels;

namespace Cuebot.UiTests;

public class SignInRunTests
{
    [Fact]
    public async Task Cancel_reaches_the_run_that_is_going_and_is_harmless_after_it_ended()
    {
        var run = new SignInRun();
        var started = new TaskCompletionSource();
        var going = run.RunAsync(async ct =>
        {
            started.SetResult();
            await Task.Delay(Timeout.Infinite, ct);
        });
        await started.Task;
        Assert.True(run.IsRunning);

        run.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => going);
        Assert.False(run.IsRunning);
        run.Cancel();   // nothing left to cancel; the ended run's source is disposed, and nothing throws
    }

    [Fact]
    public async Task The_time_limit_cancels_the_run()
    {
        var run = new SignInRun();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            run.RunAsync(ct => Task.Delay(Timeout.Infinite, ct), TimeSpan.FromMilliseconds(50)));
        Assert.False(run.IsRunning);
    }

    [Fact]
    public async Task A_new_run_can_cancel_the_old_one_and_the_old_one_ending_leaves_it_alone()
    {
        var run = new SignInRun();
        var first = run.RunAsync(ct => Task.Delay(Timeout.Infinite, ct));
        var second = new TaskCompletionSource();
        CancellationToken secondToken = default;
        var next = run.RunAsync(ct =>
        {
            secondToken = ct;
            return second.Task;
        }, cancelRunning: true);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        Assert.True(run.IsRunning);   // the first one's end did not take the second one's place
        run.Cancel();
        Assert.True(secondToken.IsCancellationRequested);
        second.SetResult();
        await next;
        Assert.False(run.IsRunning);
    }

    [Fact]
    public async Task Without_cancel_running_the_old_run_goes_on()
    {
        var run = new SignInRun();
        var firstDone = new TaskCompletionSource();
        CancellationToken firstToken = default;
        var first = run.RunAsync(ct =>
        {
            firstToken = ct;
            return firstDone.Task;
        });
        var second = run.RunAsync(_ => Task.CompletedTask);
        await second;
        Assert.False(firstToken.IsCancellationRequested);
        firstDone.SetResult();
        await first;
    }
}
