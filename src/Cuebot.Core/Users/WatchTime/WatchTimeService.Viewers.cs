using System.Text.Json.Nodes;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Users.WatchTime;

/// <summary>Reading and changing people's minutes.</summary>
public sealed partial class WatchTimeService
{
    /// <summary>False while watch time has never been used: it is off and nobody has any.</summary>
    public bool HasData
    {
        get { lock (_gate) return _settings.Enabled || _store.All.Count > 0; }
    }

    /// <summary>A person's time over all their linked accounts.</summary>
    public WatchTimeStanding Get(string platform, string userId, string userName = "")
    {
        var who = Account(platform, userId, userName);
        lock (_gate) return Standing(who, Accounts(who));
    }

    /// <summary>True when the person has watched the hours of a regular. Gives no rights of its own.</summary>
    public bool IsRegular(string platform, string userId)
    {
        if (userId.Length == 0) return false;
        var who = Account(platform, userId, "");
        lock (_gate) return _settings.RegularHours > 0 && IsRegular(Sum(Accounts(who)));
    }

    /// <summary>Shared time via an imported link does not unlock commands.</summary>
    internal bool IsRegularForAccess(string platform, string userId)
    {
        if (userId.Length == 0) return false;
        if (_links is null) return IsRegular(platform, userId);
        var accounts = _links.ForAccess(platform, userId);
        lock (_gate) return IsRegular(accounts.Sum(a => _store.Get(a.Key)?.Minutes ?? 0));
    }

    /// <summary>
    /// Whether <paramref name="group"/> is the built-in @Regulars (a user group of that name wins) and the viewer is one.
    /// </summary>
    internal bool IsInRegularsGroup(GroupStore groups, string group, string platform, string userId, string userName) =>
        Commands.BuiltInGroups.IsRegulars(group) && !groups.Exists(group)
        && IsRegularForAccess(platform, userId.Length > 0 ? userId : FindUserId(platform, userName) ?? "");

    /// <summary>The minutes saved for this account alone, without the linked ones.</summary>
    public WatchTimeEntry? SavedFor(string platform, string userId)
    {
        lock (_gate) return _store.Get(Account(platform, userId, "").Key);
    }

    /// <summary>The unique id for a chat or saved name. Null if missing or ambiguous.</summary>
    public string? FindUserId(string platform, string name)
    {
        platform = UserVariables.NormalizePlatform(platform);
        name = CleanName(name);
        if (name.Length == 0) return null;
        var known = _users?.MatchingIds(platform, name) ?? [];
        lock (_gate)
        {
            var saved = _store.All.Where(e => e.Platform == platform && string.Equals(e.UserName, name, StringComparison.OrdinalIgnoreCase));
            return known.Concat(saved.Select(e => e.UserId)).Distinct(StringComparer.Ordinal).Take(2).ToArray() is [var id] ? id : null;
        }
    }

    /// <summary>Adds minutes to a person (negative takes some away, never below 0). Can make them a regular.</summary>
    public WatchTimeStanding Add(string platform, string userId, string userName, long minutes) =>
        Change(Account(platform, userId, userName), _ => minutes);

    /// <summary>Sets a person's total. Can make them a regular.</summary>
    public WatchTimeStanding Set(string platform, string userId, string userName, long minutes) =>
        Change(Account(platform, userId, userName), total => Math.Max(0, minutes) - total);

    private WatchTimeStanding Change(WatchingAccount who, Func<long, long> difference)
    {
        if (who.UserId.Length == 0) throw new ArgumentException("No user id given");
        WatchTimeStanding standing;
        Events.BotEvent? regular = null;
        lock (_gate)
        {
            var accounts = Accounts(who);
            var before = Sum(accounts);
            var left = Math.Clamp(difference(before), -before, MaxMinutes - Math.Min(before, MaxMinutes));
            var now = _time.GetUtcNow();
            // Taking away starts at the account itself and goes on with the linked ones.
            foreach (var account in accounts.OrderBy(a => a.Key == who.Key ? 0 : 1))
            {
                if (left == 0) break;
                var entry = _store.Get(account.Key) ?? new WatchTimeEntry(account.Platform, account.UserId, account.UserName, 0, now);
                var step = Math.Max(left, -entry.Minutes);
                if (step != 0) _store.Put(entry with { Minutes = entry.Minutes + step, UserName = account.Key == who.Key && who.UserName.Length > 0 ? who.UserName : entry.UserName, Updated = now });
                left -= step;
            }
            standing = Standing(who, accounts);
            if (standing.IsRegular && !IsRegular(before)) regular = BecameRegular(who, accounts);
            _store.SaveSoon();
        }
        if (regular is not null) _bus.Publish(regular);
        Changed?.Invoke();
        return standing;
    }

    /// <summary>
    /// Sets the minutes of many accounts and saves them once, without triggers, for an import. With
    /// <paramref name="addToSaved"/> they are added to what is saved. All or nothing: throws an
    /// <see cref="IOException"/> when it cannot be saved.
    /// </summary>
    /// <returns>How many accounts got a different number.</returns>
    public int SetMany(IReadOnlyCollection<WatchTimeValue> values, bool addToSaved = false)
    {
        if (values.Count == 0) return 0;
        var now = _time.GetUtcNow();
        var changed = _store.Commit(() =>
        {
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var v in values)
            {
                var who = Account(v.Platform, v.UserId, v.UserName);
                if (who.Platform.Length == 0 || who.UserId.Length == 0) continue;
                var old = _store.Get(who.Key);
                var minutes = Clamp(Clamp(v.Minutes) + (addToSaved ? old?.Minutes ?? 0 : 0));
                var offline = v.OfflineMinutes is { } o ? Clamp(Clamp(o) + (addToSaved ? old?.OfflineMinutes ?? 0 : 0)) : old?.OfflineMinutes ?? 0;
                if (minutes == (old?.Minutes ?? 0) && offline == (old?.OfflineMinutes ?? 0)) continue;
                _store.Put(new WatchTimeEntry(who.Platform, who.UserId, who.UserName.Length > 0 ? who.UserName : old?.UserName ?? "", minutes, now) { OfflineMinutes = offline });
                keys.Add(who.Key);
            }
            return keys.Count;
        });
        Changed?.Invoke();
        return changed;

        static long Clamp(long n) => Math.Clamp(n, 0, MaxMinutes);
    }

    /// <summary>What is saved for every account, by <see cref="WatchTimeEntry.Key"/>.</summary>
    internal Dictionary<string, WatchTimeEntry> ExactMinutes()
    {
        lock (_gate) return _store.All.ToDictionary(e => e.Key, StringComparer.Ordinal);
    }

    /// <summary>
    /// Puts entries in place of others, saved at once: all of them, or none and false when one is not what it was. Without
    /// triggers. Throws an <see cref="IOException"/> when it cannot be saved.
    /// </summary>
    internal bool Exchange(IReadOnlyList<(string Key, WatchTimeEntry? Before, WatchTimeEntry? After)> entries)
    {
        if (entries.Count == 0) return true;
        lock (_gate)
            if (!Same()) return false;
        var done = _store.Commit(() =>
        {
            if (!Same()) return false;
            foreach (var (_, before, after) in entries) _store.Put(after ?? before! with { Minutes = 0, OfflineMinutes = 0 });
            return true;
        });
        if (done) Changed?.Invoke();
        return done;

        bool Same() => entries.All(e => _store.Get(e.Key) == e.Before);
    }

    /// <summary>Takes everybody's minutes away, or those of one platform. Returns how many accounts had some.</summary>
    public int ResetAll(string? platform = null)
    {
        platform = string.IsNullOrWhiteSpace(platform) ? null : UserVariables.NormalizePlatform(platform);
        var count = _store.Commit(() => Remove(e => platform is null || e.Platform == platform));
        Changed?.Invoke();
        return count;
    }

    /// <summary>Who watched longest, one row per person, without the people who are left out.</summary>
    /// <param name="platform">Only people with an account there; empty = everywhere.</param>
    public IReadOnlyList<WatchTimeRow> Leaderboard(int count, string? platform = null)
    {
        platform = string.IsNullOrWhiteSpace(platform) ? null : UserVariables.NormalizePlatform(platform);
        lock (_gate)
        {
            var leftOut = LeftOut();
            var rows = new List<WatchTimeRow>();
            foreach (var (accounts, minutes) in People().OrderByDescending(p => p.Minutes).ThenBy(p => p.Accounts[0].Key, StringComparer.Ordinal))
            {
                if (rows.Count >= count) break;
                if (platform is not null && accounts.All(a => a.Platform != platform) || accounts.Any(leftOut)) continue;
                var shown = platform is null ? accounts.MaxBy(a => _store.Get(a.Key)?.Minutes ?? 0) : accounts.First(a => a.Platform == platform);
                var rank = rows.Count > 0 && rows[^1].Minutes == minutes ? rows[^1].Rank : rows.Count + 1;
                rows.Add(new(rank, shown.Platform, shown.UserId, Standing(shown, accounts).UserName, minutes));
            }
            return rows;
        }
    }

    /// <summary>A person's place on the leaderboard; 0 when they have no minutes or are left out.</summary>
    public int Place(string platform, string userId)
    {
        var who = Account(platform, userId, "");
        lock (_gate)
        {
            var mine = Accounts(who);
            var minutes = Sum(mine);
            var leftOut = LeftOut();
            if (minutes == 0 || mine.Any(leftOut)) return 0;
            return 1 + People().Count(p => p.Minutes > minutes && !p.Accounts.Any(leftOut));
        }
    }

    /// <summary>
    /// Regulars who are not left out: the ones watching now, or everybody with <paramref name="absentToo"/>. Empty while
    /// nobody can be a regular.
    /// </summary>
    /// <param name="platform">Only people with an account there; empty = everywhere.</param>
    public IReadOnlyList<WatchTimeStanding> Regulars(bool absentToo, string? platform = null)
    {
        platform = string.IsNullOrWhiteSpace(platform) ? null : UserVariables.NormalizePlatform(platform);
        lock (_gate)
        {
            if (_settings.RegularHours <= 0) return [];
            var leftOut = LeftOut();
            var here = absentToo ? null : Here();
            return People().Where(p => IsRegular(p.Minutes) && !p.Accounts.Any(leftOut))
                .Select(p => (p.Accounts, Shown: p.Accounts.Where(a => here?.Contains(a.Key) != false && (platform is null || a.Platform == platform)).ToArray()))
                .Where(p => p.Shown.Length > 0)
                .Select(p => Standing(p.Shown.MaxBy(a => _store.Get(a.Key)?.Minutes ?? 0), p.Accounts)).ToArray();
        }

        HashSet<string> Here() => _presence.Platforms.SelectMany(p => _presence.Watching(p, IntervalOf(p), _clock.Now, TimeSpan.FromMinutes(_settings.ChatMinutes)))
            .Select(w => w.Key).ToHashSet(StringComparer.Ordinal);
    }

    /// <summary>Everybody with live minutes, once. Under _gate.</summary>
    private IEnumerable<(WatchingAccount[] Accounts, long Minutes)> People()
    {
        var done = new HashSet<string>(StringComparer.Ordinal);
        foreach (var e in _store.All)
        {
            var accounts = Accounts(new(e.Platform, e.UserId, e.UserName));
            if (accounts.Length > 1 && !done.Add(accounts[0].Key)) continue;
            var minutes = accounts.Length > 1 ? Sum(accounts) : e.Minutes;
            if (minutes > 0) yield return (accounts, minutes);
        }
    }

    private int Remove(Func<WatchTimeEntry, bool> match)
    {
        var gone = _store.All.Where(match).ToArray();
        foreach (var e in gone) _store.Put(e with { Minutes = 0, OfflineMinutes = 0 });
        return gone.Length;
    }

    private static WatchingAccount Account(string platform, string userId, string userName) =>
        new(UserVariables.NormalizePlatform(platform), userId.Trim(), CleanName(userName));

    // ---- viewer data: forgetting, the YouTube rule, linked accounts, names, export ----

    string IViewerDataStore.Name => "watch time";

    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        bool Matches(WatchTimeEntry e) => match(new ViewerRef(e.Platform, e.UserId, e.UserName));
        lock (_gate)
        {
            _presence.Forget(match);
            if (!_store.All.Any(Matches)) return 0;
        }
        return _store.Commit(() => Remove(Matches));
    }

    IEnumerable<ViewerHolding> IViewerDataStore.Holdings(string platform)
    {
        platform = UserVariables.NormalizePlatform(platform);
        lock (_gate)
            return _store.All.Where(e => e.Platform == platform).Select(e => new ViewerHolding(e.UserId, e.UserName, true, Written: e.Updated)).ToArray();
    }

    void IViewerDataStore.MoveTo(IReadOnlyList<ViewerMove> moves)
    {
        lock (_gate)
            if (moves.All(m => _store.Get(m.SourceKey) is null)) return;
        _store.Commit(() =>
        {
            foreach (var (from, to) in moves)
            {
                if (_store.Get(ViewerMove.Key(from.Platform, from.UserId)) is not { } source) continue;
                var target = Account(to.Platform, to.UserId, to.UserName);
                if (target.Key == source.Key) continue;
                var entry = _store.Get(target.Key) ?? new WatchTimeEntry(target.Platform, target.UserId, target.UserName, 0, source.Updated);
                _store.Put(entry with
                {
                    Minutes = entry.Minutes + source.Minutes, OfflineMinutes = entry.OfflineMinutes + source.OfflineMinutes,
                    Updated = entry.Updated > source.Updated ? entry.Updated : source.Updated,
                });
                _store.Put(source with { Minutes = 0, OfflineMinutes = 0 });
            }
            return true;
        });
    }

    void IViewerDataStore.Rename(string platform, IReadOnlyDictionary<string, ViewerName> names)
    {
        platform = UserVariables.NormalizePlatform(platform);
        lock (_gate)
        {
            foreach (var (id, name) in names)
                if (_store.Get(ViewerMove.Key(platform, id)) is { } e && name.Replace(e.UserName) is var now && now != e.UserName)
                    _store.Put(e with { UserName = now });
            _store.SaveSoon();
        }
    }

    JsonNode? IViewerDataStore.Export(IReadOnlyList<ViewerRef> accounts)
    {
        lock (_gate)
        {
            var rows = _store.All.Where(e => accounts.Any(a => ViewerData.Same(new(e.Platform, e.UserId, e.UserName), a.Platform, a.UserId, a.UserName)))
                .Select(e => (JsonNode)new JsonObject
                {
                    ["platform"] = e.Platform, ["userId"] = e.UserId, ["userName"] = e.UserName, ["minutes"] = e.Minutes,
                    ["offlineMinutes"] = e.OfflineMinutes, ["updated"] = e.Updated.ToString("O"),
                }).ToArray();
            return rows.Length == 0 ? null : new JsonArray(rows);
        }
    }
}
