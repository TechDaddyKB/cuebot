using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Speech;

/// <summary>Voice aliases take part in the same check, save and undo as imported actions.</summary>
internal sealed partial class ProfileAudio(JsonFile<SpeechSettings> file, Func<AudioService> audio, Func<SpeechService> speech) : IImportAudio, IImportStore
{
    private static readonly JsonSerializerOptions Options = new(Json.Options) { WriteIndented = false };
    public string Kind => "voiceAlias";
    public string Title => "voice aliases";
    public string Name(string key, string json) => key;
    public string Print(string json) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(json)));

    public IReadOnlyList<(string Id, string Name)> Devices() => audio().GetOutputDevices().Select(d => (d.Id, d.Name)).ToArray();

    public void AddVoice(ProfileImportDraft item, string name, ImportedVoice voice) =>
        item.Put(Kind, "voice", new VoiceAlias
        {
            Name = name, EngineId = voice.Engine, VoiceId = voice.Voice, Rate = voice.Rate,
            Pitch = voice.Pitch, Volume = voice.Volume, DeviceId = voice.Device, ImportId = voice.ImportId,
            StandIn = voice.StandInEngine.Length == 0 ? null : new AliasVoice { EngineId = voice.StandInEngine, VoiceId = voice.StandInVoice },
        }, name);

    /// <summary>The two differ only in which voice of this computer was picked.</summary>
    public bool SamePick(string now, string imported)
    {
        return WithoutPick(now) is { } a && WithoutPick(imported) is { } b && a == b;

        string? WithoutPick(string json)
        {
            if (JsonSerializer.Deserialize<VoiceAlias>(json, Options) is not { } alias) return null;
            if (speech().Engines.Any(e => e.IsLocal && string.Equals(e.Id, alias.EngineId, StringComparison.OrdinalIgnoreCase)))
                (alias.EngineId, alias.VoiceId) = ("", "");
            if (alias.StandIn is { } standIn) (standIn.EngineId, standIn.VoiceId) = ("", "");
            return JsonSerializer.Serialize(alias, Options);
        }
    }

    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys)
    {
        var wanted = keys.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var alias in file.Value.Aliases)
            if (wanted.Contains(alias.Name) && !result.TryAdd(alias.Name, JsonSerializer.Serialize(alias, Options))) throw new ImportStaleException();
        return result;
    }

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
    {
        var keys = writes.Select(w => w.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var before = Read(keys);
        var aliases = file.Value.Aliases.Where(a => !keys.Contains(a.Name)).ToList();
        foreach (var write in writes)
        {
            if (write.Before != before.GetValueOrDefault(write.Key)) throw new ImportStaleException();
            if (write.After is null) continue;
            var alias = JsonSerializer.Deserialize<VoiceAlias>(write.After, Options);
            if (alias?.Name != write.Key) throw new ImportStaleException();
            aliases.Add(alias);
        }
        file.Value.Aliases = aliases;
        file.ScheduleSave();
        return Task.CompletedTask;
    }

    public Exception? TrySave() => file.TrySave();
}
