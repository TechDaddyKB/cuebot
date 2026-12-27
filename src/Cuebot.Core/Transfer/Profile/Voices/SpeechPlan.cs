using System.Globalization;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Voices;

/// <summary>
/// What becomes of one speech step of the other bot. The report and the import both ask here, so that they cannot
/// disagree. It changes nothing.
/// </summary>
internal sealed record SpeechPlan
{
    /// <summary>The other bot's service, as a streamer knows it.</summary>
    public required string Service { get; init; }
    public required string SourceVoice { get; init; }

    /// <summary>The Cuebot voice alias. All steps with the same source voice share it.</summary>
    public string Alias { get; init; } = "";

    /// <summary>The alias's settings, without an output device. Null when there is no alias: see <see cref="Problem"/>.</summary>
    public ImportedVoice? Voice { get; init; }

    /// <summary>Why the step cannot come over.</summary>
    public string Problem { get; init; } = "";

    /// <summary>Why the command has to stay off, although its voice alias is ready.</summary>
    public string KeepOff { get; init; } = "";

    /// <summary>A service number that could mean two things and the voice name does not say which.</summary>
    public string Question { get; init; } = "";

    /// <summary>The other bot had stopped speaking with this service, so the step comes over switched off.</summary>
    public bool Silent { get; init; }

    /// <summary>The service whose key has to be entered in Cuebot.</summary>
    public string Key { get; init; } = "";

    /// <summary>The voice of this computer that could speak until the key is there, when nobody said yes to that; or "".</summary>
    public string CouldSpeak { get; init; } = "";

    /// <summary>What speaks in Cuebot, in words.</summary>
    public string Speaks { get; init; } = "";

    public bool Unchanged => Speaks is SameWindowsVoice or WindowsDefault && Notes.Count == 0;
    public string Description => $"Speaks with {Speaks}. To change it for all its steps, edit the voice alias \"{Alias}\".";

    /// <summary>A voice on this computer to listen to now.</summary>
    public ImportedVoice? Sample { get; init; }
    public IReadOnlyList<string> Notes { get; init; } = [];

    /// <summary>The other bot played this voice in its overlay, not on an audio device.</summary>
    public bool UsesDevice { get; init; } = true;

    internal const string SameWindowsVoice = "the same Windows voice", WindowsDefault = "the Windows default voice";

    private sealed record Kind(string Title, string Short, string? Account = null);

    private static readonly Dictionary<string, Kind> Kinds = new(StringComparer.Ordinal)
    {
        ["WindowsTextToSpeech"] = new("Windows voices", "Windows"),
        ["ResponsiveVoice"] = new("the browser voice service", ""),
        ["TikTokTTS"] = new("TikTok voices", "TikTok"),
        ["EdgeTTS"] = new("Edge voices", "Edge"),
        ["TTSMonster"] = new("TTS Monster", "TTS Monster", "ttsmonster"),
        ["TTSMonsterAPI"] = new("TTS Monster", "TTS Monster", "ttsmonster"),
        ["AmazonPolly"] = new("Amazon Polly", "Polly", "polly"),
        ["MicrosoftAzureSpeech"] = new("Azure Speech", "Azure", "azure"),
        ["GoogleCloudTTS"] = new("Google Cloud", "Google", "google"),
        ["Uberduck"] = new("Uberduck", "Uberduck", "uberduck"),
        ["ElevenLabs"] = new("ElevenLabs", "ElevenLabs", "elevenlabs"),
    };

    /// <summary>What a streamer calls a service of the other bot.</summary>
    public static string TitleOf(string service) => Kinds.GetValueOrDefault(service)?.Title ?? service;

    public static SpeechPlan For(SourceStep step, VoiceNames names, SpeechChoices choices)
    {
        var voices = names.Voices;
        var fields = step.Fields;
        var saved = (fields.Text("Voice") ?? "").Trim();
        var shown = saved.Length > 0 ? MoveTexts.Line(saved) : "default voice";
        var choice = fields.Choice("ProviderType");
        var service = fields["ProviderType"] is null ? "ResponsiveVoice" : choice?.Name ?? (choice is { IsUncertain: true } ? Meant(choice.Number, saved, choices) : null);
        if (service is null && choice is { IsUncertain: true })
        {
            var question = $"Speech service number {choice.Number.ToString(CultureInfo.InvariantCulture)} meant {string.Join(" in older versions and ", choice.Meanings.Select(m => Kinds.GetValueOrDefault(m)?.Title ?? m))} "
                + "in newer ones, and the voice name does not say which. Which did you use? One answer counts for all these steps.";
            return new() { Service = "unclear speech service", SourceVoice = shown, Question = question, Problem = question };
        }
        if (service is null || !Kinds.TryGetValue(service, out var kind))
            return new() { Service = "unknown speech service", SourceVoice = shown, Problem = "Cuebot does not know this speech service. Choose a voice for the step in Cuebot." };

        var notes = new List<string>();
        var (rate, pitch, volume) = Settings(service, fields, notes);
        var device = (fields.Text("OutputDevice") ?? "").Trim();
        var usesDevice = service != "ResponsiveVoice";
        var elsewhere = usesDevice && device.Length > 0 ? MoveTexts.Line(device) : "";
        var wanted = string.Join(' ', new[] { "Imported", kind.Short, shown, elsewhere.Length > 0 ? "on " + elsewhere : "" }.Where(p => p.Length > 0));
        var (id, alias, previous) = names.Get(service, saved, usesDevice ? device : "", wanted);
        var plan = new SpeechPlan
        {
            Service = kind.Title, SourceVoice = shown, Notes = notes, UsesDevice = usesDevice,
            Alias = alias,
        };
        var (language, gender) = SourceVoices.Read(service, saved);
        var installed = names.Installed;
        var local = installed.FirstOrDefault(v => v.Engine == previous?.Engine && v.Id == previous.Voice)
            ?? VoiceChooser.Choose(installed, language, gender);
        if (service == "ResponsiveVoice") notes.Add("It was heard in the overlay. Cuebot plays it on this computer's sound output: check that your recording picks it up.");

        if (kind.Account is { } engine)
        {
            var silent = service is "Uberduck" or "ElevenLabs";
            var ready = voices.Ready.Contains(engine, StringComparer.Ordinal);
            var standIn = !ready && choices.LocalUntilKey ? local : null;
            var keep = "";
            if (saved.Length == 0) keep = $"No voice was saved. Choose one in the voice alias \"{plan.Alias}\".";
            else if (!ready && standIn is null && !silent)
                keep = $"Enter your {kind.Title} key under Audio > Text to Speech > Engines. Cuebot never takes keys over, so this voice cannot speak until then."
                    + (local is null ? "" : $" If you agree, {local.Name} on this computer can speak until then.");
            if (silent) notes.Add($"Your other bot no longer spoke with {kind.Title}, so the step stays switched off. Switch it on to use it with your own key.");
            if (standIn is not null)
            {
                notes.Add($"Until you enter your {kind.Title} key, {standIn.Name} on this computer speaks instead.");
                Differences(notes, language, gender, standIn);
            }
            return plan with
            {
                Voice = new(engine, saved, volume, rate, pitch, "", standIn?.Engine ?? "", standIn?.Id ?? "") { ImportId = id },
                Speaks = ready ? $"the same {kind.Title} voice, with your key" : $"the same {kind.Title} voice, once you enter your key",
                KeepOff = keep, Silent = silent, CouldSpeak = saved.Length > 0 && !ready && standIn is null && !silent ? local?.Name ?? "" : "", Key = ready ? "" : kind.Title,
                Sample = standIn is null ? null : new(standIn.Engine, standIn.Id, volume, rate, pitch, ""),
            };
        }

        // Windows voices: the very voice, when it is installed here.
        if (service == "WindowsTextToSpeech")
        {
            var same = installed.FirstOrDefault(v => v.Engine == "windows" && (saved.Length == 0
                ? v.SystemDefault : v.Id.Equals(saved, StringComparison.OrdinalIgnoreCase)))?.Id;
            if (same is not null)
            {
                var voice = new ImportedVoice("windows", same, volume, rate, pitch, "") { ImportId = id };
                return plan with { Voice = voice, Sample = voice, Speaks = saved.Length == 0 ? WindowsDefault : SameWindowsVoice };
            }
        }
        var offer = VoiceChooser.Offer(voices, language, local);
        if (local is null)
            return plan with
            {
                Alias = "", Problem = "Cuebot found no voice on this computer, so this step cannot speak. Add one under Audio > Text to Speech > Engines and import again."
                    + (offer.Length > 0 ? " " + offer : ""),
            };
        Differences(notes, language, gender, local);
        if (offer.Length > 0) notes.Add(offer);
        var replacement = new ImportedVoice(local.Engine, local.Id, volume, rate, pitch, "") { ImportId = id };
        return plan with { Voice = replacement, Sample = replacement, Speaks = local.Name + " on this computer" };
    }

    private static void Differences(List<string> notes, string language, string gender, ImportSpeechVoice voice)
    {
        if (language.Length > 0 && VoiceChooser.LanguageScore(language, voice.Language) == 0) notes.Add($"No voice on this computer speaks this language ({language}).");
        if (gender.Length > 0 && voice.Gender != gender)
            notes.Add($"Cuebot found no {(gender == SourceVoices.Female ? "woman's" : "man's")} voice that fits better.");
    }

    /// <summary>The meaning of a number that had two: from the voice name when that settles it, else the streamer's answer.</summary>
    private static string? Meant(long number, string voice, SpeechChoices choices)
    {
        var (edge, google) = (SourceVoices.IsEdgeShaped(voice), SourceVoices.IsGoogleShaped(voice));
        var named = number switch
        {
            6 when edge => "EdgeTTS",
            6 when voice.Length > 0 && !google => "Uberduck",
            7 when google => "GoogleCloudTTS",
            7 when voice.Length > 0 && !edge => "ElevenLabs",
            _ => null,
        };
        if (named is not null) return named;
        var answer = choices.Meanings?.GetValueOrDefault(number);
        return (number, answer) is (6, "EdgeTTS" or "Uberduck") or (7, "GoogleCloudTTS" or "ElevenLabs") ? answer : null;
    }

    /// <summary>
    /// Speed, pitch and volume on Cuebot's scales. Cuebot's speed -10 is half as fast and +10 twice as fast; its pitch
    /// -10 and +10 are half lower and half higher.
    /// </summary>
    private static (int Rate, int Pitch, int Volume) Settings(string service, SourceFields fields, List<string> notes)
    {
        double Read(string name, int normal)
        {
            if (fields[name] is not { } value || value.Kind == SourceValueKind.None) return normal;
            if (value.Integer is { } number) return number;
            notes.Add($"The saved {name.ToLowerInvariant()} could not be read, so the normal one is used.");
            return normal;
        }

        int Limit(string what, double value, int least, int most)
        {
            var whole = Math.Round(value, MidpointRounding.AwayFromZero);
            if (whole >= least && whole <= most) return (int)whole;
            var limited = whole < least ? least : most;
            notes.Add($"The {what} is beyond what Cuebot can do, so it is set to {limited.ToString(CultureInfo.InvariantCulture)}.");
            return limited;
        }

        // Divide the change in percent directly so a half step (such as 115%) rounds exactly.
        static double Speed(double change) => change / (change >= 0 ? 10 : 5);

        var (speed, pitch) = service switch
        {
            "WindowsTextToSpeech" => (Read("Rate", 0), 0.0),                                  // -10 to 10, no pitch
            "ResponsiveVoice" => (Speed(Read("Rate", 100) - 100), (Read("Pitch", 100) - 100) / 5),   // percent, 100 is normal
            "EdgeTTS" => (Speed(Read("Rate", 0)), Read("Pitch", 0) / 5),             // -50 to 50 percent faster or higher
            "GoogleCloudTTS" => (Speed(Read("Rate", 100) - 100), Read("Pitch", 0) / 2),        // percent speed, pitch in semitones
            _ => (0.0, 0.0),                                                                  // no settings in the other bot
        };
        return (Limit("speed", speed, -10, 10), Limit("pitch", pitch, -10, 10), Limit("volume", Read("Volume", 100), 0, 100));
    }
}
