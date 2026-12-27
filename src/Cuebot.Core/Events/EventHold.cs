using Cuebot.Core.Logging;

namespace Cuebot.Core.Events;

/// <summary>
/// While an import or its undo writes, events wait here in their order and actions pause before their next step, so
/// nobody earns points and nothing starts from half an import. The log reports how many events exceeded the limit.
/// </summary>
internal sealed class EventHold(AppLog log, Action<BotEvent> deliver)
{
    /// <summary>Far more than the busiest chat sends while an import writes.</summary>
    internal const int Most = 10_000;

    internal TimeSpan LongestHandler { get; init; } = TimeSpan.FromSeconds(5);

    private readonly Lock _gate = new();
    private readonly Queue<BotEvent> _waiting = new();
    private volatile TaskCompletionSource? _released;
    private volatile bool _keeps;
    private int _holders, _running;
    private bool _draining;
    private long _dropped;

    /// <summary>Actions and timers have to wait.</summary>
    public bool IsOn => _released is not null;

    public Task ReleasedAsync(CancellationToken ct) => _released is { } released ? released.Task.WaitAsync(ct) : Task.CompletedTask;

    /// <summary>Notes that an event is being handled; false when it has to wait instead.</summary>
    public bool Enter(BotEvent e)
    {
        Interlocked.Increment(ref _running);   // before the look, so a hold that starts now waits for this event
        if (!_keeps || !Keep(e)) return true;
        Leave();
        return false;
    }

    public void Leave() => Interlocked.Decrement(ref _running);

    private bool Keep(BotEvent e)
    {
        lock (_gate)
        {
            if (!_keeps) return false;
            if (_waiting.Count < Most) _waiting.Enqueue(e);
            else _dropped++;
            return true;
        }
    }

    /// <summary>Starts a hold, and returns once the events that were being handled are done.</summary>
    public async Task<IDisposable> StartAsync()
    {
        lock (_gate)
        {
            _holders++;
            _released ??= new(TaskCreationOptions.RunContinuationsAsynchronously);
            _keeps = true;
        }
        Interlocked.MemoryBarrier();
        var started = Environment.TickCount64;
        // A stuck handler must neither block forever nor run across a balance change.
        while (Volatile.Read(ref _running) > 0)
        {
            if (Environment.TickCount64 - started >= LongestHandler.TotalMilliseconds)
            {
                Release();
                throw new Transfer.ImportFailedException("Cuebot is still handling an event. Wait a moment and try again. Nothing was changed.", true, new InvalidOperationException());
            }
            await Task.Delay(5).ConfigureAwait(false);
        }
        return new Holder(this);
    }

    private void Release()
    {
        TaskCompletionSource? released;
        lock (_gate)
        {
            if (--_holders > 0) return;
            (released, _released) = (_released, null);
        }
        released?.SetResult();
        lock (_gate)
        {
            if (_draining) return;
            _draining = true;
        }
        while (true)
        {
            BotEvent? next;
            long dropped;
            lock (_gate)
            {
                if (_holders > 0)
                {
                    _draining = false;
                    return;   // the next hold keeps the rest
                }
                (dropped, _dropped) = (_waiting.Count == 0 ? _dropped : 0, _waiting.Count == 0 ? 0 : _dropped);
                if (!_waiting.TryDequeue(out next)) _keeps = _draining = false;
                else Interlocked.Increment(ref _running);   // a new hold must wait for replay, too
            }
            if (dropped > 0) log.Warn("Events", $"{dropped} events came while an import was writing and were too many to keep");
            if (next is null) return;
            try { deliver(next); }
            finally { Leave(); }
        }
    }

    private sealed class Holder(EventHold hold) : IDisposable
    {
        private EventHold? _hold = hold;
        public void Dispose() => Interlocked.Exchange(ref _hold, null)?.Release();
    }
}
