using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Points;

/// <summary>Extra points for groups while watching (<see cref="PointsCurrency.GroupExtras"/>).</summary>
public sealed partial class PointsService
{
    private readonly Func<ViewerStatusCache?>? _status;
    private readonly WatchTimeService? _watch;
    private readonly object _lookupGate = new();
    private volatile bool _disposed;

    /// <summary>Payouts that wait for the platform to say whether somebody follows.</summary>
    internal Task LookupsDone { get; private set; } = Task.CompletedTask;

    private void PayWithExtra(UserRecord user, string name, long amount, string currency)
    {
        var extra = Extra(user, name, currency, out var ask);
        if (!ask)
        {
            Pay(extra);
            return;
        }
        // One at a time: a payout may cover many viewers, and each question is a call to the platform.
        lock (_lookupGate) LookupsDone = PayLater(LookupsDone);

        async Task PayLater(Task before)
        {
            await Task.Yield();   // never pay while holding the gate
            await before.ConfigureAwait(false);
            if (_disposed) return;
            try
            {
                await _status!()!.RefreshAsync(user.Platform, user.UserId, follower: true, tier: false).ConfigureAwait(false);
                if (!_disposed) Pay(Extra(user, name, currency, out _));
            }
            catch (Exception ex)
            {
                _log.Error("Points", "Could not pay a viewer for watching", ex);
            }
        }

        void Pay(long more)
        {
            if (amount == 0 && more == 0) return;
            var factor = Multiplier(user.Platform, user.UserId, name, currency);
            var paid = amount > 0 && factor >= (decimal)long.MaxValue / amount ? long.MaxValue
                : (long)Math.Round(amount * factor, MidpointRounding.AwayFromZero);
            var total = paid + Math.Min(more, long.MaxValue - paid);
            Add(user.Platform, user.UserId, name, total, "present", currency, ranks: true, capAddition: true);
        }
    }

    /// <summary>
    /// The highest extra that applies. <paramref name="ask"/>: being a follower would raise it, and that is not known yet.
    /// A stored group wins over a built-in one with the same name, as in commands.
    /// </summary>
    private long Extra(UserRecord user, string name, string currency, out bool ask)
    {
        ask = false;
        KeyValuePair<string, long>[] extras;
        int tier;
        lock (_gate)
        {
            extras = Find(currency)?.GroupExtras?.ToArray() ?? [];
            tier = _tiers.GetValueOrDefault(UserKey(user.Platform, user.UserId));
        }
        if (extras.Length == 0) return 0;
        var groups = _groups?.GroupsOf(UserVariables.NormalizePlatform(user.Platform), user.UserId, name) ?? [];
        var roles = user.Roles;
        long best = 0, follower = 0;
        foreach (var (group, amount) in extras)
        {
            if (_groups?.Exists(group) == true)
            {
                if (groups.Contains(group, StringComparer.OrdinalIgnoreCase)) best = Math.Max(best, amount);
            }
            else if (BuiltInGroups.NeedsFollower(group)) follower = amount;
            else if (Is(group, BuiltInGroups.Moderators) && (roles & (ChatRoles.Moderator | ChatRoles.Broadcaster)) != 0
                     || Is(group, BuiltInGroups.Vips) && roles.HasFlag(ChatRoles.Vip)
                     || Is(group, BuiltInGroups.Subscribers) && (roles.HasFlag(ChatRoles.Subscriber) || tier > 0)
                     || BuiltInGroups.IsRegulars(group) && _watch?.IsRegular(user.Platform, user.UserId) == true
                     || Is(group, BuiltInGroups.SubscribersT2) && tier >= 2
                     || Is(group, BuiltInGroups.SubscribersT3) && tier >= 3)
                best = Math.Max(best, amount);
        }
        if (follower <= best) return best;
        switch (_status?.Invoke()?.Follower(user.Platform, user.UserId))
        {
            case ViewerFact.Yes: return follower;
            case ViewerFact.Unknown: ask = true; break;
        }
        return best;

        static bool Is(string group, string name) => string.Equals(group, name, StringComparison.OrdinalIgnoreCase);
    }
}
