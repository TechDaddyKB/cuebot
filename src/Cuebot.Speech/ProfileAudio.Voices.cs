using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Voices;

namespace Cuebot.Speech;

/// <summary>What this computer can speak imported steps with.</summary>
internal sealed partial class ProfileAudio
{
    private const string Female = "Female", Male = "Male";

    /// <summary>eSpeak's voices are men's; this variant of one sounds like a woman.</summary>
    private const string EspeakFemale = "+f3";

    private const string SampleSentence = "This is how this voice sounds.";

    private static readonly TimeSpan ListTime = TimeSpan.FromSeconds(30);

    private static readonly string[] KokoroLanguages = ["en-US", "en-GB", "es", "fr-FR", "hi", "it", "pt-BR"];

    public ImportVoiceList Voices() => Task.Run(ListAsync).GetAwaiter().GetResult();

    public Task ListenAsync(ImportedVoice voice, CancellationToken cancel)
    {
        var service = speech();
        if (!service.Engines.Any(e => e.Id == voice.Engine && e.IsLocal && e.SpeaksAtRandom)
            || !ImportVoiceList.IsLocalVoice(voice.Engine, voice.Voice))
            throw new InvalidOperationException("Choose a voice on this computer to listen to.");
        return service.TestVoiceAsync(new VoiceAlias
        {
            Name = voice.Voice, EngineId = voice.Engine, VoiceId = voice.Voice, Rate = voice.Rate, Pitch = voice.Pitch, Volume = voice.Volume,
        }, SampleSentence, cancel);
    }

    private async Task<ImportVoiceList> ListAsync()
    {
        using var time = new CancellationTokenSource(ListTime);
        var engines = speech().Engines;
        var local = new List<ImportSpeechVoice>();
        foreach (var engine in engines.Where(e => e.IsAvailable && e.IsLocal && e.SpeaksAtRandom))
        {
            try
            {
                var voices = await engine.GetVoicesAsync(time.Token).ConfigureAwait(false);
                local.AddRange(Describe(engine, voices, engine.Id == "windows" && OperatingSystem.IsWindows() ? WindowsSpeechEngine.DefaultVoiceName() : ""));
            }
            catch (Exception)
            {
                // An engine that cannot list its voices does not take part.
            }
        }
        return new ImportVoiceList
        {
            Local = local,
            Aliases = [.. file.Value.Aliases.Select(a => new ExistingVoiceAlias(a.ImportId, a.Name, a.EngineId, a.VoiceId))],
            DefaultAlias = file.Value.DefaultAlias,
            Ready = [.. engines.Where(e => !e.IsLocal && e.IsAvailable).Select(e => e.Id)],
            Downloads = Downloads(engines),
        };
    }

    internal static IEnumerable<ImportSpeechVoice> Describe(ITtsEngine engine, IReadOnlyList<VoiceInfo> voices, string systemDefault)
    {
        foreach (var voice in voices)
        {
            var (id, language, gender) = (voice.Id, voice.Language ?? "", voice.Gender ?? "");
            if (!ImportVoiceList.IsLocalVoice(engine.Id, id)) continue;
            switch (engine.Id)
            {
                case "espeak":
                    var usual = language is "en-gb" or "en";
                    yield return new(engine.Id, id, $"{engine.DisplayName} {voice.Name}", language, Male, usual);
                    yield return new(engine.Id, id + EspeakFemale, $"{engine.DisplayName} {voice.Name} (woman)", language, Female);
                    continue;
                case "windows":
                    yield return new(engine.Id, id, voice.Name, language, gender, id.Equals(systemDefault, StringComparison.Ordinal));
                    continue;
            }
            var speaker = VoiceLibraryEngine.SplitVoiceId(id).Speaker ?? "";
            if (engine.Id == "kokoro" && speaker is [var first, var second, '_', ..])
            {
                language = first switch { 'a' => "en-US", 'b' => "en-GB", 'e' => "es", 'f' => "fr-FR", 'h' => "hi", 'i' => "it", 'p' => "pt-BR", _ => language };
                gender = second switch { 'f' => Female, 'm' => Male, _ => gender };
            }
            else if (engine.Id == "kitten") gender = speaker.EndsWith("-f", StringComparison.Ordinal) ? Female : speaker.EndsWith("-m", StringComparison.Ordinal) ? Male : gender;
            else if (engine.Id == "matcha" && id.Contains("ljspeech", StringComparison.OrdinalIgnoreCase)) gender = Female;
            yield return new(engine.Id, id, $"{engine.DisplayName} {(speaker.Length > 0 ? speaker : voice.Name)}", language, gender);
        }
    }

    /// <summary>Voices that could be downloaded, from what is already known here. Nothing is asked online.</summary>
    private static IReadOnlyList<ImportVoiceDownload> Downloads(IReadOnlyList<ITtsEngine> engines)
    {
        var libraries = engines.OfType<VoiceLibraryEngine>().FirstOrDefault();
        if (libraries is null || !VoiceEngine.CanInstall) return [];
        var program = libraries.Engine.IsInstalled ? 0 : VoiceEngine.DownloadMegabytes;
        int Size(long bytes) => (int)Math.Ceiling(bytes / 1_000_000d) + program;

        var downloads = new List<ImportVoiceDownload>();
        var kokoro = VoiceFamily.Kokoro.Packages[0];
        if (!libraries.Library.Contains(kokoro.Id)) downloads.Add(new("the Kokoro voices", KokoroLanguages, Size(kokoro.Size)));
        // One Piper voice for each language: a medium one, the smallest first.
        downloads.AddRange(libraries.Store.SavedCatalog().Where(v => !libraries.Store.IsInstalled(v.Key)).GroupBy(v => v.LanguageCode, StringComparer.Ordinal)
            .Select(g => g.OrderBy(v => v.Quality == "medium" ? 0 : 1).ThenBy(v => v.SizeBytes).ThenBy(v => v.Key, StringComparer.Ordinal).First())
            .Select(v => new ImportVoiceDownload($"the Piper voice {v.Key}", [v.LanguageCode], Size(v.SizeBytes))));
        return downloads;
    }
}
