using System.Globalization;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Only voice settings cross the module boundary. There is no account, key or speech request.</summary>
public sealed record ImportedVoice(string Engine, string Voice, int Volume, int Rate, int Pitch, string Device);

public interface IImportAudio
{
    IReadOnlyList<(string Id, string Name)> Devices();
    void AddVoice(ProfileImportDraft item, string name, ImportedVoice voice);
}

internal sealed class AudioSteps(IImportAudio? audio = null) : ISourceStepTranslator
{
    public IReadOnlyCollection<string> Kinds { get; } = ["SoundActionModel", "TextToSpeechActionModel"];

    internal static string? Problem(SourceStep step)
    {
        var fields = step.Fields;
        if (step.Kind == "SoundActionModel" && fields.Integer("ActionType") == 0)
        {
            if (fields["VolumeScale"] is { Integer: null or < 0 or > 100 }) return "Choose a volume between 0 and 100.";
            if ((fields.Text("FilePath") ?? "").Split('|').Any(p => string.IsNullOrWhiteSpace(p) || LocalReview.Remote(p)))
                return "Choose a sound file on this computer. Cuebot cannot play a web address.";
            if ((fields.Text("FilePath") ?? "").Split('|').Any(p => Path.GetExtension(p.Trim()).ToLowerInvariant() is ".m4a" or ".mp4" or ".aac" or ".wma"))
                return "Convert this sound to MP3 first. Cuebot plays MP3, WAV, OGG and FLAC files.";
        }
        if (step.Kind != "TextToSpeechActionModel") return null;
        var voice = fields.Text("Voice") ?? "";
        if (voice.StartsWith("__", StringComparison.Ordinal) && voice.EndsWith("_RANDOM_VOICE__", StringComparison.Ordinal))
            return "Choose the voices that Cuebot should pick from at random.";
        if (fields.Flag("SSML")) return "Replace speech markup with plain text before speaking it.";
        if (fields["Volume"] is { Integer: null or < 0 or > 100 }) return "Choose a volume between 0 and 100.";
        if (fields["Rate"] is { Integer: null or < -10 or > 10 } || fields["Pitch"] is { Integer: null or < -10 or > 10 })
            return "The speech speed or pitch is outside Cuebot’s range. Check the voice.";
        return null;
    }

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        var fields = step.Fields;
        var speech = step.Kind == "TextToSpeechActionModel";
        if (!speech && fields.Integer("ActionType") == 1)
            return StepTranslation.Of(context.Make("audio.stopSounds", ("tag", "")), context.Make("speech.clearQueue"), context.Make("speech.skip"));

        var device = Device(fields.Text("OutputDevice"), context);
        var wait = LocalReview.Flag(fields.Flag("WaitForFinish"));
        var volume = fields.Integer(speech ? "Volume" : "VolumeScale", 100);
        if (speech) return Speak(fields, context, device, wait, (int)volume);
        var paths = LocalReview.PathOf(fields).Split('|');
        var sounds = paths.Select(p => context.Make("audio.playSound", ("file", context.Text(p)), ("device", device),
            ("wait", wait), ("volume", volume.ToString(CultureInfo.InvariantCulture)))).ToList();
        if (sounds.Count == 1) return StepTranslation.Of(sounds);
        var pick = context.Make(GroupSubAction.Id, ("name", "Pick a sound"), ("random", StepTexts.Yes));
        pick.Branches[GroupSubAction.Steps] = sounds;
        return StepTranslation.Of(pick);
    }

    private string Device(string? name, SourceStepContext context)
    {
        if (Match(name, context.Settings, () => context.Builder.AudioDevices ??= audio?.Devices() ?? []) is { } id) return id;
        context.Item.KeepOff(OtherOutput);
        return "";
    }

    private const string OtherOutput = "Cuebot could not match the audio output to one device. Choose the output again.";

    internal static string? DeviceProblem(SourceStep step, SourceFields settings, Func<IReadOnlyList<(string Id, string Name)>> outputs) =>
        step.Kind == "TextToSpeechActionModel" && step.Fields.Choice("ProviderType")?.Number is 0 or 2 or 3 or 4 or 10
        || step.Kind == "SoundActionModel" && step.Fields.Integer("ActionType") != 1
            ? Match(step.Fields.Text("OutputDevice"), settings, outputs) is null ? OtherOutput : null : null;

    /// <summary>The device's ID, nothing for the usual output, or null when no device or more than one has the name.</summary>
    private static string? Match(string? name, SourceFields settings, Func<IReadOnlyList<(string Id, string Name)>> outputs)
    {
        if (string.IsNullOrWhiteSpace(name)) name = settings.Text("DefaultAudioOutput");
        if (string.IsNullOrWhiteSpace(name)) return "";
        var devices = outputs();
        var matches = devices.Where(d => string.Equals(name, d.Name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length == 0 && name.Length == 31)
            matches = devices.Where(d => d.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches.Length == 1 ? matches[0].Id : null;
    }

    private StepTranslation Speak(SourceFields fields, SourceStepContext context, string device, string wait, int volume)
    {
        var engine = fields.Choice("ProviderType")?.Number switch
        {
            0 => "windows", 2 or 10 => "ttsmonster", 3 => "polly", 4 => "azure", _ => null,
        };
        if (engine is null || audio is null) return StepTranslation.NotYet("Choose a speech service and voice in Cuebot.");
        var voice = fields.Text("Voice") ?? "";
        var rate = fields.Integer("Rate");
        var pitch = fields.Integer("Pitch");
        var settings = new ImportedVoice(engine, voice, volume, (int)rate, (int)pitch, device);
        var id = new SourceId(SourceSection.Settings, "voice/" + ImportJson.Hash(ImportJson.Write(settings)));
        var name = "Imported " + engine + " " + context.Builder.IdOf(id, "voice").ToString("N")[..12];
        if (context.Builder.IsFirst(id, "voice"))
            audio.AddVoice(context.Builder.Item(id, name, MoveGroup.Settings, "Voice alias"), name, settings);
        return StepTranslation.Of(context.Make("speech.speak", ("alias", name), ("text", context.Text(fields.Text("Text"))),
            ("wait", wait), ("badWordFilter", StepTexts.No)));
    }
}
