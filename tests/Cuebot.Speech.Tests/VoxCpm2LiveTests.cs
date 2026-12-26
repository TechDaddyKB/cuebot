using System.Diagnostics;
using Cuebot.Core.Logging;

namespace Cuebot.Speech.Tests;

/// <summary>
/// The real VoxCPM2, installed the way Cuebot does it. Only by hand: it downloads 5 to 9 GB.
/// CUEBOT_LIVE_VOXCPM2 = the runtime (such as linux-x64-cuda) or "auto"; CUEBOT_LIVE_VOXCPM2_DIR = a folder to install in and
/// keep (it is installed once and used again); CUEBOT_LIVE_VOXCPM2_RECORDING and CUEBOT_LIVE_VOXCPM2_ADAPTER (the
/// lora_config.json) try a voice of your own as well. WAVs go to CUEBOT_LIVE_VOICE_WAV_DIR when it is set.
/// </summary>
public sealed class VoxCpm2LiveTests
{
    private static string? Env(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : null;

    [Fact]
    public async Task Installs_makes_a_voice_and_speaks()
    {
        if (Env("CUEBOT_LIVE_VOXCPM2") is not { } runtimeId) return;
        if (runtimeId == "auto") runtimeId = VoxCpm2Runtime.Offered()[0];
        var kept = Env("CUEBOT_LIVE_VOXCPM2_DIR");
        var dir = kept ?? Directory.CreateTempSubdirectory("live voxcpm2 é ").FullName;
        var temporary = Directory.CreateTempSubdirectory("live-voxcpm2-voices").FullName;
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) }; // as in Cuebot
        using var log = new AppLog();
        var settings = new VoxCpm2Settings();
        var runtime = new VoxCpm2Runtime(Path.Combine(dir, "voxcpm"), http, log, () => settings);
        try
        {
            var watch = Stopwatch.StartNew();
            var last = "";
            if (!runtime.IsInstalled || runtime.InstalledRuntime != runtimeId || runtime.HasUpdate)
                await runtime.InstallAsync(runtimeId, new Lines(m =>
                {
                    if (m != last && (!m.StartsWith("Downloading", StringComparison.Ordinal) || watch.Elapsed.Seconds % 20 == 0)) Console.WriteLine($"{watch.Elapsed:mm\\:ss} {last = m}");
                }));
            Assert.True(runtime.IsInstalled);
            Assert.False(runtime.HasUpdate);
            Console.WriteLine($"{watch.Elapsed:mm\\:ss} installed; found {string.Join(", ", runtime.Devices.Select(d => $"{d.Id} ({d.Name})"))}");

            var engine = new VoxCpm2Engine(runtime, new VoxCpm2Voices(Path.Combine(temporary, "voices"), log), log);
            watch.Restart();
            await runtime.LoadAsync();
            Console.WriteLine($"loaded on {runtime.LoadedDevice} in {watch.Elapsed.TotalSeconds:0.0} s");
            var made = await engine.AddFromDescriptionAsync("Made up", "A warm, calm middle-aged woman");
            await SpeakAsync(engine, made, LiveVoiceTests.Line, "described");
            await SpeakAsync(engine, made, LiveVoiceTests.Line, "described-hype", "hype");

            using (var skip = new CancellationTokenSource(TimeSpan.FromSeconds(1)))
            {
                watch.Restart();
                await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                    engine.SynthesizeAsync(new SynthesisRequest(string.Join(' ', Enumerable.Repeat(LiveVoiceTests.Line, 8)), made.Id), skip.Token));
                Console.WriteLine($"skipped after {watch.Elapsed.TotalSeconds:0.0} s");
            }
            await SpeakAsync(engine, made, LiveVoiceTests.Line, "after-skip");
            Assert.NotNull(runtime.LoadedDevice);

            if (Env("CUEBOT_LIVE_VOXCPM2_RECORDING") is { } recording)
            {
                var own = await engine.AddFromRecordingsAsync("Own", [recording]);
                await SpeakAsync(engine, own, LiveVoiceTests.Line, "own");
                if (Env("CUEBOT_LIVE_VOXCPM2_ADAPTER") is { } adapter)
                {
                    await engine.AttachAdapterAsync(own, [adapter]);
                    await SpeakAsync(engine, engine.Voices.Find(own.Id)!, LiveVoiceTests.Line, "own-adapter");
                    await SpeakAsync(engine, made, LiveVoiceTests.Line, "after-adapter"); // the same as "described"
                }
            }
            await runtime.UnloadAsync();
            Assert.Null(runtime.LoadedDevice);
        }
        finally
        {
            await runtime.DisposeAsync();
            Directory.Delete(temporary, recursive: true);
            if (kept is null) Directory.Delete(dir, recursive: true);
        }
    }

    private static async Task SpeakAsync(VoxCpm2Engine engine, VoxCpm2Voice voice, string line, string name, string style = "")
    {
        var watch = Stopwatch.StartNew();
        var audio = await engine.SynthesizeAsync(new SynthesisRequest(line, voice.Id) { Style = style }, default);
        var seconds = Wav.Parse(audio.Data).DataLength / 96000.0;
        Console.WriteLine($"{name}: {seconds:0.0} s of sound in {watch.Elapsed.TotalSeconds:0.0} s");
        Assert.InRange(seconds, 1.5, 15);
        if (Env("CUEBOT_LIVE_VOICE_WAV_DIR") is { } output) await File.WriteAllBytesAsync(Path.Combine(output, $"voxcpm2-{name}.wav"), audio.Data);
    }

    private sealed class Lines(Action<string> write) : IProgress<string>
    {
        public void Report(string value) => write(value);
    }
}
