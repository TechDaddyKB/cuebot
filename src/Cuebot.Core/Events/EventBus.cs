using Cuebot.Core.Logging;

namespace Cuebot.Core.Events;

/// <summary>Something that happened on a platform (a chat message, a follow, an OBS scene change...).</summary>
public sealed class BotEvent
{
    public BotEvent(string type, IReadOnlyDictionary<string, object?>? args = null)
    {
        Type = type;
        Args = args is null
            ? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, object?>(args, StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>The same event with its arguments read through <paramref name="args"/> (explaining a trigger).</summary>
    internal BotEvent(BotEvent original, IReadOnlyDictionary<string, object?> args)
    {
        Type = original.Type;
        Args = args;
        Time = original.Time;
    }

    /// <summary>Namespaced event type, e.g. "twitch.chatMessage" or "obs.sceneChanged".</summary>
    public string Type { get; }

    public IReadOnlyDictionary<string, object?> Args { get; }

    public DateTimeOffset Time { get; } = DateTimeOffset.Now;
    /// <summary>The platform's timestamp, when available. Kept out of action arguments.</summary>
    public DateTimeOffset? MessageSentAt { get; init; }
    internal Chat.ChatMessage? ChatSource { get; init; }

    // Optional delivery receipts, never copied into action arguments or replayed.
    // A wheel dispatches its pinned prize separately, even if the same action listens for all results.
    internal Guid? ReservedAction { get; init; }
    internal Action? KeepQueuePrice { get; set; }
    internal Action<Guid>? RunSelected { get; set; }
    internal string? FailureReply { get; init; }
    internal Task<bool>? Reply { get; set; }

    /// <summary>
    /// The event this one was published for, while that was being handled: "chat.message" for a platform's chat message,
    /// "command.triggered" for both. Null for events that came from outside, or from work started by an event.
    /// </summary>
    public BotEvent? Origin { get; internal set; }
}

/// <summary>In-process publish/subscribe hub. Handlers run synchronously and must not block.</summary>
public sealed class EventBus
{
    private readonly AppLog _log;
    private readonly object _gate = new();
    private Action<BotEvent>[] _handlers = [];
    private readonly EventHold _hold;

    public EventBus(AppLog log)
    {
        _log = log;
        _hold = new EventHold(log, Deliver);
    }

    /// <summary>An import or undo is writing: see <see cref="EventHold"/>.</summary>
    internal bool IsHeld => _hold.IsOn;
    internal Task<IDisposable> HoldAsync() => _hold.StartAsync();
    internal Task WhileHeldAsync(CancellationToken ct) => _hold.ReleasedAsync(ct);

    public IDisposable Subscribe(Action<BotEvent> handler)
    {
        lock (_gate) _handlers = [.. _handlers, handler];
        return new Subscription(() =>
        {
            lock (_gate) _handlers = _handlers.Where(h => h != handler).ToArray();
        });
    }

    /// <summary>The event being handled on this thread, or the one that led to it (so origins never form chains).</summary>
    [ThreadStatic] private static BotEvent? t_handling;

    private volatile Func<BotEvent, bool>? _allows;
    private long _allowsFailed;

    /// <summary>
    /// Auto-moderation: asked before an event goes out; false keeps it back. Null (the default) lets everything through,
    /// and so does a check that fails: chat is never lost to a mistake in it.
    /// </summary>
    internal Func<BotEvent, bool>? Allows
    {
        get => _allows;
        set => _allows = value;
    }

    /// <summary>While a filter is present, derive chat events only from messages that passed it.</summary>
    public bool FiltersChat => _allows is not null;

    private bool IsAllowed(BotEvent e)
    {
        if (_allows is not { } allows) return true;
        try { return allows(e); }
        catch (Exception ex)
        {
            var last = Interlocked.Read(ref _allowsFailed);
            var now = Environment.TickCount64;
            if ((last == 0 || now - last >= 60_000) && Interlocked.CompareExchange(ref _allowsFailed, Math.Max(1, now), last) == last)
                _log.Error("Events", $"The check of {e.Type} failed, so it was let through", ex);
            return true;
        }
    }

    public void Publish(BotEvent e) => TryPublish(e);

    /// <summary>As <see cref="Publish"/>. False when auto-moderation kept the event back, so nobody got it.</summary>
    public bool TryPublish(BotEvent e)
    {
        if (!IsAllowed(e)) return false;
        // An event published by a handler belongs to the one being handled. Somebody waits for the runs of the other kind.
        if (t_handling is not null || e.RunSelected is not null) Deliver(e);
        else if (_hold.Enter(e))
        {
            try { Deliver(e); }
            finally { _hold.Leave(); }
        }
        return true;
    }

    private void Deliver(BotEvent e)
    {
        var outer = t_handling;
        if (outer is not null && !ReferenceEquals(outer, e)) e.Origin ??= outer;
        t_handling = e.Origin ?? e;
        try
        {
            foreach (var handler in _handlers)
            {
                try { handler(e); }
                catch (Exception ex) { _log.Error("Events", $"Handler failed for {e.Type}", ex); }
            }
        }
        finally
        {
            t_handling = outer;
        }
    }

    private sealed class Subscription(Action dispose) : IDisposable
    {
        private Action? _dispose = dispose;
        public void Dispose() => Interlocked.Exchange(ref _dispose, null)?.Invoke();
    }
}
