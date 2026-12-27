using System.Text;
using System.Text.RegularExpressions;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Use the profile and current command to bind their own names before the built-in codes.</summary>
public sealed class SourceTextConverter : ISourceTextConverter
{
    private readonly TextCodeNames _names;

    public SourceTextConverter(SourceProfile? profile = null, SourceCommand? command = null)
    {
        _names = profile is null ? new() : new(profile);
        if (command is not null) _names.BeginCommand(command);
    }

    public SourceTextResult Convert(string text)
    {
        var output = new StringBuilder(text.Length);
        var unknown = new HashSet<string>(StringComparer.Ordinal);
        var resolver = false;
        var start = 0;
        foreach (Match match in TextCodes.Code().Matches(text))
        {
            Literal(start, match.Index);
            start = match.Index + match.Length;
            var raw = match.Groups[1].Value;
            var code = TextCodes.Read(match, text, _names);
            if (code.Replacement is { } replacement)
            {
                output.Append(replacement).Append(raw.AsSpan(code.Name.Length));
                resolver |= !replacement.All(char.IsAscii);
            }
            else
            {
                // A Cuebot function written in ordinary source text was never a call.
                if (start < text.Length && text[start] == '(' && TextFunctions.Find(raw) is not null)
                {
                    output.Append('\\');
                    resolver = true;
                }
                else if (code.Status is TextCodeStatus.NotYet or TextCodeStatus.Unknown)
                    unknown.Add(code.Name);
                else resolver = true;
                output.Append(match.Value);
            }
        }
        Literal(start, text.Length);
        return new(output.ToString(), resolver, [.. unknown]);

        // Keep the author's punctuation separate from the native variables we just wrote.
        void Literal(int from, int to)
        {
            for (var i = from; i < to; i++)
            {
                if (text[i] is '%' or '~' || text[i] == '\\' && i + 1 < text.Length && text[i + 1] is '\\' or '%' or '~' or '$')
                {
                    output.Append('\\');
                    resolver = true;
                }
                output.Append(text[i]);
            }
        }
    }
}
