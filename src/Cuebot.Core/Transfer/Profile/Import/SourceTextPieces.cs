using System.Text.RegularExpressions;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.Profile.Import;

internal enum SourceTextPiece { Text, Native, Code }

/// <summary>Where the variables, old codes and calls are in a stored text. Knows no values, so a preview can use it too.</summary>
internal static partial class SourceTextPieces
{
    [GeneratedRegex(@"\\[\\%~$]|%[\p{L}\p{Nd}_.\[\]]+(?::[^%\r\n]{1,100})?%|~[\p{L}\p{Nd}_.\[\]]+(?::[^~\r\n]{1,100})?~|\$\p{L}[\p{L}\p{Nd}_]*(?::[0-9]+(?:[A-Za-z][A-Za-z0-9]*)?)?", RegexOptions.CultureInvariant)]
    internal static partial Regex Token();

    internal static bool IsOld(string name) => name is "$count" or "$urldecode" or "$datefrom" or "$dateto" or "$math";
    internal static bool IsFunction(string raw) => IsOld(raw.ToLowerInvariant()) || TextFunctions.Find(raw[1..]) is not null;

    /// <summary>Where a call that opens at this bracket ends, after its ")$"; -1 when it has no end.</summary>
    internal static int End(string text, int open)
    {
        var level = 0;
        for (var i = open + 1; i + 1 < text.Length; i++)
        {
            if (text[i] == '(') level++;
            if (text[i] == ')' && level-- == 0)
            {
                if (text[i + 1] == '$') return i + 2;
                level = 0;
            }
        }
        return -1;
    }

    /// <summary>The parts of a text for a preview, which fills in no old code.</summary>
    internal static IEnumerable<(SourceTextPiece Kind, string Text)> Pieces(string text)
    {
        var start = 0;
        for (var token = Token().Match(text); token.Success; token = Token().Match(text, start))
        {
            if (token.Index > start) yield return (SourceTextPiece.Text, text[start..token.Index]);
            start = token.Index + token.Length;
            var raw = token.Value;
            if (raw[0] == '\\') yield return (SourceTextPiece.Text, raw[1..]);
            else if (raw[0] != '$') yield return (SourceTextPiece.Native, raw);
            else if (start < text.Length && text[start] == '(' && IsFunction(raw) && End(text, start) is > 0 and var end)
            {
                yield return (IsOld(raw.ToLowerInvariant()) ? SourceTextPiece.Code : SourceTextPiece.Native, text[token.Index..end]);
                start = end;
            }
            else yield return (SourceTextPiece.Code, raw);
        }
        if (start < text.Length) yield return (SourceTextPiece.Text, text[start..]);
    }
}
