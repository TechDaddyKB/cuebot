using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Headless;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Controls;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.History;
using Cuebot.App.ViewModels.Home;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays;
using Cuebot.Server;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.UiTests;

/// <summary>F2, F5, U5 and F7 of the review follow-up: the Dashboard's first run, readiness, events and pins, and the command templates.</summary>
public sealed class DashboardTests : IAsyncDisposable
{
    /// <summary>A connection the tests drive; it counts what is asked of it.</summary>
    private sealed class Fake(string name, bool setUp = true) : IConnectable
    {
        public string Name => name;
        public ConnectionState State { get; private set; } = ConnectionState.Disconnected;
        public bool IsSetUp { get; set; } = setUp;
        public string StatusMessage { get; private set; } = "Not connected";
        public event Action? StatusChanged;
        public int Connects { get; private set; }
        public string? Refuses { get; set; }

        public void Set(ConnectionState state, string message = "")
        {
            State = state;
            StatusMessage = message;
            StatusChanged?.Invoke();
        }

        public Task ConnectAsync(CancellationToken ct = default)
        {
            Connects++;
            if (Refuses is { } reason)
            {
                Set(ConnectionState.Error, reason);
                throw new InvalidOperationException("secret-token-123 was refused");
            }
            Set(ConnectionState.Connected);
            return Task.CompletedTask;
        }

        public Task DisconnectAsync()
        {
            Set(ConnectionState.Disconnected);
            return Task.CompletedTask;
        }
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 11, 29, 20, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class FakeClipboard : Cuebot.Core.Desktop.Clipboard.IClipboardService
    {
        public string Text { get; private set; } = "";
        public bool IsAvailable => true;
        public Task SetTextAsync(string text, CancellationToken ct = default)
        {
            Text = text;
            return Task.CompletedTask;
        }
        public Task<string?> GetTextAsync(CancellationToken ct = default) => Task.FromResult<string?>(Text);
    }

    private sealed class Sender : IChatSender
    {
        public int Sent { get; private set; }
        public string Platform => "Twitch";
        public bool CanSend => true;
        public Task SendAsync(string text, CancellationToken ct = default)
        {
            Sent++;
            return Task.CompletedTask;
        }
    }

    private readonly List<string> _folders = [];
    private readonly List<AppHost> _hosts = [];
    private readonly FakeClipboard _clipboard = new();

    private string Folder()
    {
        var folder = Directory.CreateTempSubdirectory("cuebot-ui-dash-").FullName;
        _folders.Add(folder);
        return folder;
    }

    /// <param name="fakes">These replace every real connection.</param>
    private AppHost Host(string? folder = null, Fake[]? fakes = null, Action<IServiceCollection>? more = null)
    {
        var host = AppHost.Create(new AppPaths(folder ?? Folder()), overrides: s =>
        {
            s.AddSingleton<Cuebot.Core.Desktop.Clipboard.IClipboardService>(_clipboard);
            if (fakes is not null)
            {
                foreach (var real in s.Where(d => d.ServiceType == typeof(IConnectionStatus)).ToList()) s.Remove(real);
                foreach (var fake in fakes) s.AddSingleton<IConnectionStatus>(fake);
            }
            more?.Invoke(s);
        });
        _hosts.Add(host);
        return host;
    }

    private static (MainWindow Window, MainWindowViewModel ViewModel) Open(AppHost host, int width = 1360, int height = 860)
    {
        TestApp.BindingErrors.Clear();
        var vm = new MainWindowViewModel(host);
        var window = new MainWindow { DataContext = vm, Width = width, Height = height };
        window.Show();
        CardPump.Pump();
        return (window, vm);
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10);
            CardPump.Pump();
        }
        Assert.True(condition());
    }

    private static T Named<T>(Avalonia.Visual root, string name) where T : Control =>
        root.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Click(Button button)
    {
        Assert.True(button.IsEffectivelyVisible && button.IsEffectivelyEnabled, $"{button.Name} cannot be clicked");
        button.Focus();
        TopLevel.GetTopLevel(button)!.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        TopLevel.GetTopLevel(button)!.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        CardPump.Pump();
    }

    public async ValueTask DisposeAsync()
    {
        foreach (var host in _hosts) await host.DisposeAsync();
        CardPump.Pump();
        foreach (var folder in _folders)
        {
            try { Directory.Delete(folder, recursive: true); } catch (IOException) { }
        }
    }

    // ---- F2: first run ----

    [AvaloniaFact]
    public async Task A_fresh_profile_previews_its_first_reply_in_one_flow_with_the_keyboard_and_nothing_is_sent()
    {
        var sender = new Sender();
        var host = Host(fakes: [new("Twitch", false), new("OBS", false)], more: s => s.AddSingleton<IChatSender>(sender));
        var (window, vm) = Open(host);
        var setup = vm.Dashboard.Setup!;
        Assert.True(setup.IsShown);
        Assert.Equal("0 of 4 done", setup.Progress);
        Assert.Equal(["Sign in to a platform", "Make your first command", "Connect OBS (optional)", "Add an overlay to OBS"], setup.Steps.Select(s => s.Title));
        Assert.All(setup.Steps, s => Assert.Equal("To do", s.StateText));

        Named<TextBox>(window, "StarterMessage").Text = "Welcome, %user%!";
        CardPump.Pump();
        Assert.Equal("Welcome, CozyCass!", Assert.Single(setup.First.Preview).Text);
        Assert.Contains(Named<ItemsControl>(window, "StarterPreview").GetVisualDescendants().OfType<TextBlock>(), t => t.Text == "Welcome, CozyCass!");

        Click(Named<Button>(window, "MakeCommandButton"));
        await Until(() => setup.First.IsMade);
        var command = Assert.Single(host.Get<CommandStore>().Snapshot);
        Assert.False(command.Enabled);
        Assert.False(host.Get<ProfileService>().Snapshot.FindAction(CommandStarters.Hello.ActionId)!.Enabled);
        Assert.Equal(SetupStepState.ToDo, setup.CommandStep.State);
        Assert.Contains("off", setup.CommandStep.Detail);
        Cuebot.UiTests.Speech.UiPump.Save(window, "dashboard-first-run");

        Click(Named<Button>(window, "TurnOnCommandButton"));
        await Until(() => setup.First.IsOn);
        Assert.Equal(SetupStepState.Done, setup.CommandStep.State);
        Assert.True(host.Get<CommandStore>().Snapshot[0].Enabled);
        Assert.Equal(0, sender.Sent);
        Assert.Empty(host.Get<ActionEngine>().History.Entries);
        Assert.Single(host.Get<CommandStore>().Snapshot);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public void The_problems_count_opens_the_log_on_the_Dashboard()
    {
        var (window, vm) = Open(Host());
        vm.SelectedPage = vm.Support;
        vm.Status.OpenProblemsCommand.Execute(null);
        CardPump.Pump();
        Assert.Same(vm.Dashboard, vm.SelectedPage);
        Assert.Equal(DashboardViewModel.LogTab, vm.Dashboard.ActivityTab);
        var tabs = Named<TabControl>(window, "Activity");
        Assert.Equal("Log", ((TabItem)tabs.SelectedItem!).Header);
        window.Close();
        Assert.Empty(TestApp.BindingErrors.Errors);
    }

    [AvaloniaFact]
    public async Task Steps_open_their_own_pages_and_cards_and_show_who_signed_in()
    {
        var twitch = new Fake("Twitch", false);
        var host = Host(fakes: [twitch, new("OBS", false)]);
        host.Get<Cuebot.Twitch.TwitchService>().Settings.Login = "TechDaddyKB";
        var (window, vm) = Open(host);
        var setup = vm.Dashboard.Setup!;
        setup.SignInCommand.Execute(null);
        Assert.Equal("Twitch", vm.SelectedPage.Title);
        setup.Platform = "Kick";
        setup.SignInCommand.Execute(null);
        Assert.Equal("Kick", vm.SelectedPage.Title);
        setup.SetUpObsCommand.Execute(null);
        Assert.Equal("OBS & Stream Apps", vm.SelectedPage.Title);
        setup.ImportActionsCommand.Execute(null);
        Assert.Equal("Import / Export", vm.SelectedPage.Title);
        setup.OpenOverlaysCommand.Execute(null);
        Assert.Equal(OverlaysViewModel.PageTitle, vm.SelectedPage.Title);
        foreach (var platform in setup.Platforms) Assert.True(vm.ShowCard(StreamChecks.CardOf(platform)), platform);
        await setup.First.UseCommand.ExecuteAsync(null);
        setup.First.ShowCommandCommand.Execute(null);
        Assert.Equal(CommandStarters.Hello.CommandId, vm.Pages.OfType<CommandsViewModel>().Single().Editor!.Id);
        setup.First.ShowActionCommand.Execute(null);
        Assert.Equal("Actions", vm.SelectedPage.Title);

        vm.SelectedPage = vm.Dashboard;
        twitch.IsSetUp = true;
        twitch.Set(ConnectionState.Connected);
        CardPump.Pump();
        Assert.Equal(SetupStepState.Done, setup.PlatformStep.State);
        Assert.Equal("Signed in to Twitch as TechDaddyKB", setup.PlatformStep.Detail);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Skipping_OBS_does_not_hold_up_a_chat_only_profile_and_it_is_remembered()
    {
        var folder = Folder();
        var twitch = new Fake("Twitch", false);
        var host = Host(folder, [twitch, new("OBS", false)]);
        var (window, vm) = Open(host);
        var setup = vm.Dashboard.Setup!;
        setup.SkipObsCommand.Execute("skip");
        setup.SkipOverlayCommand.Execute("skip");
        Assert.Equal("Skipped", setup.ObsStep.StateText);
        twitch.IsSetUp = true;
        twitch.Set(ConnectionState.Connected);
        CardPump.Pump();
        await setup.First.UseCommand.ExecuteAsync(null);
        await setup.First.EnableCommand.ExecuteAsync(null);
        Assert.True(setup.IsFinished);
        Assert.DoesNotContain(vm.Dashboard.Readiness.Rows, r => r.Id == "obs");
        window.Close();
        await host.DisposeAsync();

        var again = new DashboardMemory(Host(folder, [twitch, new("OBS", false)]).Get<Cuebot.Core.Storage.JsonFile<DashboardSettings>>());
        Assert.True(again.Settings.Setup.SkipObs);
        Assert.True(again.Settings.Setup.Shown);
        setup.SkipObsCommand.Execute("undo");
        Assert.Equal("To do", setup.ObsStep.StateText);
    }

    [AvaloniaFact]
    public async Task Coming_back_makes_nothing_twice()
    {
        var folder = Folder();
        var host = Host(folder, [new("Twitch", false)]);
        var (window, vm) = Open(host);
        var setup = vm.Dashboard.Setup!;
        await setup.First.UseCommand.ExecuteAsync(null);
        await setup.First.UseCommand.ExecuteAsync(null);
        setup.MakeOverlay();
        setup.MakeOverlay();
        window.Close();
        await host.DisposeAsync();

        var second = Host(folder, [new("Twitch", false)]);
        var (window2, vm2) = Open(second);
        Assert.True(vm2.Dashboard.Setup!.IsShown);   // resumable
        Assert.True(vm2.Dashboard.Setup.First.IsMade);
        await vm2.Dashboard.Setup.First.UseCommand.ExecuteAsync(null);
        vm2.Dashboard.Setup.MakeOverlay();
        Assert.Single(second.Get<CommandStore>().Snapshot);
        Assert.Single(second.Get<ProfileService>().Snapshot.Actions, a => a.Group == CommandStarters.Group);
        Assert.Single(second.Get<OverlayStore>().All());
        window2.Close();
    }

    [AvaloniaFact]
    public async Task A_profile_that_already_works_sees_the_checklist_only_when_asked()
    {
        var folder = Folder();
        var host = Host(folder, [new("Twitch", false)]);
        host.Get<CommandStore>().Save(new CommandDefinition { Name = "Mine", Commands = ["!mine"] });   // as an older Cuebot left it
        var (window, vm) = Open(host);
        Assert.False(vm.Dashboard.Setup!.IsShown);
        Assert.False(CardPump.Card(window, "dashboard.setup").IsEffectivelyVisible);
        Click(Named<Button>(window, "ShowSetup"));
        Assert.True(CardPump.Card(window, "dashboard.setup").IsEffectivelyVisible);
        Click(Named<Button>(window, "HideSetup"));
        Assert.False(vm.Dashboard.Setup.IsShown);
        window.Close();
        await host.DisposeAsync();

        // Signed in, but nothing else: it works too.
        var signedIn = Host(null, [new("Twitch")]);
        var (window2, vm2) = Open(signedIn);
        Assert.False(vm2.Dashboard.Setup!.IsShown);
        window2.Close();
    }

    [AvaloniaFact]
    public async Task The_overlay_step_makes_one_copies_its_link_and_is_done_when_its_page_connects()
    {
        var host = Host(fakes: [new("Twitch", false)]);
        var servers = host.Get<ServerManager>();
        servers.Settings.Overlays.Port = 0;
        servers.Settings.Overlays.WidgetPort = 0;
        var (window, vm) = Open(host);
        var setup = vm.Dashboard.Setup!;
        await setup.DoOverlayCommand.ExecuteAsync(null);
        var overlay = Assert.Single(host.Get<OverlayStore>().All());
        Assert.NotEmpty(overlay.Layers);
        Assert.Equal("Not working", setup.OverlayStep.StateText);   // the server is not running
        Assert.Equal("Start overlay server", setup.OverlayLabel);
        await setup.DoOverlayCommand.ExecuteAsync(null);
        Assert.Equal("To do", setup.OverlayStep.StateText);
        await setup.DoOverlayCommand.ExecuteAsync(null);
        Assert.Equal(servers.OverlayUrl(overlay), _clipboard.Text);
        Assert.DoesNotContain(overlay.Token, setup.OverlayStatus);

        var check = vm.Dashboard.Readiness.Rows.Single(r => r.Id.StartsWith("overlay."));
        Assert.Equal("Not checked yet", check.StateText);
        using var page = new System.Net.WebSockets.ClientWebSocket();
        await page.ConnectAsync(new Uri(servers.OverlayUrl(overlay).Replace("http://", "ws://").Replace("?token", "/ws?token")), CancellationToken.None);
        await Until(() => check.IsPassing && setup.OverlayStep.IsDone);
        page.Abort();
        await Until(() => check.IsStale);
        Assert.Contains("is not now", check.Detail);
        Assert.Equal("Copy link", check.FixLabel);
        window.Close();
    }

    [AvaloniaFact]
    public void Screen_readers_hear_completion_and_why_a_step_is_blocked()
    {
        var obs = new Fake("OBS");
        var host = Host(fakes: [new("Twitch", false), obs]);
        host.Get<Cuebot.Core.Storage.JsonFile<DashboardSettings>>().Value.Setup.Shown = true;
        var (window, vm) = Open(host);
        obs.Set(ConnectionState.Error, "The password is wrong.");
        CardPump.Pump();
        Assert.Equal("Step 3, Connect OBS (optional), not working. The password is wrong.", vm.Dashboard.Setup!.ObsStep.AccessibleName);
        var names = window.GetVisualDescendants().OfType<Border>().Where(t => t.IsEffectivelyVisible)
            .Select(t => ControlAutomationPeer.CreatePeerForElement(t)).Where(p => p.IsContentElement()).Select(p => p.GetName()).ToList();
        Assert.Contains("Step 3, Connect OBS (optional), not working. The password is wrong.", names);
        Assert.Contains(names, n => n!.StartsWith("Step 1, Sign in to a platform, to do."));
        Assert.Contains(names, n => n!.StartsWith("OBS: Not working. The password is wrong."));
        obs.Set(ConnectionState.Connected);
        CardPump.Pump();
        Assert.Equal("Step 3, Connect OBS (optional), done. Connected.", vm.Dashboard.Setup.ObsStep.AccessibleName);
        window.Close();
    }

    // ---- F5: readiness ----

    private static (ReadinessViewModel Panel, StreamChecks Checks, EventBus Bus, List<int> Asked) Panel(Clock clock, Func<Task<string?>> obs, params Fake[] fakes)
    {
        var bus = new EventBus(new AppLog());
        var asked = new List<int>();
        var connections = fakes.Select(f => new ConnectionStatusViewModel(f)).ToArray();
        var checks = new StreamChecks(connections, bus, _ =>
        {
            asked.Add(1);
            return obs();
        }, time: clock);
        var panel = new ReadinessViewModel(new DashboardMemory(), checks.All, checks.AskObsAsync, clock);
        foreach (var c in connections)
            c.Changed += () =>
            {
                checks.ConnectionsChanged();
                panel.Update();
            };
        checks.Changed += panel.Update;
        return (panel, checks, bus, asked);
    }

    private static void Message(EventBus bus, string platform, bool test = false) => bus.Publish(new BotEvent(ChatHub.MessageEvent, new Dictionary<string, object?>
    {
        ["platform"] = platform, ["user"] = "Ann", ["message"] = "hi", ["messageId"] = Guid.NewGuid().ToString(),
        [ChatHub.PlatformArgsKey] = new Dictionary<string, object?> { ["isTest"] = test },
    }));

    [AvaloniaFact]
    public async Task Disconnecting_OBS_says_what_it_blocks_offers_one_way_back_and_is_checked_again_after_the_reconnect()
    {
        var clock = new Clock();
        var obs = new Fake("OBS");
        obs.Set(ConnectionState.Connected);
        var (panel, _, _, asked) = Panel(clock, () => Task.FromResult<string?>("BRB"), obs, new Fake("Twitch"));
        await Until(() => panel.Rows.Single(r => r.Id == "obs").IsPassing);
        var row = panel.Rows.Single(r => r.Id == "obs");
        Assert.Contains("BRB", row.Detail);
        Assert.Equal("Checked just now.", row.Checked);
        var order = panel.Rows.ToList();
        Assert.Equal(["chat.twitch", "obs"], order.Select(r => r.Id));

        clock.Now += TimeSpan.FromMinutes(2);
        obs.Set(ConnectionState.Disconnected);
        CardPump.Pump();
        Assert.True(row.IsBlocked);
        Assert.Contains("Scene switching", row.Detail);
        Assert.Equal("Checked 2 min ago.", row.Checked);
        Assert.Equal("Reconnect", row.FixLabel);
        Assert.Contains("OBS", panel.Problem);
        Assert.Equal(order, panel.Rows);

        await row.FixCommand.ExecuteAsync(null);
        await Until(() => row.IsPassing);
        Assert.Equal(1, obs.Connects);
        Assert.Equal(2, asked.Count);   // once for each connection, never in between
        Assert.Equal(order, panel.Rows);
        Assert.False(row.HasFix);
    }

    [AvaloniaFact]
    public async Task OBS_that_does_not_answer_is_blocked_and_an_old_answer_is_stale()
    {
        var clock = new Clock();
        var obs = new Fake("OBS");
        var answer = new TaskCompletionSource<string?>();
        Func<Task<string?>> ask = () => answer.Task;
        var (panel, checks, _, asked) = Panel(clock, () => ask(), obs);
        obs.Set(ConnectionState.Connected);
        CardPump.Pump();
        var row = panel.Rows.Single(r => r.Id == "obs");
        Assert.Equal("Not checked yet", row.StateText);
        Assert.Equal("Never checked.", row.Checked);
        await panel.RefreshCommand.ExecuteAsync(null);   // waits for the question already asked; it times out
        Assert.Single(asked);
        Assert.True(row.IsBlocked);
        Assert.Contains("No reply within 5 seconds", row.Detail);
        Assert.Equal("Check again", row.FixLabel);

        ask = () => Task.FromResult<string?>("Live");
        await row.FixCommand.ExecuteAsync(null);
        CardPump.Pump();
        Assert.True(row.IsPassing);
        clock.Now += StreamChecks.ObsStale + TimeSpan.FromSeconds(1);
        panel.Update();
        Assert.True(row.IsStale);

        // An answer to a question from before a drop is not about the session after it.
        var late = new TaskCompletionSource<string?>();
        ask = () => late.Task;
        var question = checks.AskObsAsync();
        obs.Set(ConnectionState.Disconnected);
        late.SetResult("Old scene");
        await question;
        CardPump.Pump();
        Assert.True(row.IsBlocked);
        Assert.DoesNotContain("Old scene", row.Detail);
    }

    [AvaloniaFact]
    public void Chat_is_unverified_until_a_real_message_arrives_and_stale_after_a_reconnect_or_an_hour()
    {
        var clock = new Clock();
        var twitch = new Fake("Twitch");
        var (panel, _, bus, _) = Panel(clock, () => Task.FromResult<string?>(null), twitch);
        var row = panel.Rows.Single();
        Assert.True(row.IsBlocked);
        Assert.Contains("Twitch commands and alerts do not run", row.Detail);
        twitch.Set(ConnectionState.Connecting);
        CardPump.Pump();
        Assert.Equal("Not checked yet", row.StateText);
        twitch.Set(ConnectionState.Connected);
        CardPump.Pump();
        Assert.Equal("Not checked yet", row.StateText);
        Message(bus, "Twitch", test: true);
        panel.Update();
        Assert.Equal("Not checked yet", row.StateText);   // a test proves nothing
        Message(bus, "Twitch");
        Assert.True(row.IsPassing);

        twitch.Set(ConnectionState.Disconnected);
        twitch.Set(ConnectionState.Connected);
        CardPump.Pump();
        twitch.Set(ConnectionState.Disconnected);
        CardPump.Pump();
        twitch.Set(ConnectionState.Connected);
        CardPump.Pump();
        Assert.True(row.IsStale);
        Message(bus, "Twitch");
        Assert.True(row.IsPassing);
        clock.Now += StreamChecks.ChatStale + TimeSpan.FromMinutes(1);
        panel.Update();
        Assert.True(row.IsStale);
        Assert.Equal("Checked 1 h ago.", row.Checked);
    }

    [AvaloniaFact]
    public async Task When_reconnecting_fails_the_one_button_becomes_the_way_to_the_page_and_no_key_is_shown()
    {
        var twitch = new Fake("Twitch") { Refuses = "Twitch refused the sign-in" };
        var (panel, checks, _, _) = Panel(new Clock(), () => Task.FromResult<string?>(null), twitch);
        var opened = "";
        checks.OpenCard = id => opened = id;
        var row = panel.Rows.Single();
        await row.FixCommand.ExecuteAsync(null);
        CardPump.Pump();
        Assert.Contains("Twitch refused the sign-in", row.Detail);
        Assert.DoesNotContain("secret", row.Detail);
        Assert.Equal("Open Twitch", row.FixLabel);
        await row.FixCommand.ExecuteAsync(null);
        Assert.Equal("twitch.sign-in", opened);
        Assert.Equal(1, twitch.Connects);
    }

    [AvaloniaFact]
    public async Task Switching_profiles_replaces_the_checks_and_the_pins()
    {
        var first = Host(Folder(), [new("Twitch"), new("OBS")]);
        var second = Host(Folder(), [new("Kick")]);
        var action = first.Get<ProfileService>().Snapshot.Actions[0];
        var (window, vm) = Open(first);
        vm.Dashboard.Pins.Pin(action.Id);
        vm.Dashboard.Readiness.Choices.Single(c => c.Id == "obs").Required = false;
        Assert.Equal(["chat.twitch"], vm.Dashboard.Readiness.Rows.Select(r => r.Id));
        window.Close();
        var (window2, vm2) = Open(second);
        Assert.Equal(["chat.kick"], vm2.Dashboard.Readiness.Rows.Select(r => r.Id));
        Assert.Empty(vm2.Dashboard.Pins.Items);
        window2.Close();
        var (window3, vm3) = Open(first);
        Assert.Equal([action.Id], vm3.Dashboard.Pins.Items.Select(p => p.ActionId));
        Assert.Equal(["chat.twitch"], vm3.Dashboard.Readiness.Rows.Select(r => r.Id));
        window3.Close();
        await Task.CompletedTask;
    }

    [AvaloniaFact]
    public async Task Nothing_in_the_checklist_or_the_checks_runs_an_action()
    {
        var host = Host(fakes: [new("Twitch"), new("OBS")]);
        host.Get<Cuebot.Core.Storage.JsonFile<DashboardSettings>>().Value.Setup.Shown = true;
        var (window, vm) = Open(host);
        await vm.Dashboard.Readiness.RefreshCommand.ExecuteAsync(null);
        foreach (var row in vm.Dashboard.Readiness.Rows.ToList()) await row.FixCommand.ExecuteAsync(null);
        foreach (var command in new[] { vm.Dashboard.Setup!.SignInCommand, vm.Dashboard.Setup.SetUpObsCommand }) command.Execute(null);
        await vm.Dashboard.Setup.First.UseCommand.ExecuteAsync(null);
        await vm.Dashboard.Setup.First.EnableCommand.ExecuteAsync(null);
        await Task.Delay(50);
        CardPump.Pump();
        Assert.Empty(host.Get<ActionEngine>().History.Entries);
        Assert.Equal(0, vm.Dashboard.RunsToday);
        window.Close();
    }

    // ---- U5: counts, Connect all, events, pins ----

    [AvaloniaFact]
    public async Task Counts_are_of_what_you_use_and_Connect_all_tries_only_that_and_says_what_failed()
    {
        var twitch = new Fake("Twitch");
        var obs = new Fake("OBS") { Refuses = "OBS is not running" };
        var kick = new Fake("Kick", false);
        var youtube = new Fake("YouTube");
        var host = Host(fakes: [twitch, obs, kick, youtube]);
        var (window, vm) = Open(host);
        youtube.Set(ConnectionState.Connected);
        CardPump.Pump();
        Assert.Equal("1 of 3 you use", vm.Dashboard.ConnectedCount);
        Assert.Equal("Not connected: Twitch, OBS", vm.Dashboard.ConnectionsDetail);
        Assert.Contains("Twitch, OBS", vm.Dashboard.ConnectAllLine);

        Click(Named<Button>(window, "ConnectAll"));
        await Until(() => !vm.Dashboard.IsConnectingAll);
        CardPump.Pump();
        Assert.Equal((1, 1, 0, 0), (twitch.Connects, obs.Connects, kick.Connects, youtube.Connects));
        Assert.Equal("2 of 3 you use", vm.Dashboard.ConnectedCount);
        Assert.Equal("1 of 2 connected. OBS: OBS is not running.", vm.Dashboard.ConnectAllResult);
        Assert.True(vm.Dashboard.ConnectAllFailed);

        obs.Refuses = null;
        await vm.Dashboard.ConnectAllCommand.ExecuteAsync(null);
        Assert.Equal("OBS is connected.", vm.Dashboard.ConnectAllResult);
        Assert.False(vm.Dashboard.ShowConnectAll);
        Assert.Equal("3 of 3 you use", vm.Dashboard.ConnectedCount);
        Assert.Equal((1, 2), (twitch.Connects, obs.Connects));
        window.Close();
    }

    private static BotEvent TwitchChat(string user, string text, string id, bool mod = false) => new("twitch.chatMessage", new Dictionary<string, object?>
    {
        ["user"] = user, ["userName"] = user.ToLowerInvariant(), ["userId"] = user, ["message"] = text, ["messageId"] = id, ["isModerator"] = mod, ["platform"] = "Twitch",
    });

    [AvaloniaFact]
    public async Task One_chat_message_is_one_readable_row_with_its_tags_and_why_opens_the_decision()
    {
        var host = Host(fakes: [new("Twitch")]);
        host.Get<ChatHub>();
        host.Get<Cuebot.Core.Users.UserRegistry>();
        host.Get<CommandService>();
        var engine = host.Get<ActionEngine>();
        var profile = host.Get<ProfileService>();
        profile.Profile.Actions.Clear();
        profile.Profile.Actions.Add(new ActionDefinition
        {
            Name = "Say hi", Triggers = [new TriggerDefinition { Type = "command.triggered", Settings = { ["command"] = "Hi" } }],
            SubActions = [new SubActionDefinition { Type = "core.comment" }],
        });
        profile.NotifyChanged();
        host.Get<CommandStore>().Save(new CommandDefinition { Name = "Hi", Commands = ["!hi"] });
        engine.Start();
        var (window, vm) = Open(host);
        var feed = vm.Dashboard.Feed;
        var bus = host.Get<EventBus>();

        bus.Publish(TwitchChat("CozyCass", "!hi everyone", "m1", mod: true));
        await Until(() => feed.Rows.Count > 0 && feed.Rows[0].Outcome == "1 action" && engine.History.Entries.Count == 1);
        var row = Assert.Single(feed.Rows);
        Assert.Equal(("Twitch", "Chat message", "CozyCass", "!hi everyone"), (row.Source, row.Title, row.User, row.Detail));
        Assert.Equal(["first words", "mod", "!hi"], row.Tags);
        Assert.DoesNotContain("=", row.Detail);
        Assert.Equal(1, vm.Dashboard.EventsToday);
        Assert.Contains("CozyCass", row.AccessibleName);

        row.WhyCommand.Execute(null);
        CardPump.Pump();
        var history = vm.Pages.OfType<HistoryViewModel>().Single();
        Assert.Same(history, vm.SelectedPage);
        Assert.Equal(1, history.SelectedTab);
        Assert.Equal(CommandService.TriggeredEvent, history.Triggers.SelectedEvent!.Type);
        Assert.Contains(history.Triggers.Decisions, d => d.ActionName == "Say hi" && d.Ran);

        // Also while the Trigger viewer is paused, so its list never saw the event.
        history.Triggers.IsPaused = true;
        bus.Publish(TwitchChat("Ann", "just talking", "m2"));
        await Until(() => feed.Rows.Count == 2);
        Assert.Equal("No action ran", feed.Rows[0].Outcome);
        feed.Rows[0].WhyCommand.Execute(null);
        CardPump.Pump();
        Assert.Equal("Ann", history.Triggers.SelectedEvent!.Event.Args["user"]);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Filters_show_follows_tips_and_problems_and_the_events_bookkeeping_stays_out()
    {
        var host = Host(fakes: [new("Twitch")]);
        host.Get<ChatHub>();
        var profile = host.Get<ProfileService>();
        profile.Profile.Actions.Clear();
        profile.Profile.Actions.Add(new ActionDefinition
        {
            Name = "Fails", Triggers = [new TriggerDefinition { Type = "twitch.cheer" }],
            SubActions = [new SubActionDefinition { Type = "commands.getState", Parameters = { ["command"] = "nobody made this" } }],
        });
        profile.NotifyChanged();
        host.Get<ActionEngine>().Start();
        var (window, vm) = Open(host);
        var feed = vm.Dashboard.Feed;
        var bus = host.Get<EventBus>();
        bus.Publish(new BotEvent("twitch.follow", new Dictionary<string, object?> { ["user"] = "Luna", ["userName"] = "luna", ["userId"] = "7" }));
        bus.Publish(new BotEvent("twitch.cheer", new Dictionary<string, object?> { ["user"] = "Max", ["userName"] = "max", ["userId"] = "8", ["bits"] = 100, ["message"] = "great" }));
        bus.Publish(new BotEvent("obs.sceneChanged", new Dictionary<string, object?> { ["sceneName"] = "BRB", ["previousScene"] = "Live" }));
        bus.Publish(new BotEvent("obs.event", new Dictionary<string, object?> { ["eventType"] = "CurrentProgramSceneChanged", ["eventData"] = "{}" }));
        bus.Publish(TwitchChat("Ann", "hi", "m9"));
        await Until(() => feed.Rows.Count == 4 && feed.Rows.Any(r => r.IsProblem));

        Assert.Equal(["Chat message", "Scene changed", "Cheer", "Follow"], feed.Rows.Select(r => r.Title));
        Assert.Equal("Scene name: BRB · Previous scene: Live", feed.Rows[1].Detail);
        Assert.Equal("Luna followed", feed.Rows[3].Detail);
        void Filter(string label, params string[] users)
        {
            feed.Filter = EventFeedViewModel.Filters.Single(f => f.Label == label);
            Assert.Equal(users, feed.Rows.Select(r => r.User));
        }
        Filter("Follows", "Luna");
        Filter("Tips", "Max");
        Filter("Chat", "Ann");
        Filter("Problems", "Max");
        Filter("Raids");
        Assert.Equal("Nothing under Raids yet.", feed.EmptyText);
        bus.Publish(TwitchChat("Ben", "hey", "m10"));
        await Until(() => vm.Dashboard.EventsToday == 5);
        Assert.Empty(feed.Rows);   // a filter keeps holding for what comes later
        Filter("Chat", "Ben", "Ann");
        Filter("All", "Ben", "Ann", "", "Max", "Luna");

        var chips = Named<ListBox>(window, "EventFilters");
        chips.ContainerFromIndex(0)!.Focus();
        window.KeyPressQwerty(PhysicalKey.ArrowRight, RawInputModifiers.None);
        CardPump.Pump();
        Assert.Equal("Chat", feed.Filter.Label);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Pins_are_kept_by_id_in_their_own_order_and_say_why_they_cannot_run()
    {
        var folder = Folder();
        var obs = new Fake("OBS");
        var host = Host(folder, [obs]);
        var profile = host.Get<ProfileService>();
        ActionDefinition brb = new() { Name = "BRB", SubActions = [new SubActionDefinition { Type = "obs.setScene", Parameters = { ["scene"] = "BRB" } }] };
        ActionDefinition off = new() { Name = "Off one", Enabled = false, SubActions = [new SubActionDefinition { Type = "core.comment" }] };
        ActionDefinition fine = new() { Name = "Fine", SubActions = [new SubActionDefinition { Type = "core.comment" }] };
        profile.Profile.Actions.AddRange([brb, off, fine]);
        profile.NotifyChanged();
        var (window, vm) = Open(host);
        var pins = vm.Dashboard.Pins;
        foreach (var a in new[] { brb, off, fine })
        {
            pins.Choice = pins.Choices.Single(c => c.Id == a.Id);
            Click(Named<Button>(window, "PinButton"));
        }
        pins.Pin(fine.Id);   // once is enough
        Assert.Equal(["BRB", "Off one", "Fine"], pins.Items.Select(p => p.Name));
        Assert.Equal("Needs OBS, which is not connected.", pins.Items[0].Reason);
        Assert.Equal("This action is turned off.", pins.Items[1].Reason);
        Assert.Equal("", pins.Items[2].Reason);
        Assert.Equal("Run BRB, not available: Needs OBS, which is not connected.", pins.Items[0].RunName);
        obs.Set(ConnectionState.Connected);
        CardPump.Pump();
        Assert.True(pins.Items[0].IsAvailable);
        Assert.Equal(["BRB", "Off one", "Fine"], pins.Items.Select(p => p.Name));
        pins.Items[2].MoveUpCommand.Execute(null);
        Assert.Equal(["BRB", "Fine", "Off one"], pins.Items.Select(p => p.Name));
        profile.Profile.Actions.RemoveAll(a => a.Id == fine.Id);
        profile.NotifyChanged();
        await Until(() => pins.Items[1].Reason.Contains("deleted"));
        Assert.Equal("Fine", pins.Items[1].Name);
        pins.Items[2].UnpinCommand.Execute(null);
        window.Close();
        await host.DisposeAsync();

        var again = Host(folder, [new("OBS")]);
        var (window2, vm2) = Open(again);
        Assert.Equal([brb.Id, fine.Id], vm2.Dashboard.Pins.Items.Select(p => p.ActionId));
        window2.Close();
    }

    // ---- F7: templates ----

    [AvaloniaFact]
    public async Task The_empty_commands_pane_offers_templates_and_says_what_is_missing()
    {
        var twitch = new Fake("Twitch", false);
        var host = Host(fakes: [twitch, new("Spotify", false)]);
        var (window, vm) = Open(host);
        var page = vm.Pages.OfType<CommandsViewModel>().Single();
        vm.SelectedPage = page;
        CardPump.Pump();
        Assert.Equal(["!uptime", "!so", "!followage", "!sr", "!points", "!quote"], page.Templates.Select(t => t.Word));
        Assert.Equal(["!points", "!quote"], page.Templates.Where(t => t.CanUse).Select(t => t.Word));
        var uptime = page.Templates[0];
        Assert.Equal("Needs Twitch, and you are not signed in to it.", uptime.Missing);
        uptime.SetUpMissingCommand.Execute(null);
        Assert.Equal("Twitch", vm.SelectedPage.Title);
        page.Templates[3].SetUpMissingCommand.Execute(null);
        Assert.Equal("Music", vm.SelectedPage.Title);

        twitch.IsSetUp = true;   // signed in meanwhile
        vm.SelectedPage = page;
        CardPump.Pump();
        Assert.True(uptime.CanUse);
        await uptime.UseCommand.ExecuteAsync(null);
        CardPump.Pump();
        Assert.Equal(uptime.Starter.CommandId, page.Editor!.Id);
        Assert.False(page.Editor.Enabled);
        Assert.Same(uptime, page.WaitingStarter);
        Assert.Equal(["Live for 1 h 23 min.", "The stream is offline right now."], uptime.Preview.Select(l => l.Text));
        Assert.Equal(["", "Otherwise"], uptime.Preview.Select(l => l.When));
        Cuebot.UiTests.Speech.UiPump.Save(window, "commands-template-made");
        Click(Named<Button>(window, "TurnOnStarter"));
        await Until(() => uptime.IsOn);
        Assert.False(page.HasWaitingStarter);
        Assert.True(page.Editor.Enabled);
        Assert.Empty(host.Get<ActionEngine>().History.Entries);

        page.ShowTemplatesCommand.Execute(null);
        CardPump.Pump();
        Assert.True(Named<Border>(window, "TemplatePane").IsEffectivelyVisible);
        Assert.Equal("On", uptime.StateText);
        uptime.ShowCommandCommand.Execute(null);
        await uptime.UseCommand.ExecuteAsync(null);
        Assert.Single(host.Get<CommandStore>().Snapshot);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public void Every_template_is_made_of_steps_and_settings_Cuebot_has()
    {
        var host = Host(fakes: [new("Twitch"), new("Spotify")]);
        var starters = host.Get<CommandStarters>();
        var registry = host.Get<Registry>();
        foreach (var starter in CommandStarters.All)
        {
            Assert.Empty(starters.Missing(starter));
            foreach (var step in Cuebot.Core.Transfer.TransferReferences.Walk(starter.Steps(starter.Message)))
            {
                var type = registry.GetSubAction(step.Type)!;
                Assert.All(step.Parameters.Keys, key => Assert.Contains(type.Parameters, p => p.Key == key));
                if (step.Branches.Count > 0) Assert.Equal(step.Branches.Keys.Order(), SubActionBranches.For(type, step).Order());
            }
            // Every variable in what it writes has a made-up value.
            Assert.All(starters.Preview(starter), line => Assert.False(line.Text.Contains('%') || line.Text.Contains('$'), $"{starter.Word}: {line.Text}"));
        }
    }

    // ---- the smallest window ----

    [AvaloniaFact]
    public void Everything_on_the_Dashboard_and_the_templates_fits_960_by_600()
    {
        var obs = new Fake("OBS");
        var host = Host(fakes: [new("Twitch"), obs]);
        host.Get<Cuebot.Core.Storage.JsonFile<DashboardSettings>>().Value.Setup.Shown = true;
        host.Get<OverlayStore>().Create("An overlay with a very long name that nobody would ever choose");
        var action = new ActionDefinition { Name = "An action with quite a long name for such a small window", SubActions = [new SubActionDefinition { Type = "obs.setScene" }] };
        host.Get<ProfileService>().Profile.Actions.Add(action);
        host.Get<ProfileService>().NotifyChanged();
        var (window, vm) = Open(host, 960, 600);
        vm.Dashboard.Pins.Pin(action.Id);
        obs.Set(ConnectionState.Error, "Could not reach OBS at 127.0.0.1:4455. Is OBS running with its WebSocket server enabled?");
        host.Get<EventBus>().Publish(TwitchChat("a_viewer_with_a_long_name", "A long message from chat that certainly does not fit on one line at this size, so it is cut", "m1", mod: true));
        CardPump.Pump();
        var page = Named<ContentControl>(window, "PageHost");
        NothingSticksOut(page);
        Cuebot.UiTests.Speech.UiPump.Save(window, "dashboard-full-960");
        Named<ScrollViewer>(window, "Scroll").ScrollToEnd();
        CardPump.Pump();
        Cuebot.UiTests.Speech.UiPump.Save(window, "dashboard-full-960-end");
        vm.SelectedPage = vm.Pages.OfType<CommandsViewModel>().Single();
        CardPump.Pump();
        NothingSticksOut(page);
        Cuebot.UiTests.Speech.UiPump.Save(window, "commands-templates-960");
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    private static void NothingSticksOut(Control host)
    {
        var problems = new List<string>();
        foreach (var control in host.GetVisualDescendants().OfType<Control>())
        {
            if (!control.IsEffectivelyVisible || control.TemplatedParent is not null && control is not TextBlock) continue;
            if (control.GetVisualParent() is not Control parent) continue;
            if (control.Bounds.Left < -1 || control.Bounds.Right > parent.Bounds.Width + 1)
                problems.Add($"{control.GetType().Name} {control.Name} \"{(control as TextBlock)?.Text ?? (control as Button)?.Content}\" {control.Bounds} in {parent.GetType().Name} {parent.Bounds.Size}");
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }
}
