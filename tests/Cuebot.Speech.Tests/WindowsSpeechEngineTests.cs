namespace Cuebot.Speech.Tests;

public sealed class WindowsSpeechEngineTests
{
    [Fact]
    public async Task Cancel_stops_a_long_Windows_voice_prompt()
    {
        if (!OperatingSystem.IsWindows()) return;
        var engine = new WindowsSpeechEngine();
        var voices = await engine.GetVoicesAsync(default);
        if (voices.Count == 0) return;

        const string sentence = "The quick brown fox jumps over the lazy dog. ";
        const int times = 800;
        var one = await engine.SynthesizeAsync(new SynthesisRequest(sentence, voices[0].Id), default);

        using var audio = new MemoryStream();
        using var cancellation = new CancellationTokenSource();
        var speech = WindowsSpeechEngine.SpeakToAsync(audio, new SynthesisRequest(string.Concat(Enumerable.Repeat(sentence, times)), voices[0].Id), cancellation.Token);
        // Watched on this thread: on a busy computer a timer can fire after the whole text was spoken.
        SpinWait.SpinUntil(() => audio.Length > one.Data.Length || speech.IsCompleted, TimeSpan.FromSeconds(60));
        Assert.False(speech.IsCompleted);

        cancellation.Cancel();
        // Windows can report the end late on a busy computer, so the time says little. The amount of audio shows whether it stopped.
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => speech.WaitAsync(TimeSpan.FromMinutes(2)));
        Assert.Equal(cancellation.Token, error.CancellationToken);
        Assert.InRange(audio.Length, 1, (long)one.Data.Length * times / 2);
    }
}
