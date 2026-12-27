using System.Collections.Frozen;
using System.Globalization;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>How one saved field is read.</summary>
/// <param name="Numbers">The list its numbers come from, or null.</param>
/// <param name="Type">The record type inside it, or null for a plain value.</param>
internal sealed record SourceFieldRule(string Name, bool IsMap, string? Numbers, string? Type)
{
    /// <summary>Holds an object this reader does not look into.</summary>
    public bool IsOpaque => Type == "?";
}

/// <summary>One known record type with every field it has, those of its parents included.</summary>
internal sealed class SourceType(string name, SourceType? parent, IReadOnlyList<SourceFieldRule> own)
{
    public string Name => name;

    public FrozenDictionary<string, SourceFieldRule> Fields { get; } =
        (parent?.Fields.Values ?? []).Concat(own).GroupBy(f => f.Name).ToFrozenDictionary(g => g.Key, g => g.Last(), StringComparer.Ordinal);

    /// <summary>It is <paramref name="type"/> or one of its children.</summary>
    public bool Is(string type)
    {
        for (var t = this; t is not null; t = t.Parent)
            if (t.Name == type) return true;
        return false;
    }

    internal SourceType? Parent => parent;
}

/// <summary>
/// The field names, record types and number lists of the other bot's files, as plain tables. A type label found in a file is
/// only looked up here by its short name; no object is ever made from it.
/// </summary>
internal static partial class SourceSchema
{
    public const string Command = "CommandModelBase", Step = "ActionModelBase", Requirement = "RequirementModelBase", Requirements = "RequirementsSetModel";
    public const string Platforms = "StreamingPlatformTypeEnum", Roles = "UserRoleEnum", EventTypes = "EventTypeEnum";
    public const string LabelTypes = "OverlayLabelDisplayV3TypeEnum", StepTypes = "ActionTypeEnum", CommandTypes = "CommandTypeEnum";

    /// <summary>
    /// Numbers that meant something else in older versions of the other bot, with every meaning they had. A file does not
    /// say which one applies, so they are marked uncertain and never named.
    /// </summary>
    private static readonly FrozenDictionary<(string List, long Number), string[]> Moved = new Dictionary<(string, long), string[]>
    {
        [("VoicemodActionTypeEnum", 2)] = ["RandomVoice", "SelectPreviousVoice"],
        [("VoicemodActionTypeEnum", 3)] = ["BeepSoundOnOff", "RandomVoice"],
        [("VoicemodActionTypeEnum", 4)] = ["PlaySound", "BeepSoundOnOff"],
        [("VoicemodActionTypeEnum", 5)] = ["StopAllSounds", "PlaySound"],
        [("VoicemodActionTypeEnum", 6)] = ["HearMyselfOnOff", "StopAllSounds"],
        [("VoicemodActionTypeEnum", 7)] = ["MuteOnOff", "HearMyselfOnOff"],
        [("VoicemodRandomVoiceType", 2)] = ["CustomVoices", "FreeVoices"],
        [("TextToSpeechProviderType", 6)] = ["Uberduck", "EdgeTTS"],
        [("TextToSpeechProviderType", 7)] = ["ElevenLabs", "GoogleCloudTTS"],
        [(LabelTypes, 9)] = ["LatestTrovoElixir", "LatestYouTubeSuperChat"],
        [(LabelTypes, 10)] = ["LatestYouTubeSuperChat", "LatestSubscriptionGifter", "LatestKicksGifted"],
        [(LabelTypes, 11)] = ["LatestSubscriptionGifter"],
        [("OverlayEndCreditsSectionV3Type", 60)] = ["TrovoSpells", "KickKicks"],
    }.ToFrozenDictionary();

    private static readonly FrozenDictionary<string, FrozenDictionary<long, SourceChoice>> Numbers = ReadNumbers();
    private static readonly FrozenDictionary<string, FrozenDictionary<string, SourceChoice>> Names =
        Numbers.ToFrozenDictionary(l => l.Key, l => l.Value.Values.Where(c => c.Name is not null).DistinctBy(c => c.Name).ToFrozenDictionary(c => c.Name!, StringComparer.Ordinal), StringComparer.Ordinal);
    private static readonly FrozenDictionary<string, SourceType> Types = ReadTypes();

    internal static IEnumerable<SourceType> Records => Types.Values;
    internal static IEnumerable<SourceChoice> Choices(string list) => Numbers[list].Values;

    public static SourceType? Find(string? name) => name is not null && Types.TryGetValue(name, out var type) ? type : null;

    /// <summary>The number with its name; without a name when it is not known or uncertain.</summary>
    public static SourceChoice Choice(string list, long number) =>
        Numbers[list].TryGetValue(number, out var known) ? known : new SourceChoice(number, null, []);

    /// <summary>The choice with this name, as map keys are saved; null when the name is not known (or the number would be uncertain).</summary>
    public static SourceChoice? Named(string list, string name) => Names[list].GetValueOrDefault(name);

    /// <summary>
    /// The class name in a type label like "Some.Space.ChatCommand, Assembly": no namespace, no assembly. Null for
    /// anything that is not a plain name.
    /// </summary>
    public static string? ShortName(string? label)
    {
        if (string.IsNullOrEmpty(label) || label.Length > 2000) return null;
        var end = label.AsSpan().IndexOfAny(',', '[');
        var name = (end < 0 ? label : label[..end]).Trim();
        name = name[(name.LastIndexOfAny(['.', '+']) + 1)..];
        var generic = name.IndexOf('`', StringComparison.Ordinal);
        if (generic >= 0) name = name[..generic];
        return name.Length is > 0 and <= 80 && name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') ? name : null;
    }

    private static FrozenDictionary<string, FrozenDictionary<long, SourceChoice>> ReadNumbers()
    {
        var lists = new Dictionary<string, FrozenDictionary<long, SourceChoice>>(StringComparer.Ordinal);
        foreach (var line in Lines(NumberTable))
        {
            var (list, entries) = Split(line, '=');
            var choices = new Dictionary<long, SourceChoice>();
            foreach (var entry in entries.Split(',', StringSplitOptions.RemoveEmptyEntries))
            {
                var (number, name) = Split(entry, ' ');
                var value = long.Parse(number, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
                choices.TryAdd(value, Moved.TryGetValue((list, value), out var meanings)
                    ? new SourceChoice(value, null, meanings) : new SourceChoice(value, name, []));
            }
            lists.Add(list, choices.ToFrozenDictionary());
        }
        return lists.ToFrozenDictionary(StringComparer.Ordinal);
    }

    private static FrozenDictionary<string, SourceType> ReadTypes()
    {
        var rows = Lines(TypeTable).Select(line =>
        {
            var (head, fields) = Split(line, '=');
            var (name, parent) = Split(head, ':');
            return (Name: name, Parent: parent, Fields: fields);
        }).ToDictionary(r => r.Name, StringComparer.Ordinal);
        var types = new Dictionary<string, SourceType>(StringComparer.Ordinal);
        foreach (var name in rows.Keys) Add(name);
        return types.ToFrozenDictionary(StringComparer.Ordinal);

        SourceType Add(string name)
        {
            if (types.TryGetValue(name, out var done)) return done;
            var row = rows[name];
            var own = row.Fields.Split(',', StringSplitOptions.RemoveEmptyEntries).Select(Field).ToList();
            return types[name] = new SourceType(name, row.Parent.Length > 0 ? Add(row.Parent) : null, own);
        }
    }

    private static SourceFieldRule Field(string text)
    {
        var end = text.IndexOfAny(['{', '#', '@']);
        if (end < 0) return new SourceFieldRule(text, false, null, null);
        var isMap = text[end] == '{';
        var rest = text[(isMap ? end + 1 : end)..];
        return new SourceFieldRule(text[..end], isMap, rest.StartsWith('#') ? rest[1..] : null, rest.StartsWith('@') ? rest[1..] : null);
    }

    /// <summary>The table's lines, with continued ones joined.</summary>
    private static List<string> Lines(string table)
    {
        var lines = new List<string>();
        foreach (var raw in table.Split('\n'))
        {
            var line = raw.TrimEnd('\r');
            if (line.StartsWith(' ')) lines[^1] += (char.IsAsciiDigit(lines[^1][^1]) ? " " : "") + line.Trim();   // a line can end between a number and its name
            else if (line.Length > 0) lines.Add(line);
        }
        return lines;
    }

    private static (string Head, string Tail) Split(string text, char separator)
    {
        var at = text.IndexOf(separator, StringComparison.Ordinal);
        return (text[..at], text[(at + 1)..]);
    }
}
