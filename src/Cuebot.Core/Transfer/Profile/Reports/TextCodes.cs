using System.Collections.Frozen;
using System.Text.RegularExpressions;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>
/// Recognises the other bot's text codes (<c>$username</c>). Its codes have no end mark, so only a whole word that fits a
/// known code is judged; anything else is reported as unknown, never guessed from how it starts.
/// </summary>
internal static partial class TextCodes
{
    private const string User = "user";

    private static readonly FrozenDictionary<string, TextCodeStatus> Known =
        new[] { (AnsweredNames, TextCodeStatus.Answered), (DiffersNames, TextCodeStatus.Differs), (NotYetNames, TextCodeStatus.NotYet) }
            .SelectMany(t => t.Item1.Split((char[])[' ', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries), (t, name) => (name, t.Item2))
            .ToFrozenDictionary(t => t.name, t => t.Item2, StringComparer.Ordinal);

    /// <summary>What can stand before "user..." to mean another person than the one who ran the command.</summary>
    private static readonly FrozenDictionary<string, TextCodeStatus> People = new Dictionary<string, TextCodeStatus>(StringComparer.Ordinal)
    {
        ["target"] = TextCodeStatus.Differs, ["streamer"] = TextCodeStatus.Differs, ["bot"] = TextCodeStatus.NotYet, ["random"] = TextCodeStatus.Differs,
        ["randomfollower"] = TextCodeStatus.NotYet, ["randomregular"] = TextCodeStatus.NotYet, ["randomsubscriber"] = TextCodeStatus.NotYet,
        ["randomany"] = TextCodeStatus.NotYet, ["randomanyfollower"] = TextCodeStatus.NotYet, ["randomanyregular"] = TextCodeStatus.NotYet,
        ["randomanysubscriber"] = TextCodeStatus.NotYet, ["latestfollower"] = TextCodeStatus.Differs, ["latestsubscriber"] = TextCodeStatus.Differs,
        ["latestbitscheered"] = TextCodeStatus.NotYet, ["latestdonation"] = TextCodeStatus.NotYet, ["latesthost"] = TextCodeStatus.NotYet,
        ["latestraid"] = TextCodeStatus.NotYet, ["topsubgifter"] = TextCodeStatus.NotYet, ["topsubscriber"] = TextCodeStatus.NotYet,
        ["topsubstreak"] = TextCodeStatus.NotYet, ["toptime"] = TextCodeStatus.NotYet, ["streamboss"] = TextCodeStatus.NotYet,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    [GeneratedRegex(@"\$(\p{L}[\p{L}\p{Nd}_]*(?::[0-9]+(?:[A-Za-z][A-Za-z0-9]*)?)?)", RegexOptions.CultureInvariant)]
    private static partial Regex Code();

    [GeneratedRegex(@"^(?:arg\d+(?::\d+)?text|arg\d+numberdisplay|argdelimited\d+text|quote\d+|top\d+bitscheered(?:day|week|month|year|all)?)$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberedDiffers();

    [GeneratedRegex(@"^(?:arg[12]text|randomnumber\d+(?::\d+)?|unicode\d+|topbitscheered(?:day|week|month|year|all)?amount)$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberedAnswered();

    [GeneratedRegex(@"^(?:top\d+(?:time|subscribers|subgifters|substreaks|kicksgifted(?:lifetime|month|week)?)|gameanswer\d+|gamequeueusers\d+|vconnectmessageargument\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberedNotYet();

    [GeneratedRegex(@"^(?:arg\d+|topbitscheered(?:day|week|month|year|all)?|streamtogetherparticipant\d+)$", RegexOptions.CultureInvariant)]
    private static partial Regex NumberedPeople();

    /// <summary>The codes in a text, in lower case and without the dollar sign. Prices such as $5 are not codes.</summary>
    public static IEnumerable<string> Find(string text)
    {
        if (!text.Contains('$', StringComparison.Ordinal)) yield break;
        foreach (Match match in Code().Matches(text))
        {
            var name = match.Groups[1].Value;
            yield return name.Length > 80 ? "(long text code)" : name.ToLowerInvariant();
        }
    }

    public static TextCodeStatus Judge(string name, TextCodeNames own)
    {
        // What the profile defines itself comes first, as in the other bot.
        if (own.Defines(name)) return TextCodeStatus.Answered;
        if (Known.TryGetValue(name, out var status)) return status;
        if (NumberedAnswered().IsMatch(name)) return TextCodeStatus.Answered;
        if (NumberedDiffers().IsMatch(name)) return TextCodeStatus.Differs;
        if (NumberedNotYet().IsMatch(name)) return TextCodeStatus.NotYet;
        if (own.Judge(name) is { } defined) return defined;
        for (var at = name.IndexOf(User, 1, StringComparison.Ordinal); at > 0; at = name.IndexOf(User, at + 1, StringComparison.Ordinal))
        {
            TextCodeStatus? who = People.TryGetValue(name[..at], out var person) ? person
                : NumberedPeople().IsMatch(name[..at]) || own.IsLeader(name[..at]) ? TextCodeStatus.Differs : null;
            if (who is not { } known) continue;
            var what = Known.TryGetValue(name[at..], out var value) ? value : own.Judge(name[at..]) ?? TextCodeStatus.Unknown;
            return Worst(known, what);
        }
        return TextCodeStatus.Unknown;
    }

    private static TextCodeStatus Worst(TextCodeStatus a, TextCodeStatus b) => a > b ? a : b;
}

/// <summary>The words of one profile that its text codes are made of: counters, points, and values its steps set.</summary>
internal sealed class TextCodeNames
{
    private static readonly string[] PointsDiffer = ["rank", "next", "nextdisplay", "nextrank", "position"];

    private readonly HashSet<string> _globals = new(StringComparer.Ordinal);
    private readonly HashSet<string> _values = new(StringComparer.Ordinal);
    private readonly HashSet<string> _counters = new(StringComparer.Ordinal);
    private readonly HashSet<string> _points = new(StringComparer.Ordinal);
    private readonly HashSet<string> _extras = new(StringComparer.Ordinal);

    public TextCodeNames(SourceProfile profile)
    {
        foreach (var counter in profile.Counters) Add(_counters, counter.Name);
        foreach (var currency in profile.Currencies) Add(_points, currency.Identifier);
        foreach (var inventory in profile.Inventories) Add(_extras, inventory.Identifier);
        foreach (var pass in profile.StreamPasses) Add(_extras, pass.Fields.Text("SpecialIdentifier"));
        foreach (var command in profile.Commands.Where(c => c.Enabled))
            foreach (var step in Enabled(command.Steps).Where(s => s.Fields.Flag("MakeGloballyUsable")))
                Add(_globals, step.Fields.Text("SpecialIdentifierName"));
    }

    private static IEnumerable<SourceStep> Enabled(IReadOnlyList<SourceStep> steps)
    {
        foreach (var step in steps.Where(s => s.Enabled))
        {
            yield return step;
            foreach (var child in Enabled(step.Children)) yield return child;
        }
    }

    public void BeginCommand(SourceCommand command)
    {
        foreach (var rule in command.Requirements)
            foreach (var item in rule.Fields.List("Items")) Add(_values, item.Fields.Text("Name"));
        foreach (var value in command.Fields.List("JSONParameters")) Add(_values, value.Fields.Text("SpecialIdentifierName"));
        foreach (var step in Enabled(command.Steps))
        {
            Add(_values, step.Fields.Text("SpecialIdentifierName"));
            // Reading from a file keeps the text under this name; when saving to one it is the text itself.
            if (step.Kind == "FileActionModel" && step.Fields.Choice("ActionType")?.Number is >= 2 and not (5 or 6 or 7 or 8 or 9)) Add(_values, step.Fields.Text("TransferText"));
            foreach (var (_, name) in step.Fields.Map("JSONToSpecialIdentifiers")) Add(_values, name.Text);
        }
    }

    public void EndCommand() => _values.Clear();

    /// <summary>The other bot keeps only letters and digits of a name.</summary>
    private static void Add(HashSet<string> names, string? name)
    {
        var word = string.Concat((name ?? "").Where(char.IsLetterOrDigit)).ToLowerInvariant();
        if (word.Length > 0) names.Add(word);
    }

    /// <summary>"topcoins" before "username".</summary>
    public bool IsLeader(string prefix) => prefix.StartsWith("top", StringComparison.Ordinal) && _points.Contains(prefix[3..]);

    /// <summary>A counter, or a value one of the steps sets.</summary>
    public bool Defines(string name) => _values.Contains(name) || _counters.Contains(name);

    /// <summary>A code made of one of the profile's own names and an ending; null when it has none of them.</summary>
    public TextCodeStatus? Judge(string name)
    {
        if (_globals.Contains(name)) return TextCodeStatus.Differs;
        if (name.EndsWith("display", StringComparison.Ordinal) && _counters.Contains(name[..^7])) return TextCodeStatus.Differs;
        if (name.StartsWith("user", StringComparison.Ordinal))
        {
            var rest = name[4..];
            if (Starts(_points, rest) is { } points)
                return rest[points..] is "" or "display" ? TextCodeStatus.Answered : PointsDiffer.Contains(rest[points..], StringComparer.Ordinal) ? TextCodeStatus.Differs : TextCodeStatus.Unknown;
            if (Starts(_extras, rest) is not null) return TextCodeStatus.NotYet;
        }
        else if (name.StartsWith("top", StringComparison.Ordinal) && name.Length > 3 && char.IsAsciiDigit(name[3]))
        {
            var rest = name[3..].TrimStart(['0', '1', '2', '3', '4', '5', '6', '7', '8', '9']);
            if (_points.Contains(rest)) return TextCodeStatus.Differs;
            if (Starts(_extras, rest) is not null) return TextCodeStatus.NotYet;
        }
        else if (Starts(_points, name) is { } all && name[all..] is var end && (end is "alltotal" or "alltotaldisplay" || end.StartsWith("rankcount", StringComparison.Ordinal)))
        {
            return TextCodeStatus.NotYet;
        }
        else if (Starts(_extras, name) is not null)
        {
            return TextCodeStatus.NotYet;
        }
        return null;
    }

    /// <summary>The length of the longest of these names the text starts with, or null.</summary>
    private static int? Starts(HashSet<string> names, string text)
    {
        for (var length = text.Length; length > 1; length--)
            if (names.Contains(text[..length])) return length;
        return null;
    }
}
