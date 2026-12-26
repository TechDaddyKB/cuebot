using System.Text.RegularExpressions;

namespace Cuebot.Speech;

/// <summary>How VoxCPM2 can say a line, and what may reach the model of a text.</summary>
public static partial class VoxCpm2Styles
{
    public const string Neutral = "neutral";

    /// <summary>Style name to the instruction the model gets. Only these ever become an instruction; a viewer's text never does.</summary>
    private static readonly IReadOnlyDictionary<string, string> Instructions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [Neutral] = "calm conversational tone",
        ["grateful"] = "warm, sincere gratitude",
        ["hype"] = "very excited, energetic sports announcer",
        ["playful"] = "playful, teasing tone",
        ["whisper"] = "whisper very softly",
        ["deadpan"] = "flat, dry deadpan delivery",
        ["laugh"] = "laughing, amused delivery",
    };

    public static IReadOnlyList<string> All { get; } = [.. Instructions.Keys];

    /// <summary>The first known style: the one asked for, then the voice's own, then neutral.</summary>
    public static string Pick(string? asked, string? voiceDefault) =>
        new[] { asked, voiceDefault }.Select(s => s?.Trim() ?? "").FirstOrDefault(Instructions.ContainsKey)?.ToLowerInvariant() ?? Neutral;

    public static string InstructionFor(string style) => Instructions[style];

    /// <summary>
    /// VoxCPM2 takes words in round brackets at the start as an instruction, so no brackets of the text are left: the
    /// words in them are simply read.
    /// </summary>
    public static string PlainText(string text)
    {
        var plain = Brackets().Replace(text, ", ");
        plain = Commas().Replace(plain, ", ");
        return plain.Trim(' ', ',', '\t', '\r', '\n');
    }

    /// <summary>A description of a voice in the user's own words, as an instruction: one line, no brackets.</summary>
    public static string Description(string text)
    {
        var plain = string.Join(' ', PlainText(text).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return plain.Length <= 300 ? plain : plain[..300];
    }

    [GeneratedRegex(@"[()\uFF08\uFF09\u2768-\u276B\uFE59\uFE5A\u207D\u207E\u208D\u208E]+")]
    private static partial Regex Brackets();

    [GeneratedRegex(@"(\s*,){2,}\s*|\s+,\s*|,\s{2,}")]
    private static partial Regex Commas();
}
