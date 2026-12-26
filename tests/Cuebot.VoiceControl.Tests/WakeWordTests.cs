using System.Collections.Concurrent;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Voice;
using Cuebot.Speech;
using Cuebot.VoiceControl.Engines;
using Cuebot.VoiceControl.Tests.Support;
using Cuebot.VoiceControl.Wake;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.VoiceControl.Tests;

public sealed class WakeWordMatchingTests
{
    private static readonly string[] Phrases = ["Hey Cuebot", "OK Cuebot"];

    [Theory]
    [InlineData("Hey Cuebot, what time is it?", "what time is it?")]
    [InlineData("Hey, Q-Bot. Start recording.", "Start recording.")]
    [InlineData("hey cue bot start recording", "start recording")]
    [InlineData("Hey Cubot start recording", "start recording")]
    [InlineData("Hey Qbot start recording", "start recording")]
    [InlineData("Okay Cuebot, clip that", "clip that")]
    [InlineData("So anyway. Hey Cuebot, clip that!", "clip that!")]
    [InlineData("Hey Cuebot.", "")]
    public void Finds_the_request_after_the_wake_word(string heard, string request) =>
        Assert.Equal(request, WakeWord.Match(Phrases, heard, 0.2)!.Remainder);

    [Theory]
    [InlineData("hey everybody welcome back")]
    [InlineData("that robot is cute")]
    [InlineData("hey you both stop")]
    [InlineData("hey what about it")]
    [InlineData("I made Cuebot myself")]
    [InlineData("")]
    public void Ordinary_talk_is_no_wake_word(string heard) => Assert.Null(WakeWord.Match(Phrases, heard, 0.2));

    [Fact]
    public void One_word_must_be_close()
    {
        Assert.NotNull(WakeWord.Match(["Computer"], "computer, clip that", 0.4));
        Assert.Null(WakeWord.Match(["Computer"], "the commuter train", 0.4));
    }

    [Theory]
    [InlineData("Can you please start recording for me?", "start recording")]
    [InlineData("Please clip that.", "clip that")]
    [InlineData("stop", "stop")]
    [InlineData("please", "please")]
    [InlineData("What time is it right now?", "What time is it")]
    public void Politeness_is_left_out(string said, string asked) => Assert.Equal(asked, WakeWord.WithoutPoliteness(said));

    [Theory]
    [InlineData("Yes.", true)]
    [InlineData("yeah do it", true)]
    [InlineData("go ahead", true)]
    [InlineData("No!", false)]
    [InlineData("No, don't.", false)]
    [InlineData("Say yes or no", null)]
    [InlineData("yes chat that was a really good one", null)]
    [InlineData("hello there", null)]
    public void Yes_or_no(string said, bool? answer) => Assert.Equal(answer, WakeWord.YesOrNo(said));

    [Theory]
    [InlineData("gaming", "Gaming")]
    [InlineData("the gaming scene", "Gaming")]
    [InlineData("just chatting", "Just Chatting")]
    [InlineData("scene two", "Scene 2")]
    [InlineData("starting", "Starting Soon")]
    [InlineData("bathroom", null)]
    [InlineData("scene", null)]
    public void Names_are_found_as_people_say_them(string said, string? name) =>
        Assert.Equal(name, VoiceFunctionMatcher.FindName(said, ["Gaming", "Just Chatting", "Scene 1", "Scene 2", "Starting Soon"]));

    [Fact]
    public void Answers_are_made_fit_to_read_out()
    {
        Assert.Equal("You have 3 actions. Lurk and Hug. See the guide or a link", SpokenText.From("**You have 3 actions.**\n- Lurk and `Hug`.\n\nSee [the guide](https://x.test/a) or https://x.test/b"));
        var many = string.Concat(Enumerable.Repeat("This is a sentence. ", 100));
        var spoken = SpokenText.From(many);
        Assert.InRange(spoken.Length, 300, SpokenText.MaxLength);
        Assert.EndsWith(".", spoken);
    }
}

public sealed class WakeWordServiceTests : IAsyncDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-wake-").FullName;
    private readonly FakeEngine _engine = new();
    private readonly Steps _steps = new();
    private readonly FakeReplies _replies = new();
    private readonly FakeAssistant _assistant = new();
    private readonly ConcurrentQueue<BotEvent> _events = new();
    private readonly ServiceProvider _services;
    private readonly VoiceControlService _voice;
    private readonly WakeWordService _wake;

    public WakeWordServiceTests()
    {
        var services = new ServiceCollection().AddCuebotCore(new AppPaths(_dir)).AddVoiceControl()
            .AddSingleton<IAudioInput>(new FakeMicrophone()).AddSingleton<ISpeechRecognizerEngine>(_engine);
        foreach (var step in _steps.All) services.AddSingleton(step);
        _services = services.BuildServiceProvider();
        var bus = _services.GetRequiredService<EventBus>();
        bus.Subscribe(_events.Enqueue);
        _voice = _services.GetRequiredService<VoiceControlService>();
        _voice.Settings.Engine = "fake";
        _voice.Settings.Wake.Enabled = true;
        _wake = new WakeWordService(_voice, _services.GetRequiredService<VoiceFunctions>(), _replies, _assistant, bus, _services.GetRequiredService<AppLog>());
    }

    private int _id;

    private async Task Say(string text, double confidence = 0.9)
    {
        if (!_voice.IsListening) await _voice.StartListeningAsync();
        _engine.Session!.Hear(text, confidence, id: ++_id);
    }

    private async Task<VoiceExchange> Ask(string text)
    {
        var before = _wake.History.Count;
        await Say(text);
        await Wait.UntilAsync(() => _wake.History.Count > before && _wake.Activity.Length == 0, $"an answer to \"{text}\"");
        return _wake.History[0];
    }

    private Task Action(string name, bool enabled = true) => _services.GetRequiredService<ProfileService>().EditAsync(p => p.Actions.Add(new ActionDefinition
    {
        Name = name, Enabled = enabled, SubActions = [new SubActionDefinition { Type = "test.ran", Parameters = new() { ["name"] = name } }],
    }));

    [Fact]
    public async Task Built_in_functions_do_what_was_asked_and_say_so()
    {
        Assert.Equal(("Recording.", "Start recording"), (await Ask("Hey Cuebot, can you start recording please?")) is var a ? (a.Reply, a.By) : default);
        Assert.Equal("Recording stopped.", (await Ask("Hey Q-Bot, stop recording.")).Reply);
        Assert.Equal("Gaming.", (await Ask("Hey Cuebot, switch to the gaming scene")).Reply);
        Assert.Equal("Muted Mic/Aux.", (await Ask("Hey Cuebot, mute my mic")).Reply);
        Assert.Equal("You have been live for 1 hour and 5 minutes.", (await Ask("Hey Cuebot, how long have I been live?")).Reply);
        Assert.StartsWith("It's ", (await Ask("Hey Cuebot, what's the time?")).Reply);
        Assert.Equal(["obs.recording Start", "obs.recording Stop", "obs.setScene Gaming", "obs.setInputMute Mic/Aux Mute"], _steps.Ran.Where(r => !r.Contains("getOutput")));
        await Wait.UntilAsync(() => _replies.Said.Count == 6, "the answers");
        Assert.Contains("Recording.", _replies.Said);
        Assert.Empty(_assistant.Asked);
        Assert.Equal(6, _events.Count(e => e.Type == VoiceControlEvents.WakeWord));
        Assert.Contains(_events, e => e.Type == VoiceControlEvents.Answer && Equals(e.Args["voiceAnswer"], "Gaming.") && Equals(e.Args["voiceRequest"], "switch to the gaming scene"));
    }

    [Fact]
    public async Task Without_the_wake_word_nothing_happens()
    {
        await Say("start recording");
        await Say("hey everybody, start recording", 0.9);
        await Say("Hey Cuebot, start recording", 0.2);   // not sure enough
        Assert.Empty(_wake.History);
        _voice.Settings.Wake.Enabled = false;
        await Say("Hey Cuebot, start recording");
        Assert.Empty(_wake.History);
        Assert.Empty(_steps.Ran);
        Assert.DoesNotContain(_events, e => e.Type == VoiceControlEvents.WakeWord);
    }

    [Fact]
    public async Task The_wake_word_alone_waits_for_the_next_sentence()
    {
        await Say("Hey Cuebot.");
        await Wait.UntilAsync(() => _replies.Said.Contains("Yes?"), "the reply");
        await Say("yes");   // its own "Yes?" from the speakers
        Assert.Empty(_wake.History);
        Assert.Equal("Recording.", (await Ask("start recording")).Reply);
        await Say("stop recording");   // the request was used up
        Assert.Single(_wake.History);
    }

    [Fact]
    public async Task Listening_for_a_request_needs_no_wake_word()
    {
        await _voice.StartListeningAsync();
        var registry = _services.GetRequiredService<Registry>();
        var listening = _wake.ListenForRequestAsync();
        Assert.Equal("Recording.", (await Ask("start recording")).Reply);
        _ = listening;
        Assert.NotNull(registry.GetSubAction("voiceControl.listenForRequest"));
        _voice.Settings.Wake.Enabled = false;
        await Assert.ThrowsAsync<InvalidOperationException>(() => _wake.ListenForRequestAsync());
    }

    [Fact]
    public async Task Voice_commands_and_actions_come_before_the_assistant()
    {
        _voice.AddCommand("Record", "start recording");
        await Action("Start the countdown");
        await Action("Secret", enabled: false);

        Assert.Equal("voice command Record", (await Ask("Hey Cuebot, start recording")).By);
        Assert.Single(_events, e => e.Type == VoiceControlEvents.Command);
        Assert.Empty(_steps.Ran);   // the built-in function did not run too

        Assert.Equal("Running Start the countdown.", (await Ask("Hey Cuebot, run start the countdown")).Reply);
        Assert.Equal("Running Start the countdown.", (await Ask("Hey Cuebot, start the countdown")).Reply);
        await Wait.UntilAsync(() => _steps.Ran.Count(r => r == "test.ran Start the countdown") == 2, "the action");

        _assistant.Ready = false;
        Assert.Equal("I can't find an action called secret.", (await Ask("Hey Cuebot, run secret")).Reply);
    }

    [Fact]
    public async Task Commands_can_need_the_wake_word()
    {
        _voice.AddCommand("Lights", "lights on");
        await Say("lights on");
        Assert.Single(_events, e => e.Type == VoiceControlEvents.Command);
        _voice.Settings.Wake.RequiredForCommands = true;
        await Say("lights on");
        Assert.Single(_events, e => e.Type == VoiceControlEvents.Command);
        await Say("Hey Cuebot, lights on");
        Assert.Equal(2, _events.Count(e => e.Type == VoiceControlEvents.Command));
    }

    [Fact]
    public async Task Everything_else_is_a_question_for_the_assistant()
    {
        _assistant.Answer = "**Paris** is the capital.";
        var answer = await Ask("Hey Cuebot, what is the capital of France?");
        Assert.Equal(("Paris is the capital.", "the assistant"), (answer.Reply, answer.By));
        Assert.Equal(("what is the capital of France?", false), _assistant.Asked.Single());

        _voice.Settings.Wake.AssistantMayAct = true;
        Assert.Equal("Paris is the capital.", (await Ask("Hey Cuebot, switch to the bathroom")).Reply);   // no such scene: it may know better
        Assert.True(_assistant.Asked.Last().MayAct);

        _assistant.Ready = false;
        Assert.StartsWith("I don't know that one.", (await Ask("Hey Cuebot, what is love?")).Reply);
        _assistant.Ready = true;
        _voice.Settings.Wake.AskAssistant = false;
        Assert.Equal("I can't find a scene called the bathroom.", (await Ask("Hey Cuebot, switch to the bathroom")).Reply);
        Assert.Equal(2, _assistant.Asked.Count);
    }

    [Theory]
    [InlineData("yes", "Starting the stream.", 1)]
    [InlineData("no thanks", "OK, I won't.", 0)]
    public async Task Going_live_asks_first(string said, string reply, int runs)
    {
        await Say("Hey Cuebot, go live");
        await Wait.UntilAsync(() => _wake.IsConfirming && _replies.Said.Contains("Start the stream? Say yes or no."), "the question");
        await Say("Start the stream? Say yes or no.");   // itself, from the speakers
        await Say("chat, what do you think about that");
        Assert.True(_wake.IsConfirming);
        Assert.Empty(_steps.Ran);
        Assert.Equal(reply, (await Ask(said)).Reply);
        Assert.Equal(runs, _steps.Ran.Count);
        Assert.False(_wake.IsConfirming);
    }

    [Fact]
    public async Task The_assistant_asks_aloud_before_something_risky()
    {
        _assistant.Confirms = "Send \"hi\" to chat";
        await Say("Hey Cuebot, say hi in chat");
        await Wait.UntilAsync(() => _replies.Said.Contains("Send \"hi\" to chat? Say yes or no."), "the question");
        Assert.Equal("confirmed True", (await Ask("yes")).Reply);
    }

    [Fact]
    public async Task What_Cuebot_reads_out_cannot_give_orders()
    {
        _replies.Speaking = true;
        await Say("Hey Cuebot, start recording");
        Assert.Empty(_wake.History);
        Assert.Equal("Stop talking", (await Ask("Hey Cuebot, stop talking")).By);
        Assert.Equal(1, _replies.Stops);
        _voice.Settings.Wake.IgnoreWhileSpeaking = false;
        Assert.Equal("Recording.", (await Ask("Hey Cuebot, start recording")).Reply);
    }

    /// <summary>A viewer's message that is read out is no approval, and no request after the wake word alone.</summary>
    [Fact]
    public async Task What_Cuebot_reads_out_cannot_say_yes_or_ask()
    {
        await Say("Hey Cuebot, go live");
        await Wait.UntilAsync(() => _wake.IsConfirming && !_replies.Said.IsEmpty, "the question");
        _replies.Speaking = true;
        await Say("yes");
        await Say("Hey Cuebot, yes");
        Assert.True(_wake.IsConfirming);
        Assert.Equal("OK, I won't.", (await Ask("no")).Reply);
        Assert.Empty(_steps.Ran);

        _replies.Speaking = false;
        await Say("Hey Cuebot.");
        await Wait.UntilAsync(() => _replies.Said.Contains("Yes?"), "the reply");
        _replies.Speaking = true;
        await Say("start recording");
        Assert.Single(_wake.History);
        _replies.Speaking = false;
        Assert.Equal("Recording.", (await Ask("start recording")).Reply);   // the streamer still can
    }

    [Fact]
    public async Task Functions_can_be_turned_off_or_get_other_words()
    {
        _assistant.Ready = false;
        var record = _wake.Functions.All.Single(f => f.Id == "startRecording");
        _wake.SetFunction(record, true, "roll the cameras,  action ");
        Assert.Equal(["roll the cameras", "action"], _wake.PhrasesOf(record));
        Assert.Equal("Recording.", (await Ask("Hey Cuebot, roll the cameras")).Reply);
        Assert.StartsWith("I don't know", (await Ask("Hey Cuebot, start recording")).Reply);
        _wake.SetFunction(record, true, "");
        Assert.Empty(_voice.Settings.Wake.Functions);
        _wake.SetFunction(record, false, "");
        Assert.StartsWith("I don't know", (await Ask("Hey Cuebot, start recording")).Reply);
        Assert.Contains("Hey Cuebot stop recording", _engine.Session!.Options.ExactPhrases);
        Assert.DoesNotContain("Hey Cuebot start recording", _engine.Session.Options.ExactPhrases);
        Assert.Equal("Hey Cuebot", _engine.Session.Options.Phrases[0]);
    }

    [Fact]
    public async Task Problems_are_answered_not_thrown()
    {
        _steps.Fail = "OBS is not connected.";
        Assert.Equal("That did not work. OBS is not connected.", (await Ask("Hey Cuebot, start recording")).Reply);
        _assistant.Fail = "Too many requests.";
        Assert.Equal("That did not work. Too many requests.", (await Ask("Hey Cuebot, who are you")).Reply);
    }

    [Fact]
    public async Task Quiet_settings_are_quiet()
    {
        _voice.Settings.Wake.SpeakWhenDone = false;
        await Ask("Hey Cuebot, start recording");
        await Ask("Hey Cuebot, what day is it?");
        await Wait.UntilAsync(() => _replies.Said.Count == 1, "the answer");
        Assert.StartsWith("It's ", _replies.Said.Single());
        _voice.Settings.Wake.Speak = false;
        await Ask("Hey Cuebot, what day is it?");
        await Task.Delay(50);
        Assert.Single(_replies.Said);
    }

    [Fact]
    public async Task Viewer_counts_of_all_platforms_add_up()
    {
        var bus = _services.GetRequiredService<EventBus>();
        bus.Publish(new BotEvent("kick.viewerCountUpdate", new Dictionary<string, object?> { ["viewerCount"] = 5 }));
        Assert.Equal("You have 17 viewers: 12 on Twitch, 5 on Kick.", (await Ask("Hey Cuebot, how many viewers do I have?")).Reply);
    }

    [Fact]
    public void Settings_survive_the_file()
    {
        var file = Path.Combine(_dir, "wake.json");
        var log = new AppLog();
        using (var settings = new Core.Storage.JsonFile<VoiceControlSettings>(file, log))
        {
            settings.Value.Wake.Phrases = "Computer please";
            settings.Value.Wake.Functions["Time"] = new VoiceFunctionSettings { Enabled = false };
            settings.SaveNow();
        }
        using var again = new Core.Storage.JsonFile<VoiceControlSettings>(file, log);
        again.Value.Wake.Normalize();
        Assert.False(again.Value.Wake.Functions["time"].Enabled);
        Assert.Equal(["Computer please"], again.Value.Wake.PhraseList);
    }

    public async ValueTask DisposeAsync()
    {
        _wake.Dispose();
        await _services.DisposeAsync();
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private sealed class FakeReplies : ISpokenReplies
    {
        private string _last = "";
        public ConcurrentQueue<string> Said { get; } = new();
        public bool Speaking { get; set; }
        public int Stops { get; private set; }

        public Task SpeakAsync(string text, string alias, CancellationToken ct)
        {
            _last = Matching.PhraseText.Normalize(text);
            Said.Enqueue(text);
            return Task.CompletedTask;
        }

        public void Stop() => Stops++;
        public bool SpokeSince(DateTimeOffset since, string except = "") => Speaking;
        public bool IsEcho(string heard) => Matching.PhraseText.Normalize(heard) == _last;
    }

    private sealed class FakeAssistant : IVoiceAssistant
    {
        public bool Ready { get; set; } = true;
        public string Answer { get; set; } = "";
        public string? Confirms { get; set; }
        public string? Fail { get; set; }
        public ConcurrentQueue<(string Question, bool MayAct)> Asked { get; } = new();

        public Task<VoiceAssistantStatus> GetStatusAsync(CancellationToken ct = default) => Task.FromResult(new VoiceAssistantStatus(Ready, Ready ? "Fake" : "No AI is set up yet."));

        public async Task<string> AskAsync(string question, bool mayAct, Func<string, CancellationToken, Task<bool>> confirm, CancellationToken ct = default)
        {
            Asked.Enqueue((question, mayAct));
            if (Fail is not null) throw new InvalidOperationException(Fail);
            return Confirms is null ? Answer : $"confirmed {await confirm(Confirms, ct)}";
        }
    }

    /// <summary>The OBS and Twitch steps the functions use, faked.</summary>
    private sealed class Steps
    {
        public Steps() => All =
        [
            new Step(this, "obs.recording", [new("mode", "Mode")]),
            new Step(this, "obs.streaming", [new("mode", "Mode")]),
            new Step(this, "obs.setScene", [new("scene", "Scene") { Suggestions = () => ["Gaming", "Just Chatting"] }]),
            new Step(this, "obs.setInputMute", [new("input", "Input") { Suggestions = () => ["Desktop Audio", "Mic/Aux"] }, new("state", "State")]),
            new Step(this, "obs.getOutputState", [new("output", "Output")], a => a["obsOutputDuration"] = 3_900_000),
            new Step(this, "twitch.getStreamInfo", [], a => { a["isLive"] = true; a["viewerCount"] = 12; }),
            new Step(this, "test.ran", [new("name", "Name")]),
        ];

        public IReadOnlyList<ISubActionHandler> All { get; }
        public ConcurrentQueue<string> Ran { get; } = new();
        public string? Fail { get; set; }

        private sealed class Step(Steps owner, string type, IReadOnlyList<ParameterDescriptor> parameters, Action<Dictionary<string, object?>>? result = null) : ISubActionHandler
        {
            public string TypeId => type;
            public string Category => "Test";
            public string DisplayName => type;
            public IReadOnlyList<ParameterDescriptor> Parameters => parameters;

            public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues values, CancellationToken ct)
            {
                if (owner.Fail is not null) throw new InvalidOperationException(owner.Fail);
                owner.Ran.Enqueue(string.Join(' ', [type, .. parameters.Select(p => values[p.Key])]));
                result?.Invoke(context.Args);
                return Task.FromResult(SubActionResult.Next);
            }
        }
    }
}
