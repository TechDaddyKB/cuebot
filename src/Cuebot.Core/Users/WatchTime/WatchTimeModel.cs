using System.Text.Json.Serialization;

namespace Cuebot.Core.Users.WatchTime;

/// <summary>watch-time.json. Off until the streamer turns it on.</summary>
public sealed class WatchTimeSettings
{
    public const int DefaultChatMinutes = 15;

    /// <summary>Count minutes. Off keeps what was counted, and regulars stay regulars.</summary>
    public bool Enabled { get; set; }

    /// <summary>Where the platform gives no list of viewers: somebody watches while they chatted within this many minutes.</summary>
    public int ChatMinutes { get; set; } = DefaultChatMinutes;

    /// <summary>Also count time in chat while the platform is not live. Kept apart, and never makes a regular.</summary>
    public bool CountOffline { get; set; }

    /// <summary>A viewer is a regular from this many hours; 0 = nobody is.</summary>
    public int RegularHours { get; set; }

    /// <summary>User names that earn no minutes and are left off the leaderboard.</summary>
    public List<string> IgnoredUsers { get; set; } = [];

    /// <summary>User groups whose members earn no minutes and are left off the leaderboard.</summary>
    public List<string> IgnoredGroups { get; set; } = [];

    /// <summary>The same for chat bots: Cuebot's own bot account and the known bots of the Points and Moderation pages.</summary>
    public bool IgnoreBots { get; set; } = true;
}

/// <summary>What one platform account watched. A person's time is the sum of their linked accounts.</summary>
/// <param name="Platform">Lower case.</param>
public sealed record WatchTimeEntry(string Platform, string UserId, string UserName, long Minutes, DateTimeOffset Updated)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long OfflineMinutes { get; init; }

    [JsonIgnore]
    internal string Key => ViewerMove.Key(Platform, UserId);
}

/// <summary>watch-time-viewers.json.</summary>
public sealed class WatchTimeFile
{
    public int Version { get; set; } = 1;

    /// <summary>Goes up with every write; the minutes since are in the journal that names this number.</summary>
    public long Revision { get; set; }

    public List<WatchTimeEntry> Viewers { get; set; } = [];
}

/// <summary>One person's watch time, over all their linked accounts.</summary>
/// <param name="MinutesToRegular">0 for a regular, and when nobody can become one.</param>
public sealed record WatchTimeStanding(string Platform, string UserId, string UserName, long Minutes, long OfflineMinutes,
    bool IsRegular, long MinutesToRegular);

/// <summary>A row of the watch time leaderboard.</summary>
public sealed record WatchTimeRow(int Rank, string Platform, string UserId, string UserName, long Minutes);

/// <summary>Minutes of one account for <see cref="WatchTimeService.SetMany"/>.</summary>
/// <param name="OfflineMinutes">Null leaves the saved ones as they are.</param>
public sealed record WatchTimeValue(string Platform, string UserId, string UserName, long Minutes, long? OfflineMinutes = null);

public static class WatchTimeEvents
{
    /// <summary>A viewer reached the hours of a regular.</summary>
    public const string BecameRegular = "users.becameRegular";
}

/// <summary>
/// A platform that asks who is in chat from time to time and publishes them as "{platform}.presentViewers", so that
/// people who only watch count too.
/// </summary>
public interface IViewerListSource
{
    string Platform { get; }

    /// <summary>How often the list comes; null when the platform does not ask now (off, signed out, no permission).</summary>
    TimeSpan? Interval { get; }

    /// <summary>A list this long may be cut off, so people missing from it may still be there.</summary>
    int Limit { get; }

    /// <summary>The streamer's and Cuebot's own accounts there, which are no viewers.</summary>
    IReadOnlyCollection<string> OwnUserIds { get; }
}
