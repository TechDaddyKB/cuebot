using System.Runtime.Versioning;
using System.Speech.Synthesis;

namespace Cuebot.Speech;

/// <summary>Speaks with the voices installed in Windows (SAPI). Listed on every OS, available only on Windows.</summary>
internal sealed class WindowsSpeechEngine : ITtsEngine
{
    public string Id => "windows";
    public string DisplayName => "Windows voices";
    public bool IsLocal => true;
    public bool IsAvailable => OperatingSystem.IsWindows();
    public string? UnavailableReason => IsAvailable ? null : "Windows voices are only available on Windows.";

    public Task<IReadOnlyList<VoiceInfo>> GetVoicesAsync(CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException(UnavailableReason);
        return Task.Run(ListVoices, ct);
    }

    public Task<SynthesizedAudio> SynthesizeAsync(SynthesisRequest request, CancellationToken ct)
    {
        if (!OperatingSystem.IsWindows()) throw new PlatformNotSupportedException(UnavailableReason);
        return SynthesizeInBackground(request, ct);
    }

    /// <summary>
    /// Cuebot shifts the pitch: SAPI has no pitch property, and the SSML prosody pitch it reads is ignored by the
    /// natural voices (such as "Microsoft Ana Online"), so the slider did nothing for them.
    /// </summary>
    public PitchSupport PitchSupport => PitchSupport.Cuebot;

    /// <summary>The name of the voice Windows speaks with when none is chosen.</summary>
    [SupportedOSPlatform("windows")]
    internal static string DefaultVoiceName()
    {
        using var synthesizer = new SpeechSynthesizer();
        return synthesizer.Voice?.Name ?? "";
    }

    [SupportedOSPlatform("windows")]
    private static Task<SynthesizedAudio> SynthesizeInBackground(SynthesisRequest request, CancellationToken ct) =>
        Task.Run(() => SynthesizeAsyncCore(request, ct), ct);

    [SupportedOSPlatform("windows")]
    private static IReadOnlyList<VoiceInfo> ListVoices()
    {
        using var synthesizer = new SpeechSynthesizer();
        return synthesizer.GetInstalledVoices()
            // System.Speech 11 marks the name nullable; a voice without one can't be picked anyway.
            .Where(v => v.Enabled && !string.IsNullOrEmpty(v.VoiceInfo.Name))
            .Select(v => new VoiceInfo(v.VoiceInfo.Name ?? "", v.VoiceInfo.Name ?? "", v.VoiceInfo.Culture?.Name)
            {
                Gender = v.VoiceInfo.Gender switch
                {
                    VoiceGender.Female => "Female",
                    VoiceGender.Male => "Male",
                    _ => null,
                },
            })
            .ToArray();
    }

    [SupportedOSPlatform("windows")]
    private static async Task<SynthesizedAudio> SynthesizeAsyncCore(SynthesisRequest request, CancellationToken ct)
    {
        using var stream = new MemoryStream();
        await SpeakToAsync(stream, request, ct).ConfigureAwait(false);
        return SynthesizedAudio.Wav(stream.ToArray());
    }

    [SupportedOSPlatform("windows")]
    internal static async Task SpeakToAsync(Stream stream, SynthesisRequest request, CancellationToken ct)
    {
        using var synthesizer = new SpeechSynthesizer();
        if (!string.IsNullOrWhiteSpace(request.VoiceId)) synthesizer.SelectVoice(request.VoiceId);
        synthesizer.Rate = Math.Clamp(request.Rate, -10, 10);
        synthesizer.Volume = Math.Clamp(request.Volume, 0, 100);
        synthesizer.SetOutputToWaveStream(stream);
        var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        synthesizer.SpeakCompleted += (_, result) =>
        {
            if (result.Cancelled) completed.TrySetCanceled(ct);
            else if (result.Error is { } error) completed.TrySetException(error);
            else completed.TrySetResult();
        };

        ct.ThrowIfCancellationRequested();
        var prompt = synthesizer.SpeakAsync(request.Text); // pitch: SpeechService shifts the WAV (see PitchSupport)
        using (ct.Register(() => synthesizer.SpeakAsyncCancel(prompt)))
            await completed.Task.ConfigureAwait(false);

        synthesizer.SetOutputToNull(); // finalizes the WAV header
        ct.ThrowIfCancellationRequested();
    }
}
