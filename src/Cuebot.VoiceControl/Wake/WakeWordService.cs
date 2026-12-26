using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Voice;
using Cuebot.VoiceControl.Engines;
using Cuebot.VoiceControl.Matching;

namespace Cuebot.VoiceControl.Wake;

/// <summary>How one recognised sentence is treated.</summary>
/// <param name="Commands">What the streamer's voice commands are checked against; null = not at all.</param>
/// <param name="Request">What was asked after the wake word ("" for the wake word alone); null = not meant for Cuebot.</param>
internal readonly record struct WakeRoute(string? Commands, string? Request)
{
    public static WakeRoute Ordinary(string text) => new(text, null);
}

/// <summary>What <see cref="VoiceControlService"/> asks about every sentence while a wake word is used.</summary>
internal interface IWakeRouter
{
    WakeRoute Route(RecognitionResult result);

    /// <summary>A sentence meant for Cuebot is complete; <paramref name="commands"/> names the voice commands it ran.</summary>
    void Requested(string request, IReadOnlyList<string> commands);

    /// <summary>Phrases the engine should expect: (hints, whole sentences).</summary>
    (IReadOnlyList<string> Hints, IReadOnlyList<string> Sentences) Phrases();
}

/// <summary>One request and what came of it (Voice Control → Wake word).</summary>
public sealed record VoiceExchange(DateTimeOffset Time, string Request, string Reply, string By);

/// <summary>
/// The wake word: "Hey Cuebot, …". What follows is, in this order, one of the streamer's voice commands, a built-in function
/// (<see cref="VoiceFunctions"/>), one of their actions by name, or a question for the AI of the Assistant page. Answers are
/// read aloud. Everything up to the AI happens on this computer.
/// </summary>
public sealed class WakeWordService : IWakeRouter, IDisposable
{
    private const string LogSource = "Wake word";
    private const int HistorySize = 50;
    private const string Listening = "Listening for your request";

    /// <summary>How long a spoken "yes or no" is waited for, from the end of the question.</summary>
    internal static readonly TimeSpan ConfirmTime = TimeSpan.FromSeconds(15);

    private readonly VoiceControlService _voice;
    private readonly ISpokenReplies _replies;
    private readonly IVoiceAssistant? _assistant;
    private readonly EventBus _bus;
    private readonly AppLog _log;
    private readonly TimeProvider _time;
    private readonly CancellationTokenSource _stop = new();
    private readonly CancellationToken _stopping;   // work still running may look at it after _stop is gone
    private readonly LinkedList<VoiceExchange> _history = new();
    private readonly Lock _gate = new();
    private DateTimeOffset _waitingUntil = DateTimeOffset.MinValue;
    private TaskCompletionSource<bool>? _confirm;
    private CancellationTokenSource? _asking;

    internal WakeWordService(VoiceControlService voice, VoiceFunctions functions, ISpokenReplies replies, IVoiceAssistant? assistant,
        EventBus bus, AppLog log, TimeProvider? time = null)
    {
        _stopping = _stop.Token;
        _voice = voice;
        Functions = functions;
        _replies = replies;
        _assistant = assistant;
        _bus = bus;
        _log = log;
        _time = time ?? TimeProvider.System;
        functions.StopListening = voice.StopListeningAsync;
        functions.StopTalking = replies.Stop;
        functions.Help = HelpText;
        voice.UseWakeWord(this);
    }

    public WakeWordSettings Settings => _voice.Settings.Wake;

    public VoiceFunctions Functions { get; }

    /// <summary>False when this Cuebot has no Assistant at all.</summary>
    public bool HasAssistant => _assistant is not null;

    /// <summary>What was asked last, newest first.</summary>
    public IReadOnlyList<VoiceExchange> History
    {
        get { lock (_history) return [.. _history]; }
    }

    /// <summary>What it does right now, in words ("" while it only waits for the wake word).</summary>
    public string Activity { get; private set; } = "";

    /// <summary>Raised on a background thread when <see cref="Activity"/> or <see cref="History"/> changed.</summary>
    public event Action? Changed;

    public Task<VoiceAssistantStatus> AssistantStatusAsync(CancellationToken ct = default) =>
        _assistant?.GetStatusAsync(ct) ?? Task.FromResult(new VoiceAssistantStatus(false, "This Cuebot has no assistant."));

    /// <summary>Saves the settings and tells the engine about changed phrases.</summary>
    public void SettingsChanged()
    {
        Settings.Normalize();
        _voice.CommandEdited();
    }

    // ---- Functions as the streamer set them up ----------------------------------------------------------------------

    public bool IsEnabled(VoiceFunction function) => !Settings.Functions.TryGetValue(function.Id, out var s) || s.Enabled;

    public IReadOnlyList<string> PhrasesOf(VoiceFunction function) =>
        Settings.Functions.TryGetValue(function.Id, out var s) && WakeWordSettings.Split(s.Phrases) is { Count: > 0 } own ? own : function.Phrases;

    /// <summary>Turns a function on or off, or changes what to say for it (empty = its own phrases again).</summary>
    public void SetFunction(VoiceFunction function, bool enabled, string phrases)
    {
        var own = string.Join(", ", WakeWordSettings.Split(phrases));
        if (own == string.Join(", ", function.Phrases)) own = "";
        if (enabled && own.Length == 0) Settings.Functions.Remove(function.Id);
        else Settings.Functions[function.Id] = new VoiceFunctionSettings { Enabled = enabled, Phrases = own };
        SettingsChanged();
    }

    private IEnumerable<(VoiceFunction, IReadOnlyList<string>)> ActiveFunctions() => Functions.All.Where(IsEnabled).Select(f => (f, PhrasesOf(f)));

    private string HelpText()
    {
        var examples = Functions.All.Where(f => IsEnabled(f) && f.Id is "time" or "startRecording" or "scene" or "clip" or "runAction")
            .Select(f => PhrasesOf(f)[0].Replace("{", "", StringComparison.Ordinal).Replace("}", "", StringComparison.Ordinal));
        return $"You can say things like: {string.Join("; ", examples)}. "
            + (Settings.AskAssistant && HasAssistant ? "Or just ask me a question." : "The Voice Control page has the whole list.");
    }

    // ---- Hearing ----------------------------------------------------------------------------------------------------

    (IReadOnlyList<string> Hints, IReadOnlyList<string> Sentences) IWakeRouter.Phrases()
    {
        if (!Settings.Enabled) return ([], []);
        var names = Settings.PhraseList;
        // Windows Speech Recognition has never heard of "Cuebot": it needs the whole sentences.
        var fixedPhrases = ActiveFunctions().SelectMany(f => f.Item2).Where(p => !p.Contains('{', StringComparison.Ordinal))
            .Concat(_voice.Settings.Commands.Where(c => c.Enabled && c.Phrase.Trim().Length > 0).Select(c => c.Phrase.Trim())).ToArray();
        return (names, [.. names, .. names.SelectMany(n => fixedPhrases.Select(p => $"{n} {p}"))]);
    }

    WakeRoute IWakeRouter.Route(RecognitionResult result)
    {
        var settings = Settings;
        if (!settings.Enabled) return WakeRoute.Ordinary(result.Text);
        var ordinary = new WakeRoute(settings.RequiredForCommands ? null : result.Text, null);
        var tolerance = _voice.Settings.MatchTolerance / 100.0;
        var match = WakeWord.Match(settings.PhraseList, result.Text, tolerance);
        if (match is not null && result.Confidence * match.Similarity * 100 < _voice.Settings.ConfidenceThreshold) match = null;

        TaskCompletionSource<bool>? confirm;
        bool waiting;
        lock (_gate)
        {
            confirm = _confirm;
            waiting = _waitingUntil > (result.StartedAt ?? _time.GetUtcNow());
        }

        // Its own answer coming back through the microphone.
        if ((confirm is not null || waiting) && match is null && _replies.IsEcho(result.Text)) return new WakeRoute(null, null);

        if (confirm is not null && WakeWord.YesOrNo(match?.Remainder ?? result.Text) is { } yes)
        {
            // A viewer's message that is read out can say "yes" too. "No" is always safe.
            if (yes && SpeechOverlaps(result)) return ordinary;
            if (result.IsFinal) confirm.TrySetResult(yes);
            return new WakeRoute(null, null);
        }

        if (match is not null)
        {
            return MayBeCuebotTalking(result, match.Remainder) ? ordinary : new WakeRoute(match.Remainder, match.Remainder);
        }
        // Its own "Yes?" does not count: people talk on.
        return waiting && !SpeechOverlaps(result, settings.Acknowledge) ? new WakeRoute(result.Text, result.Text) : ordinary;
    }

    /// <summary>The sentence began while something was read out, which may have said the wake word. "Stop talking" always counts.</summary>
    private bool MayBeCuebotTalking(RecognitionResult result, string request) =>
        SpeechOverlaps(result) && FindFunction(request)?.Function.Id != VoiceFunctions.StopTalkingId;

    /// <summary>Something was read out during the sentence, so the microphone may have heard the speakers.</summary>
    private bool SpeechOverlaps(RecognitionResult result, string except = "") =>
        Settings.IgnoreWhileSpeaking && _replies.SpokeSince(result.StartedAt ?? _time.GetUtcNow() - result.Duration - TimeSpan.FromSeconds(2), except);

    void IWakeRouter.Requested(string request, IReadOnlyList<string> commands)
    {
        lock (_gate) _waitingUntil = DateTimeOffset.MinValue;
        _bus.Publish(new BotEvent(VoiceControlEvents.WakeWord, new Dictionary<string, object?>
        {
            ["voiceRequest"] = request,
            ["voiceCommandName"] = commands.Count > 0 ? commands[0] : "",
        }));
        if (commands.Count > 0)
        {
            Remember(request, "", $"voice command {string.Join(", ", commands)}");
            return;
        }
        if (PhraseText.Normalize(request).Length == 0) _ = Task.Run(() => ListenAsync(Settings.Acknowledge), _stopping);
        else _ = Task.Run(() => HandleAsync(request), _stopping);
    }

    /// <summary>Takes the next sentence as a request, without the wake word (a hotkey or a Stream Deck button).</summary>
    public async Task ListenForRequestAsync(CancellationToken ct = default)
    {
        CheckCanListen();
        try
        {
            if (!_voice.IsListening) await _voice.StartListeningAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _log.Warn(LogSource, $"Could not listen for a request: {ex.Message}");
            return;
        }
        await ListenAsync("").ConfigureAwait(false);
    }

    internal void CheckCanListen()
    {
        if (!Settings.Enabled) throw new InvalidOperationException("The wake word is off. Turn it on under Audio > Voice Control > Wake word.");
    }

    private async Task ListenAsync(string say)
    {
        var time = TimeSpan.FromSeconds(Settings.ListenSeconds);
        void Wait()
        {
            lock (_gate) _waitingUntil = _time.GetUtcNow() + time;
        }
        Wait();   // already while it answers: people talk on
        SetActivity(Listening);
        if (say.Trim().Length > 0)
        {
            await SayAsync(say).ConfigureAwait(false);
            lock (_gate)
            {
                if (_waitingUntil == DateTimeOffset.MinValue) return;   // they did
            }
            Wait();
        }
        try { await Task.Delay(time, _time, _stopping).ConfigureAwait(false); }
        catch (OperationCanceledException) { return; }
        lock (_gate)
        {
            if (_waitingUntil > _time.GetUtcNow() || _asking is not null) return;
        }
        if (Activity == Listening) SetActivity("");
    }

    // ---- Doing ------------------------------------------------------------------------------------------------------

    private (VoiceFunction Function, string Said)? FindFunction(string request) =>
        VoiceFunctionMatcher.Match(WakeWord.WithoutPoliteness(request), ActiveFunctions(), _voice.Settings.MatchTolerance / 100.0);

    /// <summary>
    /// Does what was asked and answers it, as after the wake word ("Try it" on the page types it instead). Never throws;
    /// returns what was answered.
    /// </summary>
    public async Task<string> HandleAsync(string request)
    {
        VoiceReply reply;
        var by = "";
        try
        {
            SetActivity($"Working on: {request}");
            (reply, by) = await AnswerAsync(request.Trim(), _stopping).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            SetActivity("");
            return "";
        }
        catch (Exception ex)
        {
            _log.Warn(LogSource, $"\"{request}\": {ex.Message}");
            reply = new VoiceReply($"That did not work. {ex.Message}", IsAnswer: true);
        }
        Remember(request, reply.Text, by);
        SetActivity("");
        _bus.Publish(new BotEvent(VoiceControlEvents.Answer, new Dictionary<string, object?>
        {
            ["voiceRequest"] = request, ["voiceAnswer"] = reply.Text, ["voiceAnsweredBy"] = by,
        }));
        if (reply.Text.Length > 0 && (reply.IsAnswer || Settings.SpeakWhenDone)) await SayAsync(reply.Text).ConfigureAwait(false);
        return reply.Text;
    }

    private async Task<(VoiceReply Reply, string By)> AnswerAsync(string request, CancellationToken ct)
    {
        VoiceReply? problem = null;
        if (FindFunction(request) is { } found)
        {
            var (function, rest) = found;
            if (function.Confirm.Length > 0 && !await ConfirmAsync(function.Confirm, ct).ConfigureAwait(false))
                return (new VoiceReply("OK, I won't.", IsAnswer: true), function.Title);
            var reply = await function.Run(rest, ct).ConfigureAwait(false);
            if (reply.Understood) return (reply, function.Title);
            problem = reply;
        }
        if (Functions.All.Any(f => f.Id == VoiceFunctions.RunActionId && IsEnabled(f))
            && Functions.FindAction(WakeWord.WithoutPoliteness(request), exact: true) is { } action)
            return (Functions.Run(action, request), "your action");

        if (Settings.AskAssistant && _assistant is not null)
        {
            var status = await _assistant.GetStatusAsync(ct).ConfigureAwait(false);
            if (status.Ready) return (await AskAsync(_assistant, request, ct).ConfigureAwait(false), "the assistant");
            _log.Info(LogSource, $"The assistant can't answer: {status.Message}");
        }
        return (problem ?? new VoiceReply("I don't know that one. Say \"what can you do\" for a few examples.", IsAnswer: true), "");
    }

    private async Task<VoiceReply> AskAsync(IVoiceAssistant assistant, string request, CancellationToken ct)
    {
        using var asking = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lock (_gate)
        {
            if (_asking is not null) return new VoiceReply("I am still working on your last question.", IsAnswer: true);
            _asking = asking;
        }
        try
        {
            var answer = SpokenText.From(await assistant.AskAsync(request, Settings.AssistantMayAct, ConfirmAsync, asking.Token).ConfigureAwait(false));
            return new VoiceReply(answer.Length > 0 ? answer : "I have no answer to that.", IsAnswer: true);
        }
        finally
        {
            lock (_gate) _asking = null;
        }
    }

    /// <summary>Asks "… Say yes or no." and waits for the answer; silence means no.</summary>
    private async Task<bool> ConfirmAsync(string what, CancellationToken ct)
    {
        var answer = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (_gate)
        {
            _confirm?.TrySetResult(false);
            _confirm = answer;
        }
        try
        {
            SetActivity($"{what}? Say yes or no");
            _log.Info(LogSource, $"Asks: {what}");
            await SayAsync($"{what.TrimEnd('.', '?')}? Say yes or no.", always: true).ConfigureAwait(false);
            return await answer.Task.WaitAsync(ConfirmTime, _time, ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            return false;
        }
        finally
        {
            lock (_gate)
            {
                if (_confirm == answer) _confirm = null;
            }
        }
    }

    /// <summary>Answers the open "yes or no" (the page's buttons). False when there is none.</summary>
    public bool Confirm(bool yes)
    {
        lock (_gate) return _confirm?.TrySetResult(yes) ?? false;
    }

    public bool IsConfirming
    {
        get { lock (_gate) return _confirm is not null; }
    }

    /// <summary>Stops a question the AI is still working on.</summary>
    public void CancelQuestion()
    {
        lock (_gate) _asking?.Cancel();
    }

    /// <param name="always">A question that needs an answer is asked aloud even when answers are not.</param>
    private async Task SayAsync(string text, bool always = false)
    {
        if (!Settings.Speak && !always) return;
        try { await _replies.SpeakAsync(text, Settings.VoiceAlias, _stopping).ConfigureAwait(false); }
        catch (OperationCanceledException) { /* skipped */ }
        catch (Exception ex) { _log.Warn(LogSource, $"The answer could not be read out: {ex.Message}"); }
    }

    private void Remember(string request, string reply, string by)
    {
        lock (_history)
        {
            _history.AddFirst(new VoiceExchange(DateTimeOffset.Now, request, reply, by));
            while (_history.Count > HistorySize) _history.RemoveLast();
        }
        // What was said stays out of the log, as with dictation, unless the streamer wants it there.
        var who = by.Length > 0 ? by : "nothing";
        _log.Info(LogSource, _voice.Settings.LogDictation ? $"\"{request}\" → {who}" : $"Answered by {who}");
        Changed?.Invoke();
    }

    private void SetActivity(string text)
    {
        Activity = text;
        Changed?.Invoke();
    }

    public void Dispose()
    {
        if (_stopping.IsCancellationRequested) return;
        _stop.Cancel();
        lock (_gate) _confirm?.TrySetCanceled(_stopping);
        (_replies as IDisposable)?.Dispose();
        _stop.Dispose();
    }
}
