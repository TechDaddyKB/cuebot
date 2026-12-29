using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.App.Shell;
using Cuebot.App.ViewModels.Actions;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Obs;
using Cuebot.Scripting;
using Cuebot.Speech;
using Cuebot.Twitch;

namespace Cuebot.App.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject
{
    /// <summary>
    /// The sections of the icon rail, in order, and the page titles each one holds (in order). To place a new page, add
    /// its <see cref="PageViewModel.Title"/> to a section here; a page that is not listed lands in
    /// <see cref="FallbackGroup"/>. Icons are Lucide names (Styles/Icons.axaml).
    /// </summary>
    public static readonly IReadOnlyList<NavSection> NavLayout =
    [
        new("Home", "Home", "house", ["Dashboard", "History", "Assistant"]),
        new("Connect", "Connect", "plug", ["Twitch", "YouTube", "Kick", "Rumble", "OBS & Stream Apps", "Apps & devices", "Donations", "Webhooks", "Servers"])
        {
            Extras = ["Servers"],
            SeeAlso =
            [
                new("Change your stream title and game", "Twitch", "twitch.stream-info"),
                new("Connect a VTuber avatar app", "OBS & Stream Apps", "apps.vnyan"),
                new("Pair the Cuebot phone app", "Servers", "servers.rest"),
            ],
        },
        new("Chat", "Chat", "message-square", ["Chat", "Chat Commands", "Timers", "Quotes", "Users & Groups", Chat.AutoModViewModel.PageTitle, ModPortalViewModel.PageTitle]),
        new("Automation", "Automation", "zap", ["Actions", "Queues", "Variables", "Watchers", "Scripting"])
        {
            Extras = ["Queues", "Variables", "Watchers", "Scripting"],
            SeeAlso =
            [
                new("Answer chat commands", "Chat Commands"),
                new("Run something every few minutes", "Timers"),
                new("Run something with a key press", "Hotkeys"),
                new("See what ran, and what did not", "History"),
            ],
        },
        new("On stream", "On stream", "layers", [OverlaysViewModel.PageTitle, Extras.SubathonGoalsViewModel.PageTitle, Extras.TopSpendersViewModel.PageTitle, "Credits",
            GameCategoriesViewModel.PageTitle, Extras.StreamDataViewModel.PageTitle])
        {
            Extras = [Extras.StreamDataViewModel.PageTitle],
            SeeAlso =
            [
                new("Control scenes and sources in OBS", "OBS & Stream Apps", "obs.connection"),
                new("Change your stream title and game", "Twitch", "twitch.stream-info"),
            ],
        },
        new("Audio", "Audio", "audio-lines", [SpeechViewModel.PageTitle, MusicViewModel.PageTitle, MediaRequestsViewModel.PageTitle, "Voice Control"])
        {
            SeeAlso = [new("Play a sound for follows, subs and more", "Actions")],
        },
        new("Community", "Community", "users", ["Points", Extras.PointsCommandsViewModel.PageTitle, Extras.ChatGamesViewModel.PageTitle, Extras.ViewerQueueViewModel.PageTitle,
            Extras.GiveawaysStoreViewModel.PageTitle]),
        new("Buttons & Keys", "Buttons", "layout-grid", ["Phone & Web Decks", "Stream Deck", "Hotkeys", InputPageViewModel.PageTitle])
        {
            SeeAlso = [new("Pair the Cuebot phone app", "Servers", "servers.rest")],
        },
        new("Settings", "Settings", "settings", ["Settings", "Import / Export", "Support"], Bottom: true),
    ];

    /// <summary>Section for pages missing from <see cref="NavLayout"/> (placed before the bottom sections).</summary>
    public const string FallbackGroup = "More";

    /// <summary>The line under each page's title in the page header.</summary>
    public static readonly IReadOnlyDictionary<string, string> PageDescriptions = new Dictionary<string, string>
    {
        ["Dashboard"] = "What is connected, and what just happened.",
        ["Assistant"] = "Ask an AI assistant to help you set Cuebot up.",
        ["Actions"] = "When something happens, do something: play a sound, switch a scene, post in chat.",
        ["Chat Commands"] = "What Cuebot answers when someone types !something in chat.",
        ["Timers"] = "Reminders and other actions every few minutes, or at a set time.",
        ["Queues"] = "Make actions wait for each other, and see what is waiting.",
        ["Variables"] = "Values your actions remember, like a death counter.",
        ["Watchers"] = "React to files, folders and programs.",
        ["Hotkeys"] = "Keyboard shortcuts that run actions.",
        ["Scripting"] = "C# and Python for anything custom.",
        ["Chat"] = "Read and answer chat across platforms.",
        ["History"] = "What ran, and what triggered it.",
        ["Users & Groups"] = "Viewers Cuebot knows, and the groups you put them in.",
        [Chat.AutoModViewModel.PageTitle] = "Rules that keep unwanted messages out of chat by themselves, with strikes.",
        [ModPortalViewModel.PageTitle] = "Let your mods manage commands, actions and alerts from their phone or browser.",
        ["Points"] = "Your channel currency.",
        [Extras.PointsCommandsViewModel.PageTitle] = "!points, leaderboards, account linking and points games in every chat.",
        [Extras.ChatGamesViewModel.PageTitle] = "Set up Spin, Slots, Duel, Steal and Heist with your channel points.",
        [Extras.ViewerQueueViewModel.PageTitle] = "Viewers join in chat to play with you, and you pick who is next.",
        [Extras.GiveawaysStoreViewModel.PageTitle] = "Giveaways and a store viewers spend their points in.",
        ["Quotes"] = "Quotes saved from your streams.",
        ["Credits"] = "End-of-stream credits.",
        [Extras.TopSpendersViewModel.PageTitle] = "Who spent the most this stream, day, week, month or year.",
        [Extras.StreamDataViewModel.PageTitle] = "The events and totals behind labels, goals and event lists: fix or remove them.",
        [Extras.SubathonGoalsViewModel.PageTitle] = "Subathon timers that events add time to, and points goals with steps.",
        [SpeechViewModel.PageTitle] = "Reads chat and alerts out loud: voices, queue and filters.",
        [MediaRequestsViewModel.PageTitle] = "YouTube videos viewers request in chat, played on your overlay.",
        [MusicViewModel.PageTitle] = "The song you play now, and Spotify song requests.",
        ["Phone & Web Decks"] = "Turn a phone, tablet or browser into a button pad.",
        [InputPageViewModel.PageTitle] = "Run actions with MIDI devices and game controllers.",
        ["Stream Deck"] = "Elgato Stream Deck keys, through the plugin or USB.",
        ["Voice Control"] = "Talk to Cuebot: a wake word, questions, and your own voice commands.",
        ["Twitch"] = "Your Twitch account, channel and settings.",
        ["YouTube"] = "Your YouTube channel, chat and settings.",
        ["Kick"] = "Your Kick account, channel and settings.",
        ["Rumble"] = "Your Rumble channel and chat.",
        [GameCategoriesViewModel.PageTitle] = "The Steam game you play, and switching your stream category to it after someone says yes.",
        [OverlaysViewModel.PageTitle] = "Overlays for OBS browser sources, with widgets, alerts and the designer.",
        ["OBS & Stream Apps"] = "OBS Studio, Streamlabs Desktop and other streaming apps.",
        ["Apps & devices"] = "VTube Studio, lights, mixers, Discord and other apps.",
        ["Donations"] = "Tips and charity services.",
        ["Webhooks"] = "Events from web services, through your relay.",
        ["Servers"] = "Local servers for decks, docks, other apps and AI tools.",
        ["Settings"] = "Window, appearance, backups and more.",
        ["Import / Export"] = "Bring in Streamer.bot data, import a backup of another bot, or share your own.",
        ["Support"] = "Report a problem and check for updates.",
    };

    private bool _syncingSelection;
    private readonly AppHost _host;
    private readonly IShellHost _shell;

    public MainWindowViewModel(AppHost host, IShellHost? shell = null)
    {
        var shellHost = shell ?? new DetachedShellHost(host.Settings);
        _host = host;
        _shell = shellHost;
        Settings = new SettingsViewModel(host, shellHost);
        Settings.Profiles.ProfilesChanged += OnProfilesChanged;
        Support = new Cuebot.App.ViewModels.Support.SupportViewModel(Cuebot.App.ViewModels.Support.SupportServices.From(host, shellHost));
        var log = host.Get<AppLog>();
        var dashboardMemory = new Home.DashboardMemory(host.Get<Cuebot.Core.Storage.JsonFile<Home.DashboardSettings>>());
        Home.StreamChecks? checks = null;
        Dashboard = new DashboardViewModel(log, host.Get<ActionEngine>(), host.GetAll<IConnectionStatus>(), connections =>
        {
            var obs = host.Get<ObsService>();
            checks = new Home.StreamChecks(connections, host.Get<EventBus>(), async ct =>
            {
                var scene = await obs.RequestAsync("GetCurrentProgramScene", ct: ct).ConfigureAwait(false);
                return scene.TryGetProperty("currentProgramSceneName", out var name) ? name.GetString() : null;
            }, host.Get<Cuebot.Core.Overlays.OverlayStore>(), host.Get<Cuebot.Server.ServerManager>(), log: log)
            {
                Platform = () => dashboardMemory.Settings.Setup.Platform,
            };
            return new DashboardParts
            {
                Memory = dashboardMemory,
                Checks = checks,
                Setup = new Home.SetupChecklistViewModel(dashboardMemory, connections, host.Get<Cuebot.Core.Commands.CommandStarters>(),
                    host.Get<Cuebot.Core.Commands.CommandStore>(), host.Get<ProfileService>(), host.Get<Cuebot.Core.Overlays.OverlayStore>(),
                    host.Get<Cuebot.Server.ServerManager>(), host.Get<Cuebot.Core.Desktop.Clipboard.IClipboardService>(), Accounts(host)),
            };
        });
        var actions = new ActionsViewModel(host.Get<ProfileService>(), host.Get<Registry>(), host.Get<ActionEngine>(), host.Settings);
        var queues = new QueuesViewModel(host.Get<ProfileService>(), host.Get<ActionEngine>());
        var history = new History.HistoryViewModel(host.Get<ActionEngine>(), host.Get<EventBus>(), host.Get<Registry>());
        history.Triggers.Seen += Dashboard.AddEvent;
        Pages =
        [
            Dashboard,
            new ChatViewModel(host.Get<Cuebot.Core.Chat.ChatHub>(), Cuebot.App.ViewModels.Chat.ChatPageServices.From(host)),
            actions,
            new CommandsViewModel(host.Get<Cuebot.Core.Commands.CommandStore>(), host.Get<Cuebot.Core.Users.GroupStore>(), host.Get<ProfileService>(),
                host.Get<Cuebot.Core.Commands.CommandStarters>()),
            history,
            new Cuebot.App.ViewModels.Assistant.AssistantViewModel(host.Get<Cuebot.Assistant.AssistantService>()),
            queues,
            new TimersViewModel(host.Get<ProfileService>(), host.Get<TimerService>()),
            new UsersViewModel(host.Get<Cuebot.Core.Users.UserRegistry>(), host.Get<Cuebot.Core.Users.GroupStore>(), host.Get<Cuebot.Core.Users.ViewerData>(),
                Path.Combine(host.Get<Cuebot.Core.AppPaths>().Root, "exports"), host.Get<Cuebot.Core.Users.YouTube.YouTubeViewerKeeper>(),
                host.Get<Cuebot.Core.Users.WatchTime.WatchTimeService>(), host.Get<Cuebot.Core.Users.ViewerNotes>()),
            new Chat.AutoModViewModel(host.Get<Cuebot.Core.Chat.AutoModeration.AutoModService>(), host.Get<ProfileService>()),
            new VariablesViewModel(host.Get<Cuebot.Core.Variables.VariableViewer>()),
            new WatchersViewModel(host.Get<Cuebot.Core.SystemTools.WatcherService>()),
            new TwitchViewModel(host.Get<TwitchService>()),
            new RumbleViewModel(host.Get<Cuebot.Rumble.RumbleService>()),
            new GameCategoriesViewModel(host.Get<Cuebot.Core.Games.CategorySwitcher>(),
                host.Get<Cuebot.Core.Storage.JsonFile<Cuebot.Integrations.IntegrationsSettings>>(), host.Get<EventBus>(),
                host.Get<Cuebot.Integrations.Steam.SteamGameWatcher>()),
            new Cuebot.App.ViewModels.YouTube.YouTubeViewModel(host.Get<Cuebot.YouTube.YouTubeService>()),
            new Cuebot.App.ViewModels.Kick.KickViewModel(host.Get<Cuebot.Kick.KickService>(), host.Get<Cuebot.Obs.ObsService>()),
            new Cuebot.App.ViewModels.Donations.DonationsViewModel(host.Get<Cuebot.Donations.DonationServices>()),
            new Cuebot.App.ViewModels.VoiceControl.VoiceControlViewModel(host.Get<Cuebot.VoiceControl.VoiceControlService>(),
                host.Get<Cuebot.VoiceControl.Wake.WakeWordService>(), host.Get<Cuebot.Speech.SpeechService>()),
            new InputPageViewModel(
                new Cuebot.App.ViewModels.Midi.MidiViewModel(host.Get<Cuebot.Midi.MidiService>()),
                new Cuebot.App.ViewModels.Controllers.ControllersViewModel(host.Get<Cuebot.Controllers.ControllerService>())),
            new Cuebot.App.ViewModels.Integrations.IntegrationsPageViewModel(
                new Cuebot.App.ViewModels.Integrations.IntegrationsViewModel(
                    host.Get<Cuebot.Integrations.VTubeStudio.VTubeStudioService>(), host.Get<Cuebot.Integrations.Voicemod.VoicemodService>(),
                    host.Get<Cuebot.Integrations.HeartRate.Pulsoid.PulsoidService>(), host.Get<Cuebot.Integrations.HeartRate.HypeRate.HypeRateService>(),
                    host.Get<Cuebot.Integrations.StreamLoots.StreamLootsService>(), host.Get<Cuebot.Integrations.CrowdControl.CrowdControlService>()),
                new Cuebot.App.ViewModels.Elgato.ElgatoViewModel(host.Get<Cuebot.Elgato.Lights.ElgatoLightsService>(),
                    host.Get<Cuebot.Elgato.CameraHub.CameraHubService>()),
                new Cuebot.App.ViewModels.WaveLink.WaveLinkViewModel(host.Get<Cuebot.WaveLink.WaveLinkService>()),
                new Cuebot.App.ViewModels.GoXlr.GoXlrViewModel(host.Get<Cuebot.GoXlr.GoXlrService>()),
                new Cuebot.App.ViewModels.Integrations.DiscordBotViewModel(host.Get<Cuebot.Discord.DiscordBotService>())),
            new Cuebot.App.ViewModels.StreamDeck.StreamDeckViewModel(host.Get<Cuebot.StreamDeck.StreamDeckHub>(),
                host.Get<Cuebot.Server.ServerManager>(), usb: host.Get<Cuebot.StreamDeck.Hid.StreamDeckHidService>()),
            new Cuebot.App.ViewModels.Webhooks.WebhooksPageViewModel(
                new Cuebot.App.ViewModels.Webhooks.WebhookServicesViewModel(host.Get<Cuebot.Webhooks.WebhookServices>()),
                new Cuebot.App.ViewModels.Webhooks.WebhooksViewModel(host.Get<Cuebot.Relay.RelayClient>(), host.Get<Cuebot.Core.Desktop.Clipboard.IClipboardService>(),
                    host.Get<Cuebot.Portal.Relay.PortalRelayClient>())),
            new Extras.QuotesViewModel(host.Get<Cuebot.Core.Quotes.QuoteStore>()),
            new Extras.CreditsViewModel(host.Get<Cuebot.Core.Credits.CreditsCollector>()),
            new Extras.TopSpendersViewModel(host.Get<Cuebot.Core.Spending.SpendingLedger>()),
            new Extras.StreamDataViewModel(host.Get<Cuebot.Core.Overlays.Session.SessionDataStore>()),
            new Extras.SubathonGoalsViewModel(host.Get<Cuebot.Core.Subathon.SubathonService>()),
            new Extras.PointsViewModel(host.Get<Cuebot.Core.Points.PointsService>()),
            new Extras.PointsCommandsViewModel(host.Get<Cuebot.Core.Points.PointsChatCommands>(), host.Get<Cuebot.Core.Points.PointsService>(),
                host.Get<Cuebot.Core.Users.AccountLinks>()),
            new Extras.ChatGamesViewModel(host.Get<Cuebot.Core.Actions.ProfileService>(), host.Get<Cuebot.Core.Points.PointsService>(),
                host.Get<Cuebot.Core.ChatGames.RoundCoordinator>()),
            new Extras.ViewerQueueViewModel(host.Get<Cuebot.Core.ViewerQueues.ViewerQueue>(), host.Get<Cuebot.Core.Commands.CommandStarters>(), host.Get<EventBus>()),
            new Extras.GiveawaysStoreViewModel(host.Get<Cuebot.Core.Giveaways.Giveaways>(), host.Get<Cuebot.Core.Store.PointsStore>()),
            new Extras.DecksViewModel(host.Get<Cuebot.Core.Decks.DeckService>(),
                () => host.Get<Cuebot.Server.ServerManager>().DockUrls[0].Url.Replace("/feed/chat", "", StringComparison.Ordinal),
                () => host.Get<Cuebot.Server.ServerManager>().Settings.Http.Enabled,
                () => host.Get<ProfileService>().Snapshot.Actions.Select(a => a.Name),
                () => host.Get<Cuebot.Server.ServerManager>().Settings.Http.DeckToken,
                a => host.Get<ProfileService>().Snapshot.FindAction(a)?.Name),
            new Extras.HotkeysViewModel(host.Get<Cuebot.Core.Desktop.Hotkeys.HotkeyService>(),
                host.Get<Cuebot.Core.Storage.JsonFile<Cuebot.Core.Desktop.Notifications.DesktopSettings>>(),
                () => host.Get<ProfileService>().Snapshot.Actions.Select(a => a.Name)),
            new Cuebot.App.ViewModels.StreamApps.StreamAppsPageViewModel(new ObsViewModel(host.Get<ObsService>()),
                new Cuebot.App.ViewModels.StreamApps.StreamAppsViewModel(host.Get<Cuebot.StreamApps.Meld.MeldStudioService>(),
                    host.Get<Cuebot.StreamApps.PolyPop.PolyPopService>()))
            {
                Tits = new Cuebot.App.ViewModels.StreamApps.TitsViewModel(host.Get<Cuebot.StreamApps.Tits.TitsService>()),
                Lumia = new Cuebot.App.ViewModels.StreamApps.LumiaViewModel(host.Get<Cuebot.StreamApps.Lumia.LumiaService>()),
                Obsbot = new Cuebot.App.ViewModels.StreamApps.ObsbotViewModel(host.Get<Cuebot.StreamApps.Obsbot.ObsbotService>()),
                Mtion = new Cuebot.App.ViewModels.StreamApps.MtionViewModel(host.Get<Cuebot.StreamApps.Mtion.MtionService>()),
                Vtuber = new Cuebot.App.ViewModels.StreamApps.VtuberAppsViewModel(host.Get<Cuebot.StreamApps.Veadotube.VeadotubeService>(),
                    host.Get<Cuebot.StreamApps.Vnyan.VnyanService>(), host.Get<Cuebot.StreamApps.Vrchat.VrchatService>(),
                    host.Get<Cuebot.StreamApps.Warudo.WarudoService>(), host.Get<Cuebot.StreamApps.PngtuberRemix.PngtuberRemixService>(),
                    host.Get<Cuebot.StreamApps.Animaze.AnimazeService>(), host.Get<Cuebot.StreamApps.Vmc.VmcService>(),
                    host.Get<Cuebot.StreamApps.Nizima.NizimaService>(), host.Get<Cuebot.StreamApps.Rahituber.RahituberService>()),
            },
            new SpeechViewModel(host.Get<SpeechService>(), host.Get<IAudioInput>()),
            new MediaRequestsViewModel(host.Get<Cuebot.Core.Media.MediaRequests>()),
            new MusicViewModel(host.Get<Cuebot.Integrations.NowPlaying.NowPlayingService>(), host.Get<Cuebot.Core.Desktop.Clipboard.IClipboardService>()),
            new ModPortalViewModel(host.Get<Cuebot.Portal.Members.PortalDirectory>(), host.Get<Cuebot.Portal.Changes.PortalChanges>(),
                host.Get<Cuebot.Core.Desktop.Clipboard.IClipboardService>(), host.Get<Cuebot.Portal.Relay.PortalRelayClient>(),
                host.Get<Cuebot.Portal.Uploads.PortalMediaStore>()),
            new Transfer.ImportExportViewModel(host.Get<Cuebot.Core.Transfer.TransferService>(), host.Get<Cuebot.Core.Actions.ProfileService>(),
                host.Get<Cuebot.Core.Commands.CommandStore>(), host.Get<Cuebot.Core.Actions.GlobalVariables>(),
                host.Get<Cuebot.Core.Desktop.Clipboard.IClipboardService>(), host.Get<Transfer.MoveReportViewModel>(),
                host.Get<Transfer.StreamerBotFolderViewModel>()),
            new ScriptingViewModel(host.Get<PythonRuntime>(), host.Get<Cuebot.Core.Scripting.ScriptApi>()),
            new OverlaysViewModel(host.Get<Cuebot.Core.Overlays.OverlayStore>(), host.Get<Cuebot.Server.ServerManager>(),
                host.Get<Cuebot.Core.Overlays.Widgets.WidgetLibrary>(), host.Get<Cuebot.Core.Overlays.OverlayAlertQueue>(),
                new ChatPollPanelViewModel(host.Get<Cuebot.Core.Polls.ChatPolls>(), host.Get<Cuebot.Core.Polls.PollTracker>()),
                host.Get<Cuebot.Donations.StreamElements.StreamElementsService>(), host.Get<Cuebot.Core.Overlays.Sharing.OverlayPackages>(),
                host.Get<Cuebot.Core.Overlays.Sharing.OverlayGallery>()),
            new Cuebot.App.ViewModels.Servers.ServersViewModel(host.Get<Cuebot.Server.ServerManager>(),
                new Cuebot.App.ViewModels.Servers.RemoteInstancesViewModel(host.Get<Cuebot.Remote.RemoteHub>())),
            Support,
            Settings,
        ];

        // Cross-page links from the History page.
        history.OpenQueuesRequested += () => SelectedPage = queues;
        Support.CrashBanner.ReportRequested += () => ShowCard("support.report");
        Support.ShowRequested += () =>
        {
            if (Support.SelectedTab == Cuebot.App.ViewModels.Support.SupportViewModel.ReportTab) ShowCard("support.report");
            else SelectedPage = Support;
        };
        history.OpenActionRequested += id =>
        {
            if (actions.SelectAction(id)) SelectedPage = actions;
            else history.Status = "That action no longer exists.";
        };
        var afterImport = host.Get<Transfer.MoveAfterViewModel>();
        afterImport.ActionRequested += id =>
        {
            if (actions.SelectAction(id)) SelectedPage = actions;
        };
        afterImport.PlaceRequested += place =>
        {
            if (place.Card is { } card) ShowCard(card);
            else if (Pages.FirstOrDefault(p => p.Title == place.Page) is { } page) SelectedPage = page;
        };
        history.OpenStepRequested += (id, steps) =>
        {
            if (actions.ShowStep(id, steps)) SelectedPage = actions;
            else history.Status = "That action no longer exists.";
        };
        history.Triggers.CreateActionRequested += type =>
        {
            actions.CreateActionFromTrigger(type);
            SelectedPage = actions;
        };

        NavGroups = BuildGroups(Pages);
        _selectedPage = Dashboard;
        WireDashboard(host, checks!, actions, history);
        _isSectionListOpen = !host.Settings.Settings.General.CollapseSectionList;
        Status = new StatusBarViewModel(host, Dashboard);
        Status.ProblemsRequested += () =>
        {
            // The warnings and errors are in the Dashboard's log, where Clear also resets the count.
            Dashboard.ActivityTab = DashboardViewModel.LogTab;
            SelectedPage = Dashboard;
        };
        SyncGroupSelection(Dashboard);
        _backups = host.Backups;
        DismissRestoreProblemCommand = new RelayCommand(DismissRestoreProblem);
        OpenBackupsCommand = new RelayCommand(() =>
        {
            Settings.SubPageIndex = Settings.SubPages.ToList().IndexOf("Backups");
            SelectedPage = Settings;
        });
        _backups.Changed += () => Avalonia.Threading.Dispatcher.UIThread.Post(RaiseRestoreProblem);
        WatchModApprovals(host);
        WatchModerationNotices(host);
        WatchRequests(host);
        WatchPairing(host);

        PageViewModel Page(string title) => Pages.First(p => p.Title == title);
        void OpenTransfer(int tab)
        {
            var transfer = (Transfer.ImportExportViewModel)Page("Import / Export");
            transfer.SelectedTab = tab;
            SelectedPage = transfer;
        }
        ShortcutCommands = new Dictionary<string, System.Windows.Input.ICommand>
        {
            ["save"] = new RelayCommand(SaveAll),
            ["help"] = new RelayCommand(() => SelectedPage = Support),
            ["testTrigger"] = new RelayCommand(() => actions.TestTriggerCommand.Execute(null),
                () => SelectedPage == actions && actions.HasSelection && !actions.Test.IsOpen),
            ["import"] = new RelayCommand(() => OpenTransfer(Transfer.ImportExportViewModel.ImportTab), NotTyping),
            ["export"] = new RelayCommand(() => OpenTransfer(Transfer.ImportExportViewModel.ExportTab), NotTyping),
            ["chat"] = new RelayCommand(() => SelectedPage = Page("Chat"), NotTyping),
            ["variables"] = new RelayCommand(() => SelectedPage = Page("Variables"), NotTyping),
            ["logs"] = new RelayCommand(() => _shell.OpenFolder(_host.Get<AppPaths>().Logs), NotTyping),
            ["jump"] = new RelayCommand(() => JumpRequested?.Invoke()),
            ["fullScreen"] = new RelayCommand(() => FullScreenRequested?.Invoke()),
            ["zoomIn"] = new RelayCommand(() => SetUiScale(UiZoom.In(UiScale))),
            ["zoomOut"] = new RelayCommand(() => SetUiScale(UiZoom.Out(UiScale))),
            ["zoomReset"] = new RelayCommand(() => SetUiScale(UiZoom.Default)),
        };
        // Kept directly: a save during shutdown can post this after the host's services are disposed.
        _appSettings = host.Settings;
        ReadAppearance();
        _appSettings.Saved += () => Avalonia.Threading.Dispatcher.UIThread.Post(ReadAppearance);
    }

    private readonly AppSettingsStore _appSettings;

    /// <summary>The interface zoom (the window applies it).</summary>
    [ObservableProperty] private double _uiScale = UiZoom.Default;

    /// <summary>Tighter rows and controls (the window applies it).</summary>
    [ObservableProperty] private bool _compactDensity;

    /// <summary>Only the pages and cards most streamers need; the rest waits behind "Show more". Remembered in app.json.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowsEverything))]
    private bool _isSimpleView;

    public bool ShowsEverything
    {
        get => !IsSimpleView;
        set
        {
            if (value == ShowsEverything) return;
            _appSettings.Settings.General.SimpleView = !value;
            _appSettings.TrySave();
            IsSimpleView = !value;
        }
    }

    partial void OnIsSimpleViewChanged(bool value)
    {
        foreach (var group in NavGroups) group.ShowPages(value);
    }

    /// <summary>The simple view may keep this card behind "Show more settings".</summary>
    public bool IsExtraCard(string id) => Cards.FirstOrDefault(c => c.Id == id)?.IsExtra == true;

    /// <summary>A link at the end of a section's list to something people look for there.</summary>
    [RelayCommand]
    private void FollowLink(NavLink? link)
    {
        if (link is null) return;
        if (link.Card is { } card) ShowCard(card);
        else if (Pages.FirstOrDefault(p => p.Title == link.Page) is { } page) SelectedPage = page;
    }

    internal bool RemembersMorePages(string section) => _host.Settings.Settings.General.MorePages.Contains(section);

    internal void RememberMorePages(string section, bool open)
    {
        var sections = _host.Settings.Settings.General.MorePages;
        if (open == sections.Contains(section)) return;
        if (open) sections.Add(section);
        else sections.Remove(section);
        _host.Settings.TrySave();
    }

    private void ReadAppearance()
    {
        var general = _appSettings.Settings.General;
        UiScale = UiZoom.Normalize(general.UiScale);
        CompactDensity = general.CompactDensity;
        IsSimpleView = general.SimpleView == true;
    }

    /// <summary>Applies and remembers a zoom (the zoom keys; the Settings page saves its own).</summary>
    public void SetUiScale(double scale)
    {
        var value = UiZoom.Normalize(scale);
        if (value == UiScale) return;
        UiScale = value;
        _appSettings.Settings.General.UiScale = value;
        _appSettings.TrySave();
    }

    /// <summary>
    /// The window shortcuts' commands by <see cref="AppShortcut.Id"/> (<see cref="AppShortcuts.Window"/>); the window
    /// turns them into KeyBindings.
    /// </summary>
    public IReadOnlyDictionary<string, System.Windows.Input.ICommand> ShortcutCommands { get; }

    /// <summary>
    /// True while a text field has focus (set by the window). The Ctrl+Alt shortcuts then stay out of the way: on many
    /// layouts AltGr arrives as Ctrl+Alt (AltGr+E types €), so a KeyBinding would swallow the character.
    /// </summary>
    public Func<bool> IsTypingText { get; set; } = () => false;

    private bool NotTyping() => !IsTypingText();

    /// <summary>Result of the last Ctrl+S (also shown as an in-app toast when available).</summary>
    [ObservableProperty] private string _saveStatus = "";

    /// <summary>Ctrl+S: writes every pending change to disk now (stores also save on their own within a second).</summary>
    public void SaveAll()
    {
        var log = _host.Get<AppLog>();
        try
        {
            _host.Get<ProfileService>().Flush();
            _host.Get<Cuebot.Core.Users.GroupStore>().Flush();
            _host.Get<Cuebot.Core.Users.UserRegistry>().Flush();
            SaveStatus = _host.Settings.TrySave()
                ? $"Saved at {DateTime.Now:HH:mm:ss}"
                : "Saved, but the app settings could not be written (see the log)";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            SaveStatus = "Save failed: " + ex.Message;
            log.Error("Cuebot", "Save failed", ex);
        }
        log.Info("Cuebot", SaveStatus);
        var toast = _host.Get<Cuebot.Core.Desktop.Notifications.IToastPresenter>();
        if (toast.IsAvailable)
            toast.Show(new Cuebot.Core.Desktop.Notifications.DesktopNotification("Cuebot", SaveStatus) { DurationSeconds = 2 }, () => { });
    }

    public DashboardViewModel Dashboard { get; }
    public SettingsViewModel Settings { get; }

    /// <summary>Problem reports, crash banner and update checks.</summary>
    public Cuebot.App.ViewModels.Support.SupportViewModel Support { get; }

    /// <summary>Every page, flat (registration order).</summary>
    public IReadOnlyList<PageViewModel> Pages { get; }

    /// <summary>The sections: the icon rail shows them, the section list shows the current one's pages.</summary>
    public IReadOnlyList<NavGroupViewModel> NavGroups { get; }

    public IEnumerable<NavGroupViewModel> RailTop => NavGroups.Where(g => !g.IsBottom);
    public IEnumerable<NavGroupViewModel> RailBottom => NavGroups.Where(g => g.IsBottom);

    /// <summary>The bottom bar: connections, counts, uptime, warnings.</summary>
    public StatusBarViewModel Status { get; }

    public string Version => BackupService.Version;

    // ---- a restore that failed at start ----

    private readonly BackupService _backups;

    /// <summary>What to tell about a backup that could not be restored at start ("" when nothing failed).</summary>
    public string RestoreProblem => _backups.FailedRestore is { } f
        ? $"{Path.GetFileName(f.Zip)} could not be restored. Your data is as it was before. {f.Message}" : "";
    public bool HasRestoreProblem => _backups.FailedRestore is not null;
    public IRelayCommand DismissRestoreProblemCommand { get; }
    public IRelayCommand OpenBackupsCommand { get; }

    private void DismissRestoreProblem()
    {
        try { _backups.DismissFailedRestore(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // shown again at the next start
    }

    private void RaiseRestoreProblem()
    {
        OnPropertyChanged(nameof(RestoreProblem));
        OnPropertyChanged(nameof(HasRestoreProblem));
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageDescription), nameof(ShowGroupInHeader))]
    private PageViewModel _selectedPage;

    /// <summary>The section of the selected page.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowGroupInHeader))]
    private NavGroupViewModel? _currentGroup;

    /// <summary>The header shows "Section / Page", but not the section when it has the page's own name ("Settings / Settings").</summary>
    public bool ShowGroupInHeader => CurrentGroup is { } group && group.Name != SelectedPage.Title;

    public string PageDescription => PageDescriptions.GetValueOrDefault(SelectedPage.Title, "");

    /// <summary>The section list next to the rail; closing it leaves the rail only (remembered in app.json).</summary>
    [ObservableProperty] private bool _isSectionListOpen;

    partial void OnIsSectionListOpenChanged(bool value)
    {
        _host.Settings.Settings.General.CollapseSectionList = !value;
        _host.Settings.TrySave();
    }

    [RelayCommand]
    private void ToggleSectionList() => IsSectionListOpen = !IsSectionListOpen;

    /// <summary>Rail click: the section's last page (its first page the first time).</summary>
    [RelayCommand]
    private void SelectGroup(NavGroupViewModel? group)
    {
        if (group is not null) SelectedPage = group.LastPage ?? group.Pages[0];
    }

    partial void OnSelectedPageChanged(PageViewModel? oldValue, PageViewModel newValue)
    {
        Try(() => oldValue?.OnLeft());
        SyncGroupSelection(newValue);
        Try(newValue.OnEntered);
        OnPropertyChanged(nameof(ShowApprovalNotice));

        // A page that fails here must not stop the change half way (the window would keep showing the old page): the
        // change finishes, and the error is thrown again on its own for the UI thread's handler.
        static void Try(Action step)
        {
            try { step(); }
            catch (Exception ex)
            {
                var error = System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex);
                Avalonia.Threading.Dispatcher.UIThread.Post(error.Throw);
            }
        }
    }

    // ---- Errors in the window that Cuebot survived ----

    /// <summary>Raised when the window should come to the front (it may be minimized or in the tray).</summary>
    public event Action? ShowWindowRequested;

    /// <summary>A toast whose button opens the report form with the error attached. Nothing is sent from here.</summary>
    public void ShowSurvivedError(Cuebot.App.Diagnostics.SurvivedError error)
    {
        var toast = _host.Get<Cuebot.Core.Desktop.Notifications.IToastPresenter>();
        if (!toast.IsAvailable) return;
        var message = "Cuebot hit an error and kept running. If a page looks wrong, open another page, or restart Cuebot when you can.";
        if (error.Path is not null) message += " Send report lets you read the report first.";
        toast.Show(new Cuebot.Core.Desktop.Notifications.DesktopNotification("Something went wrong", message)
        {
            ActionLabel = error.Path is null ? "" : "Send report",
            DurationSeconds = 20,
        }, () =>
        {
            if (error.Path is null) return;
            Support.ReviewError(error.Path);
            ShowCard("support.report");
            ShowCard("support.preview");
            ShowWindowRequested?.Invoke();
        });
    }

    // ---- Mod changes waiting for approval: a strip above every page, a sidebar badge and a notification ----

    private const string ApprovalToastId = "mod-portal-approval";
    private ModPortalViewModel? _modPortal;

    /// <summary>What waits for approval, for the strip above the page ("" when nothing does).</summary>
    public string ApprovalNotice => _modPortal?.PendingSummary ?? "";

    /// <summary>The strip shows while something waits, except on the Mod portal page itself (the list is there).</summary>
    public bool ShowApprovalNotice => ApprovalNotice.Length > 0 && !ReferenceEquals(SelectedPage, _modPortal);

    [RelayCommand]
    private void ReviewApprovals()
    {
        if (_modPortal is not null) SelectedPage = _modPortal;
    }

    /// <summary>
    /// A mod's change that waits for approval used to show only in a card far down the Mod portal page, so nobody
    /// noticed it (2026-11-14). Now it also shows above every page, as a count in the sidebar, and as a notification.
    /// </summary>
    private void WatchModApprovals(AppHost host)
    {
        _modPortal = Pages.OfType<ModPortalViewModel>().FirstOrDefault();
        if (_modPortal is null) return;
        _modPortal.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(ModPortalViewModel.PendingSummary)) return;
            OnPropertyChanged(nameof(ApprovalNotice));
            OnPropertyChanged(nameof(ShowApprovalNotice));
        };
        var log = host.Get<AppLog>();
        host.Get<Cuebot.Portal.Changes.PortalChanges>().StreamerNotice += change =>
        {
            var pending = change.Status == Cuebot.Portal.Changes.ChangeStatus.Pending;
            var text = pending
                ? ModPortalViewModel.Wants(change) + " Open the Mod portal page to approve or reject it."
                : ModPortalViewModel.Did(change) + " It is live.";
            log.Info("Mod portal", text);
            _ = NotifyAsync(host, new Cuebot.Core.Desktop.Notifications.DesktopNotification(
                pending ? "A mod's change is waiting for you" : "A mod changed something", text) { Id = ApprovalToastId, DurationSeconds = 10 }, log);
        };
        host.Get<Cuebot.Core.Events.EventBus>().Subscribe(e =>
        {
            if (e.Type == Cuebot.Core.Desktop.Notifications.DesktopEvents.ToastActivated
                && string.Equals(e.Args.GetValueOrDefault("toastId") as string, ApprovalToastId, StringComparison.Ordinal))
                Avalonia.Threading.Dispatcher.UIThread.Post(ReviewApprovals);
        });
    }

    // ---- Cuebot's own requests (e.g. switch the category to the game being played) ----

    private Cuebot.Core.Requests.StreamRequests? _requests;

    /// <summary>The oldest request waiting for a yes, shown in a strip above every page.</summary>
    public Cuebot.Core.Requests.StreamRequest? CurrentRequest => _requests?.Pending.FirstOrDefault();

    public bool HasRequest => CurrentRequest is not null;

    public string RequestText => CurrentRequest is { } r ? (r.Detail.Length > 0 ? $"{r.Title}  {r.Detail}" : r.Title) : "";

    public string RequestAcceptLabel => CurrentRequest?.AcceptLabel ?? "Allow";

    public string RequestRememberLabel => CurrentRequest?.Remember ?? "";

    public bool HasRequestRemember => RequestRememberLabel.Length > 0;

    [RelayCommand]
    private Task AcceptRequest() => AnswerRequestAsync(Cuebot.Core.Requests.RequestAnswer.Accept);

    [RelayCommand]
    private Task AlwaysRequest() => AnswerRequestAsync(Cuebot.Core.Requests.RequestAnswer.AcceptAndRemember);

    [RelayCommand]
    private Task DeclineRequest() => AnswerRequestAsync(Cuebot.Core.Requests.RequestAnswer.Decline);

    private async Task AnswerRequestAsync(Cuebot.Core.Requests.RequestAnswer answer)
    {
        if (_requests is null || CurrentRequest is not { } r) return;
        var outcome = await _requests.AnswerAsync(r.Id, answer, "You (desktop)");
        // The strip goes away with the answer, so say how it went in a short in-app notice.
        var toast = _host.Get<Cuebot.Core.Desktop.Notifications.IToastPresenter>();
        if (toast.IsAvailable)
            toast.Show(new Cuebot.Core.Desktop.Notifications.DesktopNotification("Cuebot", outcome.Message) { DurationSeconds = 4 }, () => { });
    }

    private void RequestsChanged()
    {
        foreach (var name in (string[])[nameof(CurrentRequest), nameof(HasRequest), nameof(RequestText), nameof(RequestAcceptLabel),
                     nameof(RequestRememberLabel), nameof(HasRequestRemember)])
            OnPropertyChanged(name);
    }

    private void WatchRequests(AppHost host)
    {
        _requests = host.Get<Cuebot.Core.Requests.StreamRequests>();
        var log = host.Get<AppLog>();
        _requests.Changed += () => Avalonia.Threading.Dispatcher.UIThread.Post(RequestsChanged);
        _requests.Added += r => _ = NotifyAsync(host, new Cuebot.Core.Desktop.Notifications.DesktopNotification("Cuebot needs a yes",
            r.Detail.Length > 0 ? $"{r.Title} {r.Detail}" : r.Title) { Id = "cuebot-request", DurationSeconds = 15 }, log);
        RequestsChanged();
    }

    private const string ModerationToastId = "moderation.linked";

    /// <summary>
    /// Linked actions by mods, automatic mirroring and accounts newly linked to a banned person (identity links,
    /// docs/design/UNIFIED_MOD_CHAT_PLAN.md section 7.4) notify the streamer, like "Live and tell me" changes. Clicking the
    /// notification opens the Chat page, where the mod log has "Undo incident".
    /// </summary>
    private void WatchModerationNotices(AppHost host)
    {
        if (host.GetAll<Cuebot.Core.Chat.Moderation.ModerationService>().FirstOrDefault() is not { } moderation) return;
        var log = host.Get<AppLog>();
        moderation.StreamerNotice += notice =>
        {
            log.Info("Moderation", $"{notice.Title}: {notice.Message}");
            _ = NotifyAsync(host, new Cuebot.Core.Desktop.Notifications.DesktopNotification(notice.Title, notice.Message)
            {
                Id = ModerationToastId,
                DurationSeconds = 10,
            }, log);
        };
        host.Get<Cuebot.Core.Events.EventBus>().Subscribe(e =>
        {
            if (e.Type == Cuebot.Core.Desktop.Notifications.DesktopEvents.ToastActivated
                && string.Equals(e.Args.GetValueOrDefault("toastId") as string, ModerationToastId, StringComparison.Ordinal))
                Avalonia.Threading.Dispatcher.UIThread.Post(() => SelectedPage = Pages.FirstOrDefault(p => p.Title == "Chat") ?? SelectedPage);
        });
    }

    private static async Task NotifyAsync(AppHost host, Cuebot.Core.Desktop.Notifications.DesktopNotification notification, AppLog log)
    {
        try
        {
            await host.Get<Cuebot.Core.Desktop.Notifications.INotifier>().ShowAsync(notification).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or System.ComponentModel.Win32Exception)
        {
            log.Debug("Mod portal", "Could not show the notification: " + ex.Message);
        }
    }

    /// <summary>Shows a page (and its section).</summary>
    public void Navigate(PageViewModel page) => SelectedPage = page;

    /// <summary>The jump box's entries (Ctrl+K): the pages in rail order, then the cards they show now, then the other profiles.</summary>
    public IReadOnlyList<string> JumpTargets =>
    [
        .. NavGroups.SelectMany(g => g.Pages).Select(p => p.Title),
        .. NavGroups.SelectMany(g => g.Pages).SelectMany(p => CardsOf(p).Where(c => !p.HidesCard(c.Id))).Select(c => c.JumpText),
        .. ProfileJumpTargets,
    ];

    /// <summary>What pages show changes (OBS connects): the jump box looks again when the streamer goes to it.</summary>
    public void RefreshJumpTargets() => OnPropertyChanged(nameof(JumpTargets));

    private static IEnumerable<CardEntry> CardsOf(PageViewModel page) => CardCatalog.On(page.Title).Concat(page.OwnCards);

    /// <summary>Every card the jump box and links can open, page by page in rail order.</summary>
    public IEnumerable<CardEntry> Cards => NavGroups.SelectMany(g => g.Pages).SelectMany(CardsOf);

    /// <summary>Where the window remembers which cards are open (the app settings: the same for every profile).</summary>
    public AppSettingsStore CardMemory => _appSettings;

    /// <summary>A card was asked for and its page is now selected; the window opens the card and scrolls to it.</summary>
    public event Action<CardEntry>? CardRequested;

    /// <summary>Goes to the card's page and opens the card. False when no page has it.</summary>
    public bool ShowCard(string id)
    {
        if (Cards.FirstOrDefault(c => c.Id == id) is not { } card || Pages.FirstOrDefault(p => p.Title == card.Page) is not { } page) return false;
        SelectedPage = page;
        if (id == "dashboard.setup") Dashboard.ShowSetupCommand.Execute(null);   // asked for, so it shows again
        CardRequested?.Invoke(card);
        return true;
    }

    /// <summary>Ctrl+K: the window focuses the jump box.</summary>
    public event Action? JumpRequested;

    /// <summary>F11: the window turns full screen on or off.</summary>
    public event Action? FullScreenRequested;

    /// <summary>
    /// Opens the page with this title (case-insensitive), or else the first page in the jump list whose title contains
    /// it (what the jump box's list shows first); a card's entry also opens that card, and a "Profile: name" entry
    /// switches to that profile. False when there is none.
    /// </summary>
    public bool JumpTo(string? title)
    {
        var text = title?.Trim();
        if (string.IsNullOrEmpty(text)) return false;
        if (JumpToProfile(text)) return true;
        if (Cards.FirstOrDefault(c => string.Equals(c.JumpText, text, StringComparison.OrdinalIgnoreCase)) is { } named) return ShowCard(named.Id);
        var partial = JumpTargets.FirstOrDefault(t => PageSearch.Matches(text, t));
        var page = Pages.FirstOrDefault(p => string.Equals(p.Title, text, StringComparison.OrdinalIgnoreCase))
                   ?? Pages.FirstOrDefault(p => PageSearch.IsNamed(p.Title, text))
                   ?? Pages.FirstOrDefault(p => p.Title == partial);
        if (page is null)
            return partial is not null
                   && (Cards.FirstOrDefault(c => c.JumpText == partial) is { } card ? ShowCard(card.Id) : JumpToProfile(partial));
        SelectedPage = page;
        return true;
    }

    /// <summary>"by Tech Daddy Digital" in the top bar opens Settings (its About tab).</summary>
    [RelayCommand]
    private void OpenAbout()
    {
        Settings.ShowAbout();
        ShowCard("settings.about");
    }

    public NavGroupViewModel? GroupOf(PageViewModel page) => NavGroups.FirstOrDefault(g => g.Pages.Contains(page));

    private IReadOnlyList<NavGroupViewModel> BuildGroups(IReadOnlyList<PageViewModel> pages)
    {
        var groups = new List<NavGroupViewModel>();
        var placed = new HashSet<PageViewModel>();
        foreach (var section in NavLayout)
        {
            var members = section.Titles.Select(t => pages.FirstOrDefault(p => p.Title == t)).OfType<PageViewModel>().ToList();
            placed.UnionWith(members);
            if (members.Count > 0) groups.Add(new NavGroupViewModel(this, section, members));
        }
        var rest = pages.Where(p => !placed.Contains(p)).ToList();
        if (rest.Count > 0)
        {
            var at = groups.FindIndex(g => g.IsBottom);
            groups.Insert(at < 0 ? groups.Count : at,
                new NavGroupViewModel(this, new NavSection(FallbackGroup, FallbackGroup, "ellipsis", []), rest));
        }
        foreach (var group in groups) group.WatchBadges();
        return groups;
    }

    private void SyncGroupSelection(PageViewModel page)
    {
        _syncingSelection = true;
        try
        {
            foreach (var group in NavGroups)
            {
                var contains = group.Pages.Contains(page);
                if (contains) group.Reveal(page);
                group.Selected = contains ? page : null;
                group.IsCurrent = contains;
                if (!contains) continue;
                group.LastPage = page;
                CurrentGroup = group;
            }
        }
        finally
        {
            _syncingSelection = false;
        }
    }

    internal void OnGroupSelected(PageViewModel page)
    {
        if (!_syncingSelection) SelectedPage = page;
    }
}

/// <summary>A rail section and its pages (one row of <see cref="MainWindowViewModel.NavLayout"/>).</summary>
public sealed record NavSection(string Name, string Label, string Icon, string[] Titles, bool Bottom = false)
{
    /// <summary>Pages the simple view keeps behind "Show more pages".</summary>
    public string[] Extras { get; init; } = [];

    /// <summary>Things people look for in this section that live elsewhere.</summary>
    public NavLink[] SeeAlso { get; init; } = [];
}

/// <summary>A link to a page, or to a card on it, in the words of someone looking for it.</summary>
public sealed record NavLink(string Text, string Page, string? Card = null);

/// <summary>A section of the icon rail. Its list box selection mirrors the window's selected page.</summary>
public sealed partial class NavGroupViewModel(MainWindowViewModel owner, NavSection section, IReadOnlyList<PageViewModel> pages) : ObservableObject
{
    public string Name { get; } = section.Name;

    /// <summary>Short label under the rail icon.</summary>
    public string Label { get; } = section.Label;

    /// <summary>Lucide icon name.</summary>
    public string Icon { get; } = section.Icon;

    /// <summary>Shown at the bottom of the rail (Settings).</summary>
    public bool IsBottom { get; } = section.Bottom;

    public IReadOnlyList<PageViewModel> Pages { get; } = pages;

    /// <summary>The pages the list shows now: all of them, or without the extras nobody asked for yet.</summary>
    public System.Collections.ObjectModel.ObservableCollection<PageViewModel> ShownPages { get; } = [.. pages];

    public IReadOnlyList<NavLink> SeeAlso { get; } = section.SeeAlso;
    public bool HasSeeAlso => SeeAlso.Count > 0;

    private readonly HashSet<PageViewModel> _visited = [];
    private bool _simple;

    /// <summary>"Show more pages" was clicked here (remembered).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MoreText))]
    private bool _isMoreOpen;

    private bool IsExtra(PageViewModel page) => section.Extras.Contains(page.Title);
    public bool HasMore => _simple && (Pages.Count > ShownPages.Count || IsMoreOpen && Pages.Any(IsExtra));
    public string MoreText => IsMoreOpen ? "Show fewer" : $"Show {Pages.Count - ShownPages.Count} more";
    public string MoreTip => "Pages for finer control: " + string.Join(", ", Pages.Where(IsExtra).Select(p => p.Title));

    /// <summary>Applies the simple view (or shows everything).</summary>
    internal void ShowPages(bool simple)
    {
        _simple = simple;
        IsMoreOpen = owner.RemembersMorePages(Name);
        _visited.RemoveWhere(p => p != Selected);
        SyncPages();
    }

    /// <summary>A page that is gone to (search, a link) shows in the list from then on.</summary>
    internal void Reveal(PageViewModel page)
    {
        if (_visited.Add(page)) SyncPages();
    }

    [RelayCommand]
    private void ToggleMore()
    {
        IsMoreOpen = !IsMoreOpen;
        owner.RememberMorePages(Name, IsMoreOpen);
        if (!IsMoreOpen) _visited.RemoveWhere(p => p != Selected);
        SyncPages();
    }

    /// <summary>Adds and removes single pages, so the list box keeps its selection.</summary>
    private void SyncPages()
    {
        var wanted = Pages.Where(p => !_simple || IsMoreOpen || !IsExtra(p) || p.HasBadge || _visited.Contains(p)).ToList();
        foreach (var gone in ShownPages.Except(wanted).ToList()) ShownPages.Remove(gone);
        for (var i = 0; i < wanted.Count; i++)
            if (i >= ShownPages.Count || ShownPages[i] != wanted[i]) ShownPages.Insert(i, wanted[i]);
        foreach (var name in (string[])[nameof(HasMore), nameof(MoreText), nameof(IsMoreOpen)]) OnPropertyChanged(name);
    }

    /// <summary>True when a page in this section shows a badge (a dot on the rail icon).</summary>
    public bool HasBadge => Pages.Any(p => p.HasBadge);

    /// <summary>The section's name, with the dot's meaning in words.</summary>
    public string AccessibleName => HasBadge ? $"{Name}: something waits for you" : Name;

    /// <summary>Call once: keeps <see cref="HasBadge"/> current.</summary>
    internal void WatchBadges()
    {
        foreach (var page in Pages)
            page.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(PageViewModel.HasBadge)) SyncPages();
                if (e.PropertyName == nameof(PageViewModel.HasBadge)) OnPropertyChanged(nameof(HasBadge));
                if (e.PropertyName == nameof(PageViewModel.HasBadge)) OnPropertyChanged(nameof(AccessibleName));
            };
    }

    [ObservableProperty] private PageViewModel? _selected;

    /// <summary>True for the selected page's section (highlighted in the rail).</summary>
    [ObservableProperty] private bool _isCurrent;

    /// <summary>The page shown when the section is picked in the rail.</summary>
    public PageViewModel? LastPage { get; set; }

    partial void OnSelectedChanged(PageViewModel? value)
    {
        if (value is not null) owner.OnGroupSelected(value);
    }
}
