namespace Cuebot.Core.Transfer.Profile.Voices;

/// <summary>
/// Picks the voice on this computer that comes closest: by language, then by a woman's or man's voice, then the system's
/// default voice. It never picks a voice of a service with an account.
/// </summary>
internal static class VoiceChooser
{
    /// <summary>Engines that need the streamer's account, with the names the streamer knows them by.</summary>
    public static readonly IReadOnlyDictionary<string, string> Accounts = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["polly"] = "Amazon Polly", ["azure"] = "Azure Speech", ["google"] = "Google Cloud", ["ttsmonster"] = "TTS Monster",
        ["elevenlabs"] = "ElevenLabs", ["uberduck"] = "Uberduck", ["watson"] = "IBM Watson", ["acapela"] = "Acapela", ["cereproc"] = "CereProc", ["openai"] = "OpenAI",
    };

    private static readonly string[] Preferred = ["windows", "kokoro", "piper", "kitten", "matcha", "espeak"];

    public static ImportSpeechVoice? Choose(IEnumerable<ImportSpeechVoice> voices, string language, string gender) => voices
        .Where(v => !Accounts.ContainsKey(v.Engine))
        .OrderByDescending(v => LanguageScore(language, v.Language))
        .ThenByDescending(v => gender.Length == 0 ? 0 : v.Gender == gender ? 2 : v.Gender.Length == 0 ? 1 : 0)
        .ThenByDescending(v => v.SystemDefault)
        .ThenBy(v => Array.IndexOf(Preferred, v.Engine) is var at && at < 0 ? Preferred.Length : at)
        .ThenBy(v => v.Name, StringComparer.Ordinal)
        .ThenBy(v => v.Id, StringComparer.Ordinal)
        .FirstOrDefault();

    /// <summary>3 the same, 2 the same language and one side names no country, 1 another country, 0 another language.</summary>
    public static int LanguageScore(string wanted, string has)
    {
        var (a, b) = (Parts(wanted), Parts(has));
        if (a.Language.Length == 0 || a.Language != b.Language) return 0;
        return a.Region == b.Region ? 3 : a.Region.Length == 0 || b.Region.Length == 0 ? 2 : 1;
    }

    // Programs write one language in several ways: pt_BR and pt-br, cmn and zh, yue and zh-HK, tl and fil.
    private static (string Language, string Region) Parts(string code)
    {
        var parts = code.ToLowerInvariant().Replace('_', '-').Split('-');
        var region = parts.Skip(1).FirstOrDefault(p => p.Length == 2 || p == "419") ?? "";
        return parts[0] switch
        {
            "cmn" => ("zh", region),
            "yue" => ("zh", "hk"),
            "no" => ("nb", region),
            "tl" => ("fil", region),
            "arb" => ("ar", region),
            var language => (language, region),
        };
    }

    /// <summary>A download that would speak this better, in one sentence, or "".</summary>
    public static string Offer(ImportVoiceList voices, string language, ImportSpeechVoice? chosen)
    {
        var fits = chosen is not null && (language.Length == 0 || LanguageScore(language, chosen.Language) > 0);
        if (fits && chosen!.Engine != "espeak") return "";
        var better = voices.Downloads.Select(d => (Download: d, Score: language.Length == 0 ? 1 : d.Languages.Max(l => (int?)LanguageScore(language, l)) ?? 0))
            .Where(d => d.Score > 0).OrderByDescending(d => d.Score).ThenBy(d => d.Download.Megabytes).Select(d => d.Download).FirstOrDefault();
        return better is null ? ""
            : $"For a {(fits ? "more natural" : "better")} voice you can download {better.Name} (about {better.Megabytes.ToString(System.Globalization.CultureInfo.InvariantCulture)} MB) under Speech > Engines. Cuebot never downloads it by itself.";
    }
}
