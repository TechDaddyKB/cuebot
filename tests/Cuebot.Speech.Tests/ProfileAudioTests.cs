using System.Text.Json;
using Cuebot.Core;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.Profile.Import;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Speech.Tests;

public sealed class ProfileAudioTests
{
    [Fact]
    public async Task Alias_store_preserves_other_voices_rechecks_edits_and_can_undo()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            await using var services = new ServiceCollection().AddCuebotCore(new AppPaths(temp.FullName)).AddSpeech().BuildServiceProvider();
            var store = services.GetServices<IImportStore>().Single(s => s.Kind == "voiceAlias");
            Assert.Same(store, services.GetRequiredService<IImportAudio>());
            var file = services.GetRequiredService<JsonFile<SpeechSettings>>();
            file.Value.Aliases.Add(new VoiceAlias { Name = "Own" });
            var voice = new VoiceAlias { Name = "Demo", VoiceId = "Example:neural", EngineId = "polly", Rate = -2, Pitch = 3, Volume = 47, DeviceId = "Output" };
            var json = JsonSerializer.Serialize(voice, new JsonSerializerOptions(Json.Options) { WriteIndented = false });
            await store.WriteAsync([new("Demo", null, json)]);
            Assert.Null(store.TrySave());
            Assert.Equal(json, store.Read(["Demo"])["Demo"]);
            var added = file.Value.Aliases.Single(a => a.Name == "Demo");
            added.Rate++;
            await Assert.ThrowsAsync<ImportStaleException>(() => store.WriteAsync([new("Demo", json, null)]));
            Assert.Equal(2, file.Value.Aliases.Count);
            added.Rate--;
            await store.WriteAsync([new("Demo", json, null)]);
            Assert.Equal("Own", Assert.Single(file.Value.Aliases).Name);
        }
        finally { temp.Delete(true); }
    }
}
