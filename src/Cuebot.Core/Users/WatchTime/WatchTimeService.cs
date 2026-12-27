using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Users.WatchTime;

/// <summary>
/// Counts how long viewers watch, in whole minutes, and says who is a regular. Off by default. Every full minute, each
/// person who is watching a live platform gets one, however many of their linked accounts are there. It is an estimate:
/// see <see cref="WatchTimePresence"/> for who counts as watching. Minutes are kept per account and added up over the
/// linked ones, so linking and unlinking never loses or doubles any. Missed minutes are never made up for.
/// Driven by the timer service (<see cref="IPeriodicService"/>). Thread-safe.
/// </summary>
public sealed partial class WatchTimeService : IPeriodicService, IViewerDataStore, IDisposable
{
    private const string ListEventEnd = ".presentViewers";
    private const long MaxMinutes = 1_000_000_000;
    private static readonly TimeSpan Minute = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan LongestStep = TimeSpan.FromMinutes(2);

    /// <summary>Which account of a person on several platforms gets the minute.</summary>
    private static readonly string[] PlatformOrder = ["twitch", "kick", "rumble", "youtube"];

    private readonly JsonFile<WatchTimeSettings>? _file;
    private readonly WatchTimeSettings _settings;
    private readonly WatchTimeStore _store;
    private readonly WatchTimePresence _presence = new();
    private readonly WatchTimeClock _clock;
    private readonly UserRegistry? _users;
    private readonly AccountLinks? _links;
    private readonly GroupStore? _groups;
    private readonly StreamLiveState _live;
    private readonly Lazy<Dictionary<string, IViewerListSource>> _lists;
    private readonly Func<Func<string, bool>>? _bots;
    private readonly EventBus _bus;
    private readonly AppLog _log;
    private readonly TimeProvider _time;
    private readonly IDisposable _subscription;
    private readonly object _gate;
    private Dictionary<string, WatchingAccount[]>? _linked;   // account → its person's accounts; null = read again
    private TimeSpan _elapsed;                               // of the minute being counted
    private bool _counting;
    private volatile bool _disposed;

    /// <param name="paths">Null keeps everything in memory (tests).</param>
    /// <param name="lists">The platforms that know who is in chat; asked on first use.</param>
    /// <param name="bots">Gives the test for a chat bot's name; asked once per count.</param>
    public WatchTimeService(AppPaths? paths, EventBus bus, AppLog log, UserRegistry? users = null, AccountLinks? links = null,
        GroupStore? groups = null, StreamLiveState? live = null, Func<IEnumerable<IViewerListSource>>? lists = null,
        Func<Func<string, bool>>? bots = null, TimeProvider? time = null)
    {
        _file = paths is null ? null : new JsonFile<WatchTimeSettings>(paths.File("watch-time.json"), log);
        _settings = _file?.Value ?? new WatchTimeSettings();
        _settings.IgnoredUsers ??= [];
        _settings.IgnoredGroups ??= [];
        _store = new WatchTimeStore(paths, log);
        _gate = _store.Gate;
        _time = time ?? TimeProvider.System;
        _clock = new WatchTimeClock(_time);
        (_bus, _log, _users, _links, _groups, _bots) = (bus, log, users, links, groups, bots);
        _live = live ?? new StreamLiveState();
        _lists = new(() => (lists?.Invoke() ?? []).ToDictionary(s => UserVariables.NormalizePlatform(s.Platform), StringComparer.Ordinal));
        if (users is not null) users.UserSeen += OnChat;
        if (links is not null) links.Changed += OnLinksChanged;
        _subscription = bus.Subscribe(OnEvent);
    }

    /// <summary>Raised when settings or minutes changed by anything but the counting itself.</summary>
    public event Action? Changed;

    /// <summary>A copy of the settings.</summary>
    public WatchTimeSettings Settings
    {
        get { lock (_gate) return Json.Clone(_settings); }
    }

    public void UpdateSettings(Action<WatchTimeSettings> change)
    {
        lock (_gate)
        {
            change(_settings);
            _settings.ChatMinutes = Math.Clamp(_settings.ChatMinutes, 1, 1440);
            _settings.RegularHours = Math.Clamp(_settings.RegularHours, 0, 1_000_000);
            _file?.ScheduleSave();
        }
        Changed?.Invoke();
    }

    /// <summary>Whether a list of viewers is coming from the platform now (otherwise people have to chat to count).</summary>
    public bool HasViewerList(string platform)
    {
        platform = UserVariables.NormalizePlatform(platform);
        lock (_gate) return _presence.HasList(platform, IntervalOf(platform), _clock.Now);
    }

    /// <summary>Whether Cuebot asks the platform who is in chat, so that people who only watch count there.</summary>
    public bool AsksForViewerList(string platform) => IntervalOf(UserVariables.NormalizePlatform(platform)) is not null;

    void IPeriodicService.Tick(DateTimeOffset now) => Tick();

    /// <summary>Moves time on, and gives everybody who is watching their minute when one is full.</summary>
    public void Tick()
    {
        List<BotEvent> regulars = [];
        lock (_gate)
        {
            if (_disposed) return;
            if (_settings.Enabled) Count(regulars);
            else if (_counting)
            {
                _counting = false;
                _elapsed = TimeSpan.Zero;
                _presence.Clear();
            }
            _store.SaveSoon();
        }
        foreach (var e in regulars) _bus.Publish(e);
    }

    // ---- counting, under _gate ----

    private void Count(List<BotEvent> regulars)
    {
        var step = _clock.Step();
        if (!_counting)
        {
            _counting = true;
            _elapsed = TimeSpan.Zero;
            Seed();
            return;
        }
        if (step > LongestStep)   // the computer slept: nobody knows who watched
        {
            _elapsed = TimeSpan.Zero;
            return;
        }
        // The minute waits while nothing is live, so a short reconnect costs nobody anything.
        if (!_settings.CountOffline && !_live.IsLive()) return;
        _elapsed += step;
        if (_elapsed < Minute) return;
        _elapsed -= Minute;
        if (_elapsed > Minute) _elapsed = TimeSpan.Zero;
        GiveMinute(regulars);
        _presence.Trim(_clock.Now - TimeSpan.FromMinutes(Math.Max(_settings.ChatMinutes, 60)));
    }

    private void GiveMinute(List<BotEvent> regulars)
    {
        var now = _time.GetUtcNow();
        var chatTime = TimeSpan.FromMinutes(_settings.ChatMinutes);
        var leftOut = LeftOut();
        var done = new HashSet<string>(StringComparer.Ordinal);
        var platforms = _presence.Platforms.OrderBy(p => Array.IndexOf(PlatformOrder, p) is >= 0 and var i ? i : PlatformOrder.Length)
            .ThenBy(p => p, StringComparer.Ordinal).Select(p => (Name: p, Live: _live.IsLive([p]))).ToArray();
        // Live platforms first: somebody watching one of them is not offline.
        foreach (var platform in platforms.Where(p => p.Live).Concat(_settings.CountOffline ? platforms.Where(p => !p.Live) : []).ToArray())
        {
            foreach (var who in _presence.Watching(platform.Name, IntervalOf(platform.Name), _clock.Now, chatTime))
            {
                var accounts = Accounts(who);
                if (!done.Add(accounts[0].Key) || accounts.Any(leftOut)) continue;
                var entry = _store.Get(who.Key) ?? new WatchTimeEntry(who.Platform, who.UserId, who.UserName, 0, now);
                if (!platform.Live)
                {
                    _store.Put(entry with { UserName = who.UserName, OfflineMinutes = entry.OfflineMinutes + 1, Updated = now });
                    continue;
                }
                _store.Put(entry with { UserName = who.UserName, Minutes = entry.Minutes + 1, Updated = now });
                var minutes = Sum(accounts);
                if (IsRegular(minutes) && !IsRegular(minutes - 1)) regulars.Add(BecameRegular(who, accounts));
            }
        }
    }

    /// <summary>People who chatted just before counting began are watching too.</summary>
    private void Seed()
    {
        var now = _time.GetUtcNow();
        foreach (var user in _users?.PresentUsers(null, TimeSpan.FromMinutes(_settings.ChatMinutes)) ?? [])
            if (now - user.LastSeen is { } ago && ago >= TimeSpan.Zero && user.UserId.Length > 0)
                _presence.Chatted(new(UserVariables.NormalizePlatform(user.Platform), user.UserId, NameOf(user)), _clock.Now - ago);
    }

    private TimeSpan? IntervalOf(string platform) => _lists.Value.GetValueOrDefault(platform)?.Interval;

    private void OnChat(UserRecord user)
    {
        if (user.UserId.Length == 0) return;
        lock (_gate)
            if (_counting) _presence.Chatted(new(UserVariables.NormalizePlatform(user.Platform), user.UserId, NameOf(user)), _clock.Now);
    }

    private void OnEvent(BotEvent e)
    {
        if (!e.Type.EndsWith(ListEventEnd, StringComparison.OrdinalIgnoreCase) || e.Args.GetBool("isTest")
            || e.Args.GetValueOrDefault("users") is not IEnumerable<IReadOnlyDictionary<string, object?>> users) return;
        var platform = e.Type[..^ListEventEnd.Length].ToLowerInvariant();
        lock (_gate)
        {
            if (!_counting || !_lists.Value.TryGetValue(platform, out var source)) return;
            _presence.Listed(platform, users.Select(u => new WatchingAccount(platform, u.GetString("id"),
                u.GetString("userName") is { Length: > 0 } name ? name : u.GetString("display"))).Where(w => w.UserId.Length > 0), _clock.Now, source.Limit);
        }
    }

    // ---- people, under _gate ----

    /// <summary>The accounts of the person behind this one, always in the same order.</summary>
    private WatchingAccount[] Accounts(WatchingAccount account)
    {
        _linked ??= (_links?.Groups ?? []).Select(g => g.Accounts.Select(a => new WatchingAccount(a.Platform, a.UserId, a.UserName)).ToArray())
            .SelectMany(g => g.Select(a => (a.Key, Group: g))).DistinctBy(x => x.Key).ToDictionary(x => x.Key, x => x.Group, StringComparer.Ordinal);
        return _linked.GetValueOrDefault(account.Key) ?? [account];
    }

    private long Sum(WatchingAccount[] accounts) => accounts.Sum(a => _store.Get(a.Key)?.Minutes ?? 0);

    private bool IsRegular(long minutes) => _settings.RegularHours > 0 && minutes >= _settings.RegularHours * 60L;

    /// <summary>The test for accounts that do not count: named, in a left-out group, a bot, or the streamer.</summary>
    private Func<WatchingAccount, bool> LeftOut()
    {
        var names = _settings.IgnoredUsers.Select(CleanName).Where(n => n.Length > 0).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var members = _settings.IgnoredGroups.SelectMany(g => _groups?.UsersIn(g) ?? []).ToArray();
        var ids = members.Where(m => m.UserId.Length > 0).Select(m => ViewerMove.Key(m.Platform, m.UserId))
            .Concat(_lists.Value.SelectMany(l => l.Value.OwnUserIds.Where(id => id.Length > 0).Select(id => ViewerMove.Key(l.Key, id))))
            .ToHashSet(StringComparer.Ordinal);
        var memberNames = members.Where(m => m.UserId.Length == 0).Select(m => ViewerMove.Key(m.Platform, CleanName(m.UserName))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var isBot = _settings.IgnoreBots ? _bots?.Invoke() : null;
        return account =>
        {
            var user = _users?.Names(account.Platform, account.UserId);
            return ids.Contains(account.Key) || user?.Roles.HasFlag(ChatRoles.Broadcaster) == true
                || _settings.IgnoreBots && user?.IsBotAccount == true
                || Named(account.UserName) || Named(_store.Get(account.Key)?.UserName) || Named(user?.UserName) || Named(user?.DisplayName);

            bool Named(string? name)
            {
                if (string.IsNullOrWhiteSpace(name)) return false;
                name = CleanName(name);
                return names.Contains(name) || isBot?.Invoke(name) == true
                    || memberNames.Count > 0 && memberNames.Contains(ViewerMove.Key(account.Platform, name));
            }
        };
    }

    private BotEvent BecameRegular(WatchingAccount who, WatchingAccount[] accounts)
    {
        var standing = Standing(who, accounts);
        var args = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["platform"] = AccountLinks.DisplayName(who.Platform),
            ["user"] = standing.UserName,
            ["userName"] = who.UserName,
            ["userId"] = who.UserId,
            ["regularHours"] = _settings.RegularHours,
        };
        WatchTimeText.Store(args, standing);
        _log.Info("Users", $"{standing.UserName} is now a regular ({WatchTimeText.Readable(standing.Minutes)} watched)");
        return new BotEvent(WatchTimeEvents.BecameRegular, args);
    }

    private WatchTimeStanding Standing(WatchingAccount who, WatchingAccount[] accounts)
    {
        var minutes = Sum(accounts);
        var name = _users?.Names(who.Platform, who.UserId)?.DisplayName is { Length: > 0 } display ? display
            : who.UserName.Length > 0 ? who.UserName : _store.Get(who.Key)?.UserName ?? "";
        return new(who.Platform, who.UserId, name, minutes, accounts.Sum(a => _store.Get(a.Key)?.OfflineMinutes ?? 0), IsRegular(minutes),
            _settings.RegularHours > 0 ? Math.Max(0, _settings.RegularHours * 60L - minutes) : 0);
    }

    private void OnLinksChanged()
    {
        lock (_gate) _linked = null;
    }

    private static string NameOf(UserRecord user) => user.UserName.Length > 0 ? user.UserName : user.DisplayName;

    private static string CleanName(string name) => name.Trim().TrimStart('@');

    /// <summary>Writes what was counted, now.</summary>
    public void Flush()
    {
        _store.Save();
        _file?.Flush();
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
        }
        _subscription.Dispose();
        if (_users is not null) _users.UserSeen -= OnChat;
        if (_links is not null) _links.Changed -= OnLinksChanged;
        _store.Dispose();
        _file?.Dispose();
    }
}
