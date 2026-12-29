namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Turns a text with another bot's codes into Cuebot text.</summary>
public interface ISourceTextConverter
{
    SourceTextResult Convert(string text);
}

/// <param name="Text">The text to store.</param>
/// <param name="NeedsResolver">True when codes are left that only the resolver for imported items can answer.</param>
/// <param name="Unknown">Codes nobody can answer, without the $ sign.</param>
public sealed record SourceTextResult(string Text, bool NeedsResolver, IReadOnlyList<string> Unknown);
