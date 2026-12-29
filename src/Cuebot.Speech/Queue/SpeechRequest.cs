using Cuebot.Core.Actions;

namespace Cuebot.Speech;

/// <summary>How to speak one text. Everything is optional.</summary>
public sealed record SpeakOptions
{
    /// <summary>Alias name; null or unknown uses the default voice.</summary>
    public string? Alias { get; init; }

    internal Guid? ImportId { get; init; }

    /// <summary>Render the audio (and save it) without playing it; skips the queue.</summary>
    public bool Silent { get; init; }

    /// <summary>Higher numbers are spoken before lower ones; equal priorities keep their order.</summary>
    public int Priority { get; init; }

    /// <summary>Who caused the text, so moderation can drop it.</summary>
    public string Platform { get; init; } = "";
    public string UserId { get; init; } = "";
    public string UserName { get; init; } = "";
    public string MessageId { get; init; } = "";

    /// <summary>
    /// The text is an action's (or script's) own words, like "Bob loses this round". A ban, a timeout or a deleted
    /// message leaves it alone, because it is not what the viewer wrote.
    /// </summary>
    public bool OwnWords { get; init; }

    /// <summary>Rate/pitch overrides (-10..10) replacing the alias values.</summary>
    public int? Rate { get; init; }
    public int? Pitch { get; init; }

    /// <summary>Volume override (0..100) replacing the alias value.</summary>
    public int? Volume { get; init; }

    /// <summary>Speaking style replacing the alias's, for voices that have styles (Azure, VoxCPM2).</summary>
    public string Style { get; init; } = "";

    /// <summary>Run the text through a filter profile first (bad words, links, length...).</summary>
    public bool ApplyFilters { get; init; }

    /// <summary>Filter profile for <see cref="ApplyFilters"/>; empty uses the default.</summary>
    public string FilterProfile { get; init; } = "";

    /// <summary>Save the audio even when no save folder is configured (to the temp folder).</summary>
    public bool SaveToFile { get; init; }

    /// <summary>"chat", "event", "action", "script", "api"...; published with the speech events.</summary>
    public string Source { get; init; } = "api";

    /// <summary>
    /// These options with the viewer an action runs for, so "Stop user's speech" and moderation find the text. The text of
    /// an action that reports a ban, timeout or deletion stays without a viewer: it must not be stopped by that same event.
    /// </summary>
    internal SpeakOptions For(IReadOnlyDictionary<string, object?> args, string text)
    {
        string Get(string key) => VariableResolver.Format(args.GetValueOrDefault(key)).Trim();
        var eventType = Get("eventType");
        if (ModerationEvents.Any(m => eventType.EndsWith(m, StringComparison.OrdinalIgnoreCase))) return this;
        var user = Get("user") is { Length: > 0 } name ? name : Get("userName");
        var quotes = ViewerTextArgs.Select(Get).Any(t => t.Length > 0 && text.Contains(t, StringComparison.OrdinalIgnoreCase));
        return this with
        {
            Platform = Get("platform"),
            UserId = Get("userId"),
            UserName = user,
            MessageId = !quotes ? "" : Get("messageId") is { Length: > 0 } id ? id : Get("msgId"),
            OwnWords = !quotes,
        };
    }

    private static readonly string[] ModerationEvents = ["userBanned", "userTimedOut", "messageDeleted"];

    /// <summary>Arguments holding what the viewer wrote: a command's or reward's text, or the chat or tip message.</summary>
    private static readonly string[] ViewerTextArgs = ["rawInput", "message"];
}

/// <summary>What happened to one spoken text.</summary>
public sealed record SpeechResult(string Text, string Alias, string EngineId, string VoiceId)
{
    /// <summary>Length of the audio (estimated from its header for compressed formats).</summary>
    public TimeSpan Duration { get; init; }

    /// <summary>Where the audio was saved, or null.</summary>
    public string? FilePath { get; init; }

    /// <summary>True when the audio played to the end (false for silent texts and skips).</summary>
    public bool Played { get; init; }

    public bool Skipped { get; init; }

    public static readonly SpeechResult None = new("", "", "", "");
}

/// <summary>One queued utterance and the task its caller may await.</summary>
internal sealed class SpeechRequest
{
    private static long _sequence;
    private readonly TaskCompletionSource<SpeechResult> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenRegistration _registration;

    /// <param name="aliasName">Alias to resolve when it is played; ignored when <paramref name="voice"/> is given.</param>
    /// <param name="voice">Explicit voice (voice tests), bypassing alias lookup.</param>
    /// <param name="cancellation">Cancels the request while queued or playing.</param>
    public SpeechRequest(string text, string? aliasName, VoiceAlias? voice, CancellationToken cancellation,
        SpeakOptions? options = null)
    {
        Text = text;
        AliasName = aliasName;
        Voice = voice;
        Cancellation = cancellation;
        Options = options ?? new SpeakOptions { Alias = aliasName };
        Id = Interlocked.Increment(ref _sequence);
        _registration = cancellation.Register(() => _completion.TrySetCanceled(cancellation));
        // Most callers don't wait for the result; a failure is already logged where it happens, so it must not also
        // surface as an "unobserved background task" error. Callers that await still get the exception.
        _ = _completion.Task.ContinueWith(static t => _ = t.Exception, CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    public long Id { get; }
    public string Text { get; }
    public string? AliasName { get; }
    public VoiceAlias? Voice { get; }
    public CancellationToken Cancellation { get; }
    public SpeakOptions Options { get; }
    public DateTimeOffset Queued { get; } = DateTimeOffset.Now;

    public Task<SpeechResult> Completion => _completion.Task;

    /// <summary>True once the request completed, failed or was cancelled.</summary>
    public bool IsFinished => _completion.Task.IsCompleted;

    public bool IsFrom(string? platform, string? userId, string? userName)
    {
        if (!string.IsNullOrEmpty(platform) && Options.Platform.Length > 0
            && !string.Equals(platform, Options.Platform, StringComparison.OrdinalIgnoreCase)) return false;
        if (!string.IsNullOrEmpty(userId) && Options.UserId.Length > 0)
            return string.Equals(userId, Options.UserId, StringComparison.OrdinalIgnoreCase);
        return !string.IsNullOrWhiteSpace(userName) && Options.UserName.Length > 0
               && string.Equals(userName.Trim().TrimStart('@'), Options.UserName, StringComparison.OrdinalIgnoreCase);
    }

    public void Complete(SpeechResult result) => Finish(() => _completion.TrySetResult(result));

    public void Cancel() => Finish(() => _completion.TrySetCanceled());

    public void Fail(Exception error) => Finish(() => _completion.TrySetException(error));

    private void Finish(Action setResult)
    {
        _registration.Dispose();
        setResult();
    }
}

/// <summary>A waiting text as the UI shows it.</summary>
public sealed record QueuedSpeech(long Id, string Text, string Alias, string User, int Priority, string Source, string Platform = "", string UserId = "");
