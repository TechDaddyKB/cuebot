using Cuebot.Core.Logging;

namespace Cuebot.Speech;

/// <summary>
/// VoxCPM2: copies a voice from a short recording, on this computer. Voices are the user's own
/// (<see cref="VoxCpm2Voices"/>), and each speaks in several styles.
/// </summary>
public sealed class VoxCpm2Engine(VoxCpm2Runtime runtime, VoxCpm2Voices voices, AppLog log) : ITtsEngine
{
    public const string EngineId = "voxcpm2";
    private const int Seed = 42; // the same line sounds the same every time

    public VoxCpm2Runtime Runtime { get; } = runtime;

    public VoxCpm2Voices Voices { get; } = voices;

    public string Id => EngineId;
    public string DisplayName => "VoxCPM2";
    public bool IsLocal => true;

    /// <summary>Slow, and often somebody's own voice: a viewer only gets one when the streamer picks it.</summary>
    public bool SpeaksAtRandom => false;

    public bool IsAvailable => Runtime.IsInstalled && Voices.All().Count > 0;

    public string? UnavailableReason
    {
        get
        {
            if (VoxCpm2Pins.RuntimesForThisComputer().Count == 0) return "VoxCPM2 has no build for this computer.";
            if (!Runtime.IsInstalled) return "Not installed yet. Install it on its card in Audio > Text to Speech > Engines.";
            return Voices.All().Count == 0 ? "Installed. Make a voice below to use it." : null;
        }
    }

    public PitchSupport PitchSupport => PitchSupport.Cuebot;

    public Task<IReadOnlyList<VoiceInfo>> GetVoicesAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<VoiceInfo>>(
        [.. Voices.All().Select(v => new VoiceInfo(v.Id, v.Name, null) { Styles = VoxCpm2Styles.All })]);

    public async Task<SynthesizedAudio> SynthesizeAsync(SynthesisRequest request, CancellationToken ct)
    {
        var voice = Voices.Find(request.VoiceId) ?? throw new InvalidOperationException($"There is no VoxCPM2 voice \"{request.VoiceId}\" any more.");
        var text = VoxCpm2Styles.PlainText(request.Text);
        if (!text.Any(char.IsLetterOrDigit)) throw new InvalidOperationException("There is nothing to say in this text.");
        var style = VoxCpm2Styles.Pick(request.Style, voice.DefaultStyle);
        var wav = await Runtime.SpeakAsync(text, VoxCpm2Styles.InstructionFor(style), voice.ReferenceFor(style), voice.Adapter, Seed, ct).ConfigureAwait(false);
        // VoxCPM2 has no speed setting, so Cuebot makes the finished sound shorter or longer, at the same pitch.
        return SynthesizedAudio.Wav(PitchShifter.ChangeSpeed(wav, Prosody.RateMultiplier(request.Rate)));
    }

    /// <summary>Makes a voice from recordings: the first one, and any named after a style ("hype.wav") for that style.</summary>
    public Task<VoxCpm2Voice> AddFromRecordingsAsync(string name, IReadOnlyList<string> files, CancellationToken ct = default) => Voices.AddAsync(name, async folder =>
    {
        if (files.Count == 0) throw new InvalidOperationException("Pick a recording first.");
        static string? StyleOf(string file) => VoxCpm2Styles.All.FirstOrDefault(s => string.Equals(s, Path.GetFileNameWithoutExtension(file), StringComparison.OrdinalIgnoreCase));
        var main = files.FirstOrDefault(f => StyleOf(f) == VoxCpm2Styles.Neutral) ?? files.FirstOrDefault(f => StyleOf(f) is null) ?? files[0];
        await Runtime.ImportRecordingAsync(main, Path.Combine(folder, VoxCpm2Styles.Neutral + ".wav"), ct).ConfigureAwait(false);
        foreach (var file in files.Where(f => StyleOf(f) is { } s && s != VoxCpm2Styles.Neutral))
            await Runtime.ImportRecordingAsync(file, Path.Combine(folder, StyleOf(file) + ".wav"), ct).ConfigureAwait(false);
    });

    /// <summary>Makes a voice that belongs to nobody, from a description such as "a cheerful old man with a deep voice".</summary>
    public Task<VoxCpm2Voice> AddFromDescriptionAsync(string name, string description, CancellationToken ct = default) => Voices.AddAsync(name, async folder =>
    {
        var words = VoxCpm2Styles.Description(description);
        if (!words.Any(char.IsLetter)) throw new InvalidOperationException("Describe the voice first, like \"a cheerful old man with a deep voice\".");
        var wav = await Runtime.SpeakAsync("Hello, and welcome to the stream. It is lovely to see you all here today, so sit back, relax and enjoy the show.",
            words, null, null, Random.Shared.Next(1, int.MaxValue), ct).ConfigureAwait(false);
        await File.WriteAllBytesAsync(Path.Combine(folder, VoxCpm2Styles.Neutral + ".wav"), wav, ct).ConfigureAwait(false);
    });

    public Task AttachAdapterAsync(VoxCpm2Voice voice, IReadOnlyList<string> files, CancellationToken ct = default) =>
        Voices.AttachAdapterAsync(voice, files, folder => Runtime.TryAdapterAsync(folder, ct));

    /// <summary>With "keep it ready" on, loads the model in the background when Cuebot starts.</summary>
    internal void Start()
    {
        if (!Runtime.Settings().KeepLoaded || !IsAvailable) return;
        _ = Task.Run(async () =>
        {
            try
            {
                await Runtime.LoadAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                log.Warn("Speech", $"VoxCPM2 could not be made ready: {ex.Message}");
            }
        });
    }
}
