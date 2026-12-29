using System.Globalization;
using System.Text.Json.Serialization;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Points;

/// <summary>One loyalty currency: its name, the user variable holding balances, earning rules and multipliers.</summary>
public class PointsCurrency
{
    /// <summary>Earning on/off (balances and sub-actions keep working when off).</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>Currency name (plural), e.g. "points", "cookies". Unique; sub-actions pick a currency by this name.</summary>
    public string Name { get; set; } = "points";

    /// <summary>Singular name, used for an amount of exactly 1.</summary>
    public string SingularName { get; set; } = "point";

    /// <summary>Optional symbol written before amounts instead of the name (e.g. "🍪"); empty by default.</summary>
    public string Symbol { get; set; } = "";

    /// <summary>User variable holding each viewer's balance (unique per currency); variable sub-actions can read and change it.</summary>
    public string VariableName { get; set; } = "points";

    /// <summary>Only pay for presence and chat while a platform reports the stream as live.</summary>
    public bool OnlyWhileLive { get; set; } = true;

    /// <summary>Paid to every present viewer each <see cref="PresentIntervalMinutes"/> (0 = off).</summary>
    public long PresentAmount { get; set; } = 1;

    public int PresentIntervalMinutes { get; set; } = 1;

    /// <summary>Paid for a chat message, at most once per <see cref="MessageCooldownSeconds"/> per viewer (0 = off).</summary>
    public long MessageAmount { get; set; } = 1;

    public int MessageCooldownSeconds { get; set; } = 60;

    public long FollowBonus { get; set; } = 10;
    public long SubscriptionBonus { get; set; } = 100;

    /// <summary>Paid to the gifter per gifted subscription.</summary>
    public long GiftBonusPerSub { get; set; } = 50;

    /// <summary>Paid to the raiding broadcaster.</summary>
    public long RaidBonus { get; set; }

    /// <summary>Highest balance anyone can earn to (0 = no cap). Set/Add sub-actions are capped too.</summary>
    public long MaxBalance { get; set; }

    /// <summary>Balances that fire the "Points threshold reached" trigger when crossed upwards.</summary>
    public List<long> Thresholds { get; set; } = [];

    /// <summary>User names that never earn automatically and are left off leaderboards and ranks.</summary>
    public List<string> IgnoredUsers { get; set; } = [];

    /// <summary>Leave the broadcaster's own accounts off leaderboards and ranks (they still keep their balance).</summary>
    public bool HideBroadcaster { get; set; } = true;

    /// <summary>Leave chat bots off leaderboards and ranks: Cuebot's own bot account and every name in <see cref="KnownBots"/>.</summary>
    public bool HideBots { get; set; } = true;

    /// <summary>Common chat bots' user names, hidden from leaderboards while <see cref="HideBots"/> is on. Editable.</summary>
    public List<string> KnownBots { get; set; } = [.. DefaultKnownBots];

    /// <summary>The bots a new currency starts with in <see cref="KnownBots"/>.</summary>
    public static readonly string[] DefaultKnownBots =
    [
        "StreamElements", "Nightbot", "Moobot", "Streamlabs", "Fossabot", "Sery_Bot", "Wizebot", "SoundAlerts",
        "BotRix", "BotRixOficial", "Kicklet", "PokemonCommunityGame", "StreamStickers",
    ];

    /// <summary>A currency nobody earns yet: every amount and bonus is 0. Its variable is named after it when it is added.</summary>
    public static PointsCurrency Blank(string name) => new()
    {
        Name = name, SingularName = "", VariableName = "", PresentAmount = 0, MessageAmount = 0,
        FollowBonus = 0, SubscriptionBonus = 0, GiftBonusPerSub = 0, RaidBonus = 0,
    };

    // ---- multipliers (automatic earning only: presence, chat and bonuses) ----

    /// <summary>Subscribers (tier 1, or a subscriber whose tier is not known).</summary>
    public decimal SubscriberMultiplier { get; set; } = 1;

    public decimal Tier2Multiplier { get; set; } = 1;
    public decimal Tier3Multiplier { get; set; } = 1;
    public decimal VipMultiplier { get; set; } = 1;

    /// <summary>Moderators and the broadcaster.</summary>
    public decimal ModeratorMultiplier { get; set; } = 1;

    /// <summary>User group name → multiplier (groups from the Users &amp; Groups page).</summary>
    public Dictionary<string, decimal> GroupMultipliers { get; set; } = [];

    /// <summary>"platform:userId" → a per-user multiplier, applied on top of the role/group one.</summary>
    public Dictionary<string, decimal> UserMultipliers { get; set; } = [];

    // ---- options that are off, and not in the file, until they are used ----

    /// <summary>
    /// Named ranks, lowest amount first. A viewer has the highest one their balance reaches, up and down; null when the
    /// currency has none. Names and amounts are unique.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<PointsRank>? Ranks { get; set; }

    /// <summary>
    /// Group → extra points with every payout for watching. Only the highest one that applies is added, after the
    /// multipliers. A group is a user group's name or @Followers, @Subscribers, @Subscribers T2+, @Subscribers T3, @VIPs,
    /// @Moderators or @Regulars (<see cref="BuiltInGroups"/>; the broadcaster counts as a moderator).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, long>? GroupExtras { get; set; }

    /// <summary>Watching pays viewers who chatted within this many minutes; 0 = the Users page's own time.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ActiveMinutes { get; set; }

    /// <summary>Everyone back to zero on a schedule; null = never.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public PointsReset? Reset { get; set; }

    /// <summary>User groups whose members never earn automatically and are left off leaderboards and ranks; null = none.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? IgnoredGroups { get; set; }

    /// <summary>Set on a currency that came from another bot, so a later import finds it under any name.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ImportedPoints? Imported { get; set; }
}

/// <summary>Where an imported currency came from.</summary>
/// <param name="Id">Made from its id in the other bot, and the same in every import.</param>
/// <param name="Code">The word its old text codes use ("coins" in $usercoins), lower case; may be empty.</param>
public sealed record ImportedPoints(Guid Id, string Code);

/// <summary>
/// points.json. The root object is the default currency, so version-1 files (one currency, no Version field) load
/// as the default currency unchanged, with every balance (the same user variable) kept; <see cref="Currencies"/>
/// holds the additional currencies.
/// </summary>
public sealed class PointsSettings : PointsCurrency
{
    /// <summary>2 = multiple currencies and multipliers. Version 1 files have the same root shape and need no conversion.</summary>
    public int Version { get; set; } = 2;

    /// <summary>Additional currencies (besides the default one at the root).</summary>
    public List<PointsCurrency> Currencies { get; set; } = [];
}

/// <summary>
/// One leaderboard row. On a combined board a viewer's linked accounts are one row: <see cref="Platform"/>,
/// <see cref="UserId"/> and <see cref="UserName"/> are the account holding most of it and <see cref="Platforms"/> lists them all.
/// </summary>
public sealed record PointsEntry(int Rank, string Platform, string UserId, string UserName, long Points, string Platforms = "");

/// <summary>One linked account's share of a wallet.</summary>
public sealed record PointsShare(string Platform, string UserId, string UserName, long Points);

public sealed record PointsChange(string Platform, string UserId, string UserName, long OldPoints, long NewPoints, string Reason,
    string Currency = "");

public static class PointsEvents
{
    public const string ThresholdCrossed = "points.thresholdCrossed";
    public const string RankUp = "points.rankUp";
    public const string RankDown = "points.rankDown";
}

/// <summary>
/// First-class loyalty currencies on top of <see cref="UserVariables"/>: each balance is the persisted user variable
/// named by the currency's <see cref="PointsCurrency.VariableName"/> (default currency: "points"), so the generic
/// variable sub-actions see the same numbers. Earns from chat (with cooldown), presence while live (ticked by the timer
/// service, using the <see cref="UserRegistry"/>'s present viewers) and follow/sub/gift/raid bonuses (recognized through
/// the platform modules' <see cref="IChatEventAdapter"/>s, which carry the user id); automatic earnings are multiplied
/// by <see cref="Multiplier"/>. Live state comes from chat.activity StreamOnline/StreamOffline, plus each platform's
/// <see cref="IStreamLiveStatus"/> (checked every tick) so a stream that was already live when Cuebot started still counts.
/// <para>
/// Every method taking a <c>currency</c> accepts a currency's name, variable name or singular name; null or empty is
/// the default currency, so callers that predate multiple currencies keep working unchanged.
/// Thread-safe: every balance change runs under one lock.
/// </para>
/// </summary>
public sealed partial class PointsService : IPeriodicService, IViewerDataStore, ICommandRanks, IDisposable
{
    private readonly UserVariables _vars;
    private readonly JsonFile<PointsSettings>? _file;
    private readonly PointsSettings _settings;
    private readonly EventBus _bus;
    private readonly AppLog _log;
    private readonly UserRegistry? _users;
    private readonly GroupStore? _groups;
    private readonly AccountLinks? _links;
    private readonly IReadOnlyList<IChatEventAdapter> _adapters;
    private readonly TimeProvider _time;
    private readonly IDisposable _subscription;
    private readonly object _gate = new();
    private readonly HashSet<string> _live = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _lastMessagePay = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, DateTimeOffset> _nextPresentPay = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, int> _tiers = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<IEnumerable<IStreamLiveStatus>>? _liveSourcesFactory;
    private IStreamLiveStatus[]? _liveSources;
    private readonly Dictionary<string, bool> _sourceLive = new(StringComparer.OrdinalIgnoreCase);

    public PointsService(UserVariables vars, JsonFile<PointsSettings>? settings, EventBus bus, AppLog log,
        UserRegistry? users = null, IEnumerable<IChatEventAdapter>? adapters = null, TimeProvider? time = null, GroupStore? groups = null,
        Func<IEnumerable<IStreamLiveStatus>>? liveSources = null, AccountLinks? links = null,
        Func<ViewerStatusCache?>? status = null, WatchTimeService? watch = null)
    {
        _watch = watch;
        _links = links;
        _status = status;
        _liveSourcesFactory = liveSources;
        _vars = vars;
        _file = settings;
        _settings = settings?.Value ?? new PointsSettings();
        _bus = bus;
        _log = log;
        _users = users;
        _groups = groups;
        _adapters = adapters?.ToArray() ?? [];
        _time = time ?? TimeProvider.System;
        Normalize(_settings);
        LoadPermission();
        _subscription = bus.Subscribe(Handle);
    }

    /// <summary>Raised after any balance change (on the thread that made it).</summary>
    public event Action<PointsChange>? Changed;

    /// <summary>Raised after currencies are added, removed or renamed.</summary>
    public event Action? CurrenciesChanged;

    /// <summary>A copy of everything (the default currency at the root, the others in Currencies).</summary>
    public PointsSettings Settings
    {
        get { lock (_gate) return Json.Clone(_settings); }
    }

    /// <summary>
    /// Changes the settings (the root is the default currency). A change leaving two currencies with the same name or
    /// variable is rejected and nothing changes.
    /// </summary>
    /// <exception cref="InvalidOperationException">Duplicate currency name or variable.</exception>
    public void UpdateSettings(Action<PointsSettings> change) => UpdateSettings(change, confirmReset: false);

    private void UpdateSettings(Action<PointsSettings> change, bool confirmReset)
    {
        bool renamed;
        lock (_gate)
        {
            var before = Identity(_settings);
            var copy = Json.Clone(_settings);
            change(copy);
            Normalize(copy);
            Validate(copy);
            foreach (var variable in _vars.Locked(() => _vars.Bets.Select(b => b.Variable).Distinct().ToArray()))
                if (Find(variable) is { } current && !All(copy).Any(c =>
                    c.VariableName == variable && c.Name == current.Name && c.MaxBalance == current.MaxBalance))
                    throw new InvalidOperationException("Cancel the open chat game before changing this currency or its highest balance.");
            // Only ScheduleReset can approve a new schedule or a different balance variable.
            if (!confirmReset)
                foreach (var c in All(copy))
                    if (c.Reset is { Confirmed: true } reset && !All(_settings).Any(old =>
                        old.VariableName == c.VariableName && Json.Same(old.Reset, reset))) reset.Confirmed = false;
            foreach (var p in typeof(PointsSettings).GetProperties())
            {
                if (p.CanWrite) p.SetValue(_settings, p.GetValue(copy));
            }
            _nextPresentPay.Clear();
            _file?.ScheduleSave();
            renamed = before != Identity(_settings);
        }
        if (renamed) CurrenciesChanged?.Invoke();
    }

    /// <summary>Changes one currency (null = the default).</summary>
    /// <exception cref="InvalidOperationException">Unknown currency, or a duplicate name or variable.</exception>
    public void UpdateCurrency(string? currency, Action<PointsCurrency> change)
    {
        string key;
        lock (_gate) key = Resolve(currency).VariableName;
        UpdateSettings(s => change(All(s).First(c => string.Equals(c.VariableName, key, StringComparison.OrdinalIgnoreCase))));
    }

    /// <summary>Adds a currency (earning rules start at the defaults). Returns a copy.</summary>
    /// <exception cref="InvalidOperationException">No name, or the name or variable is taken.</exception>
    public PointsCurrency AddCurrency(string name, string? singularName = null, string? variableName = null)
    {
        name = name.Trim();
        if (name.Length == 0) throw new InvalidOperationException("A currency needs a name");
        var currency = new PointsCurrency
        {
            Name = name,
            SingularName = string.IsNullOrWhiteSpace(singularName)
                ? name.Length > 1 && name.EndsWith('s') ? name[..^1] : name
                : singularName.Trim(),
            VariableName = string.IsNullOrWhiteSpace(variableName) ? VariableNameFor(name) : variableName.Trim(),
        };
        UpdateSettings(s => s.Currencies.Add(currency));
        return Json.Clone(currency);
    }

    /// <summary>Removes an additional currency (never the default). Balances stay as user variables unless <paramref name="deleteBalances"/>.</summary>
    public bool RemoveCurrency(string currency, bool deleteBalances = false)
    {
        string variable;
        lock (_gate)
        {
            var c = Find(currency);
            if (c is null || ReferenceEquals(c, _settings)) return false;
            variable = c.VariableName;
        }
        UpdateSettings(s => s.Currencies.RemoveAll(c => string.Equals(c.VariableName, variable, StringComparison.OrdinalIgnoreCase)));
        if (deleteBalances) _vars.DeleteForAllUsers(variable, null);
        return true;
    }

    /// <summary>Copies of every currency, the default first.</summary>
    public IReadOnlyList<PointsCurrency> Currencies
    {
        get { lock (_gate) return All(_settings).Select(c => Json.Clone(c)).ToArray(); }
    }

    /// <summary>Every currency name, the default first.</summary>
    public IReadOnlyList<string> CurrencyNames
    {
        get { lock (_gate) return All(_settings).Select(c => c.Name).ToArray(); }
    }

    /// <summary>A copy of one currency; null when unknown (null/empty = the default).</summary>
    public PointsCurrency? GetCurrency(string? currency)
    {
        lock (_gate) return Find(currency) is { } c ? Json.Clone(c) : null;
    }

    public bool CurrencyExists(string? currency)
    {
        lock (_gate) return Find(currency) is not null;
    }

    /// <summary>The default currency's balance variable.</summary>
    public string VariableName
    {
        get { lock (_gate) return _settings.VariableName; }
    }

    /// <summary>The default currency's name.</summary>
    public string CurrencyName
    {
        get { lock (_gate) return _settings.Name; }
    }

    /// <summary>A currency's canonical name (null/empty = the default).</summary>
    /// <exception cref="InvalidOperationException">Unknown currency.</exception>
    public string NameOf(string? currency)
    {
        lock (_gate) return Resolve(currency).Name;
    }

    /// <summary>"1,250 points", "1 point", or "🍪1,250" when a symbol is set.</summary>
    public string Format(long amount, string? currency = null)
    {
        lock (_gate) return FormatWith(Resolve(currency), amount);
    }

    private static string FormatWith(PointsCurrency c, long amount)
    {
        var number = amount.ToString("#,0", CultureInfo.InvariantCulture);
        if (c.Symbol.Length > 0) return c.Symbol + number;
        var name = Math.Abs(amount) == 1 && c.SingularName.Trim().Length > 0 ? c.SingularName : c.Name;
        return $"{number} {name}";
    }

    // ---- live state ----

    public bool IsLive(string platform)
    {
        lock (_gate) return _live.Contains(platform);
    }

    public IReadOnlyList<string> LivePlatforms
    {
        get { lock (_gate) return _live.Order(StringComparer.OrdinalIgnoreCase).ToArray(); }
    }

    /// <summary>Marks a platform live or offline (normally from stream online/offline events).</summary>
    public void SetLive(string platform, bool live)
    {
        lock (_gate)
        {
            if (live) _live.Add(platform);
            else _live.Remove(platform);
        }
    }

    /// <summary>
    /// Follows each platform's own live state: when it turns live (including the first time it is known, which covers a
    /// stream that was live before Cuebot started) the platform is marked live; when it turns offline it is marked
    /// offline. Only changes count, so a status that lags the stream online/offline events never overrides them.
    /// </summary>
    public void SyncLiveStatus()
    {
        var sources = _liveSources ??= _liveSourcesFactory?.Invoke().ToArray() ?? [];
        foreach (var source in sources)
        {
            bool? now;
            string platform;
            try
            {
                now = source.IsLive;
                platform = source.Platform;
            }
            catch (Exception ex)
            {
                _log.Debug("Points", $"Could not read the live state: {ex.Message}");
                continue;
            }
            if (now is not { } live || platform.Length == 0) continue;
            bool picked;
            lock (_gate)
            {
                var known = _sourceLive.TryGetValue(platform, out var before);
                if (known && before == live) continue;
                _sourceLive[platform] = live;
                if (live) picked = _live.Add(platform);
                else
                {
                    if (known) _live.Remove(platform);
                    continue;
                }
            }
            if (picked) _log.Info("Points", $"{platform} is live, so viewers there earn points");
        }
    }

    // ---- balances ----

    public long Get(string platform, string userId, string? currency = null)
    {
        lock (_gate) return Read(Resolve(currency), platform, userId);
    }

    /// <summary>Adds (or with a negative amount removes) points; the result stays within 0..MaxBalance. Returns the balance.</summary>
    public long Add(string platform, string userId, string? userName, long amount, string reason = "add", string? currency = null) =>
        Add(platform, userId, userName, amount, reason, currency, ranks: true);

    /// <param name="ranks">False for one step that pays many viewers: their ranks move without a trigger for each.</param>
    private long Add(string platform, string userId, string? userName, long amount, string reason, string? currency, bool ranks, bool capAddition = false)
    {
        PointsChange change;
        PointsCurrency c;
        lock (_gate)
        {
            c = Resolve(currency);
            var old = Read(c, platform, userId);
            var value = (capAddition || _vars.Locked(() => _vars.Bets.Count > 0)) && old > 0 && amount > long.MaxValue - old ? long.MaxValue : old + amount;
            change = Write(c, platform, userId, userName, value, reason, ranks: ranks);
        }
        Publish(change, c, ranks);
        return change.NewPoints;
    }

    /// <summary>Removes points down to at least zero. Returns the balance.</summary>
    public long Remove(string platform, string userId, string? userName, long amount, string? currency = null) =>
        Add(platform, userId, userName, -Math.Abs(amount), "remove", currency);

    public long Set(string platform, string userId, string? userName, long amount, string? currency = null)
    {
        PointsChange change;
        PointsCurrency c;
        lock (_gate)
        {
            c = Resolve(currency);
            change = Write(c, platform, userId, userName, amount, "set");
        }
        Publish(change, c);
        return change.NewPoints;
    }

    /// <summary>Spends points only when the user has enough. Returns false (and changes nothing) otherwise.</summary>
    public bool TrySpend(string platform, string userId, string? userName, long amount, out long balance, string? currency = null)
    {
        if (amount < 0) throw new ArgumentOutOfRangeException(nameof(amount), "Cannot spend a negative amount");
        PointsChange change;
        PointsCurrency c;
        lock (_gate)
        {
            c = Resolve(currency);
            balance = Read(c, platform, userId);
            if (balance < amount) return false;
            change = Write(c, platform, userId, userName, balance - amount, "spend");
            balance = change.NewPoints;
        }
        Publish(change, c);
        return true;
    }

    /// <summary>Moves points between two users atomically.</summary>
    /// <exception cref="InvalidOperationException">Not enough points, a non-positive amount, or the same user.</exception>
    public (long From, long To) Transfer(string platform, string fromId, string? fromName, string toPlatform, string toId,
        string? toName, long amount, string? currency = null)
    {
        if (amount <= 0) throw new InvalidOperationException("The amount to give must be above zero");
        if (string.Equals(platform, toPlatform, StringComparison.OrdinalIgnoreCase) && fromId == toId || SameWallet(platform, fromId, toPlatform, toId))
            throw new InvalidOperationException("Cannot give points to yourself");
        PointsChange from, to;
        PointsCurrency c;
        lock (_gate)
        {
            c = Resolve(currency);
            var balance = Read(c, platform, fromId);
            if (balance < amount) throw new InvalidOperationException($"Not enough {c.Name}: has {balance}, needs {amount}");
            var target = Read(c, toPlatform, toId);
            var max = c.MaxBalance;
            if (max > 0 && target + amount > max) throw new InvalidOperationException($"{toName ?? toId} would go above the maximum of {max}");
            if (_vars.Locked(() => _vars.Bets.Count > 0) && (decimal)target + amount > AvailableLimit(c, Wallet(toPlatform, toId)))
                throw new InvalidOperationException("Leave room for a chat game refund.");
            from = Write(c, platform, fromId, fromName, balance - amount, "transfer");
            to = Write(c, toPlatform, toId, toName, target + amount, "transfer");
        }
        Publish(from, c);
        Publish(to, c);
        return (from.NewPoints, to.NewPoints);
    }

    /// <summary>Goes up whenever a balance may have changed.</summary>
    internal long Version => _vars.Version;

    /// <summary>
    /// Top balances (highest first; ties by name). With a platform: what each account on it holds itself (its platform
    /// points). Without: whole wallets, so a viewer's linked accounts are one row. Count 0 = everyone.
    /// </summary>
    public IReadOnlyList<PointsEntry> Leaderboard(string? platform = null, int count = 10, string? currency = null)
    {
        PointsCurrency c;
        lock (_gate) c = Json.Clone(Resolve(currency));
        var name = c.VariableName;
        var accounts = _vars.Snapshot(string.IsNullOrWhiteSpace(platform) ? null : platform)
            .Where(v => string.Equals(v.Name, name, StringComparison.OrdinalIgnoreCase))
            .Select(v => (v.Platform, v.UserId, v.UserName, Points: ToLong(v.Value)))
            .ToList();
        // Bots, the broadcaster and ignored users keep their balances but are not ranked (GitHub #35). A linked viewer
        // with any hidden account is hidden as a whole, so the broadcaster's linked accounts never show up combined.
        var hidden = accounts.Where(a => HiddenFromBoard(c, a.Platform, a.UserId, a.UserName))
            .Select(a => UserKey(a.Platform, a.UserId)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (_links is not null)
            foreach (var group in _links.Groups.Where(g => g.Accounts.Any(a => hidden.Contains(UserKey(a.Platform, a.UserId))
                         || HiddenFromBoard(c, a.Platform, a.UserId, a.UserName))))
                foreach (var a in group.Accounts) hidden.Add(UserKey(a.Platform, a.UserId));
        accounts = accounts.Where(a => !hidden.Contains(UserKey(a.Platform, a.UserId))).ToList();
        var rows = new List<(string Platform, string UserId, string UserName, long Points, string Platforms)>();
        if (!string.IsNullOrWhiteSpace(platform) || _links is null)
        {
            rows.AddRange(accounts.Select(a => (a.Platform, a.UserId, a.UserName, a.Points, "")));
        }
        else
        {
            var groups = _links.Groups;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var a in accounts)
            {
                var key = UserKey(a.Platform, a.UserId);
                if (seen.Contains(key)) continue;
                var group = groups.FirstOrDefault(g => g.Accounts.Any(x => UserKey(x.Platform, x.UserId) == key));
                if (group is null)
                {
                    rows.Add((a.Platform, a.UserId, a.UserName, a.Points, ""));
                    continue;
                }
                var members = accounts.Where(x => group.Accounts.Any(g => UserKey(g.Platform, g.UserId) == UserKey(x.Platform, x.UserId))).ToList();
                foreach (var m in members) seen.Add(UserKey(m.Platform, m.UserId));
                var top = members.OrderByDescending(m => m.Points).First();
                rows.Add((top.Platform, top.UserId, top.UserName, members.Sum(m => m.Points),
                    string.Join(" + ", group.Accounts.Select(g => AccountLinks.DisplayName(g.Platform)))));
            }
        }
        rows = rows.OrderByDescending(v => v.Points).ThenBy(v => v.UserName, StringComparer.OrdinalIgnoreCase).ToList();
        var result = new List<PointsEntry>();
        for (var i = 0; i < rows.Count && (count <= 0 || i < count); i++)
        {
            // Equal balances share a rank (1, 2, 2, 4).
            var rank = i > 0 && rows[i].Points == rows[i - 1].Points ? result[i - 1].Rank : i + 1;
            result.Add(new PointsEntry(rank, rows[i].Platform, rows[i].UserId, rows[i].UserName, rows[i].Points, rows[i].Platforms));
        }
        return result;
    }

    /// <summary>What each account sharing this user's wallet holds itself (this account first).</summary>
    public IReadOnlyList<PointsShare> Shares(string platform, string userId, string? currency = null)
    {
        lock (_gate)
        {
            var c = Resolve(currency);
            return Wallet(platform, userId).Select(a => new PointsShare(UserVariables.NormalizePlatform(a.Platform), a.UserId,
                a.UserName.Length > 0 ? a.UserName : _vars.Snapshot(a.Platform, a.UserId).FirstOrDefault()?.UserName ?? "",
                ReadOwn(c, a.Platform, a.UserId))).ToArray();
        }
    }

    /// <summary>True when both accounts share one wallet (the same account, or linked).</summary>
    public bool SameWallet(string platform, string userId, string otherPlatform, string otherId) =>
        Wallet(platform, userId).Any(a => UserKey(a.Platform, a.UserId) == UserKey(otherPlatform, otherId));

    /// <summary>Deletes every balance (optionally of one platform). Returns how many were removed.</summary>
    public int ResetAll(string? platform = null, string? currency = null)
    {
        int removed;
        string name;
        lock (_gate)
        {
            var c = Resolve(currency);
            name = c.Name;
            removed = _vars.DeleteForAllUsers(c.VariableName, string.IsNullOrWhiteSpace(platform) ? null : platform);
        }
        _log.Info("Points", $"Reset {removed} {name} balance(s)");
        Changed?.Invoke(new PointsChange(platform ?? "", "", "", 0, 0, "reset", name));
        return removed;
    }

    /// <summary>Finds a user id by name: chat users first, then users that have variables. Null when unknown.</summary>
    public string? FindUserId(string platform, string userName)
    {
        userName = userName.Trim().TrimStart('@');
        if (userName.Length == 0) return null;
        return _users?.FindByName(platform, userName)?.UserId is { Length: > 0 } id ? id : _vars.FindUserId(platform, userName);
    }

    // ---- multipliers ----

    /// <summary>
    /// The multiplier for a user's automatic earnings: the highest of the role (moderator/broadcaster, VIP, subscriber
    /// tier) and user-group multipliers that apply and are not 1 (1 when none do), times the user's own multiplier.
    /// Roles come from <paramref name="roles"/> when given, else from the user's last chat message; the subscriber tier
    /// from the last subscription event seen this session (a subscriber of unknown tier counts as tier 1).
    /// </summary>
    public decimal Multiplier(string platform, string userId, string? userName = null, string? currency = null, ChatRoles? roles = null)
    {
        var r = roles ?? _users?.RolesOf(platform, userId) ?? ChatRoles.None;
        // Watch time reads the points bot list while counting. Never take its lock under the points lock.
        var regular = _watch?.IsRegular(platform, userId) == true && _groups?.Exists(BuiltInGroups.Regulars) != true;
        lock (_gate) return Multiplier(Resolve(currency), platform, userId, userName, r, regular);
    }

    private decimal Multiplier(PointsCurrency c, string platform, string userId, string? userName, ChatRoles r, bool regular)
    {
        var tier = _tiers.GetValueOrDefault(UserKey(platform, userId));
        var candidates = new List<decimal>();
        if (r.HasFlag(ChatRoles.Moderator) || r.HasFlag(ChatRoles.Broadcaster)) candidates.Add(c.ModeratorMultiplier);
        if (r.HasFlag(ChatRoles.Vip)) candidates.Add(c.VipMultiplier);
        if (r.HasFlag(ChatRoles.Subscriber) || tier > 0)
            candidates.Add(tier switch { 3 => c.Tier3Multiplier, 2 => c.Tier2Multiplier, _ => c.SubscriberMultiplier });
        if (_groups is not null && c.GroupMultipliers.Count > 0)
        {
            foreach (var group in _groups.GroupsOf(UserVariables.NormalizePlatform(platform), userId, userName ?? ""))
            {
                if (Lookup(c.GroupMultipliers, group) is { } m) candidates.Add(m);
            }
        }
        if (regular && Lookup(c.GroupMultipliers, BuiltInGroups.Regulars) is { } factor) candidates.Add(factor);
        var baseMultiplier = candidates.Where(m => m != 1).DefaultIfEmpty(1).Max();
        var own = Lookup(c.UserMultipliers, UserKey(platform, userId)) ?? 1;
        return Math.Max(0, baseMultiplier * own);
    }

    /// <summary>Applies the user's multiplier to an automatic amount (rounded half away from zero).</summary>
    public long Multiplied(long amount, string platform, string userId, string? userName = null, string? currency = null, ChatRoles? roles = null)
    {
        var m = Multiplier(platform, userId, userName, currency, roles);
        return m == 1 ? amount : (long)Math.Round(amount * m, MidpointRounding.AwayFromZero);
    }

    /// <summary>A group's multiplier (null when none is set).</summary>
    public decimal? GetGroupMultiplier(string group, string? currency = null)
    {
        lock (_gate) return Lookup(Resolve(currency).GroupMultipliers, group.Trim());
    }

    /// <summary>Sets a group's multiplier; null removes it.</summary>
    public void SetGroupMultiplier(string group, decimal? multiplier, string? currency = null)
    {
        group = group.Trim();
        if (group.Length == 0) throw new InvalidOperationException("No group given");
        if (multiplier < 0) throw new InvalidOperationException("A multiplier cannot be negative");
        UpdateCurrency(currency, c =>
        {
            foreach (var key in c.GroupMultipliers.Keys.Where(k => string.Equals(k, group, StringComparison.OrdinalIgnoreCase)).ToArray())
                c.GroupMultipliers.Remove(key);
            if (multiplier is { } m) c.GroupMultipliers[group] = m;
        });
    }

    /// <summary>A user's own multiplier (null when none is set).</summary>
    public decimal? GetUserMultiplier(string platform, string userId, string? currency = null)
    {
        lock (_gate) return Lookup(Resolve(currency).UserMultipliers, UserKey(platform, userId));
    }

    /// <summary>Sets a user's own multiplier; null removes it.</summary>
    public void SetUserMultiplier(string platform, string userId, decimal? multiplier, string? currency = null)
    {
        if (string.IsNullOrEmpty(userId)) throw new InvalidOperationException("No user id given");
        if (multiplier < 0) throw new InvalidOperationException("A multiplier cannot be negative");
        var key = UserKey(platform, userId);
        UpdateCurrency(currency, c =>
        {
            foreach (var k in c.UserMultipliers.Keys.Where(k => string.Equals(k, key, StringComparison.OrdinalIgnoreCase)).ToArray())
                c.UserMultipliers.Remove(k);
            if (multiplier is { } m) c.UserMultipliers[key] = m;
        });
    }

    /// <summary>The subscriber tier (1-3) last seen for a user in a subscription event, 0 when unknown.</summary>
    public int SubscriberTier(string platform, string userId)
    {
        lock (_gate) return _tiers.GetValueOrDefault(UserKey(platform, userId));
    }

    /// <summary>Remembers a user's subscriber tier for this session (normally learned from subscription events).</summary>
    public void SetSubscriberTier(string platform, string userId, int tier)
    {
        lock (_gate)
        {
            if (tier is >= 1 and <= 3) _tiers[UserKey(platform, userId)] = tier;
            else _tiers.Remove(UserKey(platform, userId));
        }
    }

    /// <summary>Pays every member of a user group. Returns how many were paid.</summary>
    /// <exception cref="InvalidOperationException">Unknown group or currency.</exception>
    public int AwardGroup(string group, long amount, bool applyMultipliers = false, string? currency = null)
    {
        if (_groups is null) throw new InvalidOperationException("User groups are not available");
        if (!_groups.Exists(group)) throw new InvalidOperationException($"Unknown group '{group.Trim()}'");
        lock (_gate) Resolve(currency);
        var paid = 0;
        foreach (var member in _groups.UsersIn(group))
        {
            var id = member.UserId.Length > 0 ? member.UserId : FindUserId(member.Platform, member.UserName) ?? "";
            if (id.Length == 0 || member.Platform.Length == 0) continue;
            var value = applyMultipliers ? Multiplied(amount, member.Platform, id, member.UserName, currency) : amount;
            Add(member.Platform, id, member.UserName.Length > 0 ? member.UserName : null, value, "group", currency, ranks: false);
            paid++;
        }
        return paid;
    }

    /// <summary>Pays every present viewer (optionally of one platform). Returns how many were paid.</summary>
    public int AwardPresent(string? platform, long amount, bool applyMultipliers = false, string? currency = null)
    {
        lock (_gate) Resolve(currency);
        if (_users is null) return 0;
        var paid = 0;
        foreach (var user in _users.PresentUsers(string.IsNullOrWhiteSpace(platform) ? null : platform))
        {
            if (user.UserId.Length == 0) continue;
            var name = user.DisplayName.Length > 0 ? user.DisplayName : user.UserName;
            var value = applyMultipliers ? Multiplied(amount, user.Platform, user.UserId, name, currency) : amount;
            Add(user.Platform, user.UserId, name, value, "award", currency, ranks: false);
            paid++;
        }
        return paid;
    }

    /// <summary>
    /// Pays every known user (optionally of one platform): everyone the user registry has seen plus everyone holding a
    /// balance. With <paramref name="onlyActive"/> it pays present viewers only, like <see cref="AwardPresent"/>.
    /// Returns how many were paid.
    /// </summary>
    public int AwardAll(string? platform, long amount, bool onlyActive = false, bool applyMultipliers = false, string? currency = null)
    {
        if (onlyActive) return AwardPresent(platform, amount, applyMultipliers, currency);
        string variable;
        lock (_gate) variable = Resolve(currency).VariableName;
        var filter = string.IsNullOrWhiteSpace(platform) ? null : platform;
        var users = new Dictionary<string, (string Platform, string UserId, string Name)>(StringComparer.OrdinalIgnoreCase);
        foreach (var u in _users?.All() ?? [])
        {
            if (u.UserId.Length == 0) continue;
            if (filter is not null && !string.Equals(UserVariables.NormalizePlatform(u.Platform), UserVariables.NormalizePlatform(filter), StringComparison.OrdinalIgnoreCase)) continue;
            users.TryAdd(UserKey(u.Platform, u.UserId), (u.Platform, u.UserId, u.DisplayName.Length > 0 ? u.DisplayName : u.UserName));
        }
        foreach (var v in _vars.Snapshot(filter).Where(v => string.Equals(v.Name, variable, StringComparison.OrdinalIgnoreCase)))
        {
            users.TryAdd(UserKey(v.Platform, v.UserId), (v.Platform, v.UserId, v.UserName));
        }
        foreach (var (p, id, name) in users.Values)
        {
            var value = applyMultipliers ? Multiplied(amount, p, id, name, currency) : amount;
            Add(p, id, name.Length > 0 ? name : null, value, "award", currency, ranks: false);
        }
        return users.Count;
    }

    /// <summary>Deletes one user's balance record (Streamer.bot "Delete Points"). Returns false when they had none.</summary>
    public bool Delete(string platform, string userId, string? currency = null)
    {
        PointsChange change;
        lock (_gate)
        {
            var c = Resolve(currency);
            var old = Read(c, platform, userId);
            change = new PointsChange(UserVariables.NormalizePlatform(platform), userId, "", old, 0, "delete", c.Name);
            if (c.Ranks is not null && _vars.TryGet(platform, userId, c.VariableName, out var own))
            {
                var name = _vars.Snapshot(platform, userId).FirstOrDefault()?.UserName;
                QueueRank(change with { UserName = name ?? userId, NewPoints = old - ToLong(own) }, c);
            }
            if (!_vars.Delete(platform, userId, c.VariableName)) return false;
        }
        try { Changed?.Invoke(change); }
        finally { PublishRanks(); }
        return true;
    }

    // ---- earning ----

    /// <summary>Processes one bus event (subscribed automatically; public for tests).</summary>
    public void Handle(BotEvent e)
    {
        try
        {
            if (e.Type == ChatHub.MessageEvent) OnMessage(e.Args);
            else if (e.Type == ChatHub.ActivityEvent) OnActivity(e.Args);
            else if (!e.Type.StartsWith("points.", StringComparison.Ordinal) && !e.Type.StartsWith("variables.", StringComparison.Ordinal))
                OnPlatformEvent(e);
        }
        catch (Exception ex)
        {
            _log.Error("Points", $"Could not award points for {e.Type}", ex);
        }
    }

    void IPeriodicService.Tick(DateTimeOffset now) => Tick(now);

    /// <summary>Pays present viewers for each currency whose interval is due, and resets the currencies whose day has come.</summary>
    public void Tick(DateTimeOffset now)
    {
        CheckResets(now);
        SyncLiveStatus();
        if (_users is null) return;
        var due = new List<(string Currency, long Amount, bool OnlyLive, string[] Ignored, string[]? Groups, bool Extras, TimeSpan? Active)>();
        string[] live;
        lock (_gate)
        {
            foreach (var c in All(_settings))
            {
                var interval = c.PresentIntervalMinutes;
                if (!Earns(c) || c.PresentAmount <= 0 && c.GroupExtras is null || interval <= 0)
                {
                    _nextPresentPay.Remove(c.VariableName);
                    continue;
                }
                if (!_nextPresentPay.TryGetValue(c.VariableName, out var next))
                {
                    _nextPresentPay[c.VariableName] = now + TimeSpan.FromMinutes(interval);
                    continue;
                }
                if (now < next) continue;
                _nextPresentPay[c.VariableName] = now + TimeSpan.FromMinutes(interval);
                due.Add((c.VariableName, Math.Max(0, c.PresentAmount), c.OnlyWhileLive, c.IgnoredUsers.ToArray(), c.IgnoredGroups?.ToArray(), c.GroupExtras is not null,
                    c.ActiveMinutes > 0 ? TimeSpan.FromMinutes(c.ActiveMinutes) : null));
            }
            live = _live.ToArray();
        }
        foreach (var (currency, amount, onlyLive, ignored, groups, extras, active) in due)
        {
            if (onlyLive && live.Length == 0) continue;
            var present = onlyLive ? live.SelectMany(p => _users.PresentUsers(p, active)) : _users.PresentUsers(null, active);
            foreach (var user in present)
            {
                if (user.UserId.Length == 0 || IsIgnored(ignored, user.UserName) || IsIgnored(ignored, user.DisplayName)
                    || InIgnoredGroup(groups, user.Platform, user.UserId, user.UserName)) continue;
                var name = user.DisplayName.Length > 0 ? user.DisplayName : user.UserName;
                if (extras) PayWithExtra(user, name, amount, currency);
                else Add(user.Platform, user.UserId, name, Multiplied(amount, user.Platform, user.UserId, name, currency), "present", currency);
            }
        }
    }

    private void OnMessage(IReadOnlyDictionary<string, object?> args)
    {
        if (args.GetBool("isInternal")) return;
        var platform = args.GetString("platform");
        var userId = args.GetString("userId");
        var user = args.GetString("user");
        if (platform.Length == 0 || userId.Length == 0) return;
        var now = _time.GetUtcNow();
        var pay = new List<(string Currency, long Amount)>();
        lock (_gate)
        {
            foreach (var c in All(_settings))
            {
                if (!Earns(c) || c.MessageAmount <= 0 || IsIgnored(c.IgnoredUsers, user) || InIgnoredGroup(c.IgnoredGroups, platform, userId, user)) continue;
                if (c.OnlyWhileLive && !_live.Contains(platform)) continue;
                var key = c.VariableName + ":" + UserKey(platform, userId);
                if (_lastMessagePay.TryGetValue(key, out var last) && now - last < TimeSpan.FromSeconds(Math.Max(0, c.MessageCooldownSeconds))) continue;
                _lastMessagePay[key] = now;
                pay.Add((c.VariableName, c.MessageAmount));
            }
        }
        if (pay.Count == 0) return;
        var roles = ChatArgs.RolesOf(args);
        foreach (var (currency, amount) in pay)
            Add(platform, userId, user, Multiplied(amount, platform, userId, user, currency, roles), "chat", currency);
    }

    private void OnActivity(IReadOnlyDictionary<string, object?> args)
    {
        var kind = args.GetString("kind");
        var platform = args.GetString("platform");
        if (platform.Length == 0) return;
        if (string.Equals(kind, nameof(FeedKind.StreamOnline), StringComparison.OrdinalIgnoreCase))
        {
            SetLive(platform, true);
            lock (_gate) _nextPresentPay.Clear();
        }
        else if (string.Equals(kind, nameof(FeedKind.StreamOffline), StringComparison.OrdinalIgnoreCase))
        {
            SetLive(platform, false);
        }
    }

    /// <summary>Follow / subscription / gift / raid bonuses from the modules' own events (they carry the user id).</summary>
    private void OnPlatformEvent(BotEvent e)
    {
        if (_adapters.Count == 0) return;
        foreach (var adapter in _adapters)
        {
            if (adapter.ToFeedItem(e) is not { } item) continue;
            if (item.IsOutgoing) return;   // a raid the streamer sent: the raided channel earned nothing here
            if (e.Args.GetBool("isAnonymous")) return;
            // Bonuses come from the streaming platforms' own events. StreamElements, Streamlabs and the like pass the
            // same follows and subs along again, under their own name: paying those gave the viewer the bonus twice,
            // into a second "streamelements" balance (seen on 2026-11-14).
            if (AccountLinks.PlatformOf(item.Platform) is null) return;
            var userId = e.Args.GetString("userId");
            var name = item.User.Length > 0 ? item.User : e.Args.GetString("user");
            if (item.Kind == FeedKind.Subscription && userId.Length > 0
                && ParseTier(e.Args.GetValueOrDefault("tier") ?? e.Args.GetValueOrDefault("subTier")) is var tier and > 0)
                SetSubscriberTier(item.Platform, userId, tier);
            var bonuses = new List<(string Currency, long Bonus, string[] Ignored, string[]? Groups)>();
            lock (_gate)
            {
                foreach (var c in All(_settings))
                {
                    if (!Earns(c)) continue;
                    var bonus = item.Kind switch
                    {
                        FeedKind.Follow => c.FollowBonus,
                        FeedKind.Subscription => c.SubscriptionBonus,
                        FeedKind.GiftSubscription => c.GiftBonusPerSub * GiftCount(e.Args, item.Title),
                        FeedKind.Raid => c.RaidBonus,
                        _ => 0,
                    };
                    if (bonus > 0) bonuses.Add((c.VariableName, bonus, c.IgnoredUsers.ToArray(), c.IgnoredGroups?.ToArray()));
                }
            }
            if (bonuses.Count == 0) return;
            if (userId.Length == 0) userId = FindUserId(item.Platform, name) ?? "";
            if (userId.Length == 0)
            {
                _log.Debug("Points", $"No user id for {name} ({item.Kind}); bonus skipped");
                return;
            }
            foreach (var (currency, bonus, ignored, groups) in bonuses)
            {
                if (IsIgnored(ignored, name) || InIgnoredGroup(groups, item.Platform, userId, name)) continue;
                Add(item.Platform, userId, name, Multiplied(bonus, item.Platform, userId, name, currency), item.Kind.ToString(), currency);
            }
            return;
        }
    }

    /// <summary>Subscriber tier from an event argument: 1-3, Twitch's 1000/2000/3000, "Tier 2", "Prime" (1). 0 when unknown.</summary>
    public static int ParseTier(object? value)
    {
        var text = value?.ToString()?.Trim() ?? "";
        if (text.Length == 0) return 0;
        if (text.Contains("prime", StringComparison.OrdinalIgnoreCase)) return 1;
        var digits = new string(text.Where(char.IsAsciiDigit).ToArray());
        if (!int.TryParse(digits, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return 0;
        if (n >= 1000) n /= 1000;
        return n is >= 1 and <= 3 ? n : 0;
    }

    private static long GiftCount(IReadOnlyDictionary<string, object?> args, string title)
    {
        foreach (var key in new[] { "total", "count", "gifts" })
        {
            if (VariableValues.TryGetNumber(args.GetValueOrDefault(key), out var n) && n > 0) return (long)n;
        }
        return (long)(ExtrasText.FirstNumber(title) ?? 1);
    }

    /// <summary>True when this account is left off the currency's leaderboards and ranks.</summary>
    private bool HiddenFromBoard(PointsCurrency c, string platform, string userId, string userName)
    {
        var user = userId.Length > 0 ? _users?.Names(platform, userId) : null;
        bool Named(IEnumerable<string> names) => IsIgnored(names, userName) || IsIgnored(names, user?.UserName) || IsIgnored(names, user?.DisplayName);
        if (Named(c.IgnoredUsers) || InIgnoredGroup(c.IgnoredGroups, platform, userId, userName)) return true;
        if (c.HideBots && (user?.IsBotAccount == true || Named(c.KnownBots))) return true;
        return c.HideBroadcaster && user is { } known && known.Roles.HasFlag(ChatRoles.Broadcaster);
    }

    private static bool IsIgnored(IEnumerable<string> ignored, string? name) =>
        !string.IsNullOrWhiteSpace(name) && ignored.Contains(name.Trim().TrimStart('@'), StringComparer.OrdinalIgnoreCase);

    private bool InIgnoredGroup(IReadOnlyCollection<string>? groups, string platform, string userId, string userName) =>
        groups is { Count: > 0 } && _groups is not null && groups.Any(g => _groups.Contains(g, platform, userId, userName));

    private readonly HashSet<string> _held = new(StringComparer.OrdinalIgnoreCase);

    private bool Earns(PointsCurrency c) => c.Enabled && !_held.Contains(c.VariableName);

    /// <summary>
    /// Nobody earns these currencies and none is reset until the result is disposed: an import is writing their balances,
    /// and undoing it must find what it wrote.
    /// </summary>
    internal IDisposable HoldEarning(IReadOnlyCollection<string> variables)
    {
        lock (_gate) _held.UnionWith(variables);
        return new Release(this, variables);
    }

    private sealed class Release(PointsService points, IReadOnlyCollection<string> variables) : IDisposable
    {
        public void Dispose()
        {
            lock (points._gate) points._held.ExceptWith(variables);
        }
    }

    // ---- currencies (call under _gate) ----

    private static IEnumerable<PointsCurrency> All(PointsSettings s) => s.Currencies.Prepend(s);

    private static string Identity(PointsSettings s) => string.Join("|", All(s).Select(c => c.Name + "/" + c.VariableName));

    /// <summary>By name, then variable name, then singular name (names and variables never collide, see <see cref="Validate"/>).</summary>
    private PointsCurrency? Find(string? currency)
    {
        var wanted = currency?.Trim() ?? "";
        if (wanted.Length == 0) return _settings;
        var all = All(_settings).ToArray();
        return all.FirstOrDefault(c => string.Equals(c.Name, wanted, StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(c => string.Equals(c.VariableName, wanted, StringComparison.OrdinalIgnoreCase))
               ?? all.FirstOrDefault(c => string.Equals(c.SingularName, wanted, StringComparison.OrdinalIgnoreCase));
    }

    private PointsCurrency Resolve(string? currency) =>
        Find(currency) ?? throw new InvalidOperationException(
            $"Unknown currency '{currency?.Trim()}' (known: {string.Join(", ", All(_settings).Select(c => c.Name))})");

    private static void Normalize(PointsSettings s)
    {
        s.Version = 2;
        s.Currencies ??= [];
        s.Currencies.RemoveAll(c => c is null);
        var all = All(s).ToArray();
        for (var i = 0; i < all.Length; i++)
        {
            var c = all[i];
            c.Name = string.IsNullOrWhiteSpace(c.Name) ? (i == 0 ? "points" : "currency" + i) : c.Name.Trim();
            c.SingularName = c.SingularName?.Trim() ?? "";
            c.Symbol = c.Symbol?.Trim() ?? "";
            c.VariableName = string.IsNullOrWhiteSpace(c.VariableName) ? (i == 0 ? "points" : VariableNameFor(c.Name)) : c.VariableName.Trim();
            c.Thresholds ??= [];
            c.IgnoredUsers ??= [];
            c.KnownBots ??= [];
            c.GroupMultipliers ??= [];
            c.UserMultipliers ??= [];
            NormalizeOptions(c);
        }
    }

    /// <summary>Names and variable names must identify one currency each (a name may equal its own variable).</summary>
    private static void Validate(PointsSettings s)
    {
        var owner = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var all = All(s).ToArray();
        for (var i = 0; i < all.Length; i++)
        {
            if (all[i].VariableName.Any(char.IsWhiteSpace)) throw new InvalidOperationException("A currency variable name cannot contain spaces");
            foreach (var key in new[] { all[i].Name, all[i].VariableName })
            {
                if (owner.TryGetValue(key, out var other) && other != i)
                    throw new InvalidOperationException($"'{key}' is already used by the currency '{all[other].Name}'");
                owner[key] = i;
            }
            ValidateRanks(all[i]);
        }
    }

    /// <summary>"Gold coins" → "goldCoins".</summary>
    internal static string VariableNameFor(string name)
    {
        var words = name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(ch => char.IsLetterOrDigit(ch) || ch == '_').ToArray())).Where(w => w.Length > 0).ToArray();
        if (words.Length == 0) return "currency";
        return string.Concat(words.Select((w, i) => (i == 0 ? char.ToLowerInvariant(w[0]) : char.ToUpperInvariant(w[0])) + w[1..]));
    }

    private static decimal? Lookup(Dictionary<string, decimal> map, string key)
    {
        foreach (var (k, v) in map)
        {
            if (string.Equals(k, key, StringComparison.OrdinalIgnoreCase)) return v;
        }
        return null;
    }

    private static string UserKey(string platform, string userId) => UserVariables.NormalizePlatform(platform) + ":" + userId;

    // ---- storage (call under _gate) ----

    /// <summary>The whole wallet: this account plus every account linked to it.</summary>
    private long Read(PointsCurrency c, string platform, string userId) =>
        Wallet(platform, userId).Sum(a => ReadOwn(c, a.Platform, a.UserId));

    /// <summary>What one account holds itself (its variable).</summary>
    private long ReadOwn(PointsCurrency c, string platform, string userId) => ToLong(_vars.Get(platform, userId, c.VariableName));

    private IReadOnlyList<LinkedAccount> Wallet(string platform, string userId) =>
        _links?.LinkedTo(platform, userId) ?? [new LinkedAccount(platform, userId, "")];

    private PointsChange Write(PointsCurrency c, string platform, string userId, string? userName, long value, string reason,
        Action<string, string, string?, long>? store = null, IReadOnlyList<LinkedAccount>? wallet = null, bool ranks = true)
    {
        var announce = ranks && store is null;
        store ??= (p, id, name, balance) => _vars.Set(p, id, name, c.VariableName, balance, persist: true);
        if (string.IsNullOrWhiteSpace(platform)) throw new InvalidOperationException("No platform for the points user");
        if (string.IsNullOrEmpty(userId)) throw new InvalidOperationException("No user id for the points user");
        wallet ??= Wallet(platform, userId);
        var old = wallet.Sum(a => ReadOwn(c, a.Platform, a.UserId));
        if (value < 0) value = 0;
        if (_vars.Locked(() => _vars.Bets.Count > 0)) value = Math.Min(value, AvailableLimit(c, wallet));
        else if (c.MaxBalance > 0 && value > c.MaxBalance) value = c.MaxBalance;
        var name = string.IsNullOrWhiteSpace(userName) ? userId : userName;
        var change = new PointsChange(UserVariables.NormalizePlatform(platform), userId, name, old, value, reason, c.Name);
        if (announce) QueueRank(change, c);
        var delta = value - old;
        if (delta >= 0 || wallet.Count == 1)
        {
            // Earnings stay on the account that earned them; a lone account just takes the new value.
            store(platform, userId, userName, ReadOwn(c, platform, userId) + delta);
        }
        else
        {
            // Spending takes from this account first, then from the linked ones.
            var owed = -delta;
            foreach (var a in wallet)
            {
                if (owed == 0) break;
                var own = ReadOwn(c, a.Platform, a.UserId);
                var take = Math.Min(own, owed);
                if (take == 0) continue;
                var self = UserKey(a.Platform, a.UserId) == UserKey(platform, userId);
                store(a.Platform, a.UserId, self ? userName : null, own - take);
                owed -= take;
            }
        }
        return change;
    }

    private void Publish(PointsChange change, PointsCurrency c, bool ranks = true)
    {
        try
        {
            Changed?.Invoke(change);
            PublishThresholds(change, c);
        }
        finally { if (ranks) PublishRanks(); }
    }

    private void PublishThresholds(PointsChange change, PointsCurrency c)
    {
        if (change.NewPoints <= change.OldPoints) return;
        long[] crossed;
        string currency, formatted;
        lock (_gate)
        {
            crossed = c.Thresholds.Where(t => change.OldPoints < t && change.NewPoints >= t).Distinct().Order().ToArray();
            currency = c.Name;
            formatted = FormatWith(c, change.NewPoints);
        }
        foreach (var threshold in crossed)
        {
            _bus.Publish(new BotEvent(PointsEvents.ThresholdCrossed, new Dictionary<string, object?>
            {
                ["platform"] = change.Platform,
                ["userId"] = change.UserId,
                ["user"] = change.UserName,
                ["userName"] = change.UserName,
                ["threshold"] = threshold,
                ["points"] = change.NewPoints,
                ["previousPoints"] = change.OldPoints,
                ["pointsName"] = currency,
                ["currency"] = currency,
                ["pointsFormatted"] = formatted,
            }));
        }
    }

    internal static long ToLong(object? value) =>
        VariableValues.TryGetNumber(value, out var n) ? (long)decimal.Floor(Math.Clamp(n, long.MinValue, long.MaxValue)) : 0;

    public void Dispose()
    {
        _disposed = true;
        _subscription.Dispose();
    }
}
