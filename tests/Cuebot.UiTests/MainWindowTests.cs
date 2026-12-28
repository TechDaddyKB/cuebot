using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Actions;
using Cuebot.App.Views;
using Cuebot.Core;

namespace Cuebot.UiTests;

/// <summary>
/// Renders every page headlessly with the real composition root, fails on binding errors,
/// and saves screenshots to tests/Cuebot.UiTests/screenshots for visual review.
/// </summary>
public sealed class MainWindowTests : IAsyncDisposable
{
    private static readonly string ScreenshotDir =
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"));

    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-").FullName;
    private readonly AppHost _host;

    public MainWindowTests()
    {
        _host = AppHost.Create(new AppPaths(_dataDir));
        Directory.CreateDirectory(ScreenshotDir);
    }

    private (Window Window, MainWindowViewModel ViewModel) Open()
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        Pump();
        return (window, vm);
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Save(Window window, string name)
    {
        Pump();
        TestApp.SaveFrame(window, Path.Combine(ScreenshotDir, name + ".png"));
    }

    [AvaloniaFact]
    public async Task Cuebots_request_shows_above_every_page_and_the_first_answer_does_it()
    {
        var (window, vm) = Open();
        var done = 0;
        _host.Get<Cuebot.Core.Requests.StreamRequests>().Add("category", "Switch the stream category to Helldivers 2?", "Twitch: Helldivers 2",
            TimeSpan.FromMinutes(10), (_, _) => { done++; return Task.FromResult("Category switched on Twitch (Helldivers 2)."); },
            acceptLabel: "Switch", remember: "Always for this game");
        Pump();
        var banner = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "RequestBanner");
        Assert.True(banner.IsVisible);
        Assert.Equal("Switch", vm.RequestAcceptLabel);
        Assert.True(vm.HasRequestRemember);
        Save(window, "request-banner");

        await vm.AcceptRequestCommand.ExecuteAsync(null);
        Pump();
        Assert.Equal(1, done);
        Assert.False(banner.IsVisible);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_program_that_wants_to_connect_is_answered_only_in_the_window()
    {
        var (window, vm) = Open();
        var pairing = _host.Get<Cuebot.Server.ServerManager>().Pairing;
        var (request, secret) = pairing.Start("Stream Deck plugin");
        Pump();
        var banner = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "PairingBanner");
        Assert.True(banner.IsVisible);
        Assert.Contains(request.Number, vm.PairingText);
        Assert.Empty(_host.Get<Cuebot.Core.Requests.StreamRequests>().Pending);   // mods and phones answer those
        Save(window, "pairing-banner");

        // A click meant for what was there before the question came does nothing.
        var allow = banner.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == "Allow");
        Assert.False(allow.IsEffectivelyEnabled);
        for (var i = 0; i < 100 && !allow.IsEffectivelyEnabled; i++) { await Task.Delay(50); Pump(); }
        Assert.True(allow.IsEffectivelyEnabled);

        // A click meant for an earlier request does not answer this one.
        vm.AllowPairingCommand.Execute(request with { Id = Guid.NewGuid() });
        Assert.NotNull(pairing.Pending);

        allow.Command!.Execute(allow.CommandParameter);
        Pump();
        Assert.False(banner.IsVisible);
        Assert.Equal("allowed", (string?)pairing.Collect(secret)["state"]);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_mods_change_waiting_for_approval_shows_above_every_page_and_in_the_sidebar()
    {
        // 2026-11-14: a mod's change waited for approval and nothing in Cuebot made that obvious.
        var (window, vm) = Open();
        var directory = _host.Get<Cuebot.Portal.Members.PortalDirectory>();
        using var key = System.Security.Cryptography.ECDsa.Create(System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
        var invite = directory.CreateInvite(Cuebot.Portal.Members.DefaultRoles.StandardModId);
        var member = directory.RedeemInvite(invite.Secret,
            new Cuebot.Portal.Members.ProviderIdentity(Cuebot.Portal.Members.IdentityProvider.Twitch, "42", "jasmin", "jasmin"),
            Cuebot.Portal.Crypto.PortalKeys.RawPublicKey(key.ExportParameters(false)), "phone").Member;
        var id = Guid.NewGuid();
        await _host.Get<Cuebot.Portal.Changes.PortalChanges>().SubmitAsync(member, Cuebot.Portal.Changes.CommandArea.AreaName, id,
            Cuebot.Portal.Changes.PortalChanges.ToNode(new Cuebot.Core.Commands.CommandDefinition { Id = id, Name = "Discord", Commands = ["!discord"] }));
        Pump();

        var banner = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ApprovalBanner");
        Assert.True(banner.IsVisible);
        Assert.Equal("jasmin wants to add the command 'Discord'. It is waiting for your approval.", vm.ApprovalNotice);
        var portal = vm.Pages.OfType<ModPortalViewModel>().Single();
        Assert.Equal("1", portal.Badge);
        Assert.Contains(vm.NavGroups, g => g.HasBadge);
        Save(window, "approval-banner");

        vm.ReviewApprovalsCommand.Execute(null);
        Pump();
        Assert.Same(portal, vm.SelectedPage);
        Assert.False(banner.IsVisible);   // the list is on this page
        window.Close();
    }

    [AvaloniaFact]
    public void Every_page_renders_without_binding_errors()
    {
        TestApp.BindingErrors.Clear();
        var app = Avalonia.Application.Current!;
        var original = app.RequestedThemeVariant;
        var (window, vm) = Open();
        try
        {
            Assert.Equal(
                ["Dashboard", "Chat", "Actions", "Chat Commands", "History", "Assistant", "Queues", "Timers", "Users & Groups", "Auto-moderation", "Variables", "Watchers",
                 "Twitch", "Rumble", "Game categories", "YouTube", "Kick", "Donations", "Voice Control", "MIDI & Controllers", "Apps & devices", "Stream Deck", "Webhooks", "Quotes", "Credits", "Top Spenders", "Totals & Corrections", "Subathon & Goals", "Points", "Games & Commands", "Chat games", "Viewer queue", "Giveaways & Store", "Phone & Web Decks", "Hotkeys", "OBS & Stream Apps", "Text to Speech", "Media Requests", "Music", "Mod portal", "Import / Export", "Scripting", "Overlays & Widgets", "Servers", "Support", "Settings"],
                vm.Pages.Select(p => p.Title));
            foreach (var (theme, suffix) in new[] { (Cuebot.App.Shell.AppTheme.Dark, ""), (Cuebot.App.Shell.AppTheme.Light, "-light") })
            {
                vm.Settings.Theme = theme;
                foreach (var page in vm.Pages)
                {
                    vm.SelectedPage = page;
                    Save(window, $"page-{FileName(page.Title)}{suffix}");
                    window.OpenCards();   // what is in the folded cards is checked too
                    Save(window, $"page-{FileName(page.Title)}-open{suffix}");
                }
            }
        }
        finally
        {
            vm.Settings.Theme = Cuebot.App.Shell.AppTheme.Dark;
            app.RequestedThemeVariant = original;
        }
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Dashboard_shows_tiles_activity_and_pinned_actions()
    {
        var profile = _host.Get<Cuebot.Core.Actions.ProfileService>();
        profile.Profile.Actions.AddRange(
        [
            new Cuebot.Core.Actions.ActionDefinition { Name = "Shout out", SubActions = [new Cuebot.Core.Actions.SubActionDefinition { Type = "core.comment" }] },
            new Cuebot.Core.Actions.ActionDefinition { Name = "Scene: BRB", SubActions = [new Cuebot.Core.Actions.SubActionDefinition { Type = "core.comment" }] },
        ]);
        profile.NotifyChanged();
        TestApp.BindingErrors.Clear();
        var (window, vm) = Open();
        var dashboard = vm.Dashboard;
        Assert.False(dashboard.Feed.HasRows);
        Assert.False(dashboard.Pins.HasPins);
        Assert.Equal("None yet", dashboard.ConnectedCount);   // nothing is set up: not "0 of 48"
        Assert.Equal("Nothing is set up yet", dashboard.ConnectionsDetail);
        dashboard.Pins.Pin(profile.Snapshot.FindAction("Scene: BRB")!.Id);
        dashboard.Pins.Pin(profile.Snapshot.FindAction("Shout out")!.Id);
        Save(window, "dashboard-empty");

        _host.Get<Cuebot.Core.Events.EventBus>().Publish(new Cuebot.Core.Events.BotEvent("Twitch.ChatMessage",
            new Dictionary<string, object?> { ["user"] = "Ann", ["message"] = "hello there" }));
        var engine = _host.Get<Cuebot.Core.Actions.ActionEngine>();
        foreach (var name in new[] { "Shout out", "Scene: BRB", "Shout out" })
            Assert.True(await engine.RunAsync(profile.Snapshot.FindAction(name)!));
        _host.Get<Cuebot.Core.Logging.AppLog>().Warn("Test", "Something to look at");
        for (var i = 0; i < 100 && (dashboard.RunsToday < 3 || dashboard.EventsToday < 1 || dashboard.Warnings < 1); i++)
        {
            Pump();
            await Task.Delay(10);
        }

        Assert.Equal(1, dashboard.EventsToday);
        Assert.Equal(3, dashboard.RunsToday);
        Assert.Equal("No failures", dashboard.RunsDetail);
        Assert.True(dashboard.ProblemCount >= 1);
        // Pins stay where they were put, whatever ran last.
        Assert.Equal(["Scene: BRB", "Shout out"], dashboard.Pins.Items.Select(q => q.Name));
        dashboard.Pins.Items[1].RunCommand.Execute(null);
        for (var i = 0; i < 100 && dashboard.RunsToday < 4; i++)
        {
            Pump();
            await Task.Delay(10);
        }
        Assert.Equal(["Scene: BRB", "Shout out"], dashboard.Pins.Items.Select(q => q.Name));
        Save(window, "dashboard");

        // A row runs its own action, never another one that took the name after it was deleted.
        profile.Profile.Actions.RemoveAll(a => a.Name == "Shout out");
        profile.Profile.Actions.Single(a => a.Name == "Scene: BRB").Name = "Shout out";
        profile.NotifyChanged();
        Pump();
        Assert.Equal(["Shout out", "Shout out"], dashboard.Pins.Items.Select(q => q.Name));
        Assert.False(dashboard.Pins.Items[1].RunCommand.CanExecute(null));
        Assert.Contains("was deleted", dashboard.Pins.Items[1].Reason);
        dashboard.Pins.Items[1].RunCommand.Execute(null);
        await Task.Delay(50);
        Pump();
        Assert.Equal(4, dashboard.RunsToday);
        window.Width = 960;
        window.Height = 600;
        Save(window, "dashboard-960");
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public void Speech_sub_pages_sit_under_it_in_the_section_list()
    {
        TestApp.BindingErrors.Clear();
        var (window, vm) = Open();
        var speech = vm.Pages.OfType<SpeechViewModel>().Single();
        Assert.True(speech.HasSubPages);
        Assert.False(vm.Dashboard.HasSubPages);
        vm.SelectedPage = speech;
        Pump();

        var subLists = window.GetVisualDescendants().OfType<ListBox>().Where(l => l.Name == "SubPages").ToList();
        var visible = Assert.Single(subLists, l => l.IsEffectivelyVisible);
        Assert.Equal(speech.SubPages, visible.ItemsSource);
        visible.SelectedIndex = 1;
        Pump();
        Assert.Equal(1, speech.SelectedTab);
        Assert.Equal("Engines", speech.SubPageTitle);
        var tabs = window.GetVisualDescendants().OfType<TabControl>().Single(t => t.Name == "Tabs");
        Assert.Equal(1, tabs.SelectedIndex);
        Save(window, "speech-sub-pages");

        speech.SelectedTab = 0;
        Pump();
        Assert.Equal(0, visible.SelectedIndex);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public void Stream_apps_and_apps_devices_show_their_tabs_as_sub_pages()
    {
        TestApp.BindingErrors.Clear();
        var (window, vm) = Open();
        var apps = vm.Pages.OfType<Cuebot.App.ViewModels.StreamApps.StreamAppsPageViewModel>().Single();
        Assert.Equal("OBS & Streamlabs Desktop", apps.SubPages[0]);
        Assert.Equal("VTuber apps", apps.SubPages[^1]);
        apps.SubPageIndex = apps.SubPages.Count - 1;
        Assert.Equal(6, apps.SelectedTab);             // the last tab, whatever optional apps this host shows
        Assert.Equal("VTuber apps", apps.SubPageTitle);

        var devices = vm.Pages.OfType<Cuebot.App.ViewModels.Integrations.IntegrationsPageViewModel>().Single();
        Assert.Equal(["Apps & services", "Lights & cameras", "Wave Link", "GoXLR", "Discord bot"], devices.SubPages);
        vm.SelectedPage = devices;
        devices.SubPageIndex = 2;
        Pump();
        var tabs = window.GetVisualDescendants().OfType<TabControl>().Single(t => t.Name == "Tabs");
        Assert.Equal(2, tabs.SelectedIndex);
        Assert.Equal("Wave Link", devices.SubPageTitle);
        Save(window, "apps-devices-wave-link");
        vm.SelectedPage = apps;
        Pump();
        Assert.True(window.GetVisualDescendants().OfType<Cuebot.App.Views.StreamApps.VtuberAppsView>().Single().IsEffectivelyVisible);
        Save(window, "stream-apps-vtuber");
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public void Section_map_places_voice_control_stream_deck_input_and_settings_sub_pages()
    {
        TestApp.BindingErrors.Clear();
        var (window, vm) = Open();
        Assert.Equal(["Text to Speech", "Music", "Media Requests", "Voice Control"], vm.NavGroups.Single(g => g.Name == "Audio").Pages.Select(p => p.Title));
        Assert.Equal(["Phone & Web Decks", "Stream Deck", "Hotkeys", "MIDI & Controllers"], vm.NavGroups.Single(g => g.Name == "Buttons & Keys").Pages.Select(p => p.Title));

        var input = vm.Pages.OfType<InputPageViewModel>().Single();
        Assert.Equal(["MIDI", "Game controllers"], input.SubPages);
        vm.SelectedPage = input;
        input.SubPageIndex = 1;
        Pump();
        Assert.Equal(1, window.GetVisualDescendants().OfType<TabControl>().Single(t => t.Name == "Tabs").SelectedIndex);
        Save(window, "input-game-controllers");

        Assert.Equal(["General", "Profiles", "Audio & text", "Backups", "Google Drive", "About"], vm.Settings.SubPages);
        vm.OpenAboutCommand.Execute(null);
        Pump();
        Assert.Same(vm.Settings, vm.SelectedPage);
        Assert.Equal("About", vm.Settings.SubPageTitle);
        Assert.Equal(5, vm.Settings.SubPageIndex);
        Save(window, "settings-about");
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public void Narrow_number_boxes_leave_room_for_three_digits()
    {
        // Pages use NumericUpDowns 90-140 px wide; the arrow buttons must not eat the text area (found on Windows).
        var box = new NumericUpDown { Width = 110, Value = 100, FormatString = "0" };
        var window = new Window { Content = new StackPanel { Children = { box } }, Width = 400, Height = 200 };
        window.Show();
        Pump();
        var text = box.GetVisualDescendants().OfType<TextBox>().Single();
        var digits = new Avalonia.Media.FormattedText("1000", System.Globalization.CultureInfo.InvariantCulture,
            Avalonia.Media.FlowDirection.LeftToRight, new Avalonia.Media.Typeface(text.FontFamily), text.FontSize, null);
        Assert.True(text.Bounds.Width - text.Padding.Left - text.Padding.Right >= digits.Width,
            $"text area {text.Bounds.Width} px (padding {text.Padding}) is narrower than four digits ({digits.Width:0} px)");
        window.Close();
    }

    [Fact]
    public void The_app_offers_chat_moderation_for_twitch_youtube_and_kick()
    {
        var moderation = _host.Get<Cuebot.Core.Chat.Moderation.ChatModerationService>();
        foreach (var platform in new[] { "Twitch", "YouTube", "Kick" })
        {
            Assert.NotNull(moderation.ModeratorFor(platform));
            // Nothing is connected in the test host, so nothing is offered yet.
            Assert.Equal(Cuebot.Core.Chat.Moderation.ChatModerationActions.None, moderation.AvailableFor(platform));
        }
    }

    /// <summary>"Users &amp; Groups" → "users-groups".</summary>
    internal static string FileName(string title)
    {
        var name = string.Concat(title.ToLowerInvariant().Select(c => char.IsLetterOrDigit(c) ? c : '-'));
        while (name.Contains("--")) name = name.Replace("--", "-");
        return name.Trim('-');
    }

    [AvaloniaFact]
    public void Actions_page_list_and_graph_views_render_sample_flow()
    {
        TestApp.BindingErrors.Clear();
        var (window, vm) = Open();
        var actions = vm.Pages.OfType<ActionsViewModel>().Single();
        vm.SelectedPage = actions;

        var cheer = actions.Actions.Single(a => a.Name == "Cheer reaction");
        actions.SelectedAction = cheer;
        cheer.Selected = cheer.Steps.Items[0];
        Save(window, "actions-list");

        actions.IsGraphView = true;
        Save(window, "actions-graph");
        vm.Settings.Theme = Cuebot.App.Shell.AppTheme.Light;
        Save(window, "actions-graph-light");
        vm.Settings.Theme = Cuebot.App.Shell.AppTheme.Dark;

        // A code sub-action shows the syntax-highlighting editor in the properties panel.
        var python = actions.SelectedAction!.Registry.GetSubAction("code.python")!;
        cheer.AddStep(python, new StepInsertTarget(cheer.Steps, cheer.Steps.Items.Count));
        actions.IsGraphView = false;
        Save(window, "actions-code");
        // Python is not installed in the test data folder: the editor offers to install it.
        var code = cheer.Selected!.Parameters.OfType<Cuebot.App.ViewModels.Actions.CodeParameterViewModel>().Single();
        Assert.True(code.HasNotice);
        Assert.Equal("Install Python", code.NoticeButtonText);
        Assert.True(code.HasNoticeButton);

        actions.AddStepCommand.Execute(null);
        Save(window, "actions-picker");
        Assert.True(actions.Picker.IsOpen);
        actions.Picker.Search = "obs scene";
        Assert.Contains(actions.Picker.Options, o => o.Name.Contains("scene", StringComparison.OrdinalIgnoreCase));
        actions.Picker.CancelCommand.Execute(null);

        Assert.Empty(TestApp.BindingErrors.Errors);
        window.Close();
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }
}
