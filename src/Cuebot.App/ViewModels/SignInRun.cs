namespace Cuebot.App.ViewModels;

/// <summary>
/// The cancellation of a sign-in: each run gets its own source, which the Cancel button reaches while the run lasts
/// and which is disposed when the run ends (a source with a time limit holds a timer until then).
/// </summary>
internal sealed class SignInRun
{
    private CancellationTokenSource? _current;

    /// <summary>True while a run is going.</summary>
    public bool IsRunning => Volatile.Read(ref _current) is not null;

    /// <summary>
    /// Runs <paramref name="run"/> with a token of its own, cancelled by <see cref="Cancel"/> or after
    /// <paramref name="timeout"/>. With <paramref name="cancelRunning"/>, a run still going is cancelled first.
    /// </summary>
    public async Task RunAsync(Func<CancellationToken, Task> run, TimeSpan? timeout = null, bool cancelRunning = false)
    {
        using var mine = timeout is { } limit ? new CancellationTokenSource(limit) : new CancellationTokenSource();
        var older = Interlocked.Exchange(ref _current, mine);
        if (cancelRunning) Cancel(older);
        try
        {
            await run(mine.Token).ConfigureAwait(true);   // the view models go on on the UI thread
        }
        finally
        {
            // A newer run keeps its own source here.
            Interlocked.CompareExchange(ref _current, null, mine);
        }
    }

    /// <summary>Cancels the run that is going, if any.</summary>
    public void Cancel() => Cancel(Volatile.Read(ref _current));

    private static void Cancel(CancellationTokenSource? source)
    {
        try
        {
            source?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // That run has just ended.
        }
    }
}
