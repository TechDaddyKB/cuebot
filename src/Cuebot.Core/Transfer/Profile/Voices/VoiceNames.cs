namespace Cuebot.Core.Transfer.Profile.Voices;

/// <summary>One name per source voice, even when two labels look alike or the streamer renamed an alias.</summary>
internal sealed class VoiceNames(Guid profile, ImportVoiceList voices)
{
    private readonly HashSet<string> _taken = voices.Aliases.Select(a => a.Name.Trim()).Append(voices.DefaultAlias.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Guid, ExistingVoiceAlias> _previous = voices.Aliases.Where(a => a.ImportId.HasValue)
        .DistinctBy(a => a.ImportId).ToDictionary(a => a.ImportId!.Value);
    private readonly Dictionary<Guid, string> _names = [];

    public ImportVoiceList Voices { get; } = voices;
    public IReadOnlyList<ImportSpeechVoice> Installed { get; } = [.. voices.Local.Where(v => ImportVoiceList.IsLocalVoice(v.Engine, v.Id))];

    public bool Exists(Guid id) => _previous.ContainsKey(id);

    public (Guid Id, string Name, ExistingVoiceAlias? Previous) Get(string service, string voice, string device, string wanted)
    {
        var id = SourceProfileIds.Derive(profile.ToString("D"), Import.ImportJson.Write(new[] { service, voice, device }));
        var previous = _previous.GetValueOrDefault(id);
        if (!_names.TryGetValue(id, out var name))
        {
            name = previous?.Name ?? BundleImporter.UniqueName(wanted, _taken);
            _taken.Add(name);
            _names.Add(id, name);
        }
        return (id, name, previous);
    }
}
