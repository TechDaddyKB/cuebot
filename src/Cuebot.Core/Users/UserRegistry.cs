using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Users;

/// <summary>A chatter Cuebot has seen on one platform.</summary>
public sealed class UserRecord
{
    public string Platform { get; set; } = "";
    public string UserId { get; set; } = "";
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";
    public DateTimeOffset FirstSeen { get; set; }
    public DateTimeOffset LastSeen { get; set; }
    public long MessageCount { get; set; }
    public ChatRoles Roles { get; set; }

    // Only a chat event in this session can confirm a viewer's permissions.
    internal bool RolesKnown { get; set; }

    /// <summary>True once this account chatted as Cuebot's own bot account (it stays true).</summary>
    public bool IsBotAccount { get; set; }

    // Strings and value types only. A payout can copy a large active list without a JSON round trip.
    internal UserRecord Copy() => (UserRecord)MemberwiseClone();

    /// <summary>Identity within the registry: "platform:userId" (user name when there is no id), lower case.</summary>
    public string Key => KeyOf(Platform, UserId, UserName);

    public static string KeyOf(string platform, string userId, string userName) =>
        CommandStore.UserKey(platform, userId, userName);
}

public sealed class UserSettings
{
    /// <summary>A viewer is present when they chatted within this many minutes.</summary>
    public int PresentMinutes { get; set; } = 10;

    /// <summary>How often the "People in chat (every few minutes)" trigger fires, in minutes (0 turns it off).</summary>
    public int PresentIntervalMinutes { get; set; } = 5;

    /// <summary>Forget who has spoken when a platform reports the stream went live (otherwise only at app start).</summary>
    public bool ResetFirstWordsOnStreamOnline { get; set; } = true;
}

/// <summary>users.json.</summary>
public sealed class UsersFile
{
    public int Version { get; set; } = 1;
    public UserSettings Settings { get; set; } = new();
    public List<UserRecord> Users { get; set; } = [];
}

public static class UserEvents
{
    /// <summary>A user's first chat message since the app started, the stream went live, or first words were reset.</summary>
    public const string FirstWords = "users.firstWords";

    /// <summary>Periodic list of present (recently active) viewers, one event per platform.</summary>
    public const string PresentViewers = "users.presentViewers";
}

/// <summary>
/// Tracks every chatter from the combined chat (users.json): names, first/last seen, message count, roles. Also
/// keeps the first-words cache (in memory) and publishes "users.firstWords" and periodic "users.presentViewers".
/// Subscribes to the bus when constructed; <see cref="IPeriodicService.Tick"/> (driven by the timer service)
/// handles present viewers and batched saving. Thread-safe.
/// </summary>
public sealed class UserRegistry : IPeriodicService, IViewerDataStore, IDisposable
{
    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(15);

    private readonly JsonFile<UsersFile>? _file;
    private readonly UsersFile _data;
    private readonly Dictionary<string, UserRecord> _users = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _spoken = new(StringComparer.OrdinalIgnoreCase);
    private readonly EventBus _bus;
    private readonly TimeProvider _time;
    private readonly IDisposable _subscription;
    private readonly AppLog _log;
    private readonly Func<IEnumerable<IPresentViewersArgs>>? _presentViewersArgs;
    private readonly object _gate = new();
    private DateTimeOffset? _nextPresent;
    private DateTimeOffset _lastSave;
    private bool _dirty;
    private bool _disposed;

    public UserRegistry(AppPaths? paths, EventBus bus, AppLog log, TimeProvider? time = null,
        Func<IEnumerable<IPresentViewersArgs>>? presentViewersArgs = null)
    {
        _bus = bus;
        _log = log;
        _presentViewersArgs = presentViewersArgs;
        _time = time ?? TimeProvider.System;
        if (paths is not null)
        {
            _file = new JsonFile<UsersFile>(paths.File("users.json"), log);
            _data = _file.Value;
        }
        else
        {
            _data = new UsersFile();
        }
        foreach (var user in _data.Users) _users[user.Key] = user;
        _lastSave = _time.GetUtcNow();
        _subscription = bus.Subscribe(Handle);
    }

    /// <summary>Raised after a chat message updates (or creates) a user, with a copy of the record.</summary>
    public event Action<UserRecord>? UserSeen;

    public UserSettings Settings
    {
        get { lock (_gate) return Json.Clone(_data.Settings); }
    }

    public void UpdateSettings(Action<UserSettings> change)
    {
        lock (_gate)
        {
            change(_data.Settings);
            _nextPresent = null;
            MarkDirty();
        }
    }

    public int Count
    {
        get { lock (_gate) return _users.Count; }
    }

    public IReadOnlyList<UserRecord> All()
    {
        lock (_gate) return Json.Clone(_users.Values.ToList());
    }

    public UserRecord? Get(string platform, string userId)
    {
        lock (_gate) return _users.TryGetValue(UserRecord.KeyOf(platform, userId, ""), out var u) ? Json.Clone(u) : null;
    }

    /// <summary>What ranking and paying a viewer needs, without the copy <see cref="Get"/> makes.</summary>
    internal (string UserName, string DisplayName, bool IsBotAccount, ChatRoles Roles)? Names(string platform, string userId)
    {
        lock (_gate)
            return _users.TryGetValue(UserRecord.KeyOf(platform, userId, ""), out var u) ? (u.UserName, u.DisplayName, u.IsBotAccount, u.Roles) : null;
    }

    internal ChatRoles? RolesOf(string platform, string userId) => Names(platform, userId)?.Roles;

    /// <summary>When the user with this <see cref="UserRecord.Key"/> was last seen; null when unknown.</summary>
    internal DateTimeOffset? LastSeen(string key)
    {
        lock (_gate) return _users.TryGetValue(key, out var u) ? u.LastSeen : null;
    }

    /// <summary>Finds by user name or display name on a platform (case-insensitive, leading '@' ignored).</summary>
    public UserRecord? FindByName(string platform, string name)
    {
        name = name.Trim().TrimStart('@');
        lock (_gate)
        {
            var found = _users.Values.FirstOrDefault(u =>
                string.Equals(u.Platform, platform, StringComparison.OrdinalIgnoreCase)
                && (string.Equals(u.UserName, name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(u.DisplayName, name, StringComparison.OrdinalIgnoreCase)));
            return found is null ? null : Json.Clone(found);
        }
    }

    /// <summary>At most two distinct ids, so a watch-time edit can reject a shared display name.</summary>
    internal string[] MatchingIds(string platform, string name)
    {
        lock (_gate)
            return _users.Values.Where(u => u.UserId.Length > 0 && string.Equals(u.Platform, platform, StringComparison.OrdinalIgnoreCase)
                && (string.Equals(u.UserName, name, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(u.DisplayName, name, StringComparison.OrdinalIgnoreCase)))
                .Select(u => u.UserId).Distinct(StringComparer.Ordinal).Take(2).ToArray();
    }

    /// <summary>The current chatter, if the platform reported their role and exact account id.</summary>
    internal UserRecord? CurrentChatter(string platform, string userId)
    {
        var key = UserRecord.KeyOf(platform, userId, "");
        lock (_gate)
            return _spoken.Contains(key) && _users.TryGetValue(key, out var user) && user.UserId == userId && user.RolesKnown
                ? user.Copy() : null;
    }

    /// <summary>True when the user has chatted since the first-words cache was last cleared.</summary>
    public bool HasSpoken(string platform, string userId, string userName = "")
    {
        lock (_gate) return _spoken.Contains(UserRecord.KeyOf(platform, userId, userName));
    }

    /// <summary>Clears the first-words cache for one platform, or all with null / "All". Returns users forgotten.</summary>
    public int ResetFirstWords(string? platform = null)
    {
        lock (_gate)
        {
            if (platform is null || platform.Length == 0 || string.Equals(platform, ChatHub.AllPlatforms, StringComparison.OrdinalIgnoreCase))
            {
                var count = _spoken.Count;
                _spoken.Clear();
                return count;
            }
            var prefix = platform.ToLowerInvariant() + ":";
            return _spoken.RemoveWhere(k => k.StartsWith(prefix, StringComparison.OrdinalIgnoreCase));
        }
    }

    /// <summary>Users who chatted within <paramref name="window"/> (default: the PresentMinutes setting), newest first.</summary>
    public IReadOnlyList<UserRecord> PresentUsers(string? platform = null, TimeSpan? window = null)
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            var age = window ?? TimeSpan.FromMinutes(Math.Max(0, _data.Settings.PresentMinutes));
            var since = age >= now - DateTimeOffset.MinValue ? DateTimeOffset.MinValue : now - age;
            return _users.Values
                .Where(u => u.LastSeen >= since && PlatformMatches(u.Platform, platform))
                .OrderByDescending(u => u.LastSeen)
                .Select(u => u.Copy()).ToArray();
        }
    }

    /// <summary>A random present user, optionally excluding one key (e.g. the user who triggered the action).</summary>
    public UserRecord? RandomPresentUser(string? platform = null, string? excludeKey = null, Random? random = null)
    {
        var candidates = PresentUsers(platform).Where(u => !string.Equals(u.Key, excludeKey, StringComparison.OrdinalIgnoreCase)).ToArray();
        return candidates.Length == 0 ? null : candidates[(random ?? Random.Shared).Next(candidates.Length)];
    }

    /// <summary>Processes bus events: chat messages update users; stream-online activity may reset first words.</summary>
    public void Handle(BotEvent e)
    {
        if (e.Type == ChatHub.MessageEvent) OnMessage(e);
        else if (e.Type == ChatHub.ActivityEvent
                 && string.Equals(e.Args.GetString("kind"), nameof(FeedKind.StreamOnline), StringComparison.OrdinalIgnoreCase))
        {
            bool reset;
            lock (_gate) reset = _data.Settings.ResetFirstWordsOnStreamOnline;
            if (reset) ResetFirstWords(e.Args.GetString("platform"));
        }
    }

    private void OnMessage(BotEvent e)
    {
        var args = e.Args;
        var platform = args.GetString("platform");
        var userId = args.GetString("userId");
        var display = args.GetString("user");
        var userName = args.GetString("userName");
        if (userName.Length == 0) userName = display;
        if (platform.Length == 0 || (userId.Length == 0 && userName.Length == 0)) return;
        if (args.GetBool("isInternal")) return;

        var key = UserRecord.KeyOf(platform, userId, userName);
        var now = _time.GetUtcNow();
        bool first;
        UserRecord copy;
        lock (_gate)
        {
            if (!_users.TryGetValue(key, out var user))
            {
                user = new UserRecord { Platform = platform, UserId = userId, FirstSeen = now };
                _users[key] = user;
                _data.Users.Add(user);
            }
            user.UserName = userName;
            user.DisplayName = args.GetString("displayName") is { Length: > 0 } dn ? dn : display.Length > 0 ? display : userName;
            user.LastSeen = now;
            user.MessageCount++;
            user.Roles = ChatArgs.RolesOf(args);
            // The combined chat fills missing flags with false. Only trust the original event.
            var source = args.GetValueOrDefault(ChatHub.PlatformArgsKey) as IReadOnlyDictionary<string, object?> ?? args;
            user.RolesKnown = source.GetValueOrDefault("isModerator") is bool && source.GetValueOrDefault("isBroadcaster") is bool;
            if (args.GetBool("isBotAccount") || args.GetBool("isBot")) user.IsBotAccount = true;
            first = _spoken.Add(key);
            MarkDirty();
            copy = Json.Clone(user);
        }

        UserSeen?.Invoke(copy);
        if (first)
        {
            var firstArgs = new Dictionary<string, object?>(args, StringComparer.OrdinalIgnoreCase)
            {
                ["firstSeen"] = copy.FirstSeen.ToString("o"),
                ["messageCount"] = copy.MessageCount,
                ["isNewUser"] = copy.MessageCount == 1,
            };
            // Streamer.bot's First Words carries the platform's chat message variables; Cuebot's common ones win.
            if (firstArgs.Remove(ChatHub.PlatformArgsKey, out var platformArgs) && platformArgs is IReadOnlyDictionary<string, object?> source)
                foreach (var (name, value) in source) firstArgs.TryAdd(name, value);
            // Streamer.bot: the first message ever in the channel (a platform may already have said so).
            firstArgs.TryAdd("firstMessage", copy.MessageCount == 1);
            _bus.Publish(new BotEvent(UserEvents.FirstWords, firstArgs));
        }
    }

    void IPeriodicService.Tick(DateTimeOffset now) => Tick(now);

    /// <summary>Publishes present viewers when due and saves batched changes.</summary>
    public void Tick(DateTimeOffset now)
    {
        List<Dictionary<string, object?>> present = [];
        lock (_gate)
        {
            var interval = _data.Settings.PresentIntervalMinutes;
            if (interval <= 0)
            {
                _nextPresent = null;
            }
            else if (_nextPresent is null)
            {
                _nextPresent = now + TimeSpan.FromMinutes(interval);
            }
            else if (now >= _nextPresent)
            {
                _nextPresent = now + TimeSpan.FromMinutes(interval);
                var since = now - TimeSpan.FromMinutes(Math.Max(0, _data.Settings.PresentMinutes));
                foreach (var platform in _users.Values.Where(u => u.LastSeen >= since).GroupBy(u => u.Platform, StringComparer.OrdinalIgnoreCase))
                {
                    var users = platform.OrderByDescending(u => u.LastSeen).ToArray();
                    present.Add(new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                    {
                        ["platform"] = platform.Key,
                        // Streamer.bot's list of users (id, userName, display, role 1-4, isSubscribed).
                        ["users"] = users.Select(PresentUser).ToList(),
                        ["userNames"] = string.Join(", ", users.Select(u => u.DisplayName)),
                        ["userIds"] = string.Join(", ", users.Select(u => u.UserId)),
                        ["count"] = users.Length,
                        ["isLive"] = false,   // Streamer.bot's flag; the platform's IPresentViewersArgs knows the stream state
                    });
                }
            }

            if (_dirty && now - _lastSave >= SaveInterval) SaveLocked(now);
        }
        foreach (var args in present)
        {
            AddPresentViewersArgs(args);
            _bus.Publish(new BotEvent(UserEvents.PresentViewers, args));
        }
    }

    /// <summary>The platform's stream details (Streamer.bot's isLive, title, category...), outside the lock.</summary>
    private void AddPresentViewersArgs(Dictionary<string, object?> args)
    {
        if (_presentViewersArgs is null) return;
        var platform = args["platform"] as string;
        foreach (var source in _presentViewersArgs())
        {
            if (!string.Equals(source.Platform, platform, StringComparison.OrdinalIgnoreCase)) continue;
            try
            {
                source.Add(args);
            }
            catch (Exception ex)
            {
                _log.Debug("Users", $"Could not add the {platform} stream details to Present Viewers: {ex.Message}");
            }
        }
    }

    private static Dictionary<string, object?> PresentUser(UserRecord u) => new(StringComparer.OrdinalIgnoreCase)
    {
        ["id"] = u.UserId,
        ["userName"] = u.UserName,
        ["display"] = u.DisplayName,
        ["role"] = u.Roles.HasFlag(ChatRoles.Broadcaster) ? 4 : u.Roles.HasFlag(ChatRoles.Moderator) ? 3 : u.Roles.HasFlag(ChatRoles.Vip) ? 2 : 1,
        ["isSubscribed"] = u.Roles.HasFlag(ChatRoles.Subscriber),
    };

    /// <summary>
    /// Adds viewers another bot knew, for an import, in one save. Someone who is here already keeps their message count and
    /// gets the oldest "first seen" and the newest "last seen"; names and roles come from who saw them last. Nobody counts as
    /// having spoken, and nothing is raised. Returns what was there (null: nobody), for <see cref="PutBack"/>.
    /// </summary>
    internal IReadOnlyDictionary<string, UserRecord?> Import(IEnumerable<UserRecord> viewers)
    {
        var before = new Dictionary<string, UserRecord?>(StringComparer.OrdinalIgnoreCase);
        lock (_gate)
        {
            foreach (var viewer in viewers)
            {
                if (!_users.TryGetValue(viewer.Key, out var user))
                {
                    before.TryAdd(viewer.Key, null);
                    _users[viewer.Key] = user = viewer.Copy();
                    user.RolesKnown = false;
                    _data.Users.Add(user);
                    continue;
                }
                before.TryAdd(user.Key, user.Copy());
                if (viewer.FirstSeen != default && (user.FirstSeen == default || viewer.FirstSeen < user.FirstSeen)) user.FirstSeen = viewer.FirstSeen;
                user.MessageCount = Math.Max(user.MessageCount, viewer.MessageCount);
                if (viewer.LastSeen <= user.LastSeen) continue;
                user.LastSeen = viewer.LastSeen;
                if (viewer.UserName.Length > 0) (user.UserName, user.DisplayName) = (viewer.UserName, viewer.DisplayName);
                // A file never stands in for what the platform said about somebody in this session.
                if (!user.RolesKnown) user.Roles = viewer.Roles;
            }
            if (before.Count > 0) SaveLocked(_time.GetUtcNow());
        }
        return before;
    }

    /// <summary>The way back from <see cref="Import"/>. Who was forgotten since stays forgotten.</summary>
    internal void PutBack(IReadOnlyDictionary<string, UserRecord?> before)
    {
        lock (_gate)
        {
            _data.Users = [.. _data.Users.Select(u => before.TryGetValue(u.Key, out var old) ? old?.Copy() : u).OfType<UserRecord>()];
            foreach (var key in before.Keys) _users.Remove(key);
            foreach (var user in _data.Users) _users[user.Key] = user;
            SaveLocked(_time.GetUtcNow());
        }
    }

    /// <summary>Writes pending changes to disk now; returns why that failed, or null.</summary>
    internal Exception? TrySave()
    {
        lock (_gate)
            if (_dirty) SaveLocked(_time.GetUtcNow());
        return _file?.TrySave();
    }

    /// <summary>Writes users.json now if anything changed.</summary>
    public void Flush()
    {
        lock (_gate)
        {
            if (_dirty) SaveLocked(_time.GetUtcNow());
        }
        _file?.Flush();
    }

    string IViewerDataStore.Name => "users";

    /// <summary>Being on the list alone (names, message count) is not worth keeping someone for.</summary>
    IEnumerable<ViewerHolding> IViewerDataStore.Holdings(string platform)
    {
        lock (_gate)
            return _users.Values.Where(u => string.Equals(u.Platform, platform, StringComparison.OrdinalIgnoreCase))
                .Select(u => new ViewerHolding(u.UserId, u.UserName, false, u.LastSeen == default ? u.FirstSeen : u.LastSeen) { OtherName = u.DisplayName == u.UserName ? "" : u.DisplayName })
                .ToArray();
    }

    /// <summary>
    /// Names only; "last seen" stays. The platform does not say again whether an absent viewer is still a member or
    /// moderator, so for them that is dropped until their next message.
    /// </summary>
    void IViewerDataStore.Rename(string platform, IReadOnlyDictionary<string, ViewerName> names)
    {
        lock (_gate)
        {
            var stale = _time.GetUtcNow() - TimeSpan.FromDays(ViewerData.YouTubeRetentionDays - YouTube.YouTubeViewerKeeper.LeadDays);
            foreach (var (id, name) in names)
            {
                if (!_users.TryGetValue(UserRecord.KeyOf(platform, id, ""), out var u)) continue;
                u.UserName = name.Replace(u.UserName);
                u.DisplayName = name.Replace(u.DisplayName);
                if (u.LastSeen < stale) u.Roles = ChatRoles.None;
                MarkDirty();
            }
        }
    }

    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        lock (_gate)
        {
            var gone = _users.Where(u => match(new ViewerRef(u.Value.Platform, u.Value.UserId, u.Value.UserName))).ToList();
            if (gone.Count == 0) return 0;
            foreach (var (key, _) in gone)
            {
                _users.Remove(key);
                _spoken.Remove(key);
            }
            _data.Users.RemoveAll(user => !_users.ContainsKey(user.Key));
            SaveLocked(_time.GetUtcNow());
            return gone.Count;
        }
    }

    private void MarkDirty() => _dirty = true;

    private void SaveLocked(DateTimeOffset now)
    {
        _dirty = false;
        _lastSave = now;
        _file?.ScheduleSave();
    }

    private static bool PlatformMatches(string platform, string? filter) =>
        filter is null || filter.Length == 0 || string.Equals(filter, ChatHub.AllPlatforms, StringComparison.OrdinalIgnoreCase)
        || string.Equals(platform, filter, StringComparison.OrdinalIgnoreCase);

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        _subscription.Dispose();
        Flush();
        _file?.Dispose();
    }
}
