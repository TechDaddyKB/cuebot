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

    // Each plan owns its vocabulary. The singleton registered in the service collection stays stateless.
    internal SourceTextConverter(ProfileImportBuilder builder) => _names = new(builder.Source, builder);

    internal bool Versus { get; init; }

    internal void BeginCommand(SourceCommand command)
    {
        _names.EndCommand();
        _names.BeginCommand(command);
    }

    public SourceTextResult Convert(string text)
    {
        var joined = new StringBuilder(text.Length);
        var codes = new HashSet<int>(); // where a code starts in the joined text; the rest is the author's own words
        var unknown = new HashSet<string>(StringComparer.Ordinal);
        var resolver = false;
        var start = 0;
        foreach (Match match in TextCodes.Code().Matches(text))
        {
            joined.Append(text, start, match.Index - start);
            start = match.Index + match.Length;
            codes.Add(joined.Length);
            var raw = match.Groups[1].Value;
            var code = TextCodes.Read(match, text, _names);
            if (code.Replacement is { } replacement)
            {
                joined.Append(Versus && code.Name == "gamepayout" ? "%bet%" : replacement).Append(raw.AsSpan(code.Name.Length));
                resolver |= !replacement.All(char.IsAscii);
                continue;
            }
            // A Cuebot function written in ordinary source text was never a call.
            if (start < text.Length && text[start] == '(' && TextFunctions.Find(raw) is not null)
            {
                joined.Append('\\');
                resolver = true;
            }
            else if (code.Status is TextCodeStatus.NotYet or TextCodeStatus.Unknown) unknown.Add(code.Name);
            else resolver = true;
            joined.Append(match.Value);
        }
        joined.Append(text, start, text.Length - start);
        return new(Escape(joined.ToString(), codes, ref resolver), resolver, [.. unknown]);
    }

    /// <summary>Puts a backslash before the author's own signs, but only where they would be read as a variable.</summary>
    private static string Escape(string text, HashSet<int> codes, ref bool resolver)
    {
        var output = new StringBuilder(text.Length);
        var start = 0;
        for (var token = SourceTextPieces.Token().Match(text); token.Success; token = SourceTextPieces.Token().Match(text, start))
        {
            output.Append(text, start, token.Index - start);
            var written = codes.Contains(token.Index);
            start = token.Index + (written ? token.Length : 1);
            if (!written)
            {
                output.Append('\\');
                resolver = true;
            }
            output.Append(text, token.Index, start - token.Index);
        }
        return output.Append(text, start, text.Length - start).ToString();
    }
}
