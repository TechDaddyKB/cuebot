using System.Globalization;

namespace Cuebot.Core.Users.YouTube;

/// <summary>The words the streamer reads about kept YouTube viewers.</summary>
public static class YouTubeKeepText
{
    /// <summary>"1,240 YouTube viewers kept. Next check with YouTube: 14 Jan. Erased so far: 12 (...)."</summary>
    public static string Line(YouTubeKeepStatus s, bool keepInactive)
    {
        if (!s.Known) return s.Problem ?? "Cuebot looks at this about a minute after it starts.";
        var text = s.Kept == 1 ? "1 YouTube viewer kept." : $"{Number(s.Kept)} YouTube viewers kept.";
        if (keepInactive && s.NextRefresh is { } next) text += s.Waiting > 0 ? $" {Number(s.Waiting)} due for a check with YouTube now." : $" Next check with YouTube: {Day(next)}.";
        if (s.Erased == 0) return text + " Nobody erased so far.";
        var why = new List<string>();
        if (s.ErasedInactive > 0) why.Add($"{Number(s.ErasedInactive)} away too long");
        if (s.ErasedGone > 0) why.Add($"{Number(s.ErasedGone)} channel no longer on YouTube");
        if (s.ErasedNotChecked > 0) why.Add($"{Number(s.ErasedNotChecked)} not checked in time");
        return text + $" Erased so far: {Number(s.Erased)} ({string.Join(", ", why)}){(s.LastErased is { } last ? $", last on {Day(last)}" : "")}.";
    }

    /// <summary>What goes wrong soon and what to do about it; empty when nothing does.</summary>
    public static string Warning(YouTubeKeepStatus s)
    {
        if (s.Problem is not { } problem || s.Waiting == 0 || s.ErasedFrom is not { } from) return "";
        var who = s.Waiting == 1 ? "1 YouTube viewer needs" : $"{Number(s.Waiting)} YouTube viewers need";
        return $"{who} a monthly check with YouTube, and Cuebot cannot do it now. {problem} "
            + $"Without the check, Cuebot will start erasing them on {Day(from)}. Shared points stay on the linked account. Other points are lost.";
    }

    private static string Number(int n) => n.ToString("N0", CultureInfo.CurrentCulture);

    private static string Day(DateTimeOffset at) => at.ToLocalTime().ToString("d", CultureInfo.CurrentCulture);
}
