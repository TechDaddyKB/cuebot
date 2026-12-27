using System.Text.Json.Serialization;

namespace Cuebot.Core.Actions;

/// <summary>
/// Extras a saved global variable used as a counter can have, kept apart from its value in counters.json. All are off
/// unless the streamer sets them.
/// </summary>
/// <param name="ResetOnStart">The value becomes 0 every time Cuebot starts.</param>
/// <param name="TextFile">A file (full path, used exactly as typed) that always holds the value, for example for OBS.</param>
/// <param name="Decimals">The counter counts in fractions: a result that is whole again is kept as 3, not as 3.0.</param>
public sealed record CounterOptions(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ResetOnStart = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TextFile = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Decimals = false)
{
    [JsonIgnore]
    public bool IsDefault => !ResetOnStart && TextFile is null && !Decimals;
}

public static class CounterValues
{
    /// <summary>
    /// A number kept by another program as floating point, as Cuebot stores it: a whole number stays whole and a
    /// fraction becomes an exact decimal (0.30000000000000004 becomes 0.3). Null when it is not a usable number.
    /// </summary>
    public static object? FromNumber(double number)
    {
        if (!double.IsFinite(number)) return null;

        // Convert whole numbers directly. The double-to-decimal cast can round off integer digits.
        // The positive limit is exclusive because long.MaxValue rounds up when converted to double.
        if (number == Math.Truncate(number) && number >= long.MinValue && number < -(double)long.MinValue)
            return (long)number;

        try
        {
            var value = (decimal)number;
            // The cast smooths out floating point noise, but can also erase a large number's entire fraction.
            if (Math.Abs(number) >= 1e13 && value == decimal.Truncate(value) && number != Math.Truncate(number)
                && decimal.TryParse(number.ToString("R", System.Globalization.CultureInfo.InvariantCulture),
                    System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var precise))
                value = precise;
            return value == 0 ? null : value;
        }
        catch (OverflowException)
        {
            return null;
        }
    }
}
