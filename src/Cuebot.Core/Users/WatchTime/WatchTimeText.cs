using System.Globalization;

namespace Cuebot.Core.Users.WatchTime;

/// <summary>Watch time in words and as action variables.</summary>
public static class WatchTimeText
{
    /// <summary>"12 hours 5 minutes", "1 hour", "0 minutes".</summary>
    public static string Readable(long minutes)
    {
        minutes = Math.Max(0, minutes);
        var hours = minutes / 60;
        var rest = minutes % 60;
        if (hours == 0) return Count(rest, "minute");
        return rest == 0 ? Count(hours, "hour") : Count(hours, "hour") + " " + Count(rest, "minute");

        static string Count(long n, string word) => n.ToString(CultureInfo.InvariantCulture) + " " + word + (n == 1 ? "" : "s");
    }

    /// <summary>
    /// watchMinutes (all of them), watchHours (whole hours), watchMinutesLeft (what is left after the hours), watchTime
    /// (in words), watchOfflineMinutes, isRegular, minutesToRegular and whose time it is.
    /// </summary>
    public static void Store(IDictionary<string, object?> args, WatchTimeStanding s)
    {
        args["watchMinutes"] = s.Minutes;
        args["watchHours"] = s.Minutes / 60;
        args["watchMinutesLeft"] = s.Minutes % 60;
        args["watchTime"] = Readable(s.Minutes);
        args["watchOfflineMinutes"] = s.OfflineMinutes;
        args["isRegular"] = s.IsRegular;
        args["minutesToRegular"] = s.MinutesToRegular;
        args["watchUser"] = s.UserName;
        args["watchUserId"] = s.UserId;
        args["watchPlatform"] = s.Platform;
    }
}
