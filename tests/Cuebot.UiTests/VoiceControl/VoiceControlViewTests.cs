using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Cuebot.App.ViewModels.VoiceControl;
using Cuebot.App.Views.VoiceControl;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Voice;
using Cuebot.Speech;
using Cuebot.VoiceControl;
using Cuebot.VoiceControl.Engines;
using Cuebot.VoiceControl.Models;
using Cuebot.VoiceControl.Wake;
using Cuebot.UiTests.Speech;

namespace Cuebot.UiTests.VoiceControl;

/// <summary>The Voice Control page renders its four tabs without binding errors in both themes (screenshots voice-*.png).</summary>
public sealed class VoiceControlViewTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-ui-voice-").FullName;

    [AvaloniaFact]
    public async Task Shows_commands_settings_and_log_in_both_themes()
    {
        var app = Application.Current!;
        var original = app.RequestedThemeVariant;
        var log = new AppLog();
        using var settings = new JsonFile<VoiceControlSettings>(Path.Combine(_dir, "voicecontrol.json"), log);
        settings.Value.Engine = "ui";
        var engine = new UiEngine();
        await using var voice = new VoiceControlService(settings, [new WhisperEngine(() => settings.Value, new ModelStore(_dir, new HttpClient(), log)), engine],
            new Mic(), new ModelStore(_dir, new HttpClient(), log), new EventBus(log), log);
        try
        {
            TestApp.BindingErrors.Clear();
            voice.AddCommand("Countdown", "start the countdown", CommandLocation.Start);
            voice.Settings.Wake.Enabled = true;
            using var wake = Wake(voice, log);
            var vm = new VoiceControlViewModel(voice, wake);
            var view = new VoiceControlView { DataContext = vm };
            var window = new Window { Content = view, Width = 1100, Height = 900, Background = app.FindResource("CuebotPanel") as Avalonia.Media.IBrush };
            window.Show();
            window.OpenCards();
            vm.Selected = vm.Commands[0];
            await vm.StartCommand.ExecuteAsync(null);
            Assert.True(vm.IsListening);
            engine.Session!.Hear("start the countdown now");
            UiPump.Pump();
            var tabs = view.FindControl<TabControl>("VoiceTabs")!;
            foreach (var (theme, name) in new[] { (ThemeVariant.Dark, "dark"), (ThemeVariant.Light, "light") })
            {
                app.RequestedThemeVariant = theme;
                for (var i = 0; i < 4; i++)
                {
                    tabs.SelectedIndex = i;
                    UiPump.Pump();
                    UiPump.Save(window, $"voice-{i}-{name}");
                }
            }
            await vm.StopCommand.ExecuteAsync(null);
            vm.Engine = vm.Engines[0];
            tabs.SelectedIndex = 2;
            UiPump.Pump();
            UiPump.Save(window, "voice-whisper-light");
            Assert.Single(vm.Log);
            Assert.Contains("Countdown", vm.Log[0].Outcome);
            vm.Selected!.Phrase = "begin";
            Assert.Equal("begin", voice.Commands[0].Phrase);
            Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
            window.Close();
        }
        finally
        {
            app.RequestedThemeVariant = original;
        }
    }

    [AvaloniaFact]
    public async Task The_wake_word_tab_sets_it_up_and_tries_it()
    {
        var log = new AppLog();
        using var settings = new JsonFile<VoiceControlSettings>(Path.Combine(_dir, "voicecontrol.json"), log);
        settings.Value.Engine = "ui";
        var engine = new UiEngine();
        await using var voice = new VoiceControlService(settings, [engine], new Mic(), new ModelStore(_dir, new HttpClient(), log), new EventBus(log), log);
        var assistant = new Assistant();
        using var wake = Wake(voice, log, assistant);
        var vm = new VoiceControlViewModel(voice, wake);
        var view = new VoiceControlView { DataContext = vm };
        var window = new Window { Content = view, Width = 1100, Height = 1200 };
        window.Show();
        window.OpenCards();
        UiPump.Pump();
        T Find<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

        Assert.Equal("Off", vm.Wake.CardStatus);
        Find<ToggleSwitch>("WakeEnabled").IsChecked = true;   // also starts listening
        await UntilAsync(() => vm.IsListening);
        Assert.Equal("Ready. Say \"Hey Cuebot, what time is it?\"", Find<TextBlock>("WakeSetupHint").Text);
        Assert.Equal("Test AI answers.", Find<TextBlock>("WakeAssistantStatus").Text);

        // Spoken: the built-in functions answer.
        engine.Session!.Hear("Hey Cuebot, what time is it?");
        await UntilAsync(() => vm.Wake.History.Count == 1);
        Assert.Equal("Tell the time", vm.Wake.History[0].By);

        // Typed: a question goes to the assistant, and a risky thing waits for the Yes button.
        vm.Wake.AssistantMayAct = true;
        vm.Wake.TryText = "who is the best viewer";
        var asked = vm.Wake.TryCommand.ExecuteAsync(null);
        await UntilAsync(() => vm.Wake.IsConfirming);
        Assert.Contains("Send a chat message?", Find<TextBlock>("WakeActivity").Text);
        vm.Wake.YesCommand.Execute(null);
        await asked;
        await UntilAsync(() => vm.Wake.History.Count == 2);
        Assert.Equal(("Night Owl. Approved.", "the assistant"), (vm.Wake.History[0].Reply, vm.Wake.History[0].By));

        // Turned off, the function is gone and the assistant gets the question; its words can be changed.
        var time = vm.Wake.Functions[0];
        var words = time.Phrases;
        time.Phrases = "tell me the hour";
        Assert.Equal("tell me the hour", settings.Value.Wake.Functions["time"].Phrases);
        time.Phrases = "";
        Assert.Equal(words, time.Phrases);
        Assert.Empty(settings.Value.Wake.Functions);
        time.Enabled = false;
        Assert.False(settings.Value.Wake.Functions["time"].Enabled);
        Assert.StartsWith($"{vm.Wake.Functions.Count - 1} of ", vm.Wake.FunctionsStatus);
        window.Close();
    }

    private static WakeWordService Wake(VoiceControlService voice, AppLog log, IVoiceAssistant? assistant = null)
    {
        voice.Settings.Wake.Speak = false;
        var bus = new EventBus(log);
        var registry = new Registry([], [], []);
        var engine = new ActionEngine(bus, new ProfileService(null, log), registry, new GlobalVariables(null, log), log);
        return new WakeWordService(voice, new VoiceFunctions(engine, registry, bus), new Silent(), assistant, bus, log);
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var i = 0; i < 400 && !condition(); i++)
        {
            await Task.Delay(25);
            UiPump.Pump();
        }
        Assert.True(condition());
    }

    private sealed class Silent : ISpokenReplies
    {
        public Task SpeakAsync(string text, string alias, CancellationToken ct) => Task.CompletedTask;
        public void Stop() { }
        public bool SpokeSince(DateTimeOffset since, string except = "") => false;
        public bool IsEcho(string heard) => false;
    }

    private sealed class Assistant : IVoiceAssistant
    {
        public Task<VoiceAssistantStatus> GetStatusAsync(CancellationToken ct = default) => Task.FromResult(new VoiceAssistantStatus(true, "Test AI"));
        public async Task<string> AskAsync(string question, bool mayAct, Func<string, CancellationToken, Task<bool>> confirm, CancellationToken ct = default) =>
            "Night Owl. " + (mayAct && await confirm("Send a chat message", ct) ? "Approved." : "Declined.");
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private sealed class Mic : IAudioInput
    {
        public IReadOnlyList<AudioDevice> GetInputDevices() => [new("Mic", "Mic", true)];
        public IDisposable MonitorLevel(string? deviceId, Action<double> onLevelDb) => throw new NotSupportedException();
        public IAudioInputStream? CaptureSamples(string? deviceId, CaptureCallback onSamples) => new Stream();
        private sealed class Stream : IAudioInputStream { public int SampleRate => 16000; public void Dispose() { } }
    }

    private sealed class UiEngine : ISpeechRecognizerEngine
    {
        public string Id => "ui";
        public string DisplayName => "UI test engine";
        public bool IsAvailable => true;
        public string? UnavailableReason => null;
        public bool NeedsModel => false;
        public UiSession? Session { get; private set; }
        public IReadOnlyList<string> GetLocales() => ["en-US"];
        public Task<IRecognitionSession> StartAsync(RecognitionOptions options, CancellationToken ct) => Task.FromResult<IRecognitionSession>(Session = new UiSession());
    }

    private sealed class UiSession : IRecognitionSession
    {
        public int SampleRate => 16000;
        public string Description => "UI test engine";
        public event Action<RecognitionResult>? Recognized;
        public event Action<Exception>? Failed { add { } remove { } }
        public void Accept(ReadOnlySpan<float> samples) { }
        public void UpdateOptions(RecognitionOptions options) { }
        public void Hear(string text) => Recognized?.Invoke(new RecognitionResult(1, text, 0.9, true));
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
