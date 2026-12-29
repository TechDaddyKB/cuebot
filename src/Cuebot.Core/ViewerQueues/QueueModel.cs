using System.Text.Json.Serialization;
using Cuebot.Core.Chat;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Core.ViewerQueues;

/// <summary>Someone waiting in the viewer queue.</summary>
public sealed class QueuedViewer
{
    /// <summary>Of this place in the queue, not of the viewer: overlay pages get it.</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>Lower case ("twitch").</summary>
    public string Platform { get; set; } = "";
    public string UserId { get; set; } = "";

    /// <summary>The login name, for a mention in chat.</summary>
    public string UserName { get; set; } = "";
    public string DisplayName { get; set; } = "";

    /// <summary>Their roles when they joined.</summary>
    public ChatRoles Roles { get; set; }

    /// <summary>What they typed after the command they joined with.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public string? Input { get; set; }

    /// <summary>They were put at the front: subscribers who go first line up behind them.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Front { get; set; }

    public DateTimeOffset JoinedAt { get; set; }

    [JsonIgnore]
    public string ShownName => DisplayName.Length > 0 ? DisplayName : UserName;

    internal string Key => ViewerMove.Key(Platform, UserId);
    internal ViewerRef Ref => new(Platform, UserId, UserName);

    public static QueuedViewer Of(string platform, string userId, string userName, string displayName = "", ChatRoles roles = ChatRoles.None, string input = "") => new()
    {
        Platform = UserVariables.NormalizePlatform(platform), UserId = userId.Trim(), UserName = userName.Trim().TrimStart('@'),
        DisplayName = displayName.Trim(), Roles = roles, Input = input.Trim() is { Length: > 0 } text ? text : null,
    };

    internal QueuedViewer Copy() => (QueuedViewer)MemberwiseClone();
}

public sealed class ViewerQueueSettings
{
    /// <summary>The groups who may join, with commas between them (@Subscribers, @VIPs, a group of your own); empty = everyone.</summary>
    public string Who { get; set; } = "";

    /// <summary>New subscribers line up behind the subscribers and before everybody else.</summary>
    public bool SubscribersFirst { get; set; }

    /// <summary>Most viewers at a time; 0 = no limit of your own (<see cref="ViewerQueue.MostViewers"/>).</summary>
    public int MaxSize { get; set; }

    /// <summary>A person with several linked accounts gets one place.</summary>
    public bool OnePlacePerPerson { get; set; } = true;

    /// <summary>Empty the queue when a new stream starts.</summary>
    public bool ClearOnStreamStart { get; set; }
}

/// <summary>viewer-queue.json.</summary>
public sealed class ViewerQueueFile
{
    public ViewerQueueSettings Settings { get; set; } = new();
    public bool Open { get; set; }
    public List<QueuedViewer> Viewers { get; set; } = [];

    /// <summary>When the stream was last known to run, only kept to tell a restart from a new stream.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? LastLive { get; set; }
}

public enum QueueJoinOutcome
{
    Joined,
    AlreadyIn,
    Closed,
    Full,
    NotAllowed,
}

/// <param name="Position">The viewer's place, from 1; 0 when they are not in the queue.</param>
public sealed record QueueJoin(QueueJoinOutcome Outcome, int Position, int Total)
{
    public bool Joined => Outcome == QueueJoinOutcome.Joined;

    /// <summary>The value of %queueReason%: empty after joining, or why not.</summary>
    public string Reason => Outcome switch
    {
        QueueJoinOutcome.Joined => "",
        QueueJoinOutcome.AlreadyIn => "alreadyIn",
        QueueJoinOutcome.Closed => "closed",
        QueueJoinOutcome.Full => "full",
        _ => "notAllowed",
    };
}

public enum QueuePick { First, Random }

public enum QueueMove { Up, Down, Front, Back }

/// <summary>What the queue tells the action engine (its triggers have the same names).</summary>
public static class ViewerQueueEvents
{
    /// <summary>Args: the viewer (user, userName, userId, platform), queuePosition, queueTotal, queueInput and its words.</summary>
    public const string Joined = "viewerQueue.joined";

    /// <summary>The same args, with the place they had, and queueReason: left, removed or banned.</summary>
    public const string Left = "viewerQueue.left";

    /// <summary>The same args as joining, with the place they had.</summary>
    public const string Taken = "viewerQueue.taken";

    /// <summary>Args: queueTotal, queueOpen.</summary>
    public const string Opened = "viewerQueue.opened";

    /// <summary>Args: queueTotal, queueOpen.</summary>
    public const string Closed = "viewerQueue.closed";
}
