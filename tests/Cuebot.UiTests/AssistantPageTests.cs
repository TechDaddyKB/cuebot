using System.Runtime.CompilerServices;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Controls;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Assistant;
using Cuebot.App.Views;
using Cuebot.Assistant;
using Cuebot.Core;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.UiTests;

/// <summary>The Assistant page with a scripted AI: picker, API key, a streamed answer, a tool call and an Approve.</summary>
public sealed class AssistantPageTests : IAsyncDisposable
{
    private static readonly string ScreenshotDir =
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"));

    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-assistant-").FullName;
    private readonly ScriptedProvider _ai = new();
    private readonly AppHost _host;

    public AssistantPageTests() =>
        _host = AppHost.Create(new AppPaths(_dataDir), overrides: services => services.AddSingleton<IAssistantProvider>(_ai));

    private const string Done = "Done. **Hello** is gone. Next steps:\n\n1. Open *Actions*\n2. Check the `Raid alert` action\n\n```\n!lurk\n```";

    /// <summary>Answers, calls delete_action on "Hello" (needs approval), then reports what happened.</summary>
    private sealed class ScriptedProvider : IAssistantProvider
    {
        public string Id => "scripted";
        public string Name => "Scripted AI";
        public AssistantProviderKind Kind => AssistantProviderKind.ApiKey;
        public string? LastResult { get; private set; }

        public List<string> Received { get; } = [];

        public Task<AssistantProviderStatus> GetStatusAsync(CancellationToken ct = default) =>
            Task.FromResult(AssistantProviderStatus.Available("ready"));

        public Task<IReadOnlyList<string>> ListModelsAsync(CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<string>>(["scripted-large", "scripted-small"]);

        public IAssistantSession StartSession(AssistantContext context) => new Session(this, context);

        private sealed class Session(ScriptedProvider owner, AssistantContext context) : IAssistantSession
        {
            public async IAsyncEnumerable<AssistantUpdate> SendAsync(string text, [EnumeratorCancellation] CancellationToken ct = default)
            {
                owner.Received.Add(text);
                yield return new AssistantText("Deleting ");
                yield return new AssistantText("it now.");
                yield return new AssistantToolStarted("c1", "delete_action");
                var confirmation = new AssistantConfirmation("delete_action", "Delete the action 'Hello'");
                yield return confirmation;
                var approved = await confirmation.Answer;
                owner.LastResult = approved ? "approved" : "declined";
                if (approved)   // really delete the example action, so the page offers to undo it
                    await context.Tools.CallAsync("delete_action", new System.Text.Json.Nodes.JsonObject { ["action"] = "!hello" },
                        (_, _) => Task.FromResult(true), ct);
                yield return new AssistantToolFinished("c1", "delete_action", Failed: !approved);
                yield return new AssistantText(approved ? Done : "Left it.");
                _ = context;
            }

            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Screenshot(Avalonia.Controls.Window window, string name)
    {
        Pump();
        Directory.CreateDirectory(ScreenshotDir);
        TestApp.SaveFrame(window, Path.Combine(ScreenshotDir, name + ".png"));
    }

    private static void PumpUntil(Func<bool> condition, [CallerArgumentExpression(nameof(condition))] string what = "")
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition() && DateTime.UtcNow < deadline)
        {
            Pump();
            Thread.Sleep(5);
        }
        Assert.True(condition(), what);
    }

    [AvaloniaFact]
    public void Local_model_shows_its_server_and_options_instead_of_a_key()
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        var page = Assert.IsType<AssistantViewModel>(vm.Pages.Single(p => p.Title == "Assistant"));
        vm.SelectedPage = page;
        page.SelectedChoice = page.Choices.Single(c => c.Id == "local");
        PumpUntil(() => page.IsLocal);

        Assert.False(page.UsesApiKey);
        Assert.False(page.IsCli);
        Assert.Equal(32768m, page.ContextLength);
        Assert.False(page.Thinking);
        Assert.False(page.AllTools);
        page.ServerUrl = " http://127.0.0.1:1234 ";
        page.ContextLength = 1000;   // below what Cuebot's tools need
        page.Thinking = true;
        var saved = page.Service.Settings.For("local");
        Assert.Equal("http://127.0.0.1:1234", saved.ServerUrl);
        Assert.Equal(4096, saved.ContextLength);
        Assert.True(saved.Thinking);
        // The card starts folded on a computer where an AI is already signed in; open it like the streamer would.
        CollapsibleCard? Setup() => window.GetVisualDescendants().OfType<CollapsibleCard>().FirstOrDefault(c => c.Name == "AssistantSetup");
        PumpUntil(() => Setup() is not null);
        Setup()!.Choose(true);
        // The fields follow the provider once the page has laid out (slower on CI).
        bool Shown(string name) => window.GetVisualDescendants().OfType<TextBox>().Any(t => t.Name == name && t.IsEffectivelyVisible);
        PumpUntil(() => Shown("AssistantServerUrl"));
        Assert.False(Shown("AssistantApiKey"));
        Screenshot(window, "assistant-local");
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public void Attached_files_go_with_the_message_as_full_paths()
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        var page = Assert.IsType<AssistantViewModel>(vm.Pages.Single(p => p.Title == "Assistant"));
        vm.SelectedPage = page;
        page.SelectedChoice = page.Choices.Single(c => c.Id == "scripted");
        PumpUntil(() => page.ProviderReady);
        Assert.False(page.SendCommand.CanExecute(null));

        var logo = Path.Combine(_dataDir, "Kick Icon (Green).png");
        var clip = Path.Combine(_dataDir, "bonk.mp4");
        page.Attach([logo, clip, logo]);   // the same file twice is attached once
        Pump();
        Assert.Equal(["Kick Icon (Green).png", "bonk.mp4"], page.Attachments.Select(a => a.Name));
        Assert.True(page.SendCommand.CanExecute(null));   // files alone can be sent
        Assert.Contains(window.GetVisualDescendants().OfType<ItemsControl>(), c => c.Name == "AssistantAttachments" && c.IsEffectivelyVisible);
        page.Input = "Make this a VTube Studio throwable";
        Screenshot(window, "assistant-attachments");

        page.RemoveAttachmentCommand.Execute(page.Attachments[1]);
        page.SendCommand.Execute(null);
        PumpUntil(() => _ai.Received.Count == 1);
        Assert.Equal($"Make this a VTube Studio throwable\n\nAttached files:\n- {logo}", _ai.Received[0]);
        Assert.Equal(_ai.Received[0], page.Items[0].Text);
        Assert.Empty(page.Attachments);
        Assert.False(page.HasAttachments);
        PumpUntil(() => page.Items.Any(i => i.AwaitingAnswer));
        page.Items.Single(i => i.AwaitingAnswer).DenyCommand.Execute(null);
        PumpUntil(() => !page.IsBusy);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
    }

    [AvaloniaFact]
    public void Chat_streams_the_answer_and_waits_for_Approve()
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        var page = Assert.IsType<AssistantViewModel>(vm.Pages.Single(p => p.Title == "Assistant"));
        Assert.Contains(vm.NavGroups.Single(g => g.Name == "Home").Pages, p => p == page);
        vm.SelectedPage = page;
        Pump();

        // Picking the provider stores it; the API key field belongs to it, and its models are offered straight away.
        page.SelectedChoice = page.Choices.Single(c => c.Id == "scripted");
        PumpUntil(() => page.ProviderReady);
        Assert.True(page.UsesApiKey);
        PumpUntil(() => page.HasModels);
        Assert.Equal(["scripted-large", "scripted-small"], page.Models);
        page.ApiKey = "  key-123 ";
        Assert.Equal("scripted", page.Service.Settings.Provider);
        Assert.Equal("key-123", page.Service.Settings.For("scripted").ApiKey);

        // Enter in the message box sends.
        var input = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "AssistantInput");
        input.Focus();
        page.Input = "Delete my Hello action";
        window.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        PumpUntil(() => page.Items.Any(i => i.AwaitingAnswer));

        Assert.Equal("Delete my Hello action", page.Items[0].Text);
        Assert.Equal("Deleting it now.", page.Items.Single(i => i.IsAssistant).Text);
        Assert.Equal("running", page.Items.Single(i => i.IsTool).State);
        Assert.True(page.IsBusy);

        // The working strip says the AI is busy, with what it is doing and for how long.
        Assert.Contains(window.GetVisualDescendants().OfType<Border>(), b => b.Name == "AssistantWorking" && b.IsEffectivelyVisible);
        var started = DateTimeOffset.Now;
        page.Clock = () => started.AddSeconds(75);
        Assert.Equal("Waiting for you to Approve or Deny... 1:15", page.BusyText);
        Assert.Equal("…", page.Badge);
        page.Activity = "Using list actions...";
        Assert.Equal("Using list actions... 1:15 - still working; Stop ends it", page.BusyText);
        page.Activity = "Waiting for you to Approve or Deny...";
        page.Clock = () => DateTimeOffset.Now;

        Screenshot(window, "assistant-confirm");
        var approve = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Approve" && b.IsEffectivelyVisible);
        approve.Command!.Execute(null);
        PumpUntil(() => !page.IsBusy);

        Assert.Equal("approved", _ai.LastResult);
        Assert.Equal(("", ""), (page.BusyText, page.Badge));
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<Border>(), b => b.Name == "AssistantWorking" && b.IsEffectivelyVisible);
        Assert.Equal("done", page.Items.Single(i => i.IsTool).State);
        Assert.Equal("Approved", page.Items.Single(i => i.IsConfirmation).State);
        Assert.Equal(Done, page.Items.Last(i => i.IsAssistant).Text);

        // The turn deleted the example action: a card says so and Undo brings it back.
        var changes = Assert.Single(page.Items, i => i.IsChanges);
        Assert.Equal("The assistant deleted the action '!hello'.", changes.Text);
        Assert.Null(_host.Get<Cuebot.Core.Actions.ProfileService>().Snapshot.FindAction("!hello"));
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => b.Name == "AssistantUndo" && b.IsEffectivelyVisible);
        changes.UndoChangesCommand.Execute(null);
        PumpUntil(() => changes.State.Length > 0);
        Assert.NotNull(_host.Get<Cuebot.Core.Actions.ProfileService>().Snapshot.FindAction("!hello"));
        Assert.Contains("brought back the action '!hello'", changes.State);
        Assert.False(changes.CanUndo);
        Screenshot(window, "assistant-done");
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));

        // The conversation is kept: a new page (as after a restart) shows it, with a note that the AI starts fresh.
        var reopened = new AssistantViewModel(page.Service);
        Assert.Equal(page.Items.Select(i => i.Text), reopened.Items.SkipLast(1).Select(i => i.Text));
        Assert.True(reopened.Items[^1].IsNotice);
        Assert.Equal("Approved", reopened.Items.Single(i => i.IsConfirmation).State);
        Assert.False(reopened.Items.Single(i => i.IsConfirmation).AwaitingAnswer);
        Assert.Equal(page.Items.Count, new AssistantViewModel(page.Service).Items.Count - 1);   // the note is not saved

        // Answers render as Markdown.
        Assert.Contains(window.GetVisualDescendants().OfType<Cuebot.App.Controls.MarkdownText>(), m => m.Markdown == Done && m.Children.Count == 4);

        page.NewChatCommand.Execute(null);
        PumpUntil(() => page.IsEmpty);
        Assert.Empty(page.Service.History);
    }

    [AvaloniaFact]
    public void Always_allow_remembers_a_tool_and_the_settings_card_revokes_it()
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        var page = Assert.IsType<AssistantViewModel>(vm.Pages.Single(p => p.Title == "Assistant"));
        vm.SelectedPage = page;
        page.SelectedChoice = page.Choices.Single(c => c.Id == "scripted");
        PumpUntil(() => page.ProviderReady);
        bool Visible<T>(string name) where T : Control => window.GetVisualDescendants().OfType<T>().Any(c => c.Name == name && c.IsEffectivelyVisible);

        // Approvals: a row in the settings card, Ask every time by default. The card folded itself: an AI is set up.
        PumpUntil(() => CardPump.Cards(window).Any(c => c is { CardId: "assistant.setup", IsExpanded: false }));
        window.OpenCards();
        Assert.Equal(AssistantApprovals.Ask, page.SelectedApproval.Value);
        PumpUntil(() => Visible<ComboBox>("AssistantApprovals"));
        Assert.False(page.HasAllowedTools);
        Assert.False(Visible<ItemsControl>("AssistantAllowedTools"));

        // The card offers Always allow for this tool: it approves and remembers it.
        page.Input = "Delete my Hello action";
        page.SendCommand.Execute(null);
        PumpUntil(() => page.Items.Any(i => i.AwaitingAnswer));
        var card = page.Items.Single(i => i.AwaitingAnswer);
        Assert.True(card.CanAlwaysAllow);
        PumpUntil(() => Visible<Button>("AssistantAlwaysAllow"));
        var always = window.GetVisualDescendants().OfType<Button>().Single(b => b.Name == "AssistantAlwaysAllow" && b.IsEffectivelyVisible);
        Assert.Equal("Always allow delete action", always.Content);
        always.Command!.Execute(null);
        PumpUntil(() => !page.IsBusy);
        Assert.Equal("approved", _ai.LastResult);
        Assert.Equal("Approved - allowed without asking from now on", card.State);
        Assert.Equal(["delete_action"], page.Service.Settings.AlwaysAllowedTools);
        Assert.Equal("delete action", Assert.Single(page.AllowedTools).Label);
        PumpUntil(() => Visible<ItemsControl>("AssistantAllowedTools"));
        Assert.True(Visible<Button>("AssistantForgetAll"));

        // Next time: no card, a line says what ran, and the strip never waits for the streamer.
        page.Input = "Delete it again";
        page.SendCommand.Execute(null);
        PumpUntil(() => !page.IsBusy);
        Assert.Single(page.Items, i => i.IsConfirmation);
        Assert.Contains(page.Items, i => i.IsNotice && i.Text == "Allowed without asking: Delete the action 'Hello'");
        Screenshot(window, "assistant-allowed");

        // Revoke: the ✕ forgets that tool, and the list hides when empty.
        var forget = window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "✕" && b.IsEffectivelyVisible
            && b.FindAncestorOfType<ItemsControl>()?.Name == "AssistantAllowedTools");
        forget.Command!.Execute(forget.CommandParameter);
        Pump();
        Assert.Empty(page.Service.Settings.AlwaysAllowedTools);
        Assert.False(page.HasAllowedTools);
        PumpUntil(() => !Visible<ItemsControl>("AssistantAllowedTools"));

        // Allow everything in this chat ends with New chat.
        page.SelectedApproval = page.ApprovalChoices.Single(c => c.Value == AssistantApprovals.ThisChat);
        Assert.Equal(AssistantApprovals.ThisChat, page.Service.Settings.Approvals);
        page.NewChatCommand.Execute(null);
        PumpUntil(() => page.IsEmpty);
        Assert.Equal(AssistantApprovals.Ask, page.SelectedApproval.Value);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, true); } catch (IOException) { }
    }
}
