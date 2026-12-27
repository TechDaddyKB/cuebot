using System.Text.Json.Nodes;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Chat.AutoModeration;

/// <summary>Strikes and the log: reading, changing, saving, and forgetting people.</summary>
public sealed partial class AutoModService
{
    private const int MaxRows = 500;
    private const int MaxPeople = 20_000;

    private readonly Dictionary<string, AutoModStrikes> _strikes = new(StringComparer.Ordinal);
    private readonly List<AutoModLogRow> _rows = [];
    private readonly Dictionary<string, AutoModUnits> _units = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, string[]>? _linked;   // account → the accounts of its person; null = read again
    private bool _dirty;

    // ---- under _gate ----

    private static string KeyOf(ViewerRef who) => AutoModFacts.Key(who.Platform, who.UserId, who.UserName);

    private string[] AccountsOf(string key)
    {
        _linked ??= (_parts.Links?.Groups ?? []).Select(g => g.Accounts.Select(a => AutoModFacts.Key(a.Platform, a.UserId, a.UserName)).ToArray())
            .SelectMany(g => g.Select(k => (Key: k, Group: g))).DistinctBy(x => x.Key).ToDictionary(x => x.Key, x => x.Group, StringComparer.Ordinal);
        return _linked.GetValueOrDefault(key) ?? [key];
    }

    private bool IsLive(AutoModStrikes s, DateTimeOffset now) =>
        s.Count > 0 && (_rules.Settings.StrikeDays is var days && days == 0 || now - s.Last < TimeSpan.FromDays(days));

    private int StrikesOf(ViewerRef who, DateTimeOffset now) =>
        AccountsOf(KeyOf(who)).Sum(k => _strikes.TryGetValue(k, out var s) && IsLive(s, now) ? s.Count : 0);

    private void RetireStrikes(string key, int count = int.MaxValue)
    {
        for (var i = _rows.Count - 1; i >= 0 && count > 0; i--)
        {
            var row = _rows[i];
            if (row.Strikes == 0 || row.StrikeRemoved || row.Undone || row.WatchOnly || KeyOf(row.Who) != key) continue;
            _rows[i] = row with { StrikeRemoved = true };
            count--;
        }
    }

    /// <summary>Adds to the account; takes away from any of the person's accounts. False when there was nothing to take away.</summary>
    private bool AddStrikes(ViewerRef who, int count, DateTimeOffset now)
    {
        _dirty = true;
        var key = KeyOf(who);
        if (count > 0)
        {
            var mine = _strikes.TryGetValue(key, out var s) && IsLive(s, now) ? s.Count : 0;
            if (s is not null && mine == 0) RetireStrikes(key);
            if (_strikes.Count >= MaxPeople && s is null)
            {
                var oldest = _strikes.MinBy(x => x.Value.Last).Key;
                _strikes.Remove(oldest);
                RetireStrikes(oldest);
            }
            _strikes[key] = new() { Platform = who.Platform, UserId = who.UserId, UserName = who.UserName, Count = Math.Min(mine + count, 1_000_000), Last = now };
            return true;
        }
        var left = -count;
        foreach (var k in AccountsOf(key).OrderBy(k => k == key ? 0 : 1))
        {
            if (left == 0) break;
            if (!_strikes.TryGetValue(k, out var s) || !IsLive(s, now)) continue;
            var step = Math.Min(left, s.Count);
            RetireStrikes(k, step);
            left -= step;
            if ((s.Count -= step) <= 0) _strikes.Remove(k);
        }
        return left < -count;
    }

    private void AddRow(AutoModLogRow row)
    {
        _rows.Add(row);
        if (_rows.Count > MaxRows) _rows.RemoveRange(0, _rows.Count - MaxRows);
        _dirty = true;
    }

    private void TrimData(DateTimeOffset now)
    {
        var before = now.AddDays(-_rules.Settings.LogDays);
        var gone = _rows.RemoveAll(r => r.Time <= before);
        if (_rows.Count > MaxRows)
        {
            gone += _rows.Count - MaxRows;
            _rows.RemoveRange(0, _rows.Count - MaxRows);
        }
        foreach (var key in _strikes.Where(s => !IsLive(s.Value, now)).Select(s => s.Key).ToArray())
        {
            _strikes.Remove(key);
            RetireStrikes(key);
            gone++;
        }
        foreach (var key in _out.Where(o => o.Value.Until <= now).Select(o => o.Key).ToArray()) _out.Remove(key);
        _dirty |= gone > 0;
    }

    private void Load(AutoModData data)
    {
        foreach (var s in data.Strikes ?? [])
            if (s is { Platform.Length: > 0, Count: > 0 } && (s.UserId ??= "").Length + (s.UserName ??= "").Length > 0) _strikes[KeyOf(s.Who)] = s;
        _rows.AddRange((data.Log ?? []).Where(r => r is not null));
        foreach (var (platform, units) in data.Units ?? [])
            if (units is not null) _units[platform] = units;
        lock (_gate) TrimData(_time.GetUtcNow());
    }

    private void Save(DateTimeOffset now)
    {
        (_dirty, _saved) = (false, now);
        if (_dataFile is null) return;
        _dataFile.Value.Strikes = [.. _strikes.Values];
        _dataFile.Value.Log = [.. _rows];
        _dataFile.Value.Units = new(_units);
        _dataFile.ScheduleSave();
    }

    /// <summary>Saves at once, for what must not come back; throws when that fails.</summary>
    private void SaveNow()
    {
        Save(_time.GetUtcNow());
        if (_dataFile?.TrySave() is { } error) throw new IOException($"Could not save {DataFile}: {error.Message}", error);
    }

    // ---- for the page, steps and imports ----

    private void ChangeRow(string id, Func<AutoModLogRow, AutoModLogRow> change)
    {
        lock (_gate)
        {
            var at = _rows.FindIndex(r => r.Id == id);
            if (at < 0) return;
            _rows[at] = change(_rows[at]);
            _dirty = true;
        }
    }

    /// <summary>The newest first.</summary>
    public IReadOnlyList<AutoModLogRow> Log(int count = MaxRows)
    {
        lock (_gate) return _rows.AsEnumerable().Reverse().Take(count).ToArray();
    }

    public void ClearLog()
    {
        lock (_gate)
        {
            _rows.Clear();
            _dirty = true;
        }
        Changed?.Invoke();
    }

    /// <summary>Everybody with strikes, account by account, the most first.</summary>
    public IReadOnlyList<AutoModStrikes> AllStrikes()
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            return _strikes.Values.Where(s => IsLive(s, now)).OrderByDescending(s => s.Count).ThenByDescending(s => s.Last)
                .Select(s => new AutoModStrikes { Platform = s.Platform, UserId = s.UserId, UserName = s.UserName, Count = s.Count, Last = s.Last }).ToArray();
        }
    }

    /// <summary>A person's strikes over all their linked accounts.</summary>
    public int GetStrikes(string platform, string userId, string userName = "")
    {
        lock (_gate) return StrikesOf(Account(platform, userId, userName), _time.GetUtcNow());
    }

    /// <summary>
    /// Gives a strike, with everything that belongs to it. Only while auto-moderation is on; with
    /// <see cref="AutoModMode.WatchOnly"/> it is only written down.
    /// </summary>
    /// <returns>Null when it was given; otherwise why not.</returns>
    public string? AddStrike(string platform, string userId, string userName, string reason, out int strikes)
    {
        strikes = 0;
        var s = _rules.Settings;
        if (s.Mode == AutoModMode.Off) return "Auto-moderation is off.";
        var who = Account(platform, userId, userName);
        if (who.UserId.Length == 0 || !PlatformNames.ContainsKey(who.Platform)) return "No unique viewer found.";
        var known = _parts.Users?.CurrentChatter(who.Platform, who.UserId);
        if (s.Mode == AutoModMode.On && known is null)
            return "Wait until this viewer has chatted so Cuebot can check their role.";
        var roles = known?.Roles ?? ChatRoles.None;
        if (known is { } viewer) who = new(who.Platform, who.UserId, viewer.UserName);
        if ((roles & (ChatRoles.Broadcaster | ChatRoles.Moderator | ChatRoles.Vip)) != 0 || known?.IsBotAccount == true
            || _parts.Standings?.IsKnownBot(who.UserName) == true) return "This viewer is protected.";
        if (_parts.Moderation?.Invoke()?.WhyProtected(who.Platform, who.UserId, who.UserName) is { } why) return why;
        reason = AutoModSettings.Text(reason) is { Length: > 0 } given ? given : "breaking the chat rules";
        var rule = new AutoModRule { Action = AutoModAction.HideOnly };
        if (Prepare(s, who, roles, rule, reason, "", "", null, new AutoModLogRow()) is not { } prepared) return "Auto-moderation changed.";
        var (plan, level) = prepared;
        strikes = plan.Row.Strikes;
        Changed?.Invoke();
        if (!plan.Row.WatchOnly && level is not null) FinishStrike(plan, level, EventArgs(plan, ""));
        return level is null ? plan.Row.Note : null;
    }

    /// <summary>Takes strikes away. Returns how many are left.</summary>
    public int RemoveStrike(string platform, string userId, string userName, int count = 1)
    {
        int left;
        lock (_gate)
        {
            var who = Account(platform, userId, userName);
            if (count > 0) AddStrikes(who, -count, _time.GetUtcNow());
            left = StrikesOf(who, _time.GetUtcNow());
        }
        Changed?.Invoke();
        return left;
    }

    /// <summary>Takes all of a person's strikes away. Returns how many they had.</summary>
    public int ResetStrikes(string platform, string userId, string userName)
    {
        int had;
        lock (_gate)
        {
            var who = Account(platform, userId, userName);
            had = StrikesOf(who, _time.GetUtcNow());
            foreach (var key in AccountsOf(KeyOf(who)))
                if (_strikes.Remove(key)) RetireStrikes(key);
            _dirty = true;
        }
        Changed?.Invoke();
        return had;
    }

    /// <summary>Takes everybody's strikes away. Returns how many accounts had some.</summary>
    public int ResetAllStrikes()
    {
        int had;
        lock (_gate)
        {
            had = _strikes.Count;
            for (var i = 0; i < _rows.Count; i++)
                if (_rows[i].Strikes > 0) _rows[i] = _rows[i] with { StrikeRemoved = true };
            _strikes.Clear();
            _dirty |= had > 0;
        }
        Changed?.Invoke();
        return had;
    }

    /// <summary>
    /// Sets the strikes of many accounts and saves them once, for an import; nothing else happens. Without a time they
    /// count as given now. Throws an <see cref="IOException"/> when it cannot be saved.
    /// </summary>
    public void SetStrikes(IReadOnlyCollection<AutoModStrikes> strikes) => SetStrikes(strikes, _ => true);

    internal Dictionary<string, AutoModStrikes> StrikeSnapshot()
    {
        lock (_gate)
            return _strikes.ToDictionary(s => s.Key, s => new AutoModStrikes { Count = s.Value.Count, Last = s.Value.Last }, StringComparer.Ordinal);
    }

    internal bool SetStrikes(IReadOnlyCollection<AutoModStrikes> strikes, Func<IReadOnlyDictionary<string, AutoModStrikes>, bool> check)
    {
        lock (_gate)
        {
            if (!check(_strikes)) return false;
            var now = _time.GetUtcNow();
            foreach (var s in strikes)
            {
                // A name from an old export may belong to someone else now.
                if (string.IsNullOrWhiteSpace(s.UserId)) continue;
                var who = Account(s.Platform, s.UserId, s.UserName);
                if (!PlatformNames.ContainsKey(who.Platform)) continue;
                if (_strikes.Remove(KeyOf(who))) RetireStrikes(KeyOf(who));
                if (s.Count > 0)
                    _strikes[KeyOf(who)] = new()
                    {
                        Platform = who.Platform, UserId = who.UserId, UserName = who.UserName, Count = Math.Min(s.Count, 1_000_000),
                        Last = s.Last == default ? now : s.Last,
                    };
            }
            SaveNow();
        }
        Changed?.Invoke();
        return true;
    }

    /// <summary>The account as the rules see it: the platform's own spelling, and the id for a name that was seen in chat.</summary>
    internal ViewerRef Account(string platform, string userId, string userName)
    {
        platform = platform.Trim();
        platform = PlatformNames.GetValueOrDefault(platform, platform);
        (userId, userName) = (userId.Trim(), userName.Trim().TrimStart('@'));
        if (userId.Length == 0 && userName.Length > 0 && _parts.Users?.MatchingIds(UserVariables.NormalizePlatform(platform), userName) is [var id]) userId = id;
        return new(platform, userId, userName);
    }

    // ---- viewer data: forgetting, the YouTube rule, linked accounts, names, export ----

    string IViewerDataStore.Name => "auto-moderation";

    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        _facts.Forget(match);
        HashSet<string> people;
        lock (_gate)
        {
            var strikes = _strikes.Where(s => match(s.Value.Who)).Select(s => s.Key).ToArray();
            people = strikes.Concat(_rows.Where(r => match(r.Who)).Select(r => KeyOf(r.Who))).ToHashSet(StringComparer.Ordinal);
            foreach (var key in people) _out.Remove(key);
            if (people.Count == 0) return 0;
            foreach (var key in strikes) _strikes.Remove(key);
            _rows.RemoveAll(r => match(r.Who));
            SaveNow();
        }
        Changed?.Invoke();
        return people.Count;
    }

    IEnumerable<ViewerHolding> IViewerDataStore.Holdings(string platform)
    {
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            return _strikes.Values.Where(s => Is(s.Platform) && IsLive(s, now)).Select(s => new ViewerHolding(s.UserId, s.UserName, true, Seen: s.Last))
                .Concat(_rows.Where(r => Is(r.Platform)).Select(r => new ViewerHolding(r.UserId, r.UserName, false, Seen: r.Time))).ToArray();
        }

        bool Is(string p) => p.Equals(platform, StringComparison.OrdinalIgnoreCase);
    }

    void IViewerDataStore.MoveTo(IReadOnlyList<ViewerMove> moves)
    {
        lock (_gate)
        {
            TrimData(_time.GetUtcNow());
            var moved = false;
            foreach (var (from, to) in moves)
            {
                if (KeyOf(from) == KeyOf(to) || !_strikes.Remove(KeyOf(from), out var strikes)) continue;
                RetireStrikes(KeyOf(from));
                moved = true;
                var target = Account(to.Platform, to.UserId, to.UserName);
                var had = _strikes.GetValueOrDefault(KeyOf(target));
                _strikes[KeyOf(target)] = new()
                {
                    Platform = target.Platform, UserId = target.UserId, UserName = target.UserName, Count = strikes.Count + (had?.Count ?? 0),
                    Last = had is not null && had.Last > strikes.Last ? had.Last : strikes.Last,
                };
            }
            if (moved) SaveNow();
        }
    }

    void IViewerDataStore.Rename(string platform, IReadOnlyDictionary<string, ViewerName> names)
    {
        lock (_gate)
        {
            foreach (var s in _strikes.Values)
                if (NewName(s.Platform, s.UserId, s.UserName) is { } name) (s.UserName, _dirty) = (name, true);
            for (var i = 0; i < _rows.Count; i++)
                if (NewName(_rows[i].Platform, _rows[i].UserId, _rows[i].UserName) is { } name) (_rows[i], _dirty) = (_rows[i] with { UserName = name }, true);
        }

        string? NewName(string p, string id, string old) =>
            p.Equals(platform, StringComparison.OrdinalIgnoreCase) && names.TryGetValue(id, out var name) && name.Replace(old) is var now && now != old ? now : null;
    }

    JsonNode? IViewerDataStore.Export(IReadOnlyList<ViewerRef> accounts)
    {
        lock (_gate)
        {
            TrimData(_time.GetUtcNow());
            bool Asked(ViewerRef who) => accounts.Any(a => ViewerData.Same(who, a.Platform, a.UserId, a.UserName));
            var strikes = _strikes.Values.Where(s => Asked(s.Who)).Select(s => (JsonNode)new JsonObject
            {
                ["platform"] = s.Platform, ["userId"] = s.UserId, ["userName"] = s.UserName, ["strikes"] = s.Count, ["last"] = s.Last.ToString("O"),
            }).ToArray();
            var rows = _rows.Where(r => Asked(r.Who)).Select(r => (JsonNode)new JsonObject
            {
                ["time"] = r.Time.ToString("O"), ["platform"] = r.Platform, ["userId"] = r.UserId, ["userName"] = r.UserName, ["message"] = r.Text,
                ["reason"] = r.Reason, ["action"] = r.Action.ToString(), ["onlyWatched"] = r.WatchOnly, ["undone"] = r.Undone,
            }).ToArray();
            return strikes.Length + rows.Length == 0 ? null : new JsonObject { ["strikes"] = new JsonArray(strikes), ["log"] = new JsonArray(rows) };
        }
    }
}
