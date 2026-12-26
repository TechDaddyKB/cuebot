namespace Cuebot.Speech;

/// <summary>A ready-made voice package Cuebot can download, with the SHA-256 and size it must have.</summary>
/// <param name="Id">The folder it unpacks to, which is its id in the voice library.</param>
/// <param name="Display">What the voice picker shows.</param>
public sealed record VoicePackage(string Id, string Display, string Sha256, long Size)
{
    public string FileName => Id + ".tar.bz2";

    public string Url => "https://github.com/k2-fsa/sherpa-onnx/releases/download/tts-models/" + FileName;
}

/// <summary>
/// One kind of voice in the <see cref="VoiceLibrary"/> that is an engine of its own to the user: its own card, its own
/// entry in the voice pickers. They share the voices folder and the program that speaks them (<see cref="VoiceEngine"/>).
/// </summary>
public sealed record VoiceFamily(string Id, string Name, IReadOnlyList<VoiceFormat> Formats, IReadOnlyList<VoicePackage> Packages)
{
    /// <summary>
    /// Piper keeps the id "piper" that spoke every library voice up to Cuebot 1.1.0, so voice aliases keep working.
    /// Its voices come from Piper's own catalog (<see cref="PiperStore"/>), not from <see cref="Packages"/>.
    /// </summary>
    public static readonly VoiceFamily Piper = new("piper", "Piper", [VoiceFormat.Piper, VoiceFormat.PiperClusters, VoiceFormat.SherpaVits], []);

    public static readonly VoiceFamily Kokoro = new("kokoro", "Kokoro", [VoiceFormat.Kokoro],
    [
        new("kokoro-int8-multi-lang-v1_0", "Six languages, smaller and quicker", "72c347230107ef8a31098ec4d468a605244beef5f1ed00db97efa13518800653", 132353410),
        new("kokoro-multi-lang-v1_0", "Six languages, best sound", "60703707bc05ccd48d60e1eb723f38b07d6e474795a0b6a588d7220400e0f7a4", 349886476),
        new("kokoro-int8-en-v0_19", "English only, smallest", "c9f0dd393615805b0bab050c340834d5e684e732aec91c0e860cd30e982c08bd", 103248205),
    ]);

    public static readonly VoiceFamily Kitten = new("kitten", "Kitten", [VoiceFormat.Kitten],
    [
        new("kitten-nano-en-v0_8-int8", "English, nano (smallest and quickest)", "6fa5be852612ce761094ba74ee6123b4fc4acfefa79bf64dc63acae4a83af2fd", 31220690),
        new("kitten-micro-en-v0_8", "English, micro", "85faaea7511ca9d1d2f251fed0a4553bdf0d1ee046102fa60ddd8046c751f76f", 44423643),
        new("kitten-mini-en-v0_8", "English, mini (best sound)", "518f9b130320f690d5b5476df77bde4215fca67773cda16710318e5081234b9d", 67547594),
    ]);

    public static readonly VoiceFamily Matcha = new("matcha", "Matcha", [VoiceFormat.Matcha],
    [
        new("matcha-icefall-en_US-ljspeech", "English (LJSpeech)", "717def62b56028ff489cbc84c769b177c861467ee79684982901a784d539260c", 76739781),
    ]);

    public static readonly IReadOnlyList<VoiceFamily> All = [Piper, Kokoro, Kitten, Matcha];

    /// <summary>
    /// The family a library folder belongs to. A folder Cuebot cannot use has no format, so its name decides; anything
    /// unknown is shown with the Piper voices, where every library voice used to be.
    /// </summary>
    public static VoiceFamily Of(LibraryVoice voice) =>
        All.FirstOrDefault(f => f.Formats.Contains(voice.Format))
        ?? All.FirstOrDefault(f => voice.Id.Contains(f.Id, StringComparison.OrdinalIgnoreCase)) ?? Piper;

    /// <summary>
    /// Up to Cuebot 1.1.0 every library voice belonged to the engine "piper". Points voice aliases and voice ignore profiles
    /// at the engine that has the voice now. Returns true when something changed; doing it again changes nothing.
    /// </summary>
    public static bool MoveAliases(SpeechSettings settings, VoiceLibrary library)
    {
        var changed = false;
        string Follow(string engineId, string voiceId)
        {
            if (!string.Equals(engineId, Piper.Id, StringComparison.OrdinalIgnoreCase)) return engineId;
            if (library.Find(VoiceLibraryEngine.SplitVoiceId(voiceId).Key) is not { } voice) return engineId;
            var family = Of(voice);
            if (family.Id == Piper.Id) return engineId;
            changed = true;
            return family.Id;
        }
        foreach (var alias in settings.Aliases)
        {
            alias.EngineId = Follow(alias.EngineId, alias.VoiceId);
            foreach (var voice in alias.Voices) voice.EngineId = Follow(voice.EngineId, voice.VoiceId);
        }
        foreach (var profile in settings.VoiceIgnoreProfiles)
            for (var i = 0; i < profile.Voices.Count; i++)
                if (profile.Voices[i].Split('|', 2) is [var engineId, var voiceId])
                    profile.Voices[i] = VoiceResolver.KeyOf(Follow(engineId, voiceId), voiceId);
        return changed;
    }
}
