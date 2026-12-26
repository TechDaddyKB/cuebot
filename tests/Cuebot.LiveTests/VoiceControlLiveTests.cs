using System.Collections.Concurrent;
using Cuebot.Core;
using Cuebot.Core.Events;
using Cuebot.Speech;
using Cuebot.VoiceControl;
using Cuebot.VoiceControl.Models;
using Cuebot.VoiceControl.Wake;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace Cuebot.LiveTests;

/// <summary>
/// Opt-in end-to-end voice control test: the speech module's own text-to-speech (Windows SAPI or eSpeak NG) says a
/// command phrase, the audio is played into voice control as if it came from a microphone, and the real engine must
/// recognise it and fire the Voice Control Command trigger. Whisper downloads its model (default Tiny English, 32 MB)
/// into the live-test data folder on the first run. No real microphone is used. See docs/LIVE_TESTING.md.
/// </summary>
public sealed class VoiceControlLiveTests(ITestOutputHelper output)
{
    private const string Phrase = "start the countdown";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(90);

    [LiveServiceFact("CUEBOT_LIVE_VOICE", flag: true)]
    public Task Whisper_recognises_a_spoken_command() => RecogniseAsync("whisper");

    [LiveServiceFact("CUEBOT_LIVE_VOICE", flag: true)]
    public async Task Windows_speech_recognition_recognises_a_spoken_command()
    {
        if (!OperatingSystem.IsWindows())
        {
            output.WriteLine("Windows Speech Recognition only exists on Windows; skipped.");
            return;
        }
        await RecogniseAsync("windows");
    }

    /// <summary>
    /// "Hey Cuebot" is not a word Whisper knows, so this also shows how it writes it. Both ways of asking: in one go, and the wake word
    /// alone first. The built-in functions answer; nothing is played.
    /// </summary>
    [LiveServiceFact("CUEBOT_LIVE_VOICE", flag: true)]
    public async Task Whisper_hears_the_wake_word_and_the_request()
    {
        var data = Path.Combine(LiveEnvironment.DataDirectory, "voicecontrol-whisper");
        Directory.CreateDirectory(data);
        var microphone = new ClipMicrophone();
        await using var services = new ServiceCollection().AddCuebotCore(new AppPaths(data)).AddSpeech().AddVoiceControl()
            .AddSingleton<IAudioInput>(microphone).BuildServiceProvider();
        var voice = services.GetRequiredService<VoiceControlService>();
        var wake = services.GetRequiredService<WakeWordService>();
        voice.Settings.Engine = "whisper";
        voice.Settings.Locale = "en-US";
        voice.Settings.Commands.Clear();
        voice.Settings.Whisper.Model = ServicesLiveEnvironment.Get("CUEBOT_LIVE_VOICE_MODEL") ?? "base.en-q5_1";
        voice.Settings.Wake = new WakeWordSettings { Enabled = true, Speak = false, AskAssistant = false };
        await voice.Models.DownloadAsync(WhisperModelCatalog.Find(voice.Settings.Whisper.Model)!);

        // Real recordings of the wake word and "what time is it" (one WAV file each) say more than a robot voice.
        var talks = ServicesLiveEnvironment.Get("CUEBOT_LIVE_VOICE_CLIPS") is { } folder
            ? Directory.EnumerateFiles(folder, "*.wav").Order().Select(f => (Name: Path.GetFileName(f), Clips: new[] { WavDecoder.Decode(File.ReadAllBytes(f)) })).ToList()
            : await SpokenAsync(services);
        await voice.StartListeningAsync();
        var understood = 0;
        foreach (var (name, clips) in talks)
        {
            var before = wake.History.Count;
            foreach (var clip in clips)
            {
                var heard = voice.DictationLog.Count;
                microphone.Say(clip);
                for (var i = 0; i < 150 && voice.DictationLog.Count == heard; i++) await Task.Delay(100);
            }
            for (var i = 0; i < 20 && wake.History.Count == before; i++) await Task.Delay(100);
            var ok = wake.History.Count > before && wake.History[0].By.Length > 0;
            if (ok) understood++;
            output.WriteLine($"{(ok ? "✓" : "✗")} {name} → heard {string.Join(" | ", voice.DictationLog.TakeLast(clips.Length).Select(d => $"\"{d.Text}\" {d.ConfidencePercent}%"))} → {(ok ? wake.History[0].Reply : "nothing")}");
        }
        await voice.StopListeningAsync();
        Assert.True(understood >= talks.Count * 3 / 4, $"{understood} of {talks.Count} understood");
    }

    private static async Task<List<(string Name, AudioClip[] Clips)>> SpokenAsync(IServiceProvider services)
    {
        var tts = services.GetServices<ITtsEngine>().First(e => e.Id is "windows" or "espeak" && e.IsAvailable);
        var voices = (await tts.GetVoicesAsync(CancellationToken.None))
            .Where(v => v.Language is { } l && (l.Equals("en-US", StringComparison.OrdinalIgnoreCase) || l.Equals("en-GB", StringComparison.OrdinalIgnoreCase))).Take(2);
        var talks = new List<(string, AudioClip[])>();
        foreach (var speaker in voices)
        {
            foreach (var sentences in new string[][] { ["Hey Cuebot, what time is it?"], ["Hey Cuebot! What day is it today?"], ["Okay Cuebot, what can you do?"], ["Hey Cuebot.", "What time is it?"] })
            {
                var clips = new List<AudioClip>();
                foreach (var sentence in sentences)
                    clips.Add(WavDecoder.Decode((await tts.SynthesizeAsync(new SynthesisRequest(sentence, speaker.Id), CancellationToken.None)).Data));
                talks.Add(($"{speaker.Name}: {string.Join(" … ", sentences)}", [.. clips]));
            }
        }
        return talks;
    }

    private async Task RecogniseAsync(string engineId)
    {
        var data = Path.Combine(LiveEnvironment.DataDirectory, "voicecontrol-" + engineId);
        Directory.CreateDirectory(data);
        var microphone = new ClipMicrophone();
        await using var services = new ServiceCollection().AddCuebotCore(new AppPaths(data)).AddSpeech().AddVoiceControl()
            .AddSingleton<IAudioInput>(microphone).BuildServiceProvider();
        var voice = services.GetRequiredService<VoiceControlService>();
        services.GetRequiredService<Cuebot.Core.Logging.AppLog>().EntryAdded += e => { try { output.WriteLine(e.ToString()); } catch (InvalidOperationException) { } };
        var engine = voice.Engines.Single(e => e.Id == engineId);
        if (!engine.IsAvailable)
        {
            output.WriteLine($"{engine.DisplayName} is not available: {engine.UnavailableReason}");
            return;
        }

        var tts = services.GetServices<ITtsEngine>().FirstOrDefault(e => e.Id is "windows" or "espeak" && e.IsAvailable)
            ?? throw new InvalidOperationException("No local text-to-speech engine (Windows SAPI or espeak-ng) is available to speak the phrase.");
        var voices = await tts.GetVoicesAsync(CancellationToken.None);
        // Prefer US then British English: eSpeak NG lists regional voices (e.g. English (Caribbean)) first on Linux, and
        // Whisper Tiny mishears those ("start the countdown" came back as "Time to come to the end.").
        var speaker = new[] { "en-US", "en-GB", "en" }
            .Select(lang => voices.FirstOrDefault(v => v.Language?.StartsWith(lang, StringComparison.OrdinalIgnoreCase) == true))
            .FirstOrDefault(v => v is not null) ?? voices.First();
        var audio = await tts.SynthesizeAsync(new SynthesisRequest(Phrase, speaker.Id), CancellationToken.None);
        microphone.Clip = WavDecoder.Decode(audio.Data);
        output.WriteLine($"Spoke \"{Phrase}\" with {tts.DisplayName} / {speaker.Name}: {microphone.Clip.Duration.TotalSeconds:0.0} s at {microphone.Clip.SampleRate} Hz");

        voice.Settings.Engine = engineId;
        voice.Settings.Locale = "en-US";
        voice.Settings.ConfidenceThreshold = 30;
        if (engineId == "whisper")
        {
            voice.Settings.Whisper.Model = ServicesLiveEnvironment.Get("CUEBOT_LIVE_VOICE_MODEL") ?? "tiny.en-q5_1";
            var model = WhisperModelCatalog.Find(voice.Settings.Whisper.Model) ?? throw new InvalidOperationException("Unknown CUEBOT_LIVE_VOICE_MODEL");
            var started = DateTime.UtcNow;
            await voice.Models.DownloadAsync(model);
            output.WriteLine($"Model {model.DisplayName} ready in {(DateTime.UtcNow - started).TotalSeconds:0} s at {voice.Models.PathFor(model)}");
        }
        voice.Settings.Commands.Clear();   // the data folder is reused between runs
        // Start, not Exact: Whisper Tiny sometimes appends a word or two after the phrase ("Start the countdown to go.").
        voice.AddCommand("Countdown", Phrase, CommandLocation.Start);

        var events = new ConcurrentQueue<BotEvent>();
        services.GetRequiredService<EventBus>().Subscribe(events.Enqueue);
        await voice.StartListeningAsync();
        output.WriteLine(voice.StatusMessage);
        try
        {
            microphone.Play();
            var deadline = DateTime.UtcNow + Timeout;
            while (!events.Any(e => e.Type == VoiceControlEvents.Command) && voice.State != ConnectionState.Error && DateTime.UtcNow < deadline) await Task.Delay(100);
            output.WriteLine($"Status: {voice.State} {voice.StatusMessage}");
            foreach (var line in services.GetRequiredService<Cuebot.Core.Logging.AppLog>().Recent().Where(l => l.Source == "Voice Control")) output.WriteLine(line.ToString());
            foreach (var entry in voice.DictationLog) output.WriteLine($"Heard \"{entry.Text}\" ({entry.ConfidencePercent}%) → {string.Join(", ", entry.Commands)}");
            var command = Assert.Single(events, e => e.Type == VoiceControlEvents.Command);
            output.WriteLine($"Command fired: spokenText \"{command.Args["spokenText"]}\", confidence {command.Args["spokenTextConfidencePercent"]}%");
            Assert.Equal(Phrase, command.Args["spokenCommand"]);
            Assert.Contains(events, e => e.Type == VoiceControlEvents.Dictation);
        }
        finally
        {
            await voice.StopListeningAsync();
        }
    }

    /// <summary>A "microphone" that plays a clip (with silence around it) in 20 ms blocks at real-time speed.</summary>
    private sealed class ClipMicrophone : IAudioInput
    {
        private Stream? _stream;

        public AudioClip? Clip { get; set; }

        public IReadOnlyList<AudioDevice> GetInputDevices() => [new("clip", "Synthesised speech", true)];

        public IDisposable MonitorLevel(string? deviceId, Action<double> onLevelDb) => throw new NotSupportedException();

        public IAudioInputStream? CaptureSamples(string? deviceId, CaptureCallback onSamples) =>
            _stream = new Stream(Clip ?? new AudioClip(new float[2205], 1, 22050), onSamples);

        public void Play() => _stream?.Start();

        /// <summary>Plays <paramref name="clip"/> next; between clips there is silence.</summary>
        public void Say(AudioClip clip) => _stream?.Queue(clip);

        private sealed class Stream(AudioClip clip, CaptureCallback callback) : IAudioInputStream
        {
            private readonly CancellationTokenSource _stop = new();

            public int SampleRate => clip.SampleRate;

            private readonly ConcurrentQueue<float> _samples = new();
            private int _started;

            public void Start() => Queue(clip);

            public void Queue(AudioClip next)
            {
                if (next.SampleRate != SampleRate) throw new InvalidOperationException($"The clip has {next.SampleRate} Hz, the microphone {SampleRate} Hz.");
                foreach (var sample in new float[SampleRate / 2].Concat(Mono(next))) _samples.Enqueue(sample);   // silence follows by itself
                if (Interlocked.Exchange(ref _started, 1) == 0) _ = Task.Run(PlayAsync);
            }

            private static IEnumerable<float> Mono(AudioClip clip)
            {
                for (var i = 0; i < clip.Frames; i++)
                {
                    float sum = 0;
                    for (var c = 0; c < clip.Channels; c++) sum += clip.Samples[i * clip.Channels + c];
                    yield return sum / clip.Channels;
                }
            }

            /// <summary>Like a real microphone the stream never ends: after the clip it keeps delivering silence.</summary>
            private async Task PlayAsync()
            {
                var block = new float[SampleRate / 50];
                while (!_stop.IsCancellationRequested)
                {
                    for (var i = 0; i < block.Length; i++) block[i] = _samples.TryDequeue(out var sample) ? sample : 0;
                    callback(block);
                    await Task.Delay(20);
                }
            }

            public void Dispose() => _stop.Cancel();
        }
    }
}
