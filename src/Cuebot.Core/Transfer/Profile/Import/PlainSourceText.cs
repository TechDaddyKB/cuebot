namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Used while no other converter is registered: every text stays as it is and nothing is reported.</summary>
internal sealed class PlainSourceText : ISourceTextConverter
{
    public SourceTextResult Convert(string text) => new(text, false, []);
}
