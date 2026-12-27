using System.Globalization;
using System.Text.RegularExpressions;

namespace Cuebot.Core.Actions;

public static class Conditions
{
    public static readonly IReadOnlyList<string> Operators =
    [
        "equals", "not equals", "contains", "does not contain", "starts with", "ends with",
        "greater than", "less than", "at least", "at most", "is empty", "is not empty", "matches regex",
        "between", "not between", "is one of", "is not one of", "contains any",
    ];

    /// <summary>Friendlier words for the operators in the editor; the stored values stay as they are.</summary>
    public static readonly IReadOnlyDictionary<string, string> Labels = new Dictionary<string, string>
    {
        ["at least"] = "at least (≥)",
        ["at most"] = "at most (≤)",
        ["between"] = "between (low..high)",
        ["not between"] = "not between (low..high)",
        ["is one of"] = "is one of (a|b|c)",
        ["is not one of"] = "is not one of (a|b|c)",
        ["contains any"] = "contains any of (a|b|c)",
    };

    /// <summary>Compares two already-resolved values. Numeric comparison is used when both sides parse.</summary>
    public static bool Evaluate(string left, string op, string right, bool caseSensitive = false)
    {
        var cmp = caseSensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return op.ToLowerInvariant() switch
        {
            "equals" => NumericOrText(left, right, cmp) == 0,
            "not equals" => NumericOrText(left, right, cmp) != 0,
            "contains" => left.Contains(right, cmp),
            "does not contain" => !left.Contains(right, cmp),
            "starts with" => left.StartsWith(right, cmp),
            "ends with" => left.EndsWith(right, cmp),
            "greater than" => NumericOrText(left, right, cmp) > 0,
            "less than" => NumericOrText(left, right, cmp) < 0,
            "at least" => NumericOrText(left, right, cmp) >= 0,
            "at most" => NumericOrText(left, right, cmp) <= 0,
            "is empty" => string.IsNullOrWhiteSpace(left),
            "is not empty" => !string.IsNullOrWhiteSpace(left),
            "matches regex" => Regex.IsMatch(left, right, RegexOptionsFor(caseSensitive), TimeSpan.FromSeconds(1)),
            "between" => Between(left, right) == true,
            "not between" => Between(left, right) == false,
            "is one of" => List(right).Any(item => NumericOrText(left, item, cmp) == 0),
            "is not one of" => !List(right).Any(item => NumericOrText(left, item, cmp) == 0),
            "contains any" => List(right).Any(item => left.Contains(item, cmp)),
            _ => throw new ArgumentException($"Unknown operator '{op}'"),
        };
    }

    public static RegexOptions RegexOptionsFor(bool caseSensitive) => caseSensitive ? RegexOptions.None : RegexOptions.IgnoreCase;

    private static string[] List(string text) => text.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Whether a number lies in "low..high" (both ends included); null when the value is not a number.</summary>
    private static bool? Between(string value, string range)
    {
        var ends = range.Split("..", StringSplitOptions.TrimEntries);
        if (ends.Length != 2 || Number(ends[0]) is not { } low || Number(ends[1]) is not { } high)
            throw new ArgumentException($"'{range}' is not a range like 1..10");
        return Number(value) is { } number ? number >= low && number <= high : null;
    }

    private static double? Number(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && !double.IsNaN(number) ? number : null;

    private static int NumericOrText(string left, string right, StringComparison cmp)
    {
        if (double.TryParse(left, NumberStyles.Float, CultureInfo.InvariantCulture, out var l) &&
            double.TryParse(right, NumberStyles.Float, CultureInfo.InvariantCulture, out var r))
        {
            return l.CompareTo(r);
        }
        return string.Compare(left, right, cmp);
    }
}
