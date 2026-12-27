using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Core.ViewerQueues;

/// <summary>
/// The line of viewers waiting to play along. Closed until the streamer opens it. A viewer has one place, and so has a
/// person with several linked accounts. The line and its settings are in the profile's viewer-queue.json, so they are
/// still there after a restart. Overlay pages get every change as <see cref="Listener"/>. Thread-safe.
/// </summary>
public sealed partial class ViewerQueue : IPeriodicService, IViewerDataStore, IDisposable
{
    /// <summary>The overlay listener the queue is sent on.</summary>
    public const string Listener = "cuebot-queue";

    /// <summary>More never fit, whatever the settings say.</summary>
    public const int MostViewers = 1000;

    /// <summary>As many names as an overlay page gets.</summary>
    public const int MostShown = 100;

    private static readonly TimeSpan LiveNote = TimeSpan.FromMinutes(1);

    private readonly object _gate = new();
    private readonly object _sending = new();
    private readonly JsonFile<ViewerQueueFile>? _file;
    private readonly ViewerQueueFile _data;
    private readonly EventBus _bus;
    private readonly OverlayFeed? _feed;
    private readonly QueueRoles _roles;
    private readonly AccountLinks? _links;
    private readonly IdentityLinks? _people;
    private readonly StreamLiveState? _live;
    private readonly TimeProvider _time;
    private readonly Random _random;
    private readonly StreamStartDetector _streams;
    private readonly IDisposable _subscription;

    /// <param name="paths">Null keeps everything in memory (tests).</param>
    /// <param name="links">Accounts viewers linked themselves.</param>
    /// <param name="people">Accounts the mods say belong together.</param>
    public ViewerQueue(AppPaths? paths, AppLog log, EventBus bus, OverlayFeed? feed = null, QueueRoles? roles = null, AccountLinks? links = null,
        IdentityLinks? people = null, StreamLiveState? live = null, TimeProvider? time = null, Random? random = null)
    {
        _file = paths is null ? null : new JsonFile<ViewerQueueFile>(paths.File("viewer-queue.json"), log);
        _data = _file?.Value ?? new ViewerQueueFile();
        _data.Settings ??= new();
        _data.Viewers = (_data.Viewers ?? []).Where(v => v is { UserId.Length: > 0, Platform.Length: > 0 }).ToList();
        (_bus, _feed, _roles, _links, _people, _live) = (bus, feed, roles ?? new QueueRoles(), links, people, live);
        _time = time ?? TimeProvider.System;
        _random = random ?? Random.Shared;
        // A restart in the middle of a stream is no new stream.
        _streams = new StreamStartDetector(_time, lastLive: _data.LastLive);
        if (_roles.Groups is { } groups) groups.Renamed += OnGroupRenamed;
        if (_roles.Users is { } users) users.UserSeen += OnUserSeen;
        _subscription = bus.Subscribe(OnEvent);
    }

    /// <summary>Raised (on the caller's thread) after any change.</summary>
    public event Action? Changed;

    /// <summary>A copy of the settings.</summary>
    public ViewerQueueSettings Settings
    {
        get { lock (_gate) return Json.Clone(_data.Settings); }
    }

    public void UpdateSettings(Action<ViewerQueueSettings> change)
    {
        lock (_gate)
        {
            change(_data.Settings);
            _data.Settings.Who = string.Join(", ", _roles.Split(_data.Settings.Who ?? ""));
            _data.Settings.MaxSize = Math.Clamp(_data.Settings.MaxSize, 0, MostViewers);
            _file?.ScheduleSave();
        }
        Changed?.Invoke();
    }

    /// <summary>Writes the settings down now, for an import. Returns why that failed, or null.</summary>
    internal Exception? TrySave() => _file?.TrySave();

    /// <summary>The groups the settings and the "take" step can name.</summary>
    public IReadOnlyList<string> Groups => _roles.Choices;

    public bool IsOpen
    {
        get { lock (_gate) return _data.Open; }
    }

    public int Total
    {
        get { lock (_gate) return _data.Viewers.Count; }
    }

    /// <summary>Everybody waiting, the next one first (copies).</summary>
    public IReadOnlyList<QueuedViewer> Viewers
    {
        get { lock (_gate) return _data.Viewers.Select(v => v.Copy()).ToArray(); }
    }

    /// <summary>What overlay pages show: whether it is open, how many wait, and the first names.</summary>
    public JsonObject Snapshot()
    {
        lock (_gate)
            return new JsonObject
            {
                ["open"] = _data.Open,
                ["total"] = _data.Viewers.Count,
                ["viewers"] = new JsonArray([.. _data.Viewers.Take(MostShown).Select(v => (JsonNode)new JsonObject
                {
                    ["id"] = v.Id, ["name"] = v.ShownName, ["platform"] = AccountLinks.DisplayName(v.Platform),
                })]),
            };
    }

    // ---- opening ----

    /// <summary>Opens or closes the queue. False when it already was. Nobody loses their place unless <paramref name="clear"/>.</summary>
    public bool SetOpen(bool open, bool clear = false)
    {
        bool changed;
        int total;
        lock (_gate)
        {
            changed = _data.Open != open;
            if (!changed && (!clear || _data.Viewers.Count == 0)) return false;
            _data.Open = open;
            if (clear) _data.Viewers.Clear();
            total = _data.Viewers.Count;
            Save();
        }
        Tell();
        if (changed)
            _bus.Publish(new BotEvent(open ? ViewerQueueEvents.Opened : ViewerQueueEvents.Closed,
                new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase) { ["queueOpen"] = open, ["queueTotal"] = total }));
        return changed;
    }

    // ---- joining and leaving ----

    /// <summary>
    /// Gives the viewer a place: the last one, behind the other subscribers when those go first, or the first with
    /// <paramref name="front"/>. Somebody who is in already keeps the place they have.
    /// </summary>
    /// <param name="ignoreRules">Let them in when the queue is closed, full or not for them.</param>
    public Task<QueueJoin> JoinAsync(QueuedViewer viewer, bool front = false, bool ignoreRules = false, CancellationToken ct = default) =>
        JoinAsync(viewer, front, ignoreRules, ct, null);

    internal async Task<QueueJoin> JoinAsync(QueuedViewer viewer, bool front, bool ignoreRules, CancellationToken ct, Action? keepPrice)
    {
        if (viewer.UserId.Length == 0 || viewer.Platform.Length == 0) throw new ArgumentException("No viewer given");
        ct.ThrowIfCancellationRequested();
        var who = ignoreRules ? "" : Settings.Who;
        await _roles.LookUpAsync(who, [viewer], ct).ConfigureAwait(false);
        var own = OwnAccounts(viewer);
        var found = AccountsModsFound(viewer);
        Dictionary<string, object?> args;
        QueueJoin result;
        lock (_gate)
        {
            ct.ThrowIfCancellationRequested();
            var line = _data.Viewers;
            var settings = _data.Settings;
            QueueJoin No(QueueJoinOutcome why, int position = 0) => new(why, position, line.Count);

            if (!_data.Open && !ignoreRules) return No(QueueJoinOutcome.Closed);
            var at = line.FindIndex(v => v.Key == viewer.Key);
            if (at < 0 && settings.OnePlacePerPerson) at = line.FindIndex(v => own.Contains(v.Key));
            if (at >= 0) return No(QueueJoinOutcome.AlreadyIn, at + 1);
            // The streamer may have changed the rules while the platform was answering.
            var allowed = !_roles.IsShutOut(viewer)
                && (ignoreRules || _roles.RolesOf(viewer).HasFlag(ChatRoles.Broadcaster) || _roles.IsAny(settings.Who, viewer));
            // Only the mods know these accounts belong together, so the answer must not give it away.
            if (!allowed || settings.OnePlacePerPerson && line.Exists(v => found.Contains(v.Key))) return No(QueueJoinOutcome.NotAllowed);
            var most = settings.MaxSize > 0 && !ignoreRules ? settings.MaxSize : MostViewers;
            if (line.Count >= most) return No(QueueJoinOutcome.Full);

            var entry = viewer.Copy();
            entry.Id = Guid.NewGuid().ToString("N");
            entry.Roles = _roles.RolesOf(viewer);
            entry.Front = front;
            entry.JoinedAt = _time.GetUtcNow();
            at = front ? 0
                : settings.SubscribersFirst && Subscribes(entry) ? line.FindLastIndex(v => v.Front || Subscribes(v)) + 1
                : line.Count;
            line.Insert(at, entry);
            Save();
            if (keepPrice is not null && _file?.TrySave() is { } error)
            {
                line.RemoveAt(at);
                Save(); // replace the failed snapshot before the retry
                throw new IOException("Could not save the place in the viewer queue.", error);
            }
            result = new(QueueJoinOutcome.Joined, at + 1, line.Count);
            args = Args(entry, at + 1, line.Count);
        }
        keepPrice?.Invoke();
        Tell();
        _bus.Publish(new BotEvent(ViewerQueueEvents.Joined, args));
        return result;

        static bool Subscribes(QueuedViewer v) => v.Roles.HasFlag(ChatRoles.Subscriber);
    }

    /// <summary>The place of a viewer or of one of their own linked accounts, from 1; 0 when they are not in the queue.</summary>
    public int PositionOf(QueuedViewer viewer)
    {
        var own = OwnAccounts(viewer);
        lock (_gate) return Find(viewer, own) + 1;
    }

    /// <summary>Takes a viewer out who does not want to wait any more. Returns the place they had, or 0.</summary>
    public int Leave(QueuedViewer viewer)
    {
        var own = OwnAccounts(viewer);
        return TakeOut(line => Find(viewer, own), ViewerQueueEvents.Left, "left")?.Position ?? 0;
    }

    /// <summary>Takes one place out of the queue without playing (<see cref="QueuedViewer.Id"/>). False when it is gone already.</summary>
    public bool Remove(string id) => TakeOut(line => line.FindIndex(v => v.Id == id), ViewerQueueEvents.Left, "removed") is not null;

    // ---- whose turn it is ----

    /// <summary>
    /// Takes somebody to play: the first or a random one, of everybody or of the groups in <paramref name="who"/>. When
    /// nobody waiting is in them, the pick is of everybody, unless <paramref name="strict"/>. Null when there is nobody.
    /// </summary>
    public async Task<QueueTurn?> TakeAsync(QueuePick pick = QueuePick.First, string who = "", bool strict = false, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        var candidates = Viewers;
        await _roles.LookUpAsync(who, candidates, ct, firstOnly: pick == QueuePick.First).ConfigureAwait(false);
        var places = candidates.Select(v => v.Id).ToHashSet(StringComparer.Ordinal);
        return TakeOut(line =>
        {
            ct.ThrowIfCancellationRequested();
            // A pending pick must not cross a clear, even when new viewers joined during the lookup.
            var waiting = Enumerable.Range(0, line.Count).Where(i => places.Contains(line[i].Id));
            var able = waiting.Where(i => _roles.IsAny(who, line[i])).ToArray();
            if (able.Length == 0 && !strict) able = [.. waiting];
            return able.Length == 0 ? -1 : able[pick == QueuePick.Random ? _random.Next(able.Length) : 0];
        }, ViewerQueueEvents.Taken);
    }

    /// <summary>Takes this one to play. Null when the place is gone already.</summary>
    public QueueTurn? Take(string id) => TakeOut(line => line.FindIndex(v => v.Id == id), ViewerQueueEvents.Taken);

    private QueueTurn? TakeOut(Func<List<QueuedViewer>, int> choose, string type, string? reason = null)
    {
        QueueTurn turn;
        lock (_gate)
        {
            var at = choose(_data.Viewers);
            if (at < 0) return null;
            var viewer = _data.Viewers[at];
            _data.Viewers.RemoveAt(at);
            Save();
            turn = new(viewer, at + 1, _data.Viewers.Count);
        }
        Tell();
        var args = Args(turn.Viewer, turn.Position, turn.Total);
        if (reason is not null) args["queueReason"] = reason;
        _bus.Publish(new BotEvent(type, args));
        return turn;
    }

    // ---- order ----

    /// <summary>Moves a place. Returns the new one, from 1, or 0 when it is gone already.</summary>
    public int Move(string id, QueueMove move)
    {
        int to;
        lock (_gate)
        {
            var line = _data.Viewers;
            var at = line.FindIndex(v => v.Id == id);
            if (at < 0) return 0;
            to = move switch
            {
                QueueMove.Up => Math.Max(0, at - 1),
                QueueMove.Down => Math.Min(line.Count - 1, at + 1),
                QueueMove.Front => 0,
                _ => line.Count - 1,
            };
            if (to == at) return at + 1;
            var viewer = line[at];
            line.RemoveAt(at);
            line.Insert(to, viewer);
            Save();
        }
        Tell();
        return to + 1;
    }

    /// <summary>The place in the queue of a viewer or one of their own linked accounts, to move or take it.</summary>
    public string? IdOf(QueuedViewer viewer)
    {
        var own = OwnAccounts(viewer);
        lock (_gate) return Find(viewer, own) is >= 0 and var at ? _data.Viewers[at].Id : null;
    }

    /// <summary>Somebody waiting by chat name; null when nobody or more than one has it.</summary>
    internal QueuedViewer? FindByName(string platform, string name)
    {
        lock (_gate)
            return _data.Viewers.Where(v => (platform.Length == 0 || v.Platform == UserVariables.NormalizePlatform(platform))
                    && (string.Equals(v.UserName, name, StringComparison.OrdinalIgnoreCase) || string.Equals(v.DisplayName, name, StringComparison.OrdinalIgnoreCase)))
                .Take(2).ToArray() is [var one] ? one.Copy() : null;
    }

    /// <summary>Sends everybody away. Returns how many waited. It starts no "left" trigger.</summary>
    public int Clear()
    {
        int count;
        lock (_gate)
        {
            count = _data.Viewers.Count;
            if (count == 0) return 0;
            _data.Viewers.Clear();
            Save();
        }
        Tell();
        return count;
    }

    // ---- helpers ----

    /// <summary>What a step or a trigger says about somebody in the queue. All of it is plain text.</summary>
    internal static Dictionary<string, object?> Args(QueuedViewer viewer, int position, int total)
    {
        var input = viewer.Input ?? "";
        var args = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["platform"] = AccountLinks.DisplayName(viewer.Platform), ["user"] = viewer.ShownName, ["userName"] = viewer.UserName, ["userId"] = viewer.UserId,
            ["isBroadcaster"] = viewer.Roles.HasFlag(ChatRoles.Broadcaster), ["isModerator"] = viewer.Roles.HasFlag(ChatRoles.Moderator),
            ["isVip"] = viewer.Roles.HasFlag(ChatRoles.Vip), ["isSubscriber"] = viewer.Roles.HasFlag(ChatRoles.Subscriber),
            ["queuePosition"] = position, ["queueTotal"] = total, ["queueInput"] = input, ["rawInput"] = input,
        };
        var words = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < words.Length; i++) args["input" + ChatArgs.Invariant(i)] = words[i];
        return args;
    }

    private int Find(QueuedViewer viewer, HashSet<string> own) =>
        _data.Viewers.FindIndex(v => v.Key == viewer.Key) is >= 0 and var at ? at : _data.Viewers.FindIndex(v => own.Contains(v.Key));

    private HashSet<string> OwnAccounts(QueuedViewer v) =>
        (_links?.ForAccess(v.Platform, v.UserId) ?? []).Select(a => ViewerMove.Key(a.Platform, a.UserId)).ToHashSet(StringComparer.Ordinal);

    private HashSet<string> AccountsModsFound(QueuedViewer v) =>
        (_people is { Enabled: true } ? _people.LinkedAccounts(v.Platform, v.UserId, v.UserName) : []).Select(a => ViewerMove.Key(a.Platform, a.UserId))
            .ToHashSet(StringComparer.Ordinal);

    private void OnEvent(BotEvent e)
    {
        if (e.Type == ChatHub.UserBannedEvent)
        {
            var (platform, id) = (e.Args.GetString("platform"), e.Args.GetString("userId"));
            if (id.Length > 0) TakeOut(line => line.FindIndex(v => v.Key == ViewerMove.Key(platform, id)), ViewerQueueEvents.Left, "banned");
        }
        else if (e.Type == ChatHub.ActivityEvent && !e.Args.GetBool("isTest") && _streams.IsNewStream(e) && Settings.ClearOnStreamStart)
        {
            Clear();
        }
    }

    /// <summary>Notes that the stream is running while that decides whether the queue is emptied after a restart.</summary>
    public void Tick(DateTimeOffset now)
    {
        lock (_gate)
        {
            if (!_data.Settings.ClearOnStreamStart || _data.Viewers.Count == 0 || now - _data.LastLive < LiveNote) return;
        }
        if (_live?.IsLive() != true) return;
        lock (_gate)
        {
            _data.LastLive = now;
            _file?.ScheduleSave();
        }
    }

    private void OnGroupRenamed(string old, string name)
    {
        lock (_gate)
        {
            var names = _roles.Split(_data.Settings.Who);
            if (string.Equals(_data.Settings.Who, old, StringComparison.OrdinalIgnoreCase)) names = [old];
            if (!names.Contains(old, StringComparer.OrdinalIgnoreCase)) return;
            _data.Settings.Who = string.Join(", ", names.Select(n => string.Equals(n, old, StringComparison.OrdinalIgnoreCase) ? name : n));
            _file?.ScheduleSave();
        }
        Changed?.Invoke();
    }

    private void Save() => _file?.ScheduleSave();

    /// <summary>Tells the pages and the app. One at a time, so the last thing a page hears is how the queue is now.</summary>
    private void Tell()
    {
        lock (_sending) _feed?.Publish(OverlayMessage.Event(Listener, Snapshot()));
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (_roles.Groups is { } groups) groups.Renamed -= OnGroupRenamed;
        if (_roles.Users is { } users) users.UserSeen -= OnUserSeen;
        _subscription.Dispose();
        _file?.Dispose();
    }
}

/// <summary>Somebody who was taken out of the queue.</summary>
/// <param name="Position">The place they had, from 1.</param>
/// <param name="Total">How many still wait.</param>
public sealed record QueueTurn(QueuedViewer Viewer, int Position, int Total);
