using System.Collections.Frozen;
using System.Globalization;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>
/// What a saved detail means to the streamer: whether they set it, and what to call it. Used for details that did not come
/// over, so a detail without a rule here is still named when it is not empty, off or zero.
/// </summary>
internal static partial class SourceDetails
{
    /// <param name="Default">What the other bot saves when the streamer changes nothing; null for empty, off or zero.</param>
    /// <param name="Label">What it is called, or null for the words of its name.</param>
    private sealed record Rule(string? Default, string? Label, bool IsInternal);

    /// <summary>By record type and field, with what a type has from its parents.</summary>
    private static readonly FrozenDictionary<(string Type, string Field), Rule> Rules = Read();

    /// <summary>The other bot's own bookkeeping, which no streamer ever chose.</summary>
    public static bool IsInternal(string? type, string name) => Find(type, name) is { IsInternal: true };

    /// <summary>What the other bot saves when the streamer changes nothing; null for empty, off or zero.</summary>
    public static string? Default(string type, string name) => Find(type, name)?.Default;

    public static string Label(string? type, string name)
    {
        if (Find(type, name)?.Label is { } label) return label;
        var words = MoveTexts.Words(name.Length > 2 && name.EndsWith("ID", StringComparison.Ordinal) ? name[..^2] : name);
        // "Text size" inside a sentence is "text size". A name in capitals, such as "URL", stays as it is.
        if (words.Length > 1 && char.IsUpper(words[0]) && !char.IsUpper(words[1])) words = char.ToLowerInvariant(words[0]) + words[1..];
        foreach (var (saved, plain) in Words) words = words.Replace(saved, plain, StringComparison.Ordinal);
        return words;
    }

    /// <summary>Names of programs as they are written, and words of the other bot's makers in everyday words.</summary>
    private static readonly (string Saved, string Plain)[] Words =
    [
        ("you tube", "YouTube"), ("twitch", "Twitch"), ("trovo", "Trovo"), ("velora", "Velora"), ("joystick", "Joystick"), ("razo ", "Razo "), ("VP zone", "VPZone"), ("patreon", "Patreon"), ("kick kicks", "Kick Kicks"),
        ("kick ", "Kick "), (" details template", " text"), (" template", " text"), (" expression", " formula"), ("chat settings ", "chat setting: "), ("color", "colour"), (" animation name", " animation"),
    ];

    /// <summary>The streamer set it: it differs from what the other bot saves by itself. An explicit off, zero or empty counts too.</summary>
    public static bool IsSet(string? type, string name, SourceValue value)
    {
        var rule = Find(type, name);
        if (rule is { IsInternal: true }) return false;
        // The source writes its minimum date for an event that never happened.
        if (name is "SettingsLastBackup" or "BackupWarningLastShown" or "LastReset" or "ResetStartCadence" or "StartDateTime"
            && value.Text?.StartsWith("0001-01-01T00:00:00", StringComparison.Ordinal) == true) return false;
        if (rule?.Default is not { } normal) return HasContent(value);
        return value.Kind switch
        {
            SourceValueKind.Flag => normal == Nothing || value.Flag != (normal == "true"),
            SourceValueKind.Integer or SourceValueKind.Decimal or SourceValueKind.Choice =>
                !double.TryParse(normal, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) || value.Number != number,
            SourceValueKind.Text => value.Text != normal && (value.Text!.Trim() is var text && text.Length > 0 || normal.Length > 0) && !SameNumber(value.Text, normal),
            SourceValueKind.None => normal != Nothing,
            _ => HasContent(value),
        };
    }

    // Older versions saved some numbers as text.
    private static bool SameNumber(string text, string normal) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var a) && double.TryParse(normal, NumberStyles.Float, CultureInfo.InvariantCulture, out var b) && a == b;

    /// <summary>Not empty, off or zero, with everything inside it.</summary>
    private static bool HasContent(SourceValue value) => value.Kind switch
    {
        SourceValueKind.None => false,
        SourceValueKind.Flag => value.Flag == true,
        SourceValueKind.Integer or SourceValueKind.Decimal or SourceValueKind.Choice => value.Number is not 0,
        SourceValueKind.Text => !string.IsNullOrWhiteSpace(value.Text) && value.Text != NoId,
        SourceValueKind.List => value.Items.Count > 0,
        SourceValueKind.Map => IsSet(value.Fields),
        SourceValueKind.Command => value.Command!.Steps.Count > 0,
        SourceValueKind.Requirements => value.Requirements.Count > 0,
        _ => true,
    };

    /// <summary>Something in it was set.</summary>
    public static bool IsSet(SourceFields fields)
    {
        foreach (var (name, value) in fields)
            if (IsSet(fields.Record, name, value)) return true;
        return false;
    }

    /// <summary>The default of a detail for which "off" and 0 are choices like any other.</summary>
    private const string Nothing = "none";

    private const string NoId = "00000000-0000-0000-0000-000000000000";

    private static Rule? Find(string? type, string name) => type is not null && Rules.TryGetValue((type, name), out var rule) ? rule : null;

    private static FrozenDictionary<(string, string), Rule> Read()
    {
        var lines = new Dictionary<string, Rule>(StringComparer.Ordinal);
        foreach (var raw in Table.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var bar = line.IndexOf(" | ", StringComparison.Ordinal);
            var (head, label) = bar < 0 ? (line, null) : (line[..bar], line[(bar + 3)..]);
            var equal = head.IndexOf('=', StringComparison.Ordinal);
            var isInternal = head.StartsWith('-');
            var key = (equal < 0 ? head : head[..equal])[(isInternal ? 1 : 0)..];
            lines.Add(key, new(equal < 0 ? null : head[(equal + 1)..], label, isInternal));
        }
        var rules = new Dictionary<(string, string), Rule>();
        foreach (var type in SourceSchema.Records)
            foreach (var field in type.Fields.Keys)
                if (RuleOf(type, field) is { } rule) rules[(type.Name, field)] = rule;
        return rules.ToFrozenDictionary();

        Rule? RuleOf(SourceType type, string field)
        {
            var any = lines.GetValueOrDefault("*." + field);
            for (var at = type; at is not null; at = at.Parent)
                if (lines.TryGetValue(at.Name + "." + field, out var own)) return own with { Label = own.Label ?? any?.Label };
            return any;
        }
    }
}
