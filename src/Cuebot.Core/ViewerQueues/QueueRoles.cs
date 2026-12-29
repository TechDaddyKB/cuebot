using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;

namespace Cuebot.Core.ViewerQueues;

/// <summary>Says who is in a group: the built-in ones a chat command can use, or the streamer's own.</summary>
public sealed class QueueRoles(GroupStore? groups = null, ViewerStatusCache? status = null, WatchTimeService? watch = null,
    UserRegistry? users = null, AccountStandings? standings = null)
{
    public const string Everyone = "@Everyone";
    public const string Broadcasters = "@Broadcasters";

    internal GroupStore? Groups => groups;
    internal UserRegistry? Users => users;

    /// <summary>The groups to choose from.</summary>
    public IReadOnlyList<string> Choices =>
    [
        BuiltInGroups.Followers, BuiltInGroups.Regulars, BuiltInGroups.Subscribers, BuiltInGroups.SubscribersT2, BuiltInGroups.SubscribersT3,
        BuiltInGroups.Vips, BuiltInGroups.Moderators, .. groups?.Names.Where(n => !BuiltInGroups.IsBuiltIn(n)) ?? [],
    ];

    /// <summary>"@Subscribers, @VIPs" as a list. A group of the streamer's whose own name has a comma stays whole.</summary>
    public string[] Split(string text) => groups?.Exists(text.Trim()) == true
        ? [text.Trim()]
        : text.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    /// <summary>Asks the platform what these groups need to know. A random draw needs all eligible viewers.</summary>
    internal async Task LookUpAsync(string who, IEnumerable<QueuedViewer> viewers, CancellationToken ct, bool firstOnly = true)
    {
        if (status is null) return;
        var names = Split(who).Where(n => groups?.Exists(n) != true).ToArray();
        var follower = names.Any(BuiltInGroups.NeedsFollower);
        var tier = names.Any(BuiltInGroups.NeedsTier);
        if (!follower && !tier) return;
        foreach (var v in viewers)
        {
            ct.ThrowIfCancellationRequested();
            await status.RefreshAsync(v.Platform, v.UserId, follower, tier, ct).ConfigureAwait(false);
            if (firstOnly && IsAny(who, v)) return;   // the first one is enough, so a long queue does not ask for everybody
        }
    }

    /// <summary>In one of the groups. What a platform could not answer counts as no.</summary>
    public bool IsAny(string who, QueuedViewer viewer) => Split(who) is var names && (names.Length == 0 || names.Any(n => Is(n, viewer)));

    /// <summary>A viewer who may not take part at all.</summary>
    internal bool IsShutOut(QueuedViewer v) =>
        standings is not null && (standings.IsBanned(v.Platform, v.UserId, v.UserName) || standings.IsKnownBot(v.UserName));

    /// <summary>The roles seen last in chat, or those from joining.</summary>
    internal ChatRoles RolesOf(QueuedViewer v) => users?.RolesOf(v.Platform, v.UserId) ?? v.Roles;

    private bool Is(string group, QueuedViewer v)
    {
        if (groups?.Exists(group) == true) return groups.Contains(group, v.Platform, v.UserId, v.UserName);
        var roles = RolesOf(v);
        return group.ToUpperInvariant() switch
        {
            "@EVERYONE" => true,
            "@BROADCASTERS" => roles.HasFlag(ChatRoles.Broadcaster),
            "@MODERATORS" => (roles & (ChatRoles.Moderator | ChatRoles.Broadcaster)) != 0,
            "@VIPS" => roles.HasFlag(ChatRoles.Vip),
            "@SUBSCRIBERS" => roles.HasFlag(ChatRoles.Subscriber),
            "@SUBSCRIBERS T2+" => roles.HasFlag(ChatRoles.Subscriber) && status?.TierAtLeast(v.Platform, v.UserId, 2) == ViewerFact.Yes,
            "@SUBSCRIBERS T3" => roles.HasFlag(ChatRoles.Subscriber) && status?.TierAtLeast(v.Platform, v.UserId, 3) == ViewerFact.Yes,
            "@FOLLOWERS" => status?.Follower(v.Platform, v.UserId) == ViewerFact.Yes,
            "@REGULARS" => watch?.IsRegularForAccess(v.Platform, v.UserId) == true,
            _ => false,
        };
    }
}
