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

        var text = string.Concat(Enumerable.Repeat("The quick brown fox jumps over the lazy dog. ", 800));
        using var cancellation = new CancellationTokenSource();
        var speech = engine.SynthesizeAsync(new SynthesisRequest(text, voices[0].Id), cancellation.Token);
        await Task.WhenAny(speech, Task.Delay(350));
        Assert.False(speech.IsCompleted);

        cancellation.Cancel();
        var error = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => speech.WaitAsync(TimeSpan.FromSeconds(20)));
        Assert.Equal(cancellation.Token, error.CancellationToken);
    }
}
