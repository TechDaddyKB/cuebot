using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Actions;
using Cuebot.App.ViewModels.Donations;
using Cuebot.App.ViewModels.Extras;
using Cuebot.App.ViewModels.VoiceControl;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Profiles;
using Cuebot.Core.Store;
using Cuebot.VoiceControl;
using static Cuebot.UiTests.DocsScreenshots;

namespace Cuebot.UiTests;

/// <summary>Desktop walkthroughs. Leave real hardware, installed voice models and signed-in accounts alone.</summary>
public sealed class GuideShots
{
    [AvaloniaFact]
    public void Write_desktop_guide_pictures()
    {
        Assert.SkipWhen(Environment.GetEnvironmentVariable("CUEBOT_WRITE_GUIDE_SHOTS") != "1",
            "Set CUEBOT_WRITE_GUIDE_SHOTS=1 to rewrite the desktop pictures in website/docs/assets/shots");
        Shoot(firstRun: true);
        Shoot(firstRun: false);
    }

    private static void Shoot(bool firstRun)
    {
        var folder = Directory.CreateTempSubdirectory("cuebot-docs-guides-").FullName;
        var profiles = ProfileCatalog.Open(folder);
        if (!firstRun)
        {
            profiles.Rename(ProfileCatalog.FirstId, "Kitsune");
            profiles.Create("Night Owl");
        }
        var host = AppHost.Create(new AppPaths(profiles.ActiveFolder, folder));
        var window = new MainWindow { Width = 1920, Height = 1080 };
        try
        {
            if (firstRun) NeutralHost.Seed(host);
            else Seed(host);
            var vm = new MainWindowViewModel(host, new Cuebot.App.Shell.DetachedShellHost(host.Settings, profiles));
            window.DataContext = vm;
            window.Show();
            Settle();
            var shots = new Walkthrough(window, vm);
            if (firstRun) shots.FirstRun();
            else shots.InUse(host);
        }
        finally
        {
            window.Close();
            host.DisposeAsync().AsTask().GetAwaiter().GetResult();
            Directory.Delete(folder, recursive: true);
        }
    }

    private static void Seed(AppHost host)
    {
        DocsDemoData.Seed(host);
        host.Get<Cuebot.Core.Subathon.SubathonService>().AddPoints("Sub goal", 6, user: "CozyCass", reason: "Sub");
        var groups = host.Get<Cuebot.Core.Users.GroupStore>();
        groups.Add("Regulars");
        groups.Add("VIP raiders");
        groups.AddUser("VIP raiders", "Twitch", "id-nightowlnora", "NightOwlNora");
        host.Get<GlobalVariables>().Set("hugCount", "42", persist: true);
        var profile = host.Get<ProfileService>();
        profile.Profile.Timers.Add(new TimerDefinition { Name = "Discord plug", IntervalSeconds = 2700 });
        profile.NotifyChanged();

        // Only save definitions. The demo never starts the global key listener.
        var keys = host.Get<Cuebot.Core.Desktop.Hotkeys.HotkeyService>();
        keys.SaveAsync(new() { Name = "Hydrate", Gesture = "Ctrl+Shift+H", Action = "Hydration break" }).GetAwaiter().GetResult();
        keys.SaveAsync(new() { Name = "Starting", Gesture = "Ctrl+Shift+F1", Group = "Scenes", Action = "Stream starting" }).GetAwaiter().GetResult();
        keys.SaveAsync(new() { Name = "Break", Gesture = "Ctrl+Shift+F2", Group = "Scenes", Action = "BRB scene" }).GetAwaiter().GetResult();

        var ledger = host.Get<Cuebot.Core.Spending.SpendingLedger>();
        ledger.AddManual("Twitch", "NightOwlNora", 12);
        ledger.AddManual("Kick", "CozyCass", 5);
        foreach (var user in new[] { "PixelPanda", "CozyCass" })
        {
            var id = "id-" + user.ToLowerInvariant();
            groups.AddUser("Regulars", "Twitch", id, user);
            host.Get<Cuebot.Core.Variables.UserVariables>().Set("Twitch", id, user, "visits", 12, true);
        }
        foreach (var item in new[] { "Hydrate", "Pick a song", "Choose a game" })
            host.Get<PointsStore>().Add(new StoreItem { Name = item, Cost = 500 });
        host.Get<VoiceControlService>().AddCommand("Countdown", "start the countdown");
    }

    private sealed class Walkthrough(MainWindow window, MainWindowViewModel vm)
    {
        private static string FileName(string name) => Path.Combine(RepoRoot(), "website", "docs", "assets", "shots", name + ".png");

        private IEnumerable<T> Find<T>() where T : Control => window.GetVisualDescendants().OfType<T>().Where(c => c.IsEffectivelyVisible);

        private void Page(string title, string? tab = null, params string[] cards)
        {
            vm.SelectedPage = vm.Pages.Single(p => p.Title == title);
            Pump();
            if (tab != null)
            {
                SelectTab(window, tab);
                Pump();
            }
            foreach (var id in cards) Open(id);
        }

        private void Open(string id)
        {
            CardPump.Card(window, id).IsExpanded = true;
            Pump();
        }

        private void Expand()
        {
            foreach (var e in Find<Expander>().ToList()) e.IsExpanded = true;
            Pump();
        }

        private void Shot(string name)
        {
            Settle();
            NeutralHost.Apply(window);
            Pump();
            TestApp.SaveFrame(window, FileName(name));
        }

        private void Flyout(Button button, string name)
        {
            button.Flyout!.ShowAt(button);
            Shot(name);
            button.Flyout.Hide();
            Pump();
        }

        private void Search(string text, string name)
        {
            var jump = Find<AutoCompleteBox>().Single(c => c.Name == "Jump");
            jump.Focus();
            jump.Text = text;
            jump.IsDropDownOpen = true;
            Shot(name);
            jump.IsDropDownOpen = false;
            jump.Text = "";
            Pump();
        }

        // Render the card itself so a scroll viewport cannot cut off its bottom edge.
        private void Card(string id, string name, int width, int height)
        {
            var card = CardPump.Card(window, id);
            var expanded = card.IsExpanded;
            card.IsExpanded = true;
            card.Width = width;
            Settle();
            NeutralHost.Apply(window);
            Pump();
            // The guides use fixed image sizes. Shrink a taller card uniformly if new settings were added.
            var size = card.Bounds.Size;
            Assert.True(size.Width > 0 && size.Height > 0, $"Empty card: {id}");
            using var rendered = new RenderTargetBitmap(PixelSize.FromSize(size, 1));
            rendered.Render(card);
            var scale = Math.Min(width / size.Width, height / size.Height);
            var target = new Rect(new Size(width, height)).CenterRect(new Rect(size * scale));
            using var image = new RenderTargetBitmap(new PixelSize(width, height));
            using (var context = image.CreateDrawingContext())
            {
                context.FillRectangle(window.Background!, new Rect(0, 0, width, height));
                context.DrawImage(rendered, target);
            }
            image.Save(FileName(name), PngBitmapEncoderOptions.Default);
            card.ClearValue(Control.WidthProperty);
            card.IsExpanded = expanded;
            Pump();
        }

        public void FirstRun()
        {
            Shot("start/home-dashboard-first-run");
            Page("Actions");
            Shot("actions/automation-actions-first-run");
            Page("Overlays & Widgets");
            Shot("overlays/overlays-first-run");
        }

        public void InUse(AppHost host)
        {
            vm.ShowsEverything = true;
            var approval = window.GetVisualDescendants().OfType<Border>().Single(b => b.Name == "ApprovalBanner");
            approval.ClipToBounds = true;
            approval.MaxHeight = 0;
            DocsDemoData.Chat(host);
            DocsDemoData.RunSome(host);
            foreach (var type in new[] { Cuebot.Twitch.TwitchEventTypes.Follow, Cuebot.Twitch.TwitchEventTypes.Sub })
                host.Get<EventBus>().Publish(new BotEvent(type, new Dictionary<string, object?>
                {
                    ["user"] = "CozyCass", ["userName"] = "cozycass", ["userId"] = "id-cozycass",
                }));
            foreach (var name in new[] { "Stream starting", "Hydration break" })
                vm.Dashboard.Pins.Pin(host.Get<ProfileService>().Snapshot.FindAction(name)!.Id);
            DemoRewards(vm);
            Dashboard(host, approval);
            Actions();
            Chat(host);
            Connect();
            Apps();
            Community();
            Audio();
            Settings();
        }

        private void Dashboard(AppHost host, Border approval)
        {
            Page("Dashboard", null, "dashboard.readiness");
            Shot("start/home-dashboard");
            Flyout(Find<Button>().First(b => Equals(b.Content, "Choose checks")), "start/home-dashboard-choose-checks");
            Flyout(Find<Button>().Single(b => b.Name == "ProfileChip"), "start/profiles-menu");
            Search("twitch", "start/search-ctrl-k-twitch");
            Search("vnyan", "vtuber/search-ctrl-k-vnyan");
            Card("dashboard.readiness", "start/card-dashboard-ready-to-stream", 643, 428);
            approval.MaxHeight = double.PositiveInfinity;
            Shot("start/banner-approval-dashboard");
            approval.MaxHeight = 0;
            var requests = host.Get<Cuebot.Core.Requests.StreamRequests>();
            var request = requests.Add("category", "Switch the stream category to Helldivers 2?", "Twitch: Helldivers 2 · Kick: HELLDIVERS 2",
                TimeSpan.FromMinutes(10), (_, _) => Task.FromResult("Category switched."), acceptLabel: "Switch", remember: "Always for this game");
            Shot("start/banner-request-dashboard");
            requests.AnswerAsync(request.Id, Cuebot.Core.Requests.RequestAnswer.Decline, "docs").GetAwaiter().GetResult();
            Page("Dashboard", "Connections");
            Shot("start/home-dashboard-connections");
            var log = host.Get<Cuebot.Core.Logging.AppLog>();
            log.Warn("Twitch", "Sign in to Twitch first.");
            log.Error("OBS", "Could not reach OBS at 127.0.0.1:4455");
            Page("Dashboard", "Log");
            Shot("start/home-dashboard-log");
            Page("Assistant");
            Shot("start/home-assistant");
            Open("assistant.setup");
            Shot("ai/home-assistant");
        }

        private void Actions()
        {
            Page("Actions");
            var actions = vm.Pages.OfType<ActionsViewModel>().Single();
            var raid = actions.Actions.Single(a => a.Name == "Welcome raiders");
            actions.SelectedAction = raid;
            actions.IsGraphView = false;
            Shot("actions/automation-actions-editor-list");
            Flyout(Find<Button>().Single(b => b.Name == "MoreButton"), "actions/automation-actions-more-menu");
            actions.AddTriggerCommand.Execute(null);
            actions.Picker.Search = "twitch";
            Shot("actions/automation-actions-trigger-picker");
            actions.Picker.IsOpen = false;
            actions.AddStepCommand.Execute(null);
            actions.Picker.Search = "obs scene";
            Shot("actions/automation-actions-step-picker");
            actions.Picker.IsOpen = false;
            var step = raid.Steps.Items.First();
            var branch = step.Branches.First();
            raid.Selected = step;
            Shot("actions/automation-actions-step-details");
            raid.Selected = branch;
            Shot("actions/automation-actions-branch-selected");
            raid.Selected = branch.Steps.Items.Last();
            Shot("actions/automation-actions-step-in-branch");
            raid.Selected = raid.Triggers.First();
            Shot("actions/automation-actions-trigger-details");
            Expand();
            Shot("actions/automation-actions-trigger-variables");
            raid.Selected = null;
            actions.TestTriggerCommand.Execute(null);
            Shot("actions/automation-actions-test-trigger");
            actions.Test.CancelCommand.Execute(null);
            actions.Filter = "alert";
            Shot("actions/automation-actions-search");
            actions.Filter = "";
            actions.SelectedAction = actions.Actions.Single(a => a.Name == "Random hype sound");
            actions.SelectedAction.Selected = actions.SelectedAction.Steps.Items.First();
            Shot("actions/automation-actions-random-action");
            actions.SelectedAction = raid;
            actions.IsGraphView = true;
            Shot("actions/automation-actions-flowchart");
            raid.Selected = branch.Steps.Items.Last();
            Shot("actions/automation-actions-flowchart-selected");
            raid.Selected = null;
            actions.SelectedAction = actions.Actions.Single(a => a.Name == "Light colour (!color)");
            actions.AutoArrangeCommand.Execute(null);
            Shot("actions/automation-actions-flowchart-switch");
            actions.SelectedAction = actions.Actions.Single(a => a.Name == "Big entrance");
            actions.AutoArrangeCommand.Execute(null);
            Shot("actions/automation-actions-flowchart-parallel");
            actions.IsGraphView = false;
            Shot("start/automation-actions");
            Page("Hotkeys");
            Shot("actions/buttons-hotkeys");
            Page("Queues", "Pending");
            Shot("start/automation-queues");
            Page("Queues", "History");
            Shot("actions/automation-queues-history");
            Page("Variables", "Saved");
            Shot("actions/automation-variables");
            Page("Variables", "Users");
            Shot("actions/automation-variables-users");
            Page("Watchers");
            Shot("actions/automation-watchers");
            Page("History", "Action history");
            Shot("actions/home-history");
            Page("History", "Trigger viewer");
            Shot("actions/home-history-trigger-viewer");
            Page("Scripting", null, "scripting.python");
            Shot("start/automation-scripting");
            Card("scripting.packages", "developers/card-scripting-python-packages", 496, 250);
            Card("scripting.python", "developers/card-scripting-python-runtime", 496, 250);
        }

        private void Chat(AppHost host)
        {
            Page("Chat");
            host.Get<EventBus>().Publish(new BotEvent(Cuebot.Kick.KickEventTypes.ChatMessage, new Dictionary<string, object?>
            {
                ["messageId"] = "example", ["user"] = "CozyCass", ["userName"] = "cozycass",
                ["userId"] = "k-cozycass", ["message"] = "What game is next?",
            }));
            Shot("chat/chat-chat");
            var chat = vm.Pages.OfType<ChatViewModel>().Single();
            var line = chat.Messages.First(m => m.Platform == "Kick");
            chat.SelectedLine = line;
            var item = Find<ListBoxItem>().First(i => i.DataContext == line);
            var menu = ChatView.BuildMenu(chat, line);
            menu.Placement = PlacementMode.BottomEdgeAlignedLeft;
            menu.Open(item);
            Shot("chat/chat-message-menu");
            menu.Close();
            Page("Users & Groups", "Users");
            Shot("start/chat-users-groups");
            Page("Users & Groups", "Groups");
            Shot("chat/chat-users-groups-groups");
            Page("Chat Commands");
            Shot("start/chat-commands");
            Page("Timers");
            Shot("actions/chat-timers");
            Page("Quotes");
            Shot("start/chat-quotes");
            Page("Mod portal");
            Shot("start/chat-mod-portal");
            Card("portal.roles", "mods/card-mod-portal-roles", 1644, 938);
        }

        private void Connect()
        {
            Page("Twitch", "Accounts");
            Shot("start/connect-twitch-accounts");
            Open("twitch.broadcaster");
            Open("twitch.bot");
            Open("twitch.test");
            Shot("platforms/connect-twitch-accounts");
            Expand();
            Card("twitch.sign-in", "platforms/card-twitch-sign-in", 801, 311);
            Page("Twitch", "Channel", "twitch.stream-info", "twitch.quick");
            Shot("platforms/connect-twitch-channel");
            Page("Twitch", "Rewards");
            Shot("platforms/connect-twitch-rewards");
            Page("Twitch", "Power-ups");
            Shot("platforms/connect-twitch-power-ups");
            Page("Twitch", "Polls & predictions", "twitch.poll", "twitch.prediction");
            Shot("platforms/connect-twitch-polls-predictions");
            Page("Twitch", "Moderation", "twitch.mod-user", "twitch.chat-modes", "twitch.announcement");
            Shot("platforms/connect-twitch-moderation");
            Page("Twitch", "Settings", "twitch.scopes", "twitch.polling", "twitch.watched", "twitch.sub-counter", "twitch.events");
            Shot("platforms/connect-twitch-settings");
            Page("YouTube");
            Shot("start/connect-youtube");
            Open("youtube.connection");
            Open("youtube.own-app");
            Open("youtube.quota");
            Open("youtube.test");
            Shot("platforms/connect-youtube");
            Page("Kick");
            Shot("start/connect-kick");
            Open("kick.connection");
            Open("kick.channel");
            Shot("platforms/connect-kick");
            Expand();
            Card("kick.sign-in", "platforms/card-kick-kick-app-and-sign-in", 801, 391);
            Card("kick.events", "platforms/card-kick-events", 801, 321);
            Page("Rumble");
            Shot("start/connect-rumble");
            Open("rumble.chat");
            Open("rumble.moderation");
            Shot("platforms/connect-rumble");
            Card("rumble.moderation", "platforms/card-rumble-moderation", 801, 209);

            Page("Servers");
            Shot("start/connect-servers");
            Open("servers.network");
            Open("servers.mcp");
            CardPump.Card(window, "servers.mcp").BringIntoView();
            // The suggested launch command otherwise points to the test runner in this checkout.
            var launch = vm.Pages.OfType<Cuebot.App.ViewModels.Servers.ServersViewModel>().Single().StdioConfigJson;
            Find<SelectableTextBlock>().Single(t => t.Text == launch).Text =
                Cuebot.Server.Mcp.McpClientConfig.StdioJson("/opt/Cuebot/Cuebot", ["--mcp-stdio"]);
            Shot("developers/connect-servers");
            Card("servers.http", "apps/card-servers-http-server", 992, 392);
            Card("servers.network", "apps/card-servers-network-and-security", 992, 325);
            Card("servers.rest", "apps/card-servers-rest-api", 992, 464);
            Card("servers.overlays", "overlays/card-servers-overlay-server", 992, 194);
            Page("Webhooks", "Services");
            Shot("start/connect-webhooks");
            CardPump.Cards(window).First(c => c.IsEffectivelyVisible &&
                c.CardId?.StartsWith("webhooks.service.", StringComparison.Ordinal) == true).IsExpanded = true;
            Shot("webhooks/connect-webhooks");
            Page("Webhooks", "Relay", "relay.shared", "relay.own");
            Shot("webhooks/connect-webhooks-relay");
            Card("relay.deliveries", "webhooks/card-webhooks-recent-deliveries", 908, 91);
            Card("relay.urls", "webhooks/card-webhooks-webhook-urls", 908, 372);

            Page("Donations");
            Shot("start/connect-donations");
            var list = Find<ListBox>().Single(l => l.Name == "ServiceList");
            foreach (var (service, file) in new[]
            {
                ("Streamlabs", "donations/connect-donations"),
                ("DonorDrive", "donations/connect-donations-donordrive"),
                ("Pally.gg", "donations/connect-donations-pally-gg"),
                ("StreamElements", "donations/connect-donations-streamelements"),
                ("TipeeeStream", "donations/connect-donations-tipeeestream"),
                ("TreatStream", "donations/connect-donations-treatstream"),
            })
            {
                list.SelectedItem = list.Items.OfType<DonationCardViewModel>().Single(c => c.Name == service);
                Pump();
                Expand();
                Shot(file);
            }
        }

        private void Apps()
        {
            const string stream = "OBS & Stream Apps";
            Page(stream, "OBS & Streamlabs Desktop", "obs.connection");
            Shot("start/connect-obs-stream-apps-obs-streamlabs-desktop");
            Open("obs.scenes");
            Shot("apps/connect-obs-stream-apps-obs-streamlabs-desktop");
            Card("obs.streamlabs", "apps/card-stream-apps-streamlabs-desktop", 1005, 307);
            Page(stream, "Meld & PolyPop", "apps.meld", "apps.polypop");
            Shot("apps/connect-obs-stream-apps-meld-polypop");
            Card("apps.polypop", "apps/card-stream-apps-polypop", 869, 435);
            Page(stream, "T.I.T.S.", "tits.connection", "tits.items");
            Shot("apps/connect-obs-stream-apps-t-i-t-s");
            Page(stream, "Lumia Stream", "lumia.connection", "lumia.commands");
            Shot("apps/connect-obs-stream-apps-lumia-stream");
            Page(stream, "OBSBOT", "obsbot.connection");
            Shot("apps/connect-obs-stream-apps-obsbot");
            Page(stream, "mtion", "mtion.connection");
            Shot("apps/connect-obs-stream-apps-mtion");
            Page(stream, "VTuber apps");
            Shot("start/cards-folded");
            Open("apps.vnyan");
            Shot("start/cards-one-open");
            Card("apps.vnyan", "vtuber/card-stream-apps-vnyan", 872, 430);
            Card("apps.animaze", "vtuber/card-stream-apps-animaze", 872, 383);
            Card("apps.nizima", "vtuber/card-stream-apps-nizima-live", 872, 374);
            Card("apps.pngtuber-remix", "vtuber/card-stream-apps-pngtuber-remix", 872, 400);
            Card("apps.rahituber", "vtuber/card-stream-apps-rahituber", 872, 334);
            Card("apps.veadotube", "vtuber/card-stream-apps-veadotube-mini-or-full", 872, 397);
            Card("apps.vmc", "vtuber/card-stream-apps-vmc-vseeface-vmagicmirror-and-other-3d-apps", 872, 343);
            Card("apps.vrchat", "vtuber/card-stream-apps-vrchat-osc", 872, 352);
            Card("apps.warudo", "vtuber/card-stream-apps-warudo", 872, 414);

            const string devices = "Apps & devices";
            Page(devices, "Apps & services");
            Shot("start/connect-apps-devices-apps-services");
            Open("apps.voicemod");
            Shot("devices/connect-apps-devices-apps-services");
            CardPump.Card(window, "apps.voicemod").IsExpanded = false;
            Open("apps.crowd-control");
            Shot("services/connect-apps-devices-apps-services");
            Card("apps.crowd-control", "services/card-apps-devices-crowd-control", 872, 424);
            Card("apps.hyperate", "services/card-apps-devices-hyperate", 872, 404);
            Card("apps.pulsoid", "services/card-apps-devices-pulsoid", 872, 364);
            Card("apps.streamloots", "services/card-apps-devices-streamloots", 872, 390);
            Page(devices, "Discord bot", "discord.create", "discord.intents", "discord.connect");
            Shot("services/connect-apps-devices-discord-bot");
            Card("discord.create", "services/card-apps-devices-1-create-your-bot", 872, 203);
            Card("discord.intents", "services/card-apps-devices-2-extra-switches-only-if-you-need-them", 872, 215);
            Card("discord.connect", "services/card-apps-devices-3-invite-the-bot-and-connect", 872, 216);
            Card("discord.commands", "services/card-apps-devices-slash-commands", 872, 209);
            Page(devices, "Lights & cameras", "elgato.lights", "elgato.camera-hub", "elgato.studio");
            Shot("devices/connect-apps-devices-lights-cameras");
            Page(devices, "GoXLR", "goxlr.connection", "goxlr.device");
            Shot("devices/connect-apps-devices-goxlr");
            Page(devices, "Wave Link");
            Shot("devices/connect-apps-devices-wave-link");
            Page("MIDI & Controllers", "MIDI", "midi.new-device", "midi.in", "midi.events", "midi.out");
            Shot("devices/buttons-midi-controllers-midi");
            Page("MIDI & Controllers", "Game controllers", "controllers.status", "controllers.learn", "controllers.list");
            Shot("devices/buttons-midi-controllers-game-controllers");
            Page("Phone & Web Decks");
            vm.Pages.OfType<DecksViewModel>().Single().AddDeckCommand.Execute(null);
            Shot("apps/buttons-phone-web-decks");
            Page("Stream Deck", null, "streamdeck.usb", "streamdeck.setup");
            Shot("apps/buttons-stream-deck");
            Card("streamdeck.usb", "apps/card-stream-deck-direct-usb-no-stream-deck-app", 871, 270);
            Card("streamdeck.setup", "apps/card-stream-deck-set-up", 871, 523);
        }

        private void Community()
        {
            Page("Points");
            Shot("start/community-points");
            Card("points.currency", "chat/card-points-names-and-symbol", 372, 237);
            Page("Games & Commands", "Commands");
            Shot("start/community-games-commands-commands");
            Page("Games & Commands", "Games");
            Card("points.command.Gamble", "chat/card-games-commands-gamble", 1602, 428);
            Page("Giveaways & Store", null, "points.giveaway", "points.store");
            Shot("start/community-giveaways-store");
            Card("points.giveaway", "chat/card-giveaways-store-giveaway", 1602, 210);
            Card("points.store", "chat/card-giveaways-store-store", 1602, 435);
            Page("Credits");
            Shot("start/on-stream-credits");
            Page("Top Spenders");
            Shot("overlays/on-stream-top-spenders");
            var spenders = (Cuebot.App.ViewModels.Extras.TopSpendersViewModel)vm.SelectedPage!;
            spenders.Period = Cuebot.App.ViewModels.Extras.TopSpendersViewModel.DateRange;
            Pump();
            var first = window.GetVisualDescendants().OfType<CalendarDatePicker>().Single(p => p.Name == "FromDay");
            first.IsDropDownOpen = true;
            Shot("overlays/top-spenders-date-range");
            first.IsDropDownOpen = false;
            spenders.Period = Cuebot.App.ViewModels.Extras.TopSpendersViewModel.Periods[0];
            Pump();
            Page("Game categories", null, "games.detection", "games.category");
            Shot("platforms/on-stream-game-categories");
            Page("Subathon & Goals", "Timers");
            Expand();
            Shot("services/on-stream-subathon-goals");
            Page("Subathon & Goals", "Goals");
            Expand();
            Shot("services/on-stream-subathon-goals-goals");
            Page("Subathon & Goals", "History");
            Shot("services/on-stream-subathon-goals-history");
            Page("Overlays & Widgets", null, "overlays.create");
            Shot("overlays/on-stream-overlays-widgets");
            CardPump.Card(window, "overlays.create").IsExpanded = false;
            Find<Expander>().Single(e => Equals(e.Header, "Chat poll and prediction (every platform)")).IsExpanded = true;
            Shot("chat/on-stream-overlays-widgets");
        }

        private void Audio()
        {
            Page("Media Requests", null, "media.now", "media.queue", "media.settings");
            Shot("sound/audio-media-requests");
            Card("media.queue", "overlays/card-media-requests-queue", 1602, 179);
            Card("media.settings", "overlays/card-media-requests-settings", 1602, 198);
            Page("Music", null, "music.now", "music.obs", "music.spotify");
            Shot("sound/audio-music");
            Card("music.spotify", "sound/card-music-spotify-song-requests", 871, 478);
            const string speech = "Text to Speech";
            Page(speech, "Overview", "speech.behaviour", "speech.output");
            Shot("sound/audio-text-to-speech-overview");
            Page(speech, "Engines");
            Shot("sound/audio-text-to-speech-engines");
            Page(speech, "Chat & commands", "speech.read-chat", "speech.tts-command");
            Shot("sound/audio-text-to-speech-chat-commands");
            Card("speech.speak-commands", "sound/card-speech-speaking-commands", 1193, 170);
            Page(speech, "Filters", "speech.filter-profile");
            Shot("sound/audio-text-to-speech-filters");
            Page(speech, "Events", "speech.events");
            Shot("sound/audio-text-to-speech-events");
            Page(speech, "Voice aliases");
            Shot("sound/audio-text-to-speech-voice-aliases");
            Page(speech, "VoiceGate & queue", "speech.voicegate", "speech.queue");
            Shot("sound/audio-text-to-speech-voicegate-queue");
            Page("Voice Control", "Wake word", "voice.wake", "voice.answers");
            Shot("sound/audio-voice-control");
            var wake = vm.Pages.OfType<VoiceControlViewModel>().Single().Wake;
            wake.Speak = false;
            wake.AskAssistant = false;
            foreach (var question in new[] { "What time is it?", "What day is it?" })
            {
                wake.TryText = question;
                wake.TryCommand.Execute(null);
                Settle();
            }
            CardPump.Card(window, "voice.wake").IsExpanded = false;
            CardPump.Card(window, "voice.answers").IsExpanded = false;
            Open("voice.try");
            CardPump.Card(window, "voice.try").BringIntoView();
            Shot("sound/audio-voice-control-try");
            Page("Voice Control", "Commands");
            Shot("sound/audio-voice-control-commands");
            Page("Voice Control", "Settings", "voice.listening", "voice.engine", "voice.model");
            Shot("sound/audio-voice-control-settings");
        }

        private void Settings()
        {
            Page("Import / Export", "Import");
            Shot("start/settings-import-export");
            Page("Import / Export", "Export");
            Shot("start/settings-import-export-export");
            Page("Settings", "General", "settings.window");
            Shot("start/settings-settings-general");
            Card("settings.window", "help/card-settings-window-and-tray", 736, 209);
            Page("Settings", "Audio & text");
            Card("settings.text", "actions/card-settings-text-formatting", 770, 166);
            vm.Settings.Profiles.Selected = vm.Settings.Profiles.Rows[^1];
            Page("Settings", "Profiles", "settings.profiles", "settings.new-profile");
            Shot("platforms/settings-settings-profiles");
            Page("Settings", "About", "settings.about");
            Shot("help/settings-settings-about");
            Page("Settings", "Backups");
            Shot("help/settings-settings-backups");
            Page("Settings", "Google Drive");
            Expand();
            Shot("help/settings-settings-google-drive");
            Page("Support", "Report a problem", "support.report", "support.include", "support.preview");
            Shot("help/settings-support");
            Page("Support", "Updates");
            Shot("start/settings-support-updates");
        }
    }
}
