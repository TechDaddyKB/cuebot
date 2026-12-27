using Cuebot.Core.Actions;
using Cuebot.Core.Chat.Emotes;
using Cuebot.Core.Chat.Moderation;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;

namespace Cuebot.Core.Chat.AutoModeration;

/// <summary>What auto-moderation needs from the rest of Cuebot. Everything is optional; the functions are asked when needed.</summary>
public sealed record AutoModParts
{
    public GroupStore? Groups { get; init; }
    public AccountLinks? Links { get; init; }
    public UserRegistry? Users { get; init; }
    public ViewerStatusCache? Status { get; init; }
    public WatchTimeService? WatchTime { get; init; }
    public AccountStandings? Standings { get; init; }
    public IEnumerable<IAccountAgeSource>? Ages { get; init; }
    public StreamLiveState? Live { get; init; }
    public Func<bool>? Switching { get; init; }
    public ProfileService? Profile { get; init; }
    public Func<EmoteService?>? Emotes { get; init; }
    public Func<ModerationService?>? Moderation { get; init; }
    public Func<ChatHub?>? Chat { get; init; }
    public Func<ActionEngine?>? Engine { get; init; }
}

/// <summary>
/// Automatic chat moderation with strikes. Off by default. It is asked by the <see cref="EventBus"/> before a chat message
/// goes out: a message a rule applies to reaches nothing in Cuebot, no command, no points, no speech, no overlay. The check
/// itself uses only what is in memory. What happens on the platform (deleting, timeouts, a chat message) runs afterwards
/// in the background. Thread-safe.
/// </summary>
public sealed partial class AutoModService : IPeriodicService, IViewerDataStore, IDisposable
{
    public const string SettingsFile = "auto-moderation.json";
    public const string DataFile = "auto-moderation-data.json";
    private const string LogSource = "Auto-moderation";
    private const string ChatEventEnd = ".chatMessage";
    private const string ApprovedEvent = "twitch.automodMessageUpdated";
    private const int MaxDecisions = 5000;
    private static readonly TimeSpan DecisionTime = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan SaveInterval = TimeSpan.FromSeconds(5);

    /// <summary>The platforms whose chat is moderated, by the start of their event names.</summary>
    private static readonly Dictionary<string, string> PlatformNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ["twitch"] = "Twitch", ["youtube"] = "YouTube", ["kick"] = "Kick", ["rumble"] = "Rumble",
    };

    public static IReadOnlyList<string> Platforms { get; } = [.. PlatformNames.Values];

    private readonly JsonFile<AutoModSettings>? _settingsFile;
    private readonly JsonFile<AutoModData>? _dataFile;
    private readonly EventBus _bus;
    private readonly AppLog _log;
    private readonly AutoModParts _parts;
    private volatile AutoModFacts _facts;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private readonly Dictionary<string, (Lazy<AutoModHit?> Hit, DateTimeOffset At)> _decisions = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _approved = new(StringComparer.Ordinal);
    private volatile AutoModRules _rules;
    private DateTimeOffset _saved, _trimmed;
    private volatile bool _disposed;

    /// <param name="paths">Null keeps everything in memory (tests).</param>
    public AutoModService(AppPaths? paths, EventBus bus, AppLog log, AutoModParts? parts = null, TimeProvider? time = null)
    {
        (_bus, _log, _parts, _time) = (bus, log, parts ?? new(), time ?? TimeProvider.System);
        _settingsFile = paths is null ? null : new(paths.File(SettingsFile), log);
        _dataFile = paths is null ? null : new(paths.File(DataFile), log);
        var settings = Json.Clone(_settingsFile?.Value ?? new());
        settings.Normalize();
        _rules = new(settings);
        _facts = NewFacts();
        Load(_dataFile?.Value ?? new());
        // Recovery compares the saved counts before deciding what to restore. A reset here would erase that evidence.
        if (settings.ResetStrikesAtStart && (paths is null ||
            !File.Exists(paths.File(ImportJournal.RunningName)) && !File.Exists(paths.File(ViewerImportFiles.MovingName)))) ResetAllStrikes();
        if (_parts.Groups is not null) _parts.Groups.Renamed += OnGroupRenamed;
        if (_parts.Links is not null) _parts.Links.Changed += OnLinksChanged;
        Connect();
    }

    /// <summary>Raised when the settings, the log or the strikes changed. Often, and on any thread.</summary>
    public event Action? Changed;

    public AutoModMode Mode => _rules.Settings.Mode;

    /// <summary>A copy of the settings.</summary>
    public AutoModSettings Settings => Json.Clone(_rules.Settings);

    /// <summary>Changes the rules; the mode stays what it is.</summary>
    public void UpdateSettings(Action<AutoModSettings> change) => Update(s =>
    {
        var (mode, watched) = (s.Mode, s.HasWatched);
        change(s);
        (s.Mode, s.HasWatched) = (mode, watched);
    });

    /// <summary>
    /// Changes the mode. Before it can be on for the first time it has to have been in
    /// <see cref="AutoModMode.WatchOnly"/>: asked for "on" too early it goes there instead.
    /// </summary>
    /// <returns>The mode it has now.</returns>
    public AutoModMode SetMode(AutoModMode mode)
    {
        Update(s =>
        {
            s.Mode = mode == AutoModMode.On && !s.HasWatched ? AutoModMode.WatchOnly : mode;
            s.HasWatched |= s.Mode == AutoModMode.WatchOnly;
        });
        return Mode;
    }

    /// <summary>Takes over a whole setup from elsewhere, in <see cref="AutoModMode.WatchOnly"/> whatever it says.</summary>
    public void Import(AutoModSettings settings) => Replace(_ => Imported(settings));

    internal Exception? TrySaveSettings() => _settingsFile?.TrySave();

    internal void ExchangeSettings(Action<AutoModSettings> check, AutoModSettings settings, bool restoring) => Replace(current =>
    {
        check(current);
        return restoring ? settings : Imported(settings);
    });

    private static AutoModSettings Imported(AutoModSettings settings)
    {
        var copy = Json.Clone(settings);
        (copy.Mode, copy.HasWatched) = (AutoModMode.WatchOnly, true);
        copy.Normalize();
        foreach (var (_, rule) in copy.Rules())
            if (rule.Action == AutoModAction.Ban) rule.Action = AutoModAction.HideOnly;
        foreach (var level in copy.Strikes)
            if (level.Action == AutoModAction.Ban) level.Action = AutoModAction.HideOnly;
        return copy;
    }

    private void Update(Action<AutoModSettings> change) => Replace(s =>
    {
        change(s);
        return s;
    });

    private AutoModFacts NewFacts() => new(_parts.Groups, _parts.Status, _parts.WatchTime, _parts.Standings, _parts.Ages, _parts.Emotes, _log, _time);

    private void Replace(Func<AutoModSettings, AutoModSettings> change)
    {
        CancellationTokenSource? previous = null;
        lock (_gate)
        {
            var settings = change(Json.Clone(_rules.Settings));
            settings.Normalize();
            if (settings.Mode != Mode)
            {
                previous = _stopping;
                _stopping = new();
                _facts = NewFacts();
                _decisions.Clear();
            }
            _rules = new(settings);
            if (_settingsFile is not null)
            {
                CopyTo(settings, _settingsFile.Value);
                _settingsFile.ScheduleSave();
            }
            Connect();
        }
        previous?.Cancel();
        Changed?.Invoke();
    }

    /// <summary>The file keeps its object; only what is in it changes.</summary>
    private static void CopyTo(AutoModSettings from, AutoModSettings to)
    {
        foreach (var property in typeof(AutoModSettings).GetProperties())
            if (property.CanWrite) property.SetValue(to, property.GetValue(from));
    }

    /// <summary>While it is off nothing at all is in the way of an event.</summary>
    private void Connect() => _bus.Allows = Mode == AutoModMode.Off || _disposed ? null : Allows;

    // ---- the check ----

    private bool Allows(BotEvent e)
    {
        if (e.Type.Equals(ApprovedEvent, StringComparison.OrdinalIgnoreCase))
        {
            if (e.Args.GetString("status").Equals("approved", StringComparison.OrdinalIgnoreCase)) Approve(e.Args.GetString("messageId"));
            return true;
        }
        if (!e.Type.EndsWith(ChatEventEnd, StringComparison.OrdinalIgnoreCase)) return true;
        var rules = _rules;
        if (rules.Settings.Mode == AutoModMode.Off || _disposed) return true;
        var a = e.Args;
        var id = a.GetString("messageId");
        if (!PlatformNames.TryGetValue(e.Type[..^ChatEventEnd.Length], out var platform))
            return !IsCopyOfBlocked(rules, a.GetString("platform"), id);   // another service passing the chat on
        if (AlwaysPasses(a)) return true;
        var name = a.GetString("userName") is { Length: > 0 } login ? login : a.GetString("user");
        if (_parts.Standings?.IsKnownBot(name) == true) return true;
        var message = new AutoModMessage(platform, a.GetString("userId"), name, a.GetString("message"), a)
        {
            MessageId = id,
            DeleteBefore = platform == "Twitch" ? e.MessageSentAt?.AddHours(6) : null,
            ChannelId = a.GetString("liveChatId") is { Length: > 0 } chat ? chat : null,
            IsShared = a.GetBool("isSharedChat"),
        };
        var facts = _facts;
        var decision = new Lazy<AutoModHit?>(() => Decide(rules, facts, message));
        var first = true;
        if (id.Length > 0)
        {
            lock (_gate)
            {
                if (_rules != rules) return true;
                var key = platform + "|" + id;
                if (_decisions.TryGetValue(key, out var made)) (decision, first) = (made.Hit, false);
                else
                {
                    if (_decisions.Count >= MaxDecisions) TrimDecisions();
                    _decisions[key] = (decision, _time.GetUtcNow());
                }
            }
        }
        if (decision.Value is not { } hit) return true;
        if (_rules != rules || _disposed) return true;
        if (first && !Act(rules, message, hit)) return true;
        return rules.Settings.Mode != AutoModMode.On;
    }

    /// <summary>The streamer, moderators, Cuebot itself, tests, and everything that was paid for.</summary>
    private static bool AlwaysPasses(IReadOnlyDictionary<string, object?> a) =>
        a.GetBool("isBroadcaster") || a.GetBool("isModerator") || a.GetBool("isInternal") || a.GetBool("isBot") || a.GetBool("isBotAccount")
        || a.GetBool("isKnownBot") || a.GetBool("isPowerUp") || a.GetBool("isTest") || a.GetBool("isRant") || a.GetString("bits") is { Length: > 0 } bits && bits != "0";

    private AutoModHit? Decide(AutoModRules rules, AutoModFacts facts, AutoModMessage message)
    {
        if (message.Text.Length == 0 || rules.Check(message, facts) is not { } hit) return null;
        lock (_gate)
            if (message.Platform == "Twitch" && _approved.ContainsKey(message.MessageId)) return null;   // a moderator let it through
        return _parts.Moderation?.Invoke()?.WhyProtected(message.Platform, message.UserId, message.UserName) is null ? hit : null;
    }

    private bool IsCopyOfBlocked(AutoModRules rules, string platform, string id)
    {
        if (id.Length == 0 || rules.Settings.Mode != AutoModMode.On || !PlatformNames.TryGetValue(platform, out var name)) return false;
        Lazy<AutoModHit?>? hit;
        lock (_gate) hit = _decisions.TryGetValue(name + "|" + id, out var made) ? made.Hit : null;
        return hit?.Value is not null;
    }

    /// <summary>A moderator allowed a message Twitch had held back, so it is not for Cuebot to block.</summary>
    private void Approve(string messageId)
    {
        if (messageId.Length == 0) return;
        lock (_gate) _approved[messageId] = _time.GetUtcNow();
    }

    private void TrimDecisions()
    {
        var before = _time.GetUtcNow() - DecisionTime;
        foreach (var key in _decisions.Where(d => d.Value.At < before).Select(d => d.Key).ToArray()) _decisions.Remove(key);
        if (_decisions.Count < MaxDecisions) return;
        foreach (var key in _decisions.OrderBy(d => d.Value.At).Take(MaxDecisions / 5).Select(d => d.Key).ToArray()) _decisions.Remove(key);
    }

    /// <summary>What the rules say to a text, whoever wrote it, for the page's "try a message". Changes nothing.</summary>
    public IReadOnlyList<AutoModTrial> Try(string text, string platform = "Twitch") =>
        _rules.Hits(new AutoModMessage(platform, "", "", text, new Dictionary<string, object?>()), new TrialFacts(_facts))
            .Select(h => new AutoModTrial(h.RuleId, h.Reason, h.Matched, h.Rule.Action, h.Rule.TimeoutSeconds, h.Rule.Strike)).ToArray();

    private sealed class TrialFacts(AutoModFacts facts) : IAutoModFacts
    {
        public IReadOnlyList<(int Start, int Length)> Emotes(AutoModMessage message) => facts.Emotes(message);
        public bool MayBeIn(IReadOnlyList<string> groups, AutoModMessage message) => false;
        public TimeSpan? AccountAge(AutoModMessage message) => null;
        public bool? Follows(AutoModMessage message) => null;
        public long? WatchedMinutes(AutoModMessage message) => null;
        public int TimesWritten(AutoModMessage message, string text, TimeSpan within) => 1;
        public bool HasPermit(AutoModMessage message, int links) => false;
    }

    // ---- what each platform can tell ----

    public bool KnowsAccountAge(string platform) => _facts.KnowsAccountAge(platform);
    public bool KnowsFollowers(string platform) => _facts.KnowsFollowers(platform);
    public bool KnowsWatchTime => _facts.KnowsWatchTime;

    /// <summary>Lets a person post links for a while. By id, or by name when the id is not known.</summary>
    public void Permit(string platform, string userId, string userName, TimeSpan duration, int links = 1) =>
        _facts.AddPermit(platform.Trim(), userId.Trim(), userName.Trim().TrimStart('@'),
            TimeSpan.FromSeconds(Math.Clamp(duration.TotalSeconds, 1, 86_400)), Math.Clamp(links, 1, 100));

    void IPeriodicService.Tick(DateTimeOffset now) => Tick();

    /// <summary>Looks up what the rules wanted to know, removes what is too old, and saves.</summary>
    public void Tick()
    {
        if (_disposed) return;
        if (Mode == AutoModMode.On) _ = LookingUp();
        var now = _time.GetUtcNow();
        lock (_gate)
        {
            if (now - _trimmed >= TimeSpan.FromMinutes(1) || now < _trimmed)
            {
                _trimmed = now;
                TrimData(now);
                TrimDecisions();
                foreach (var id in _approved.Where(a => now - a.Value > DecisionTime).Select(a => a.Key).ToArray()) _approved.Remove(id);
            }
            if (_dirty && (now - _saved >= SaveInterval || now < _saved)) Save(now);
        }
    }

    /// <summary>Waits for what is being looked up (tests).</summary>
    internal Task LookingUp()
    {
        lock (_gate) return Mode == AutoModMode.On && !_disposed ? _facts.LookUp(_stopping.Token) : Task.CompletedTask;
    }

    private void OnGroupRenamed(string old, string now)
    {
        if (!_rules.Settings.Rules().Any(r => r.Rule.Exempt.Contains(old, StringComparer.OrdinalIgnoreCase))) return;
        Update(s =>
        {
            foreach (var (_, rule) in s.Rules())
                rule.Exempt = rule.Exempt.Select(g => g.Equals(old, StringComparison.OrdinalIgnoreCase) ? now : g).ToList();
        });
    }

    private void OnLinksChanged()
    {
        lock (_gate) _linked = null;
    }

    public void Flush()
    {
        lock (_gate)
            if (_dirty) Save(_time.GetUtcNow());
        _settingsFile?.Flush();
        _dataFile?.Flush();
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _bus.Allows = null;
        if (_parts.Groups is not null) _parts.Groups.Renamed -= OnGroupRenamed;
        if (_parts.Links is not null) _parts.Links.Changed -= OnLinksChanged;
        _stopping.Cancel();
        lock (_gate)
            if (_dirty) Save(_time.GetUtcNow());
        _settingsFile?.Dispose();
        _dataFile?.Dispose();
    }
}

/// <summary>A rule that applies to a text typed on the page.</summary>
public sealed record AutoModTrial(string Rule, string Reason, string Matched, AutoModAction Action, int TimeoutSeconds, bool Strike);
