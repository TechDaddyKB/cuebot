using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Overlays;
using Cuebot.UiTests.Chat;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.UiTests;

/// <summary>
/// The first thing somebody new wants from a page, done with the mouse and the keyboard only, in a large and in the
/// smallest window. What was made is then used for real: chat arrives, a timer goes off, and Cuebot has to answer.
/// </summary>
public sealed class FirstStepsTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-first-").FullName;
    private readonly FakeSender _chat = new("Twitch");
    private readonly AppHost _host;

    public FirstStepsTests() => _host = AppHost.Create(new AppPaths(_dataDir), overrides: s => s.AddSingleton<IChatSender>(_chat));

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }

    private (MainWindow Window, MainWindowViewModel ViewModel) Open(string page, double width, double height)
    {
        TestApp.BindingErrors.Clear();
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        CardPump.Pump();
        vm.SelectedPage = vm.Pages.Single(p => p.Title == page);
        CardPump.Pump();
        return (window, vm);
    }

    private static T Named<T>(Window window, string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static Button Button(Window window, string text) => window.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && Equals(b.Content, text));

    private static void Click(Window window, Control control)
    {
        Assert.True(control.IsEffectivelyVisible && control.IsEffectivelyEnabled, $"{control} cannot be clicked");
        control.BringIntoView();
        CardPump.Pump();
        var at = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        var hit = window.InputHitTest(at) as Visual;
        Assert.True(hit is not null && (hit == control || control.IsVisualAncestorOf(hit)), $"{control} is covered by {hit} at {at}");
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        CardPump.Pump();
    }

    private static void Type(Window window, Control box, string text)
    {
        Click(window, box);
        window.KeyTextInput(text);
        CardPump.Pump();
    }

    private static async Task Until(Func<bool> done)
    {
        var end = DateTime.UtcNow.AddSeconds(10);
        while (!done() && DateTime.UtcNow < end)
        {
            CardPump.Pump();
            await Task.Delay(10);
        }
        Assert.True(done());
    }

    /// <summary>What answers chat and runs actions; the rest of Cuebot (servers, sign-ins) stays off in a test.</summary>
    private void Listen()
    {
        _host.Get<TimerService>();   // brings the command service and what answers commands with it, as when Cuebot starts
        _host.Get<ActionEngine>().Start();
    }

    private static string Shot(string name)
    {
        var folder = Environment.GetEnvironmentVariable("CUEBOT_UX_SHOTS") is { Length: > 0 } root ? root : Path.Combine(Path.GetTempPath(), "cuebot-ui-frames");
        Directory.CreateDirectory(folder);
        return Path.Combine(folder, name + ".png");
    }

    private void Say(string text) => _host.Get<EventBus>().Publish(new BotEvent(ChatHub.MessageEvent, new Dictionary<string, object?>
    {
        ["platform"] = "Twitch", ["message"] = text, ["user"] = "Ann", ["userName"] = "ann", ["displayName"] = "Ann", ["userId"] = "7", ["messageId"] = Guid.NewGuid().ToString(),
    }));

    [AvaloniaTheory]
    [InlineData(1360, 860)]
    [InlineData(960, 600)]
    public async Task A_word_and_an_answer_make_a_command_that_answers(double width, double height)
    {
        var (window, vm) = Open("Chat Commands", width, height);
        var make = Named<Button>(window, "MakeReplyButton");
        Assert.False(make.IsEffectivelyEnabled);
        Type(window, Named<TextBox>(window, "ReplyWordBox"), "discord");   // without the !
        Type(window, Named<TextBox>(window, "ReplyTextBox"), "Join us, %user%!");
        TestApp.SaveFrame(window, Shot($"first-command-{width}"));
        Click(window, make);

        var command = Assert.Single(_host.Get<CommandStore>().Snapshot);
        Assert.Equal((true, "!discord", "Join us, %user%!"), (command.Enabled, Assert.Single(command.Commands), command.Reply));
        Assert.True(((CommandsViewModel)vm.SelectedPage).HasSelection);   // everything else about it can be set now
        Listen();
        Say("!discord");
        await Until(() => _chat.Sent.Count > 0);
        Assert.Equal("Join us, Ann!", Assert.Single(_chat.Sent));
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public void A_word_that_is_taken_or_is_two_words_is_explained_and_makes_nothing()
    {
        var (window, vm) = Open("Chat Commands", 1360, 860);
        var page = (CommandsViewModel)vm.SelectedPage;
        page.ReplyWord = "!two words";
        page.ReplyText = "Hi";
        Click(window, Named<Button>(window, "MakeReplyButton"));
        Assert.Contains("one word", page.ReplyError);
        page.ReplyWord = "!hi";
        Click(window, Named<Button>(window, "MakeReplyButton"));
        Assert.Equal("", page.ReplyError);
        page.ShowTemplatesCommand.Execute(null);
        CardPump.Pump();
        page.ReplyWord = "HI";
        page.ReplyText = "Again";
        Click(window, Named<Button>(window, "MakeReplyButton"));
        Assert.Contains("already have", page.ReplyError);
        Assert.Equal("Again", page.ReplyText);   // nothing typed is lost
        Assert.Equal("Hi", Assert.Single(_host.Get<CommandStore>().Snapshot).Reply);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(1360, 860)]
    [InlineData(960, 600)]
    public async Task A_message_and_some_minutes_make_a_reminder_that_posts(double width, double height)
    {
        var (window, vm) = Open("Timers", width, height);
        var page = (TimersViewModel)vm.SelectedPage;
        Type(window, Named<TextBox>(window, "ReminderBox"), "Remember to drink water");
        page.ReminderMinutes = 20;
        TestApp.SaveFrame(window, Shot($"first-reminder-{width}"));
        Click(window, Named<Button>(window, "MakeReminderButton"));

        var profile = _host.Get<ProfileService>();
        var timer = Assert.Single(profile.Profile.Timers);
        Assert.Equal((1200, true, true, 1), (timer.IntervalSeconds, timer.Enabled, timer.OnlyWhileLive, timer.MinChatLines));
        Assert.Same(timer, Assert.Single(page.Timers).Definition);
        Assert.Contains(timer.Name, page.ReminderMade);

        // A second one is its own timer with its own action.
        page.ReminderText = "Follow for more";
        Click(window, Named<Button>(window, "MakeReminderButton"));
        Assert.Equal(2, profile.Profile.Timers.Select(t => t.Name).Distinct().Count());

        Listen();
        _host.Get<EventBus>().Publish(new BotEvent(TimerService.EventType, new Dictionary<string, object?> { ["timerName"] = timer.Name }));
        await Until(() => _chat.Sent.Count > 0);
        Assert.Equal("Remember to drink water", Assert.Single(_chat.Sent));
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData("Chat on stream", 1)]
    [InlineData("Alerts for follows, subs and tips", 1)]
    [InlineData("Both", 2)]
    public void One_click_makes_the_first_overlay(string choice, int layers)
    {
        var (window, vm) = Open(OverlaysViewModel.PageTitle, 960, 600);
        TestApp.SaveFrame(window, Shot("first-overlay"));
        Click(window, Button(window, choice));
        var overlay = Assert.Single(_host.Get<OverlayStore>().All());
        Assert.Equal(layers, overlay.Layers.Count);
        Assert.False(Named<Border>(window, "FirstOverlay").IsEffectivelyVisible);
        Assert.Contains("OBS", ((OverlaysViewModel)vm.SelectedPage).Status);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public void Reading_chat_aloud_is_one_switch_and_its_settings_one_click()
    {
        var (window, vm) = Open(SpeechViewModel.PageTitle, 960, 600);
        var speech = (SpeechViewModel)vm.SelectedPage;
        Assert.False(speech.Chat.SpeakChatEnabled);
        var row = Named<Border>(window, "ReadChat");
        Click(window, row.GetVisualDescendants().OfType<ToggleSwitch>().Single());
        Assert.True(speech.Chat.SpeakChatEnabled);
        Click(window, Button(window, "Whose messages, and how"));
        Assert.Equal("Chat & commands", speech.SubPageTitle);
        Assert.True(CardPump.Card(window, "speech.read-chat") is { IsExpanded: true, IsEffectivelyVisible: true });
        window.Close();
    }

    [AvaloniaFact]
    public void A_new_streamer_sees_no_errors_on_the_Dashboard()
    {
        var (window, vm) = Open("Dashboard", 1360, 860);
        Assert.Equal("", vm.Dashboard.Readiness.Problem);
        Assert.False(CardPump.Card(window, "dashboard.readiness").IsExpanded);
        Assert.True(CardPump.Card(window, "dashboard.setup").IsExpanded);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text is "Blocked" or "Not working");
        window.Close();
    }
}
