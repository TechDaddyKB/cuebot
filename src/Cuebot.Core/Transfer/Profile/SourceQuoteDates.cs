using System.Globalization;
using System.Text.RegularExpressions;

namespace Cuebot.Core.Transfer.Profile;

public enum SourceDateOrder
{
    /// <summary>Not to be told from the quotes (or they contradict each other): ask the streamer.</summary>
    Unclear,
    DayFirst,
    MonthFirst,
}

/// <summary>
/// Reads the dates of quotes. They were saved in the regional format of the streamer's PC, and the profile does not say
/// which: 03/04/2026 is 3 April or 4 March. One date with a number above 12 settles it for all.
/// </summary>
public static partial class SourceQuoteDates
{
    private const int FirstYear = 2010;

    [GeneratedRegex(@"^\D{0,12}?(\d{1,4})\D{1,3}(\d{1,2})\D{1,3}(\d{1,4})(\D{1,12}?)(\d{1,2})[:.](\d{2})(?:[:.](\d{2}))?(\D{0,12}?)([+\-\u2212])(\d{2}):?(\d{2})\s*$", RegexOptions.CultureInvariant)]
    private static partial Regex Shape();

    /// <summary>What all <paramref name="texts"/> together say about the order of day and month.</summary>
    public static SourceDateOrder Order(IEnumerable<string?> texts)
    {
        bool day = false, month = false;
        foreach (var text in texts)
        {
            if (Match(text) is not { } m || m.YearFirst) continue;
            if (m.A > 12 && Read(m, SourceDateOrder.DayFirst).Date is not null) day = true;
            if (m.B > 12 && Read(m, SourceDateOrder.MonthFirst).Date is not null) month = true;
        }
        return day == month ? SourceDateOrder.Unclear : day ? SourceDateOrder.DayFirst : SourceDateOrder.MonthFirst;
    }

    /// <summary>The date and what is known about it.</summary>
    public static (DateTimeOffset? Date, SourceDateStatus Status) Read(string? text, SourceDateOrder order)
    {
        if (string.IsNullOrWhiteSpace(text)) return (null, SourceDateStatus.None);
        if (Match(text) is not { } m) return (null, SourceDateStatus.Unreadable);
        return Read(m, order);
    }

    private static (DateTimeOffset? Date, SourceDateStatus Status) Read(Parts m, SourceDateOrder order)
    {
        if (m.Year == 1) return (null, SourceDateStatus.None);   // never set
        if (m.Year < FirstYear || m.Year > DateTime.UtcNow.Year + 1) return (null, SourceDateStatus.Unreadable);   // another calendar
        var (monthNumber, dayNumber) = m.YearFirst ? (m.A, m.B)
            : m.A > 12 ? (m.B, m.A)
            : m.B > 12 || m.A == m.B || order == SourceDateOrder.MonthFirst ? (m.A, m.B)
            : order == SourceDateOrder.DayFirst ? (m.B, m.A) : (0, 0);
        if (monthNumber == 0) return m.A == 0 || m.B == 0 ? (null, SourceDateStatus.Unreadable) : (null, SourceDateStatus.Unclear);
        if (monthNumber > 12 || dayNumber < 1 || dayNumber > DateTime.DaysInMonth(m.Year, monthNumber) || m.Hour > 23 || m.Minute > 59 || m.Second > 59 || m.Offset.Duration() > TimeSpan.FromHours(14))
            return (null, SourceDateStatus.Unreadable);
        return (new DateTimeOffset(m.Year, monthNumber, dayNumber, m.Hour, m.Minute, m.Second, m.Offset), SourceDateStatus.Certain);
    }

    private readonly record struct Parts(bool YearFirst, int Year, int A, int B, int Hour, int Minute, int Second, TimeSpan Offset);

    private static Parts? Match(string? text)
    {
        if (text is null || text.Length > 80) return null;
        var m = Shape().Match(text);
        if (!m.Success) return null;
        foreach (var c in text)
            if (char.IsDigit(c) && !char.IsAsciiDigit(c)) return null;   // digits of another script
        var first = m.Groups[1].Value;
        var last = m.Groups[3].Value;
        var yearFirst = first.Length > 2;
        if (yearFirst == last.Length > 2) return null;   // a year of two digits could be the day
        var hour = Number(m.Groups[5]);
        if (HalfDay(m.Groups[4].Value.TrimStart('日', '일') + m.Groups[8].Value) is not { } half || (half != 0 && hour is < 1 or > 12)) return null;
        if (half != 0) hour = (hour % 12) + (half == 2 ? 12 : 0);
        var offsetMinutes = Number(m.Groups[11]);
        if (offsetMinutes >= 60) return null;
        var offset = new TimeSpan(Number(m.Groups[10]), offsetMinutes, 0);
        return new Parts(yearFirst, yearFirst ? Number(m.Groups[1]) : Number(m.Groups[3]), yearFirst ? Number(m.Groups[2]) : Number(m.Groups[1]),
            yearFirst ? Number(m.Groups[3]) : Number(m.Groups[2]), hour, Number(m.Groups[6]), m.Groups[7].Success ? Number(m.Groups[7]) : 0,
            m.Groups[9].Value == "+" ? offset : -offset);
    }

    /// <summary>0: a 24-hour time, 1: morning, 2: afternoon, null: a word this does not know.</summary>
    private static int? HalfDay(string text)
    {
        var word = new string(text.Where(char.IsLetter).ToArray()).ToUpperInvariant();
        return word switch { "" => 0, "AM" or "A" or "上午" or "午前" or "오전" => 1, "PM" or "P" or "下午" or "午後" or "오후" => 2, _ => null };
    }

    private static int Number(Group group) => int.Parse(group.ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture);
}
