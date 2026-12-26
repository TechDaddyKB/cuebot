using System.Text.RegularExpressions;

namespace Cuebot.VoiceControl.Wake;

/// <summary>Makes an AI's answer fit to be read aloud: no markdown, no web addresses, not endless.</summary>
internal static partial class SpokenText
{
    public const int MaxLength = 700;

    public static string From(string answer)
    {
        var text = CodeBlock().Replace(answer, " ");
        text = Link().Replace(text, "$1");
        text = Address().Replace(text, "a link");
        text = LineStart().Replace(text, "");
        text = text.Replace("**", "", StringComparison.Ordinal).Replace("`", "", StringComparison.Ordinal);
        text = string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        text = Spaces().Replace(text, " ").Trim();
        if (text.Length <= MaxLength) return text;
        var end = text.LastIndexOfAny(['.', '!', '?'], MaxLength - 1);
        return end > MaxLength / 2 ? text[..(end + 1)] : text[..MaxLength].TrimEnd() + "…";
    }

    [GeneratedRegex("```.*?(```|$)", RegexOptions.Singleline)]
    private static partial Regex CodeBlock();

    [GeneratedRegex(@"!?\[([^\]]*)\]\([^)]*\)")]
    private static partial Regex Link();

    [GeneratedRegex(@"\bhttps?://\S+")]
    private static partial Regex Address();

    [GeneratedRegex(@"^\s*(#{1,6}|[-*•]|>|\d+[.)])\s+", RegexOptions.Multiline)]
    private static partial Regex LineStart();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();
}
