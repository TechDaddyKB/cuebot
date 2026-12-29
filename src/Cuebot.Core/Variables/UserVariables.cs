using System.Text.Json.Serialization;
using Cuebot.Core.Actions;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;

using Cuebot.Core.Users;

namespace Cuebot.Core.Variables;

/// <summary>One per-user variable as shown in the viewer.</summary>
public sealed record UserVariableInfo(
    string Platform, string UserId, string UserName, string Name, object? Value, bool Persisted, DateTimeOffset LastWrite)
{
    public string Text => VariableResolver.Format(Value);
    public string TypeName => VariableValues.TypeName(Value);
}

public sealed record UserVariableChange(
    string Platform, string UserId, string UserName, string Name, VariableChangeKind Kind, object? OldValue, object? NewValue, bool Persisted);

/// <summary>A value with everything that belongs to it, to put back exactly.</summary>
internal sealed record StoredVariable(object? Value, bool Persisted, DateTimeOffset LastWrite);

/// <summary>One value to put in place of another; null is no value.</summary>
internal sealed record VariableExchange(string Platform, string UserId, string UserName, string Name, StoredVariable? Before, StoredVariable? After);

/// <summary>On-disk shape of user-variables.json.</summary>
public sealed class UserVariablesDocument
{
    public int Version { get; set; } = 1;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<OpenStake>? OpenBets { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, DateTimeOffset>? RecentGameMessages { get; set; }

    public List<UserVariablesRecord> Users { get; set; } = [];
}

public sealed class UserVariablesRecord
{
    public string Platform { get; set; } = "";
    public string UserId { get; set; } = "";
    public string UserName { get; set; } = "";

    /// <summary>Name → value; values keep their JSON type (string, number, boolean).</summary>
    public Dictionary<string, object?> Variables { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public DateTimeOffset LastWrite { get; set; }
}

/// <summary>
/// Variables stored per viewer and platform (Streamer.bot's "user globals"). A user is identified by platform
/// (case-insensitive, stored lower-case, e.g. "twitch") and user id (exact); the latest user name is kept for
/// display and lookups. Persisted values go to user-variables.json; temporary ones last until restart or
/// <see cref="ClearTemporary"/>. Saves are debounced and done off the calling thread.
/// </summary>
public sealed partial class UserVariables : IViewerDataStore, IDisposable
{
    public const string FileName = "user-variables.json";
    private static readonly TimeSpan SaveDelay = TimeSpan.FromMilliseconds(500);

    /// <summary>The longest a change waits when others keep coming, so a crash on a busy stream loses seconds, not hours.</summary>
    private static readonly TimeSpan MaxSaveDelay = TimeSpan.FromSeconds(5);

    private readonly object _gate = new();
    private readonly object _saveGate = new();   // one save at a time, in order; taken before _gate
    private readonly Dictionary<string, UserEntry> _users = new(StringComparer.Ordinal);
    private readonly JsonFile<UserVariablesDocument>? _file;
    private readonly ITimer? _saveTimer;
    private readonly TimeProvider _clock;
    private bool _dirty;
    private long _dirtySince;

    public UserVariables(AppPaths? paths, AppLog log, TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        if (paths is null) return;
        _file = new JsonFile<UserVariablesDocument>(paths.File(FileName), log);
        _saveTimer = _clock.CreateTimer(_ => Save(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        var recovered = ReturnBets(_file.Value);
        foreach (var record in _file.Value.Users)
        {
            if (string.IsNullOrWhiteSpace(record.Platform) || string.IsNullOrEmpty(record.UserId)) continue;
            var user = GetOrAddUser(record.Platform, record.UserId, record.UserName);
            foreach (var (name, value) in record.Variables)
            {
                user.Vars[name] = new Entry(name, VariableValues.Normalize(value), true, record.LastWrite);
            }
        }
        // Written from its own copy: a failed write is tried again later, when the list below is empty.
        if (recovered) _file.SaveSnapshot(new() { RecentGameMessages = _file.Value.RecentGameMessages, Users = _file.Value.Users });
        _file.Value.Users = [];   // the live entries now hold the values
    }

    public event Action<UserVariableChange>? Changed;

    /// <summary>Goes up with every change, so a list made from the values knows when it is out of date.</summary>
    internal long Version => Interlocked.Read(ref _version);
    private long _version;

    /// <summary>Raised once after <see cref="SetMany"/>, which raises no <see cref="Changed"/> per value.</summary>
    public event Action? BulkChanged;

    /// <summary>
    /// Stores one variable for many users in a single operation and save. It does not raise <see cref="Changed"/> (so no
    /// "variable changed" trigger runs hundreds of times); <see cref="BulkChanged"/> is raised once.
    /// </summary>
    public void SetMany(string name, IReadOnlyList<(string Platform, string UserId, string? UserName, object? Value)> values, bool persist)
    {
        if (values.Count == 0) return;
        foreach (var v in values) Validate(v.Platform, v.UserId, name);
        lock (_gate)
        {
            foreach (var v in values) Store(GetOrAddUser(v.Platform, v.UserId, v.UserName), name, VariableValues.Normalize(v.Value), persist);
        }
        Interlocked.Increment(ref _version);
        BulkChanged?.Invoke();
    }

    /// <summary>One variable of every user, in no order. Unlike <see cref="Snapshot"/> it holds the lock only briefly with many viewers.</summary>
    internal IReadOnlyList<(string Platform, string UserId, string UserName, object? Value)> ValuesOf(string name)
    {
        var found = new List<(string, string, string, object?)>();
        lock (_gate)
            foreach (var u in _users.Values)
                if (u.Vars.TryGetValue(name, out var e)) found.Add((u.Platform, u.UserId, u.UserName, e.Value));
        return found;
    }

    /// <summary>One variable of every user, by <see cref="ViewerMove.Key"/>, to compare and put back.</summary>
    internal Dictionary<string, StoredVariable> ExactValues(string name)
    {
        var found = new Dictionary<string, StoredVariable>(StringComparer.Ordinal);
        lock (_gate)
            foreach (var u in _users.Values)
                if (u.Vars.TryGetValue(name, out var e)) found[ViewerMove.Key(u.Platform, u.UserId)] = new(e.Value, e.Persisted, e.LastWrite);
        return found;
    }

    /// <summary>What these variables hold now, in the same order; null for one that is not there.</summary>
    internal IReadOnlyList<StoredVariable?> Stored(IEnumerable<(string Platform, string UserId, string Name)> keys)
    {
        lock (_gate)
            return [.. keys.Select(k => _users.TryGetValue(Key(k.Platform, k.UserId), out var user) && user.Vars.TryGetValue(k.Name, out var e)
                ? new StoredVariable(e.Value, e.Persisted, e.LastWrite) : null)];
    }

    /// <summary>
    /// Puts values in place of others: all of them, or none and false when one is not what it was. Names of known users
    /// stay. No <see cref="Changed"/>, and <see cref="BulkChanged"/> once.
    /// </summary>
    internal bool Exchange(IReadOnlyList<VariableExchange> values)
    {
        if (values.Count == 0) return true;
        lock (_gate)
        {
            foreach (var v in values)
            {
                var now = _users.TryGetValue(Key(v.Platform, v.UserId), out var user) && user.Vars.TryGetValue(v.Name, out var e) ? new StoredVariable(e.Value, e.Persisted, e.LastWrite) : null;
                if (now != v.Before) return false;
            }
            foreach (var v in values)
            {
                if (v.After is { } after)
                {
                    var known = _users.ContainsKey(Key(v.Platform, v.UserId));
                    GetOrAddUser(v.Platform, v.UserId, known ? null : v.UserName).Vars[v.Name] = new Entry(v.Name, after.Value, after.Persisted, after.LastWrite);
                }
                else if (_users.TryGetValue(Key(v.Platform, v.UserId), out var user))
                {
                    user.Vars.Remove(v.Name);
                    RemoveIfEmpty(user);
                }
            }
            if (values.Any(v => v.Before?.Persisted == true || v.After?.Persisted == true)) MarkDirty();
        }
        Interlocked.Increment(ref _version);
        BulkChanged?.Invoke();
        return true;
    }

    // The backup runs without holding either store lock. Compare immutable entry identities under Locked
    // before deleting anything, including balances first created while the backup was running.
    internal (bool Any, Func<bool> Unchanged) BeforeReset(string name)
    {
        lock (_gate)
        {
            var entries = Entries().ToArray();
            if (entries.Any(e => !e.Persisted)) throw new IOException("Temporary balances cannot be backed up.");
            return (entries.Length > 0, () => entries.SequenceEqual(Entries(), ReferenceEqualityComparer.Instance));
        }

        IEnumerable<Entry> Entries() => _users.Values.Select(u => u.Vars.GetValueOrDefault(name)).OfType<Entry>();
    }

    /// <summary>Deletes one variable of every user like <see cref="SetMany"/>: <see cref="BulkChanged"/> once, no <see cref="Changed"/> each.</summary>
    internal int DeleteMany(string name)
    {
        var count = 0;
        lock (_gate)
            foreach (var user in _users.Values.ToArray())
            {
                if (!user.Vars.Remove(name, out var old)) continue;
                DropBets(user, name);
                count++;
                if (old.Persisted) MarkDirty();
                RemoveIfEmpty(user);
            }
        if (count > 0) Interlocked.Increment(ref _version);
        return count;
    }

    internal void NotifyReset() => BulkChanged?.Invoke();

    public object? Get(string platform, string userId, string name)
    {
        TryGet(platform, userId, name, out var value);
        return value;
    }

    public string? GetText(string platform, string userId, string name) =>
        TryGet(platform, userId, name, out var value) ? VariableResolver.Format(value) : null;

    public bool TryGet(string platform, string userId, string name, out object? value)
    {
        lock (_gate)
        {
            if (_users.TryGetValue(Key(platform, userId), out var user) && user.Vars.TryGetValue(name, out var e))
            {
                value = e.Value;
                return true;
            }
        }
        value = null;
        return false;
    }

    /// <summary>All variables of one user (name → value).</summary>
    public IReadOnlyDictionary<string, object?> GetAll(string platform, string userId)
    {
        lock (_gate)
        {
            return _users.TryGetValue(Key(platform, userId), out var user)
                ? user.Vars.Values.ToDictionary(e => e.Name, e => e.Value, StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        }
    }

    /// <summary>Stores a value; <paramref name="userName"/> (when not empty) updates the remembered name.</summary>
    public void Set(string platform, string userId, string? userName, string name, object? value, bool persist)
    {
        Validate(platform, userId, name);
        value = VariableValues.Normalize(value);
        UserVariableChange change;
        lock (_gate) change = Store(GetOrAddUser(platform, userId, userName), name, value, persist);
        Raise(change);
    }

    // A points transaction reads the linked accounts and applies the whole batch under the same lock.
    // Notify only after the wallet and command timers have both committed.
    internal T Locked<T>(Func<T> action)
    {
        lock (_gate) return action();
    }

    internal Action SetBalances(IReadOnlyList<(string Platform, string Id, string? User, string Name, long Value)> writes)
    {
        foreach (var w in writes) Validate(w.Platform, w.Id, w.Name);
        var changes = writes.Select(w => Store(GetOrAddUser(w.Platform, w.Id, w.User), w.Name, w.Value, true, planned: true)).ToArray();
        return () =>
        {
            foreach (var change in changes) Raise(change);
        };
    }

    // Under Locked: the credited wallets and the removal of the old accounts belong to one file snapshot.
    // A chat earning after this point starts a fresh account and must survive the other stores' cleanup.
    internal Action MoveBalances(IReadOnlyList<(string Platform, string Id, string? User, string Name, long Value)> writes,
        IReadOnlyList<ViewerMove> moves)
    {
        foreach (var move in moves)
            for (var i = 0; i < _bets.Count; i++)
                if (_bets[i].Key == move.SourceKey)
                    _bets[i] = _bets[i] with { Platform = move.To.Platform, Id = move.To.UserId };
        var notify = SetBalances(writes);
        var removed = new List<UserVariableChange>();
        foreach (var (from, _) in moves)
        {
            if (!_users.Remove(Key(from.Platform, from.UserId), out var user)) continue;
            removed.AddRange(user.Vars.Values.Select(e => Deleted(user, e)));
            MarkDirty();
        }
        return () =>
        {
            notify();
            foreach (var change in removed) Raise(change);
        };
    }

    internal void FlushChecked()
    {
        Save();
        if (_file?.TrySave() is { } error) throw new IOException("Could not save viewer balances.", error);
    }

    /// <summary>Atomically adds <paramref name="amount"/> (negative to decrement); missing starts at 0. Returns the new value.</summary>
    /// <exception cref="InvalidOperationException">The current value is not a number.</exception>
    public object Increment(string platform, string userId, string? userName, string name, decimal amount, bool persist)
    {
        Validate(platform, userId, name);
        UserVariableChange change;
        object result;
        lock (_gate)
        {
            var user = GetOrAddUser(platform, userId, userName);
            var current = user.Vars.TryGetValue(name, out var e) ? e.Value : null;
            try
            {
                result = VariableValues.Add(current, amount);
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException($"User variable '{name}' of {user.UserName}: {ex.Message}", ex);
            }
            change = Store(user, name, result, persist);
        }
        Raise(change);
        return result;
    }

    public bool Delete(string platform, string userId, string name)
    {
        UserVariableChange? change = null;
        var erasedBet = false;
        lock (_gate)
        {
            if (_users.TryGetValue(Key(platform, userId), out var user) && user.Vars.Remove(name, out var old))
            {
                erasedBet = DropBets(user, name);
                change = Deleted(user, old);
                if (old.Persisted) MarkDirty();
                RemoveIfEmpty(user);
            }
        }
        if (change is null) return false;
        if (erasedBet) FlushChecked();
        Raise(change);
        return true;
    }

    /// <summary>Deletes a variable from every user (optionally of one platform). Returns how many were removed.</summary>
    public int DeleteForAllUsers(string name, string? platform = null) =>
        RemoveWhere(platform, null, e => string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Deletes all variables of one user.</summary>
    public int DeleteUser(string platform, string userId) => RemoveWhere(platform, userId, _ => true);

    /// <summary>Deletes every temporary variable (optionally of one platform).</summary>
    public int ClearTemporary(string? platform = null) => RemoveWhere(platform, null, e => !e.Persisted);

    /// <summary>Deletes everything (optionally of one platform).</summary>
    public int Clear(string? platform = null) => RemoveWhere(platform, null, _ => true);

    /// <summary>Finds a known user's id by (case-insensitive) user name on a platform.</summary>
    public string? FindUserId(string platform, string userName)
    {
        var p = NormalizePlatform(platform);
        lock (_gate)
        {
            foreach (var user in _users.Values)
            {
                if (user.Platform == p && string.Equals(user.UserName, userName, StringComparison.OrdinalIgnoreCase)) return user.UserId;
            }
        }
        return null;
    }

    /// <summary>Platforms that currently have user variables, sorted.</summary>
    public IReadOnlyList<string> Platforms()
    {
        lock (_gate) return _users.Values.Select(u => u.Platform).Distinct().Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>Rows for the viewer, filtered by platform and/or user, sorted by platform, user name, variable.</summary>
    public IReadOnlyList<UserVariableInfo> Snapshot(string? platform = null, string? userId = null, bool? persisted = null)
    {
        var p = platform is null ? null : NormalizePlatform(platform);
        lock (_gate)
        {
            return _users.Values
                .Where(u => (p is null || u.Platform == p) && (userId is null || u.UserId == userId))
                .SelectMany(u => u.Vars.Values
                    .Where(e => persisted is null || e.Persisted == persisted)
                    .Select(e => new UserVariableInfo(u.Platform, u.UserId, u.UserName, e.Name, e.Value, e.Persisted, e.LastWrite)))
                .OrderBy(i => i.Platform, StringComparer.Ordinal)
                .ThenBy(i => i.UserName, StringComparer.OrdinalIgnoreCase)
                .ThenBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
    }

    /// <summary>Writes pending changes to disk now.</summary>
    public void Flush() => Save();

    public static string NormalizePlatform(string platform) => platform.Trim().ToLowerInvariant();

    /// <summary>
    /// The platform an action run belongs to: the "platform" argument, else the prefix of the event type
    /// ("twitch.follow" → "twitch"). Null when neither is present.
    /// </summary>
    public static string? PlatformFromArgs(IReadOnlyDictionary<string, object?> args)
    {
        if (args.TryGetValue("platform", out var p) && p is string s && s.Trim().Length > 0) return NormalizePlatform(s);
        if (args.TryGetValue("eventType", out var t) && t is string type)
        {
            var dot = type.IndexOf('.');
            if (dot > 0) return NormalizePlatform(type[..dot]);
        }
        return null;
    }

    private static void Validate(string platform, string userId, string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(platform);
        ArgumentException.ThrowIfNullOrEmpty(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
    }

    private static string Key(string platform, string userId) => NormalizePlatform(platform) + "\u001f" + userId;

    private UserEntry GetOrAddUser(string platform, string userId, string? userName)
    {
        var key = Key(platform, userId);
        if (!_users.TryGetValue(key, out var user))
        {
            user = new UserEntry(NormalizePlatform(platform), userId) { UserName = string.IsNullOrWhiteSpace(userName) ? userId : userName };
            _users[key] = user;
        }
        else if (!string.IsNullOrWhiteSpace(userName) && user.UserName != userName)
        {
            user.UserName = userName;
            if (user.Vars.Values.Any(e => e.Persisted)) MarkDirty();
        }
        return user;
    }

    // Planned: a points transaction that has already worked out the room for open bets, or gives back what it took.
    private UserVariableChange Store(UserEntry user, string name, object? value, bool persist, bool planned = false)
    {
        if (!planned && _bets.Count > 0 && Held(user.Platform, user.UserId, name) is > 0 and var reserved)
        {
            var limit = _bets.Where(b => b.Key == ViewerMove.Key(user.Platform, user.UserId) &&
                string.Equals(b.Variable, name, StringComparison.OrdinalIgnoreCase)).Min(b => b.Limit);
            if (!persist || !VariableValues.TryGetNumber(value, out var n) || n < 0 || decimal.Truncate(n) != n || n > limit - reserved)
                throw new InvalidOperationException("Keep room for the open chat game bet or cancel the game first.");
        }
        var existed = user.Vars.TryGetValue(name, out var old);
        var key = old?.Name ?? name;
        user.Vars[key] = new Entry(key, value, persist, _clock.GetUtcNow());
        if (persist || old?.Persisted == true) MarkDirty();
        return new UserVariableChange(user.Platform, user.UserId, user.UserName, key,
            existed ? VariableChangeKind.Updated : VariableChangeKind.Created, old?.Value, value, persist);
    }

    string IViewerDataStore.Name => "user variables";

    /// <summary>Worth keeping: any saved value that is not empty, zero or false (points, minutes, custom values).</summary>
    IEnumerable<ViewerHolding> IViewerDataStore.Holdings(string platform)
    {
        var p = NormalizePlatform(platform);
        lock (_gate)
            return _users.Values.Where(u => u.Platform == p).Select(u => new ViewerHolding(u.UserId, u.UserName == u.UserId ? "" : u.UserName,
                u.Vars.Values.Any(e => e.Persisted && HasValue(e.Value)) || _bets.Any(b => b.Key == ViewerMove.Key(p, u.UserId)),
                Written: u.Vars.Values.Max(e => e.LastWrite) is var last && last == default ? null : last)).ToArray();

        static bool HasValue(object? value) => value switch
        {
            null or false => false,
            string text => text.Length > 0,
            _ => !VariableValues.TryGetNumber(value, out var number) || number != 0,
        };
    }

    void IViewerDataStore.Rename(string platform, IReadOnlyDictionary<string, ViewerName> names)
    {
        lock (_gate)
            foreach (var (id, name) in names)
                if (_users.TryGetValue(Key(platform, id), out var user)) GetOrAddUser(platform, id, name.Replace(user.UserName));
    }

    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        var users = 0;
        var erasedBet = false;
        var changes = new List<UserVariableChange>();
        lock (_gate)
        {
            foreach (var (key, user) in _users.ToArray())
            {
                if (!match(new ViewerRef(user.Platform, user.UserId, user.UserName))) continue;
                erasedBet |= DropBets(user);
                users++;
                foreach (var entry in user.Vars.Values)
                {
                    changes.Add(Deleted(user, entry));
                    if (entry.Persisted) MarkDirty();
                }
                _users.Remove(key);
            }
        }
        if (erasedBet) FlushChecked();
        foreach (var change in changes) Raise(change);
        return users;
    }

    private int RemoveWhere(string? platform, string? userId, Func<Entry, bool> predicate)
    {
        var p = platform is null ? null : NormalizePlatform(platform);
        var erasedBet = false;
        var changes = new List<UserVariableChange>();
        lock (_gate)
        {
            foreach (var user in _users.Values.ToArray())
            {
                if ((p is not null && user.Platform != p) || (userId is not null && user.UserId != userId)) continue;
                foreach (var entry in user.Vars.Values.Where(predicate).ToArray())
                {
                    erasedBet |= DropBets(user, entry.Name);
                    user.Vars.Remove(entry.Name);
                    changes.Add(Deleted(user, entry));
                    if (entry.Persisted) MarkDirty();
                }
                RemoveIfEmpty(user);
            }
        }
        if (erasedBet) FlushChecked();
        foreach (var change in changes) Raise(change);
        return changes.Count;
    }

    private static UserVariableChange Deleted(UserEntry user, Entry old) =>
        new(user.Platform, user.UserId, user.UserName, old.Name, VariableChangeKind.Deleted, old.Value, null, old.Persisted);

    private void RemoveIfEmpty(UserEntry user)
    {
        if (user.Vars.Count == 0) _users.Remove(Key(user.Platform, user.UserId));
    }

    private void MarkDirty()
    {
        if (_file is null) return;
        if (!_dirty) _dirtySince = _clock.GetTimestamp();
        _dirty = true;
        var left = MaxSaveDelay - _clock.GetElapsedTime(_dirtySince);
        _saveTimer?.Change(left < TimeSpan.Zero ? TimeSpan.Zero : left < SaveDelay ? left : SaveDelay, Timeout.InfiniteTimeSpan);
    }

    // Under the lock. A copy of what is saved, in the order of the file.
    private List<UserVariablesRecord> SavedUsers()
    {
        var users = new List<UserVariablesRecord>(_users.Count);
        foreach (var user in _users.Values)
        {
            UserVariablesRecord? row = null;
            foreach (var entry in user.Vars.Values)
            {
                if (!entry.Persisted) continue;
                row ??= new() { Platform = user.Platform, UserId = user.UserId, UserName = user.UserName };
                row.Variables.Add(entry.Name, entry.Value);
                if (entry.LastWrite > row.LastWrite) row.LastWrite = entry.LastWrite;
            }
            if (row is not null) users.Add(row);
        }
        return users;
    }

    private static List<UserVariablesRecord> Sorted(List<UserVariablesRecord> users)
    {
        users.Sort(static (a, b) =>
        {
            var order = string.CompareOrdinal(a.Platform, b.Platform);
            return order != 0 ? order : string.CompareOrdinal(a.UserId, b.UserId);
        });
        return users;
    }

    private void Save()
    {
        if (_file is null) return;
        lock (_saveGate)
        {
            UserVariablesDocument document;
            lock (_gate)
            {
                if (!_dirty) return;
                _dirty = false;
                _file.Value.RecentGameMessages = RecentMessages();
                document = new() { OpenBets = _bets.Count == 0 ? null : [.. _bets], RecentGameMessages = _file.Value.RecentGameMessages, Users = SavedUsers() };
            }
            // Sorting and writing take longest with many viewers, so points and variables stay usable meanwhile.
            document.Users = Sorted(document.Users);
            _file.SaveSnapshot(document);
        }
    }

    private void Raise(UserVariableChange change)
    {
        Interlocked.Increment(ref _version);
        Changed?.Invoke(change);
    }

    public void Dispose()
    {
        _saveTimer?.Dispose();
        Save();
        _file?.Dispose();
    }

    private sealed class UserEntry(string platform, string userId)
    {
        public string Platform { get; } = platform;
        public string UserId { get; } = userId;
        public string UserName { get; set; } = userId;
        public Dictionary<string, Entry> Vars { get; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private sealed record Entry(string Name, object? Value, bool Persisted, DateTimeOffset LastWrite);
}
