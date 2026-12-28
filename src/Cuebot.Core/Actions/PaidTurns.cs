using System.Collections.Concurrent;

namespace Cuebot.Core.Actions;

/// <summary>
/// Whether the viewer who paid for a run still gets something for it that outlives the run, like a spin in line. An
/// accepted turn keeps the price, even when a later step fails. A turn that was refused or taken back returns it.
/// Runs started from inside a run tell the outer one as well. Thread-safe.
/// </summary>
internal sealed class PaidTurns(PaidTurns? outer = null, Action? keepQueuePrice = null)
{
    // A join can finish before the run does. Confirm the price as soon as the place is saved.
    internal Action? KeepQueuePrice { get; } = outer?.KeepQueuePrice + keepQueuePrice;

    private readonly ConcurrentBag<Task> _open = [];
    private int _accepted;
    private volatile bool _refused;

    /// <summary>At least one turn stands: nothing goes back.</summary>
    public bool Keep => Volatile.Read(ref _accepted) > 0;

    /// <summary>There was a turn to pay for, and none is left.</summary>
    public bool Refund => _refused && !Keep;

    public void Accept()
    {
        Interlocked.Increment(ref _accepted);
        outer?.Accept();
    }

    public void Refuse()
    {
        _refused = true;
        outer?.Refuse();
    }

    /// <summary>Accepts a turn that can still be cancelled after the run: <paramref name="until"/> then ends with true.</summary>
    public void Accept(Task<bool> until)
    {
        Accept();
        Open(SettleAsync(until));
    }

    /// <summary>Ends when no accepted turn can be cancelled any more. Never fails.</summary>
    public Task Settled => Task.WhenAll(_open);

    private void Open(Task turn)
    {
        _open.Add(turn);
        outer?.Open(turn);
    }

    private async Task SettleAsync(Task<bool> until)
    {
        if (await until.ConfigureAwait(false)) TakeBack();
    }

    /// <summary>An accepted turn was cancelled before it was used.</summary>
    private void TakeBack()
    {
        _refused = true;
        Interlocked.Decrement(ref _accepted);
        outer?.TakeBack();
    }

    /// <summary>What a receipt is told at the end of the run: whether it counts as started, and as gone well.</summary>
    public (bool Started, bool Ok) End(bool started, bool ok) => Keep ? (true, true) : (started && !_refused, ok);
}
