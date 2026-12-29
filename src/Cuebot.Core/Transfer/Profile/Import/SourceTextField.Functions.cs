using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Cuebot.Core.Actions;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.Profile.Import;

internal sealed partial class SourceTextField
{
    // Split before expansion: a comma or closing parenthesis in a message cannot change the call.
    private bool TryCall(string text, int open, string raw, int depth, out string? result, out int end)
    {
        result = null;
        end = SourceTextPieces.End(text, open);
        if (end < 0) return false;
        var name = raw.ToLowerInvariant();
        var call = text[(open - raw.Length)..end];
        var inside = text[(open + 1)..(end - 2)];
        var first = name == "$count" ? TopLevelComma(inside) : -1;
        // Cuebot's own functions, which the streamer may have added since the import.
        if (!SourceTextPieces.IsOld(name))
        {
            result = VariableResolver.Resolve(call, context.Args, context.Globals.Get);
            return true;
        }
        var a = Render(first < 0 ? inside : inside[..first], depth + 1, name == "$math");
        result = name switch
        {
            "$count" => first < 0 ? null : Count(a, Render(inside[(first + 1)..], depth + 1, pattern: true)),
            "$urldecode" => WebUtility.UrlDecode(a),
            "$math" => Calculate(a),
            _ => Between(a, past: name == "$datefrom"),
        } ?? call;
        return true;
    }

    private string Between(string text, bool past)
    {
        if (!DateTime.TryParse(text, Inv, DateTimeStyles.AllowWhiteSpaces, out var date)) return "Invalid date";
        if (past) return date <= _now.DateTime ? Distance(date, _now.DateTime) : "That date is still to come";
        return date >= _now.DateTime ? Distance(_now.DateTime, date) : "That date has passed";
    }

    private static int TopLevelComma(string text)
    {
        var level = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '(') level++;
            else if (text[i] == ')') level--;
            else if (text[i] == ',' && level == 0) return i;
        }
        return -1;
    }

    [GeneratedRegex(@"random(range)?\(\s*([0-9]{1,9})(?:\s*,\s*([0-9]{1,9}))?\s*\)", RegexOptions.CultureInvariant, 50)]
    private static partial Regex Draw();

    private string Calculate(string expression)
    {
        // Only bounded arithmetic reaches the existing numeric parser. No scripts, iteration or late name lookup.
        if (expression.Length > 1024) return "0";
        var started = Stopwatch.GetTimestamp();
        var numbers = Draw().Replace(expression, match =>
        {
            var pair = match.Groups[1].Success;
            if (pair != match.Groups[3].Success) return "?";
            var min = pair ? int.Parse(match.Groups[2].Value, Inv) : 0;
            var max = int.Parse(match.Groups[pair ? 3 : 2].Value, Inv);
            return min > max ? "?" : context.Globals.Text.Random.Next(min, max).ToString(Inv);
        });
        var floor = numbers.StartsWith("floor(", StringComparison.Ordinal) && numbers.EndsWith(')');
        var round = numbers.StartsWith("round(", StringComparison.Ordinal) && numbers.EndsWith(')');
        if (floor || round) numbers = numbers[6..^1];
        if (numbers.Any(c => !char.IsAsciiDigit(c) && !char.IsWhiteSpace(c) && !".+-*/%^()".Contains(c)) ||
            numbers.Contains("^^", StringComparison.Ordinal) || Stopwatch.GetElapsedTime(started).TotalMilliseconds > 50) return "0";
        return MathEvaluator.TryEvaluate(numbers, out var value, out _) && Stopwatch.GetElapsedTime(started).TotalMilliseconds <= 50
            ? MathEvaluator.FormatNumber(floor ? Math.Floor(value) : round ? Math.Round(value, MidpointRounding.AwayFromZero) : value) : "0";
    }

    /// <summary>The second part is a pattern. One that is broken or too slow leaves the call as written.</summary>
    private static string? Count(string text, string pattern)
    {
        try { return Regex.Count(text, pattern, RegexOptions.None, TimeSpan.FromMilliseconds(100)).ToString(Inv); }
        catch (Exception ex) when (ex is ArgumentException or RegexMatchTimeoutException) { return null; }
    }

    private static int Months(DateTime start, DateTime end)
    {
        var months = (end.Year - start.Year) * 12 + end.Month - start.Month;
        return start.AddMonths(months) > end ? months - 1 : months;
    }

    private static string Age(DateTimeOffset start, DateTimeOffset end) =>
        end - start < TimeSpan.FromDays(1) ? "<1 day" : Distance(start.DateTime, end.DateTime, time: false);

    private static string Distance(DateTime start, DateTime end, bool time = true)
    {
        var months = Months(start, end);
        var rest = end - start.AddMonths(months);
        if (!time) rest = TimeSpan.FromDays(rest.Days);
        var parts = new (int Value, string Unit)[]
        {
            (months / 12, "year"), (months % 12, "month"), (rest.Days, "day"), (rest.Hours, "hour"), (rest.Minutes, "minute"), (rest.Seconds, "second"),
        };
        var shown = parts.Where(p => p.Value > 0)
            .Select(p => $"{p.Value.ToString(Inv)} {p.Unit}{(p.Value == 1 ? "" : "s")}").ToArray();
        return shown.Length == 0 ? "0 seconds" : string.Join(", ", shown);
    }
}
