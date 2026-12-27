using System.Text.Json.Serialization;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Actions;

/// <summary>
/// Extras a saved global variable used as a counter can have, kept apart from its value in counters.json. Both are off
/// unless the streamer sets them.
/// </summary>
/// <param name="ResetOnStart">The value becomes 0 every time Cuebot starts.</param>
/// <param name="TextFile">A file (full path, used exactly as typed) that always holds the value, for example for OBS.</param>
public sealed record CounterOptions(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool ResetOnStart = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TextFile = null)
{
    [JsonIgnore]
    public bool IsDefault => !ResetOnStart && TextFile is null;
}

public static class CounterValues
{
    /// <summary>
    /// A number kept by another program as floating point, as Cuebot stores it: a whole number stays whole and a
    /// fraction becomes an exact decimal (0.30000000000000004 becomes 0.3). Null when it is not a usable number.
    /// </summary>
    public static object? FromNumber(double number)
    {
        if (!VariableValues.TryGetNumber(number, out var exact)) return null;
        return exact == decimal.Truncate(exact) && exact >= long.MinValue && exact <= long.MaxValue ? (object)(long)exact : exact;
    }
}
