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
/// A <see cref="CoalescedChanges"/> for a list that its source reports changes to only coarsely (any save, any status
/// change): it counts a change only when the summary of the list differs from the last one.
/// </summary>
public abstract class SummarizedChanges : CoalescedChanges
{
    private readonly Func<string> _summarize;
    private readonly Lock _gate = new();
    private string _summary;

    /// <param name="summarize">The parts of the list the companion apps show, as text. Called on the source's thread.</param>
    protected SummarizedChanges(Func<string> summarize)
    {
        _summarize = summarize;
        _summary = Summarize();
    }

    /// <summary>Counts a change when the summary differs from the last one.</summary>
    protected void Check()
    {
        var summary = Summarize();
        lock (_gate)
        {
            if (summary == _summary) return;
            _summary = summary;
        }
        Bump();
    }

    private string Summarize()
    {
        try
        {
            return _summarize();
        }
        catch (Exception ex) when (ex is ApiException or InvalidOperationException)
        {
            return "";   // unavailable for now: an empty list
        }
    }
}

/// <summary>
/// Counts changes to what <c>GET /api/v1/decks</c> returns (decks added, removed, renamed, turned on or off, resized):
/// "decks.changed" on <c>/api/v1/events</c>. Edits inside a deck do not count; its own event stream shows those.
/// </summary>
public sealed class DeckListChanges : SummarizedChanges
{
    public DeckListChanges(ServerServices services) : base(() => Summary(services.Decks))
    {
        if (services.Decks is { } decks) decks.Changed += Check;
    }

    private static string Summary(Cuebot.Core.Decks.DeckService? decks) => decks is null ? "" : string.Join('\n', decks.Decks.Select(d =>
        $"{d.Id}\t{d.Name}\t{d.Enabled}\t{d.Rows}\t{d.Columns}\t{d.Pages.Count}"));
}

/// <summary>
/// Counts changes to the actions <c>GET /api/v1/actions</c> lists (added, removed, renamed, moved to another group,
/// turned on or off): "actions.changed" on <c>/api/v1/events</c>. Edits to an action's steps or triggers do not count.
/// </summary>
public sealed class ActionListChanges : SummarizedChanges
{
    public ActionListChanges(ServerServices services) : base(() => Summary(services.Profile))
    {
        services.Profile.Changed += Check;
    }

    private static string Summary(Cuebot.Core.Actions.ProfileService profile) => string.Join('\n', profile.Snapshot.Actions.Select(a =>
        $"{a.Id}\t{a.Name}\t{a.Group}\t{a.Enabled}"));
}

/// <summary>
/// Counts changes to the profiles <c>GET /api/v1/profiles</c> lists (added, renamed, recoloured, deleted):
/// "profiles.changed" on <c>/api/v1/events</c>.
/// </summary>
public sealed class ProfileListChanges : SummarizedChanges
{
    public ProfileListChanges(ServerServices services) : base(() => Summary(services.Profiles))
    {
        if (services.Profiles is { } profiles) profiles.ProfilesChanged += Check;
    }

    private static string Summary(Cuebot.Core.Profiles.ProfileSwitcher? profiles) => profiles is null ? "" : string.Join('\n', profiles.Profiles.Select(p =>
        $"{p.Id}\t{p.Name}\t{p.Color}"));
}

/// <summary>
/// Counts changes to the approval queue <c>GET /api/v1/portal/changes</c> returns (a mod's change or a Cuebot request
/// waiting, answered or expired): "approvals.changed" on <c>/api/v1/events</c>.
/// </summary>
public sealed class ApprovalChanges : SummarizedChanges
{
    public ApprovalChanges(ServerServices services) : base(() => services.Approvals?.Pending().ToJsonString() ?? "")
    {
        if (services.Approvals is { } approvals) approvals.Changed += Check;
    }
}

/// <summary>
/// Counts changes to what the companion Chat tab can do (<c>GET /api/v1/chat/capabilities</c>, and the platforms
/// <c>GET /api/v1/chat</c> can send to): a platform connected or disconnected, or a bot account signed in or out.
/// "chat.capabilitiesChanged" on <c>/api/v1/events</c>.
/// </summary>
public sealed class ChatCapabilityChanges : SummarizedChanges
{
    /// <param name="summarize">What the Chat tab can do, as text (<see cref="ApiOperations"/> builds it).</param>
    public ChatCapabilityChanges(ServerServices services, Func<string> summarize) : base(summarize)
    {
        foreach (var connection in services.Connections) connection.StatusChanged += Check;
    }
}
