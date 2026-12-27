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
    internal Chat.ChatMessage? ChatSource { get; init; }

    // Optional delivery receipts, never copied into action arguments or replayed.
    // A wheel dispatches its pinned prize separately, even if the same action listens for all results.
    internal Guid? ReservedAction { get; init; }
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
public sealed class EventBus(AppLog log)
{
    private readonly object _gate = new();
    private Action<BotEvent>[] _handlers = [];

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

    public void Publish(BotEvent e)
    {
        var outer = t_handling;
        if (outer is not null && !ReferenceEquals(outer, e)) e.Origin ??= outer;
        t_handling = e.Origin ?? e;
        try
        {
            foreach (var handler in _handlers)
            {
                try { handler(e); }
                catch (Exception ex) { log.Error("Events", $"Handler failed for {e.Type}", ex); }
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
