using System.Text.Json;
using System.Text.Json.Serialization;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;

namespace Cuebot.Core.Variables;

/// <summary>One share of an open bet. No player names, outcomes or instructions to pay a prize.</summary>
public sealed record OpenStake(Guid Round, string Platform, string Id, string Variable, long Amount)
{
    [JsonIgnore] internal bool QueuePrice { get; init; }
    [JsonIgnore] internal long Limit { get; init; } = long.MaxValue;
    [JsonIgnore] internal string Key => ViewerMove.Key(Platform, Id);
}

public sealed partial class UserVariables
{
    private List<OpenStake> _bets = [];

    internal IReadOnlyList<OpenStake> Bets => _bets; // only under Locked
    internal long Held(string platform, string id, string name)
    {
        lock (_gate)
            return _bets.Count == 0 ? 0 : _bets.Where(b => b.Key == ViewerMove.Key(platform, id) &&
                string.Equals(b.Variable, name, StringComparison.OrdinalIgnoreCase)).Sum(b => b.Amount);
    }

    // Under Locked. An unanswered queue charge and its debit must reach the same snapshot.
    internal void HoldQueuePrice(IEnumerable<OpenStake> shares) => _bets.AddRange(shares);

    internal bool ReleaseQueuePrice(Guid receipt)
    {
        if (_bets.RemoveAll(b => b.Round == receipt) == 0) return false;
        MarkDirty();
        return true;
    }

    private bool DropBets(UserEntry user, string? name = null) =>
        _bets.Count > 0 && _bets.RemoveAll(b => b.Key == ViewerMove.Key(user.Platform, user.UserId) &&
            (name is null || string.Equals(b.Variable, name, StringComparison.OrdinalIgnoreCase))) > 0;

    // The marker and the debit always live in the same atomic file. Recovery is a pure transformation
    // of that file: even interruption before the rename leaves exactly the same refund to do next time.
    private static bool ReturnBets(UserVariablesDocument doc)
    {
        if (doc.OpenBets is not { Count: > 0 } bets) return false;
        // An edited or damaged entry is skipped: it must never stop Cuebot from starting.
        var users = doc.Users.Where(u => u is { Platform: not null, UserId: not null, Variables: not null })
            .ToLookup(u => ViewerMove.Key(u.Platform, u.UserId));
        foreach (var bet in bets)
        {
            if (bet is not { Platform: not null, Id: not null, Variable: not null, Amount: > 0 }) continue;
            foreach (var user in users[bet.Key])
            {
                var key = user.Variables.Keys.FirstOrDefault(k => string.Equals(k, bet.Variable, StringComparison.OrdinalIgnoreCase));
                if (key is null) continue;
                var old = Points.PointsService.ToLong(VariableValues.Normalize(user.Variables[key]));
                user.Variables[key] = (long)Math.Min(long.MaxValue, (decimal)old + bet.Amount);
                break;
            }
        }
        doc.OpenBets = null;
        return true;
    }

    /// <summary>Back up available balances with their stakes returned. Leave all ordinary files byte-for-byte alone.</summary>
    public static bool CopyWithoutBets(Stream source, Stream target)
    {
        var position = source.Position;
        source.Position = 0;
        Span<byte> prefix = stackalloc byte[256];
        var bytes = source.ReadAtLeast(prefix, prefix.Length, throwOnEndOfStream: false);
        source.Position = position;
        if (prefix[..bytes].IndexOf("\"openBets\""u8) < 0 && prefix[..bytes].IndexOf("\"recentGameMessages\""u8) < 0) return false;
        source.Position = 0;
        UserVariablesDocument? doc = null;
        try { doc = JsonSerializer.Deserialize<UserVariablesDocument>(source, Json.Options); }
        catch (JsonException) { }   // damaged: keep it as it is, a backup of everything else must not fail over it
        if (doc is not { Users: not null } || doc.OpenBets is null && doc.RecentGameMessages is null) { source.Position = position; return false; }
        ReturnBets(doc);
        doc.RecentGameMessages = null;
        JsonSerializer.Serialize(target, doc, Json.Options);
        return true;
    }

    // Only a fingerprint of the platform message ID. No chat text or player identifier.
    private Dictionary<string, DateTimeOffset>? RecentMessages()
    {
        var now = _clock.GetUtcNow();
        var recent = _file?.Value.RecentGameMessages?.Where(m => m.Value > now).ToDictionary();
        return recent is { Count: > 0 } ? recent : null;
    }

    internal bool AlreadyPlayed(string key) => _file?.Value.RecentGameMessages?.GetValueOrDefault(key) > _clock.GetUtcNow();

    internal T WithBetLock<T>(Func<T> action)
    {
        lock (_saveGate) lock (_gate) return action();
    }

    // Under WithBetLock. Stage only affected accounts, restore their old entries on a failed save.
    // Without save, the caller settles or returns the bet next, under the same lock, and that saves both.
    internal Action CommitBets(List<OpenStake> bets, IReadOnlyList<(string Platform, string Id, string? User, string Name, long Value)> writes, string? messageKey = null, bool save = true)
    {
        var previous = _bets;
        var before = writes.Select(w => Key(w.Platform, w.Id)).Distinct().ToDictionary(k => k, k => _users.GetValueOrDefault(k));
        foreach (var (key, user) in before)
        {
            if (user is null) continue;
            var copy = new UserEntry(user.Platform, user.UserId) { UserName = user.UserName };
            foreach (var pair in user.Vars) copy.Vars.Add(pair.Key, pair.Value);
            _users[key] = copy;
        }
        try
        {
            _bets = bets;
            var notify = SetBalances(writes);
            if (_file is not null)
            {
                var recent = RecentMessages();
                if (messageKey is not null) (recent ??= [])[messageKey] = _clock.GetUtcNow().AddMinutes(5);
                if (!save)
                {
                    _file.Value.RecentGameMessages = recent;
                    return notify;   // SetBalances has asked for a save
                }
                _file.ReplaceNow(new UserVariablesDocument
                {
                    RecentGameMessages = recent,
                    OpenBets = bets.Count == 0 ? null : [.. bets],
                    Users = Sorted(SavedUsers()),
                });
                _file.Value.Users = [];   // the live entries hold the values
                _dirty = false;
            }
            return notify;
        }
        catch
        {
            _bets = previous;
            foreach (var (key, user) in before)
                if (user is null) _users.Remove(key);
                else _users[key] = user;
            throw;
        }
    }
}
