namespace Cuebot.Server.Api;

/// <summary>
/// A revision that goes up with every change, and an event that fires at most once per <see cref="Interval"/> with the
/// latest one, so companion apps fetch a list again once per burst of changes instead of once per change.
/// </summary>
public abstract class CoalescedChanges
{
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);

    private readonly Timer _timer;
    private long _revision;
    private int _pending;

    protected CoalescedChanges() => _timer = new Timer(_ => Flush());

    /// <summary>Goes up by one for every change.</summary>
    public long Revision => Interlocked.Read(ref _revision);

    /// <summary>The revision after a burst of changes; raised on a timer thread.</summary>
    public event Action<long>? Changed;

    protected void Bump()
    {
        Interlocked.Increment(ref _revision);
        if (Interlocked.Exchange(ref _pending, 1) == 0) _timer.Change(Interval, Timeout.InfiniteTimeSpan);
    }

    private void Flush()
    {
        Interlocked.Exchange(ref _pending, 0);
        Changed?.Invoke(Revision);
    }
}

/// <summary>
/// Counts changes to what <c>GET /api/v1/dashboard</c> returns (the activity feed, stream totals, subathon timers and
/// goals, top spenders, connections): "dashboard.changed" on <c>/api/v1/events</c>.
/// </summary>
public sealed class DashboardChanges : CoalescedChanges
{
    public DashboardChanges(ServerServices services)
    {
        if (services.SessionData is { } session) session.Changed += Bump;
        if (services.Chat is { } chat) chat.FeedItemAdded += _ => Bump();
        foreach (var connection in services.Connections) connection.StatusChanged += Bump;
    }
}

/// <summary>
/// Counts changes to what <c>GET /api/v1/decks</c> returns (decks added, removed, renamed, turned on or off, resized):
/// "decks.changed" on <c>/api/v1/events</c>. Edits inside a deck do not count; its own event stream shows those.
/// </summary>
public sealed class DeckListChanges : CoalescedChanges
{
    private readonly Cuebot.Core.Decks.DeckService? _decks;
    private readonly object _gate = new();
    private string _summary;

    public DeckListChanges(ServerServices services)
    {
        _decks = services.Decks;
        _summary = Summary();
        if (_decks is not null) _decks.Changed += OnChanged;
    }

    private void OnChanged()
    {
        var summary = Summary();
        lock (_gate)
        {
            if (summary == _summary) return;
            _summary = summary;
        }
        Bump();
    }

    private string Summary() => _decks is null ? "" : string.Join('\n', _decks.Decks.Select(d =>
        $"{d.Id}\t{d.Name}\t{d.Enabled}\t{d.Rows}\t{d.Columns}\t{d.Pages.Count}"));
}
