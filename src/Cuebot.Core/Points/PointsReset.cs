using System.Text.Json.Serialization;

namespace Cuebot.Core.Points;

public enum PointsResetEvery { Never, Day, Week, Month, Year }

/// <summary>
/// When everybody's balance goes back to zero. Everything is a date on this computer's calendar, never a time, so a
/// night that is an hour longer or shorter, a computer that was asleep, or Cuebot being closed cannot skip or repeat a reset.
/// </summary>
public sealed class PointsReset
{
    public PointsResetEvery Every { get; set; }

    /// <summary>
    /// The chosen first reset or the day the schedule began. Later resets use the same weekday or date. A day a month does not
    /// have is its last day.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? First { get; set; }

    /// <summary>The day of the last reset, or the day the streamer turned this on.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateOnly? Last { get; set; }

    /// <summary>The streamer said yes to it. Nothing is ever reset before that, for example after an import.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Confirmed { get; set; }

    /// <summary>The next reset after <paramref name="last"/>, and never before <see cref="First"/>. Null for Never.</summary>
    public DateOnly? NextAfter(DateOnly last)
    {
        if (Every == PointsResetEvery.Never || !Enum.IsDefined(Every) || last >= DateOnly.MaxValue.AddYears(-2)) return null;
        if (First is { } first && first > last) return first;
        var from = First ?? last;
        return Every switch
        {
            PointsResetEvery.Day => last.AddDays(1),
            PointsResetEvery.Week => last.AddDays((from.DayOfWeek - last.DayOfWeek + 6) % 7 + 1),
            // Counted from the first one, so the 31st stays the 31st after a short month.
            PointsResetEvery.Month => Following(n => from.AddMonths(n), (last.Year - from.Year) * 12 + last.Month - from.Month),
            PointsResetEvery.Year => Following(n => from.AddYears(n), last.Year - from.Year),
            _ => null,
        };

        DateOnly Following(Func<int, DateOnly> at, int n) => at(n) > last ? at(n) : at(n + 1);
    }

    /// <summary>The next reset, or null while it is not confirmed.</summary>
    [JsonIgnore]
    public DateOnly? Next => Confirmed && Last is { } last ? NextAfter(last) : null;
}
