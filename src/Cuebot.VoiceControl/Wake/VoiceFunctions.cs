using System.Collections.Concurrent;
using System.Globalization;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.VoiceControl.Matching;

namespace Cuebot.VoiceControl.Wake;

/// <summary>
/// The built-in functions. They use the same steps actions do (by type id), so a missing connection reads the same as it
/// does in an action, and this module needs no reference to OBS or the platforms.
/// </summary>
public sealed class VoiceFunctions : IDisposable
{
    /// <summary>A platform's viewer count older than this is from a stream that ended.</summary>
    private static readonly TimeSpan ViewerCountLifetime = TimeSpan.FromMinutes(10);

    private readonly ActionEngine _engine;
    private readonly Registry _registry;
    private readonly TimeProvider _time;
    private readonly ConcurrentDictionary<string, (int Count, DateTimeOffset At)> _viewers = new(StringComparer.OrdinalIgnoreCase);
    private readonly IDisposable _subscription;

    public VoiceFunctions(ActionEngine engine, Registry registry, EventBus bus, TimeProvider? time = null)
    {
        _engine = engine;
        _registry = registry;
        _time = time ?? TimeProvider.System;
        _subscription = bus.Subscribe(OnEvent);
        All = Create();
    }

    public const string RunActionId = "runAction";
    public const string StopTalkingId = "stopTalking";
    public const string HelpId = "help";

    public IReadOnlyList<VoiceFunction> All { get; }

    /// <summary>Set by the wake word service: what listening and speaking need.</summary>
    internal Func<Task> StopListening { get; set; } = () => Task.CompletedTask;
    internal Action StopTalking { get; set; } = () => { };
    internal Func<string> Help { get; set; } = () => "";

    private VoiceFunction[] Create() =>
    [
        new("time", "Tell the time", "Says what time it is.", ["what time is it", "what's the time", "tell me the time"],
            (_, _) => Answer($"It's {Now.ToString("t", CultureInfo.CurrentCulture)}.")),
        new("date", "Tell the date", "Says what day it is.", ["what day is it", "what's the date", "what day is it today", "what's today's date"],
            (_, _) => Answer($"It's {Now.ToString("D", CultureInfo.CurrentCulture)}.")),
        new("uptime", "How long you have been live", "Asks OBS, or Twitch when OBS is not streaming.",
            ["how long have I been live", "how long have I been streaming", "what's my uptime", "uptime"], (_, ct) => UptimeAsync(ct)),
        new("viewers", "How many viewers you have", "Adds up the platforms Cuebot is connected to.",
            ["how many viewers do I have", "how many viewers", "how many people are watching", "viewer count"], (_, ct) => ViewersAsync(ct)),
        new("clip", "Make a clip", "Makes a Twitch clip of the last moments.", ["clip that", "clip it", "make a clip", "create a clip", "take a clip"],
            (_, ct) => StepAsync("twitch.createClip", [], "Clipped.", ct)),
        new("marker", "Set a stream marker", "Marks this moment in your Twitch recording, so you find it again.",
            ["set a marker", "add a marker", "mark that", "stream marker"],
            (_, ct) => StepAsync("twitch.createMarker", new() { ["description"] = "Voice control" }, "Marked.", ct)),
        new("replay", "Save the replay", "Saves OBS's replay buffer.", ["save the replay", "save replay", "save that replay"],
            (_, ct) => StepAsync("obs.replayBuffer", new() { ["mode"] = "Save" }, "Replay saved.", ct)),
        new("startRecording", "Start recording", "Starts recording in OBS.", ["start recording", "start the recording"],
            (_, ct) => StepAsync("obs.recording", new() { ["mode"] = "Start" }, "Recording.", ct)),
        new("stopRecording", "Stop recording", "Stops recording in OBS.", ["stop recording", "stop the recording", "end the recording"],
            (_, ct) => StepAsync("obs.recording", new() { ["mode"] = "Stop" }, "Recording stopped.", ct)),
        new("startStream", "Go live", "Starts streaming in OBS. Asks you \"yes or no\" first.", ["start streaming", "start the stream", "go live"],
            (_, ct) => StepAsync("obs.streaming", new() { ["mode"] = "Start" }, "Starting the stream.", ct)) { Confirm = "Start the stream" },
        new("stopStream", "End the stream", "Stops streaming in OBS. Asks you \"yes or no\" first.", ["stop streaming", "stop the stream", "end the stream", "end stream"],
            (_, ct) => StepAsync("obs.streaming", new() { ["mode"] = "Stop" }, "Ending the stream.", ct)) { Confirm = "End the stream" },
        new("scene", "Switch the scene", "Switches OBS to the scene you name. Close is good enough: \"the gaming scene\" finds \"Gaming\".",
            ["switch to {scene}", "switch scene to {scene}", "switch to scene {scene}", "change scene to {scene}", "go to {scene}", "show scene {scene}"], SceneAsync),
        new("mute", "Mute a sound", "Mutes a sound in OBS by its name, or \"my mic\".", ["mute {sound}"], (said, ct) => MuteAsync(said, "Mute", "Muted", ct)),
        new("unmute", "Unmute a sound", "Turns a sound in OBS back on, by its name, or \"my mic\".", ["unmute {sound}"], (said, ct) => MuteAsync(said, "Unmute", "Unmuted", ct)),
        new(RunActionId, "Run one of your actions", "Runs an action by its name. Just saying the name works too. Only actions that are on.",
            ["run {action}", "run the action {action}", "do {action}", "start the action {action}"], RunActionAsync),
        new(StopTalkingId, "Stop talking", "Stops what Cuebot is reading out. Works while it talks.",
            ["stop talking", "be quiet", "quiet", "shut up", "skip that", "stop reading"], (_, _) => Do(StopTalking)),
        new("stopListening", "Stop listening", "Turns the microphone off until you click Start Listening again.",
            ["stop listening"], async (_, _) =>
            {
                await StopListening().ConfigureAwait(false);
                return new VoiceReply("I stopped listening.");
            }),
        new(HelpId, "Say what you can ask", "Names a few things you can say.", ["what can you do", "what can I say", "help"], (_, _) => Answer(Help())),
    ];

    private DateTime Now => _time.GetLocalNow().DateTime;

    private static Task<VoiceReply> Answer(string text) => Task.FromResult(new VoiceReply(text, IsAnswer: true));

    private static Task<VoiceReply> Do(Action action)
    {
        action();
        return Task.FromResult(new VoiceReply(""));
    }

    // ---- OBS --------------------------------------------------------------------------------------------------------

    private async Task<VoiceReply> SceneAsync(string said, CancellationToken ct)
    {
        var scenes = Names("obs.setScene", "scene");
        if (scenes.Count == 0) return new VoiceReply("I can't see any scenes. Is OBS connected?", IsAnswer: true, Understood: false);
        if (VoiceFunctionMatcher.FindName(said, scenes) is not { } scene)
            return new VoiceReply($"I can't find a scene called {said}.", IsAnswer: true, Understood: false);
        return await StepAsync("obs.setScene", new() { ["scene"] = scene }, $"{scene}.", ct).ConfigureAwait(false);
    }

    private async Task<VoiceReply> MuteAsync(string said, string state, string done, CancellationToken ct)
    {
        var inputs = Names("obs.setInputMute", "input");
        if (inputs.Count == 0) return new VoiceReply("I can't see any sounds. Is OBS connected?", IsAnswer: true, Understood: false);
        var words = PhraseText.Normalize(said).Split(' ');
        var input = VoiceFunctionMatcher.FindName(said, inputs)
            ?? (words[^1] is "mic" or "microphone" or "mike" or "myself" or "me"
                ? inputs.FirstOrDefault(i => i.Contains("mic", StringComparison.OrdinalIgnoreCase)) : null);
        if (input is null) return new VoiceReply($"I can't find a sound called {said}.", IsAnswer: true, Understood: false);
        return await StepAsync("obs.setInputMute", new() { ["input"] = input, ["state"] = state }, $"{done} {input}.", ct).ConfigureAwait(false);
    }

    // ---- The stream -------------------------------------------------------------------------------------------------

    private async Task<VoiceReply> UptimeAsync(CancellationToken ct)
    {
        string? problem = null;
        try
        {
            var obs = await RunStepAsync("obs.getOutputState", new() { ["output"] = "Stream" }, ct).ConfigureAwait(false);
            if (Number(obs, "obsOutputDuration") is > 0 and var ms) return new VoiceReply($"You have been live for {Duration(TimeSpan.FromMilliseconds(ms))}.", IsAnswer: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { problem = ex.Message; }
        try
        {
            var twitch = await RunStepAsync("twitch.getStreamInfo", [], ct).ConfigureAwait(false);
            return new VoiceReply(Number(twitch, "uptimeSeconds") is > 0 and var s ? $"You have been live for {Duration(TimeSpan.FromSeconds(s))}." : "You are not live right now.", IsAnswer: true);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // OBS answered and is not streaming: that is an answer, whatever Twitch says.
            return new VoiceReply(problem is null ? "You are not live right now." : $"I can't tell: {problem}", IsAnswer: true);
        }
    }

    private async Task<VoiceReply> ViewersAsync(CancellationToken ct)
    {
        var oldest = _time.GetUtcNow() - ViewerCountLifetime;
        var counts = _viewers.Where(v => v.Value.At >= oldest).ToDictionary(v => v.Key, v => v.Value.Count, StringComparer.OrdinalIgnoreCase);
        if (!counts.ContainsKey("Twitch"))
        {
            try
            {
                var twitch = await RunStepAsync("twitch.getStreamInfo", [], ct).ConfigureAwait(false);
                if (twitch.TryGetValue("isLive", out var live) && live is true) counts["Twitch"] = (int)Number(twitch, "viewerCount");
            }
            catch (Exception ex) when (ex is not OperationCanceledException && counts.Count > 0) { /* the other platforms answer */ }
        }
        if (counts.Count == 0) return new VoiceReply("You are not live right now.", IsAnswer: true);
        var total = counts.Values.Sum();
        var each = counts.Count == 1 ? "" : ": " + string.Join(", ", counts.OrderByDescending(c => c.Value).Select(c => $"{c.Value} on {c.Key}"));
        return new VoiceReply($"You have {total} {(total == 1 ? "viewer" : "viewers")}{each}.", IsAnswer: true);
    }

    private void OnEvent(BotEvent e)
    {
        const string suffix = ".viewerCountUpdate";
        if (!e.Type.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) || e.Type.Length == suffix.Length) return;
        var platform = e.Type[..^suffix.Length];
        _viewers[char.ToUpperInvariant(platform[0]) + platform[1..]] = ((int)Number(e.Args, "viewerCount"), _time.GetUtcNow());
    }

    // ---- The streamer's actions -------------------------------------------------------------------------------------

    /// <summary>The action whose name was said, if it is on. <paramref name="exact"/>: only (nearly) the same words.</summary>
    internal ActionDefinition? FindAction(string said, bool exact)
    {
        var actions = _engine.Actions.Where(a => a.Enabled).ToArray();
        var name = exact
            ? actions.Select(a => a.Name).FirstOrDefault(n => PhraseMatcher.Match(n, CommandLocation.Exact, said, 0.1) is not null)
            : VoiceFunctionMatcher.FindName(said, actions.Select(a => a.Name));
        return name is null ? null : actions.First(a => a.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
    }

    private Task<VoiceReply> RunActionAsync(string said, CancellationToken ct) => Task.FromResult(FindAction(said, exact: false) is { } action
        ? Run(action, said)
        : new VoiceReply($"I can't find an action called {said}.", IsAnswer: true, Understood: false));

    /// <summary>Starts the action and does not wait for it: actions may take minutes.</summary>
    internal VoiceReply Run(ActionDefinition action, string said)
    {
        if (_engine.WhyBlocked(action) is not null) return new VoiceReply($"{action.Name} is locked until you approve it in Cuebot.");
        _ = _engine.RunAsync(action, new Dictionary<string, object?> { ["spokenText"] = said }, CancellationToken.None, "Voice control");
        return new VoiceReply($"Running {action.Name}.");
    }

    // ---- Steps ------------------------------------------------------------------------------------------------------

    private async Task<VoiceReply> StepAsync(string type, Dictionary<string, string> parameters, string done, CancellationToken ct)
    {
        await RunStepAsync(type, parameters, ct).ConfigureAwait(false);
        return new VoiceReply(done);
    }

    /// <summary>Runs one step outside any action; its results come back as the variables it set.</summary>
    private async Task<IReadOnlyDictionary<string, object?>> RunStepAsync(string type, Dictionary<string, string> parameters, CancellationToken ct)
    {
        var step = _registry.GetSubAction(type) ?? throw new InvalidOperationException("This Cuebot can't do that.");
        var context = _engine.CreateDetachedContext("Voice control");
        await step.ExecuteAsync(context, ParameterValues.From(step.Parameters, parameters), ct).ConfigureAwait(false);
        return context.Args;
    }

    /// <summary>What the step's own list offers for a setting (scenes, sounds).</summary>
    private List<string> Names(string type, string key) =>
        _registry.GetSubAction(type)?.Parameters.FirstOrDefault(p => p.Key == key)?.Suggestions?.Invoke().ToList() ?? [];

    private static double Number(IReadOnlyDictionary<string, object?> args, string key) =>
        args.TryGetValue(key, out var v) && double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n : 0;

    internal static string Duration(TimeSpan time)
    {
        static string Unit(int n, string word) => $"{n} {word}{(n == 1 ? "" : "s")}";
        var hours = (int)time.TotalHours;
        if (hours == 0 && time.Minutes == 0) return "less than a minute";
        if (hours == 0) return Unit(time.Minutes, "minute");
        return time.Minutes == 0 ? Unit(hours, "hour") : $"{Unit(hours, "hour")} and {Unit(time.Minutes, "minute")}";
    }

    public void Dispose() => _subscription.Dispose();
}
