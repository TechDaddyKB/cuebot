using Cuebot.Core.Chat;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Points;

public enum PointsBulkChange { Add, Remove, Set }

public sealed partial class PointsService
{
    /// <summary>True when the viewer counts as present (chatted recently, or listed by the platform).</summary>
    public bool IsPresent(string platform, string userId) =>
        _users?.PresentUsers(platform).Any(u => u.UserId == userId) == true;

    /// <summary>
    /// Changes many balances in one operation: one save and one <see cref="Changed"/> (reason "bulk", no user), so no
    /// "variable changed" or "points threshold reached" trigger runs once per viewer. Excluded users and, when the
    /// currency hides them, bots are left alone; linked accounts count as one viewer; balances stay within 0 and the
    /// currency's maximum. <paramref name="presentOnly"/> false means everyone Cuebot has seen or who holds a balance.
    /// Returns how many viewers were changed or already had the result.
    /// </summary>
    /// <exception cref="InvalidOperationException">Unknown group or currency.</exception>
    public int ChangeMany(PointsBulkChange mode, long amount, bool presentOnly, ChatRoles role = ChatRoles.None, string? group = null,
        string? platform = null, bool applyMultipliers = false, string? currency = null)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (amount < 0) throw new InvalidOperationException("The amount cannot be below zero");
        group = group?.Trim();
        if (string.IsNullOrEmpty(group)) group = null;
        if (group is not null && _groups?.Exists(group) != true) throw new InvalidOperationException($"Unknown group '{group}'");
        var filter = string.IsNullOrWhiteSpace(platform) ? null : UserVariables.NormalizePlatform(platform);

        PointsCurrency c, rules;
        lock (_gate)
        {
            c = Resolve(currency);
            rules = Json.Clone(c);
        }

        var people = new Dictionary<string, (string Platform, string UserId, string Name, UserRecord? User)>(StringComparer.Ordinal);
        var known = _users?.All().Where(u => u.UserId.Length > 0).ToDictionary(u => UserKey(u.Platform, u.UserId), StringComparer.Ordinal)
                    ?? new Dictionary<string, UserRecord>(StringComparer.Ordinal);
        void Add(string p, string id, string name, UserRecord? user)
        {
            if (id.Length == 0 || filter is not null && UserVariables.NormalizePlatform(p) != filter) return;
            people.TryAdd(UserKey(p, id), (p, id, name, user));
        }
        foreach (var u in presentOnly ? _users?.PresentUsers(filter) ?? [] : [.. known.Values])
            Add(u.Platform, u.UserId, u.DisplayName.Length > 0 ? u.DisplayName : u.UserName, u);
        if (!presentOnly)
            foreach (var v in _vars.Snapshot(filter).Where(v => string.Equals(v.Name, rules.VariableName, StringComparison.OrdinalIgnoreCase)))
                Add(v.Platform, v.UserId, v.UserName, known.GetValueOrDefault(UserKey(v.Platform, v.UserId)));

        bool Excluded((string Platform, string UserId, string Name, UserRecord? User) who)
        {
            bool Named(IEnumerable<string> names) =>
                IsIgnored(names, who.Name) || IsIgnored(names, who.User?.UserName) || IsIgnored(names, who.User?.DisplayName);
            return Named(rules.IgnoredUsers) || InIgnoredGroup(rules.IgnoredGroups, who.Platform, who.UserId, who.Name) || rules.HideBots && (who.User?.IsBotAccount == true || Named(rules.KnownBots));
        }
        // Snapshot links once. Looking up every viewer separately scans every link group each time.
        var linked = new Dictionary<string, List<LinkedAccount>>(StringComparer.Ordinal);
        var excluded = new HashSet<string>(StringComparer.Ordinal);
        foreach (var accounts in _links?.Groups ?? [])
        {
            var members = accounts.Accounts;
            var skip = members.Any(a => Excluded((a.Platform, a.UserId, a.UserName, known.GetValueOrDefault(a.Key))));
            foreach (var member in members)
            {
                linked[member.Key] = members;
                if (skip) excluded.Add(member.Key);
            }
        }
        var chosen = people.Values
            .Where(w => !Excluded(w) && !excluded.Contains(UserKey(w.Platform, w.UserId)))
            .Where(w => role == ChatRoles.None || w.User is not null && (w.User.Roles & role) != ChatRoles.None)
            .Where(w => group is null || _groups!.GroupsOf(w.Platform, w.UserId, w.User?.UserName ?? w.Name).Contains(group, StringComparer.OrdinalIgnoreCase))
            .ToArray();

        // Read watch-time membership before taking the wallet lock.
        var factors = applyMultipliers && mode == PointsBulkChange.Add && amount > 0
            ? chosen.ToDictionary(w => UserKey(w.Platform, w.UserId), w => Multiplier(w.Platform, w.UserId, w.Name, currency, w.User?.Roles))
            : null;
        var writes = new List<(string Platform, string UserId, string? UserName, object? Value)>();
        var changed = 0;
        lock (_gate)
        {
            var wallets = new HashSet<string>(StringComparer.Ordinal);
            foreach (var who in chosen)
            {
                // Linked accounts share one balance: change it once.
                var key = UserKey(who.Platform, who.UserId);
                var members = linked.GetValueOrDefault(key);
                if (!wallets.Add(members?[0].Key ?? key)) continue;
                LinkedAccount[] wallet = [new(who.Platform, who.UserId, who.Name), .. members?.Where(a => a.Key != key) ?? []];
                var paid = amount;
                if (factors is not null)
                {
                    var factor = factors[key];
                    paid = factor >= (decimal)long.MaxValue / amount ? long.MaxValue
                        : (long)Math.Round(amount * factor, MidpointRounding.AwayFromZero);
                }
                var old = wallet.Sum(a => ReadOwn(c, a.Platform, a.UserId));
                var value = mode switch
                {
                    PointsBulkChange.Add => old + Math.Min(paid, long.MaxValue - old),
                    PointsBulkChange.Remove => old - Math.Min(paid, old),
                    _ => paid,
                };
                changed++;
                if (value != old || mode == PointsBulkChange.Set)
                    Write(c, who.Platform, who.UserId, who.Name.Length > 0 ? who.Name : null, value, "bulk",
                        (p, id, name, balance) => writes.Add((p, id, name, balance)), wallet);
            }
            _vars.SetMany(c.VariableName, writes, persist: true);
        }
        if (writes.Count > 0) Changed?.Invoke(new PointsChange(filter ?? "", "", "", 0, 0, "bulk", c.Name));
        return changed;
    }
}
