using Cuebot.Core.Transfer;

namespace Cuebot.Speech;

/// <summary>Whether the voice aliases an import names exist here.</summary>
internal sealed class VoiceDependencySource(SpeechService speech) : IImportDependencySource
{
    public IReadOnlyCollection<DependencyKind> Kinds { get; } = [DependencyKind.Voice];

    public DependencyAnswer Check(DependencyQuery query) => DependencyAnswer.Of(query.Value.Trim(), speech.Settings.Aliases.Select(a => a.Name).ToArray(),
        StringComparer.OrdinalIgnoreCase, "Without it, your default voice speaks.");
}
