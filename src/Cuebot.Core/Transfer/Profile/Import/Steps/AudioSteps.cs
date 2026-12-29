using System.Globalization;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Transfer.Profile.Voices;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Only voice settings cross the module boundary. There is no account, key or speech request.</summary>
/// <param name="StandInEngine">A voice on this computer that speaks until the alias's own voice can, or "".</param>
public sealed record ImportedVoice(string Engine, string Voice, int Volume, int Rate, int Pitch, string Device, string StandInEngine = "", string StandInVoice = "")
{
    public Guid? ImportId { get; init; }
}

public interface IImportAudio
{
    IReadOnlyList<(string Id, string Name)> Devices();
    void AddVoice(ProfileImportDraft item, string name, ImportedVoice voice);

    /// <summary>What this computer can speak with. It downloads nothing and asks no service.</summary>
    ImportVoiceList Voices() => ImportVoiceList.Empty;

    ImportVoiceList Inventory() => Voices() with { Devices = Devices() };

    /// <summary>Says a sample sentence with a voice on this computer.</summary>
    Task ListenAsync(ImportedVoice voice, CancellationToken cancel) => Task.CompletedTask;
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
        return null;
    }

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        var fields = step.Fields;
        var speech = step.Kind == "TextToSpeechActionModel";
        if (!speech && fields.Integer("ActionType") == 1)
            return StepTranslation.Of(context.Make("audio.stopSounds", ("tag", "")), context.Make("speech.clearQueue"), context.Make("speech.skip"));

        var wait = LocalReview.Flag(fields.Flag("WaitForFinish"));
        if (Problem(step) is { } problem) return StepTranslation.NotYet(problem);
        if (speech) return Speak(step, context, wait);
        var device = Device(fields.Text("OutputDevice"), context);
        var volume = fields.Integer("VolumeScale", 100);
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
        if (string.IsNullOrWhiteSpace(name)) name = context.Settings.Text("DefaultAudioOutput");
        if (string.IsNullOrWhiteSpace(name)) return "";
        var devices = context.Builder.AudioDevices ??= audio?.Devices() ?? [];
        var matched = MatchDevice(name, devices);
        if (matched is not null) return matched;
        if (context.Enabled) context.Item.KeepOff(MissingDevice);
        return "";
    }

    internal const string MissingDevice = "Cuebot could not match the audio output to one device. Choose the output again.";

    internal static string? MatchDevice(string name, IReadOnlyList<(string Id, string Name)> devices)
    {
        var matches = devices.Where(d => string.Equals(name, d.Name, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (matches.Length == 0 && name.Length == 31)
            matches = devices.Where(d => d.Name.StartsWith(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        return matches.Length == 1 ? matches[0].Id : null;
    }

    private StepTranslation Speak(SourceStep step, SourceStepContext context, string wait)
    {
        if (audio is null || context.Builder.VoiceNames is not { } names) return StepTranslation.NotYet("Choose a speech service and voice in Cuebot.");
        var fields = step.Fields;
        // The same rule as the report.
        var plan = SpeechPlan.For(step, names, context.Builder.Options.Speech);
        if (plan.Voice is not { ImportId: { } importId } voice) return StepTranslation.NotYet(plan.Problem);
        var id = new SourceId(SourceSection.Settings, "voice/" + importId);
        if (context.Enabled)
        {
            var options = context.Builder.Options;
            if (!names.Exists(importId) && (options.Leave.Contains(id) ||
                context.Builder.IsKnown(id, "voice") && !options.TakeBackupVersion.Contains(id)))
                context.Item.KeepOff("This voice alias was deleted or left out. Choose a voice for the Speak step.");
            if (!plan.Unchanged) context.Item.Note(plan.Description);
            foreach (var note in plan.Notes) context.Item.Note(note);
            if (plan.KeepOff.Length > 0) context.Item.KeepOff(plan.KeepOff);
        }
        var settings = voice with { Device = plan.UsesDevice ? Device(fields.Text("OutputDevice"), context) : "" };

        // One alias for each source voice: the streamer changes it in one place. A step set differently says so itself.
        if (!context.Builder.SpeechAliases.TryGetValue(plan.Alias, out var shared))
        {
            context.Builder.SpeechAliases[plan.Alias] = shared = settings;
            audio.AddVoice(context.Builder.Item(id, plan.Alias, MoveGroup.Settings, "Voice alias"), plan.Alias, settings);
        }
        var made = context.Make("speech.speak", ("alias", plan.Alias), ("sourceAlias", plan.Alias),
            ("sourceVoiceId", importId.ToString("D")), ("text", context.Text(fields.Text("Text"))),
            ("wait", wait), ("badWordFilter", StepTexts.No));
        if (settings.Rate != shared.Rate) made.Parameters["rate"] = settings.Rate.ToString(CultureInfo.InvariantCulture);
        if (settings.Pitch != shared.Pitch) made.Parameters["pitch"] = settings.Pitch.ToString(CultureInfo.InvariantCulture);
        if (settings.Volume != shared.Volume) made.Parameters["volume"] = settings.Volume.ToString(CultureInfo.InvariantCulture);
        if (plan.Silent) made.Enabled = false;
        return StepTranslation.Of(made);
    }
}
