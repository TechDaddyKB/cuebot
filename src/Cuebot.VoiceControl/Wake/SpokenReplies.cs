using Cuebot.Speech;
using Cuebot.VoiceControl.Matching;

namespace Cuebot.VoiceControl.Wake;

/// <summary>Cuebot's voice as the wake word sees it: reads answers aloud, and knows what the microphone may pick up.</summary>
internal interface ISpokenReplies
{
    /// <summary>Speaks, and completes when it was heard (or skipped).</summary>
    Task SpeakAsync(string text, string alias, CancellationToken ct);

    /// <summary>Stops what is being read out.</summary>
    void Stop();

    /// <summary>True when Cuebot read out something at or after <paramref name="since"/> (or still does); <paramref name="except"/> does not count.</summary>
    bool SpokeSince(DateTimeOffset since, string except = "");

    /// <summary>True when <paramref name="heard"/> is what Cuebot itself just answered.</summary>
    bool IsEcho(string heard);
}

internal sealed class SpokenReplies : ISpokenReplies, IDisposable
{
    public const string Source = "voiceControl";

    /// <summary>Longer than any sentence the recogniser hands over.</summary>
    private static readonly TimeSpan Remembered = TimeSpan.FromMinutes(2);

    private readonly SpeechService _speech;
    private readonly TimeProvider _time;
    private readonly Lock _gate = new();
    private readonly Queue<(string Text, DateTimeOffset Ended)> _spoken = new();
    private string? _speaking;
    private string _last = "";

    public SpokenReplies(SpeechService speech, TimeProvider? time = null)
    {
        _speech = speech;
        _time = time ?? TimeProvider.System;
        speech.StateChanged += OnState;
    }

    private void OnState()
    {
        var speaking = _speech.CurrentText;   // outside the lock: it takes one of its own
        lock (_gate)
        {
            if (speaking == _speaking) return;
            var now = _time.GetUtcNow();
            if (_speaking is not null) _spoken.Enqueue((_speaking, now));
            while (_spoken.TryPeek(out var oldest) && now - oldest.Ended > Remembered) _spoken.Dequeue();
            _speaking = speaking;
        }
    }

    public Task SpeakAsync(string text, string alias, CancellationToken ct)
    {
        lock (_gate) _last = PhraseText.Normalize(text);
        // Before viewers' waiting messages: the streamer waits for an answer.
        return _speech.SpeakAsync(text, new SpeakOptions { Alias = alias.Length > 0 ? alias : null, Priority = 1000, Source = Source }, wait: true, ct);
    }

    public void Stop() => _speech.SkipCurrent();

    public bool SpokeSince(DateTimeOffset since, string except = "")
    {
        lock (_gate) return (_speaking is not null && Counts(_speaking)) || _spoken.Any(s => s.Ended >= since && Counts(s.Text));

        bool Counts(string text) => except.Length == 0 || !string.Equals(text.Trim(), except.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    public bool IsEcho(string heard)
    {
        var words = PhraseText.Normalize(heard);
        string last;
        lock (_gate) last = _last;
        if (words.Length == 0 || last.Length == 0) return false;
        // A long answer is heard in pieces, cut at its pauses.
        return PhraseMatcher.Score(last, words, 0.25) is not null || (words.Contains(' ') && $" {last} ".Contains($" {words} ", StringComparison.Ordinal));
    }

    public void Dispose() => _speech.StateChanged -= OnState;
}
