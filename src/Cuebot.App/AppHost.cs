using Cuebot.App.Shell;
using Cuebot.App.Shell.GoogleDrive;
using Cuebot.Assistant;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Discord;
using Cuebot.Obs;
using Cuebot.Relay;
using Cuebot.Portal;
using Cuebot.Remote;
using Cuebot.Kick;
using Cuebot.Donations;
using Cuebot.Integrations;
using Cuebot.Rumble;
using Cuebot.Server;
using Cuebot.Scripting;
using Cuebot.Speech;
using Cuebot.Speech.Emotes;
using Cuebot.Controllers;
using Cuebot.Elgato;
using Cuebot.GoXlr;
using Cuebot.Midi;
using Cuebot.StreamApps;
using Cuebot.StreamDeck;
using Cuebot.WaveLink;
using Cuebot.Twitch;
using Cuebot.VoiceControl;
using Cuebot.Webhooks;
using Cuebot.YouTube;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.App;

/// <summary>Composition root: wires core and modules together and owns their lifetime.</summary>
public sealed class AppHost : IAsyncDisposable
{
    private readonly ServiceProvider _services;
    private Task? _disposal;

    private AppHost(ServiceProvider services) => _services = services;

    /// <summary>The tab "Import from another bot", and the Streamer.bot folder on the tab "Import".</summary>
    internal static void AddImportPage(IServiceCollection services) => services
        .AddSingleton<ViewModels.Transfer.StreamerBotFolderViewModel>()
        .AddSingleton<ViewModels.Transfer.MoveReportViewModel>()
        .AddSingleton<ViewModels.Transfer.MoveImportViewModel>()
        .AddSingleton<ViewModels.Transfer.MoveAfterViewModel>()
        .AddSingleton<ViewModels.Transfer.MoveWaitingViewModel>()
        .AddSettingsFile<ViewModels.Transfer.MoveAnswers>("import-answers.json");

    /// <param name="paths">Data folder.</param>
    /// <param name="settings">The shell's already-loaded app.json; loaded from the data folder when null.</param>
    /// <param name="overrides">Last-minute registrations that replace defaults (tests: fake HTTP endpoints).</param>
    public static AppHost Create(AppPaths paths, AppSettingsStore? settings = null, Action<IServiceCollection>? overrides = null)
    {
        var firstRun = !File.Exists(paths.File("actions.json"));
        settings ??= new AppSettingsStore(paths);
        var services = new ServiceCollection()
            .AddCuebotCore(paths)
            .AddTwitch()
            .AddObs()
            .AddSpeech()
            .AddSpeechEmoteNames()
            .AddVoiceControl()   // uses Speech's microphone capture
            .AddScripting()
            .AddRumble()
            .AddYouTube()
            .AddKick()
            .AddDonations()
            .AddIntegrations()
            .AddStreamApps()
            .AddElgato()
            .AddWaveLink()
            .AddGoXlr()
            .AddMidi()
            .AddGameControllers()
            .AddWebhooks()
            .AddDiscordBot()
            .AddServers()
            .AddStreamDeck()
            .AddRemote()     // links to other Cuebot instances (served on the REST API listener)
            .AddPortal()     // the mod portal's members, roles, invites and change log
            .AddAssistant()  // the Assistant page; its tools are the MCP server's
            .AddRelay();   // after every module, so it sees all IWebhookHandlers
        // The App provides the real clipboard and in-app toasts; Core registers no-op defaults (last registration wins).
        services.AddSingleton<Cuebot.Core.Desktop.Clipboard.IClipboardService, Cuebot.App.Views.Extras.Desktop.AvaloniaClipboardService>();
        services.AddSingleton<Cuebot.Core.Desktop.Notifications.IToastPresenter, Cuebot.App.Views.Extras.Desktop.AvaloniaToastPresenter>();
        services.AddSingleton(settings);
        AddImportPage(services);
        services.AddSettingsFile<ViewModels.Chat.ChatPageSettings>("chat-page.json");
        services.AddSettingsFile<ViewModels.Home.DashboardSettings>("dashboard.json");
        services.AddSingleton(_ => new BackupService(paths, () => settings.Settings.Backups.Keep));
        // Its own client: uploads of big backups outlast the shared client's 30 s timeout.
        services.AddSingleton(_ => new GoogleDriveClient(new HttpClient { Timeout = TimeSpan.FromMinutes(30) },
            GoogleDriveEndpoints.Google, TimeProvider.System));
        services.AddSingleton<GoogleDriveBackups>();
        // The Assistant's request_feature tool files through the same intake as Send report.
        services.AddSingleton<Cuebot.Server.Mcp.IFeatureRequestSender>(_ => new Diagnostics.FeatureRequestSender(paths));
        overrides?.Invoke(services);
        var host = new AppHost(services.BuildServiceProvider());
        Platform.StartupWarnings.Attach(host.Get<AppLog>());
        TextCulture.Apply(host.Get<Cuebot.Core.Variables.TextEnvironment>(), settings.Settings.Text.Culture);
        if (firstRun)
        {
            var profile = host.Get<ProfileService>();
            SampleProfile.Seed(profile.Profile);
            profile.NotifyChanged();
        }
        // Every way to import (the page, the REST API, the Assistant's tools) backs up before it replaces anything.
        host.Get<Cuebot.Core.Transfer.TransferService>().BackupBeforeReplace =
            () => settings.Settings.Backups.BeforeImport && host.Backups.HasData ? host.Backups.Create("import").Name : null;
        // The move from another bot always backs up first. One that was cut off is repaired before anything runs or is shown.
        var move = host.Get<Cuebot.Core.Transfer.Profile.Import.ProfileImportService>();
        move.Backup = () => host.Backups.HasData ? host.Backups.CreateComplete(BackupService.BeforeMoveReason).Name : null;
        move.Recover();
        host.Get<Cuebot.Core.Transfer.StreamerBot.Folder.StreamerBotFolderImport>().Backup = move.Backup;
        host.Get<Cuebot.Core.Points.PointsService>().BackupBeforeReset = () => host.Backups.CreateWith("points-reset", Cuebot.Core.Variables.UserVariables.FileName, paths).Name;
        return host;
    }

    public T Get<T>() where T : notnull => _services.GetRequiredService<T>();

    public IEnumerable<T> GetAll<T>() => _services.GetServices<T>();

    public AppSettingsStore Settings => Get<AppSettingsStore>();

    public BackupService Backups => Get<BackupService>();

    public GoogleDriveBackups DriveBackups => Get<GoogleDriveBackups>();

    /// <summary>Starts the engine and auto-connects platforms. Never throws; failures are logged.</summary>
    public async Task StartAsync()
    {
        var log = Get<AppLog>();
        var paths = Get<AppPaths>();
        var profile = paths.Root == paths.Shared ? "" : $", profile: {Path.GetFileName(paths.Root)}";
        log.Info("Cuebot", $"Starting (data folder: {paths.Shared}{profile}, display backend: {Program.BackendName})");
        Get<Cuebot.Core.Chat.ChatHub>();   // created before platforms connect, so no chat is missed
        Get<Cuebot.Core.Chat.Emotes.EmoteService>();   // indexes emote args from the first message on
        // Chat and alerts for overlay widgets. Twitch names go to alejo.io for pronouns only when the streamer turned
        // pronouns on (Chat page options), as the chat page itself does.
        var chatPage = Get<Cuebot.Core.Storage.JsonFile<ViewModels.Chat.ChatPageSettings>>();
        Get<Cuebot.Core.Overlays.Events.OverlayEventBridge>().LookUpPronouns = () => chatPage.Value.ShowPronouns;
        Get<Cuebot.Core.Overlays.Session.SessionDataStore>();   // stream totals for goals and labels
        Get<Cuebot.Core.Points.PointsChatCommands>();   // !points, leaderboards, linking and the points games
        Get<Cuebot.Core.Polls.ChatPolls>();   // polls and predictions (with the tracker) for overlays
        Get<Cuebot.Core.Giveaways.Giveaways>();   // giveaways and the points store hear chat from the start
        Get<Cuebot.Core.Store.PointsStore>();
        Get<Cuebot.Core.Media.MediaRequests>();   // media requests from chat
        Get<ActionEngine>().Start();
        Get<Cuebot.Core.Overlays.Wheels.WheelService>().Start();
        Get<TimerService>().Start();
        Get<Cuebot.Core.Users.ViewerData>().Start();   // YouTube data retention
        GetAll<Cuebot.Core.Users.IdentityLinks>().FirstOrDefault()?.Start();   // link and note retention, YouTube 30-day refresh
        log.Info("Cuebot", $"Stored sign-ins and keys are encrypted (key kept by the {Cuebot.Core.Storage.SecretStore.For(Get<AppPaths>().Root).ProtectorName})");
        var pruned = Cuebot.Core.Storage.DataRetention.PruneDataFolder(Get<AppPaths>(), DateTime.Now);
        if (pruned > 0) log.Info("Cuebot", $"Deleted {pruned} report(s) and cached image(s) older than {Cuebot.Core.Storage.DataRetention.KeepDays} days");
        PruneModLog(log);
        Get<Cuebot.Core.Transfer.Profile.SourceProfileReader>().CleanUp();   // private copies a crash left behind

        WireKickEvents();   // before Kick and the portal relay start, so the first connection already registers

        await Task.WhenAll(
            StartSafely(log, "Twitch", () => Get<TwitchService>().StartAsync()),
            StartSafely(log, "Portal", () => Get<Cuebot.Portal.Members.PortalModeratorCheck>().StartAsync()),
            StartSafely(log, "OBS", () => Get<ObsService>().StartAsync()),
            StartSafely(log, "Rumble", () => Get<RumbleService>().StartAsync()),
            StartSafely(log, "YouTube", () => Get<Cuebot.YouTube.YouTubeService>().StartAsync()),
            StartSafely(log, "Kick", () => Get<Cuebot.Kick.KickService>().StartAsync()),
            StartSafely(log, "TipeeeStream", () => Get<Cuebot.Donations.TipeeeStream.TipeeeStreamService>().StartAsync()),
            StartSafely(log, "DonorDrive", () => Get<Cuebot.Donations.DonorDrive.DonorDriveService>().StartAsync()),
            StartSafely(log, "TreatStream", () => Get<Cuebot.Donations.TreatStream.TreatStreamService>().StartAsync()),
            StartSafely(log, "Pally.gg", () => Get<Cuebot.Donations.Pally.PallyService>().StartAsync()),
            StartSafely(log, "Streamlabs", () => Get<Cuebot.Donations.Streamlabs.StreamlabsService>().StartAsync()),
            StartSafely(log, "StreamElements", () => Get<Cuebot.Donations.StreamElements.StreamElementsService>().StartAsync()),
            StartSafely(log, "VTube Studio", () => Get<Cuebot.Integrations.VTubeStudio.VTubeStudioService>().StartAsync()),
            StartSafely(log, "Voicemod", () => Get<Cuebot.Integrations.Voicemod.VoicemodService>().StartAsync()),
            StartSafely(log, "Pulsoid", () => Get<Cuebot.Integrations.HeartRate.Pulsoid.PulsoidService>().StartAsync()),
            StartSafely(log, "HypeRate", () => Get<Cuebot.Integrations.HeartRate.HypeRate.HypeRateService>().StartAsync()),
            StartSafely(log, "StreamLoots", () => Get<Cuebot.Integrations.StreamLoots.StreamLootsService>().StartAsync()),
            StartSafely(log, "Crowd Control", () => Get<Cuebot.Integrations.CrowdControl.CrowdControlService>().StartAsync()),
            StartSafely(log, "Spotify", () => Get<Cuebot.Integrations.Spotify.SpotifyService>().StartAsync()),
            StartSafely(log, "Now playing", () => Get<Cuebot.Integrations.NowPlaying.NowPlayingService>().StartAsync()),
            StartSafely(log, "Meld Studio", () => Get<Cuebot.StreamApps.Meld.MeldStudioService>().StartAsync()),
            StartSafely(log, "PolyPop", () => Get<Cuebot.StreamApps.PolyPop.PolyPopService>().StartAsync()),
            StartSafely(log, "T.I.T.S.", () => Get<Cuebot.StreamApps.Tits.TitsService>().StartAsync()),
            StartSafely(log, "Lumia Stream", () => Get<Cuebot.StreamApps.Lumia.LumiaService>().StartAsync()),
            StartSafely(log, "OBSBOT", () => Get<Cuebot.StreamApps.Obsbot.ObsbotService>().StartAsync()),
            StartSafely(log, "mtion studio", () => Get<Cuebot.StreamApps.Mtion.MtionService>().StartAsync()),
            StartSafely(log, "veadotube", () => Get<Cuebot.StreamApps.Veadotube.VeadotubeService>().StartAsync()),
            StartSafely(log, "VNyan", () => Get<Cuebot.StreamApps.Vnyan.VnyanService>().StartAsync()),
            StartSafely(log, "VRChat", () => Get<Cuebot.StreamApps.Vrchat.VrchatService>().StartAsync()),
            StartSafely(log, "Warudo", () => Get<Cuebot.StreamApps.Warudo.WarudoService>().StartAsync()),
            StartSafely(log, "PNGTuber Remix", () => Get<Cuebot.StreamApps.PngtuberRemix.PngtuberRemixService>().StartAsync()),
            StartSafely(log, "Animaze", () => Get<Cuebot.StreamApps.Animaze.AnimazeService>().StartAsync()),
            StartSafely(log, "VMC", () => Get<Cuebot.StreamApps.Vmc.VmcService>().StartAsync()),
            StartSafely(log, "nizima LIVE", () => Get<Cuebot.StreamApps.Nizima.NizimaService>().StartAsync()),
            StartSafely(log, "Elgato Lights", () => Get<Cuebot.Elgato.Lights.ElgatoLightsService>().StartAsync()),
            StartSafely(log, "Camera Hub", () => Get<Cuebot.Elgato.CameraHub.CameraHubService>().StartAsync()),
            StartSafely(log, "Wave Link", () => Get<Cuebot.WaveLink.WaveLinkService>().StartAsync()),
            StartSafely(log, "GoXLR", () => Get<Cuebot.GoXlr.GoXlrService>().StartAsync()),
            StartSafely(log, "MIDI", () => Get<Cuebot.Midi.MidiService>().StartAsync()),
            StartSafely(log, "Stream Deck USB", () => Get<Cuebot.StreamDeck.Hid.StreamDeckHidService>().StartAsync()),
            StartSafely(log, "Controllers", () => Get<Cuebot.Controllers.ControllerService>().StartAsync()),
            StartSafely(log, "Voice Control", () =>
            {
                Get<Cuebot.VoiceControl.Wake.WakeWordService>();   // hears every sentence from the first one on
                return Get<Cuebot.VoiceControl.VoiceControlService>().StartAsync();
            }),
            StartSafely(log, "Servers", () => Get<Cuebot.Server.ServerManager>().StartAsync()),
            StartSafely(log, "Discord bot", () => Get<DiscordBotService>().StartAsync()),
            StartSafely(log, "Webhook relay", () => Get<Cuebot.Relay.RelayClient>().StartAsync()),
            StartSafely(log, "Mod portal relay", () => StartPortalRelay()),
            StartSafely(log, "Remote instances", () => Get<RemoteHub>().StartAsync()),
            StartSafely(log, "Hotkeys", () => Get<Cuebot.Core.Desktop.Hotkeys.HotkeyService>().StartAsync()),
            StartSafely(log, "Speech", () => Get<SpeechService>().StartAsync()),
            StartSafely(log, "Python", () => Get<PythonRuntime>().StartAsync()),
            StartSafely(log, "C# precompile", () => Get<Cuebot.Scripting.CSharpPrecompiler>().StartAsync()),
            StartSafely(log, "Watchers", () => Get<Cuebot.Core.SystemTools.WatcherService>().StartAsync()),
            StartSafely(log, "Google Drive backups", () => Get<GoogleDriveBackups>().StartAsync()),
            StartSafely(log, "Audio", () => Get<Cuebot.Speech.AudioOutput>().WarmUpAsync()));   // first sound plays without device-open delay

        Get<EventBus>().Publish(new BotEvent(CoreEvents.AppStarted));
        Get<Cuebot.Core.Profiles.ProfileSwitcher>().PublishStarted();
    }

    /// <summary>Webhooks from the shared portal relay go through the webhook relay client's handlers and history.</summary>
    private Task StartPortalRelay()
    {
        var portal = Get<Cuebot.Portal.Relay.PortalRelayClient>();
        var relay = Get<Cuebot.Relay.RelayClient>();
        portal.WebhookSink = relay.DeliverAsync;
        return portal.StartAsync();
    }

    /// <summary>
    /// Kick's official events for streamers on the built-in Kick app come through Cuebot's shared intake and the portal
    /// relay (src/Cuebot.Kick/PROTOCOL.md section 3): the relay registers the broadcaster whenever Kick wants that, and
    /// tells the Kick page how it went.
    /// </summary>
    private void WireKickEvents()
    {
        var portal = Get<Cuebot.Portal.Relay.PortalRelayClient>();
        var kick = Get<Cuebot.Kick.KickService>();
        portal.KickRouteToken = kick.GetSharedEventsTokenAsync;
        portal.KickRouteWanted = () => kick.WantsSharedEvents;
        portal.KickRouteStatusChanged += kick.SetSharedEventsStatus;
        kick.SharedEventsChanged += () => _ = portal.RefreshKickRouteAsync();
    }

    /// <summary>Applies the mod log's retention once at start; a broken or newer database is logged, never fatal.</summary>
    private void PruneModLog(AppLog log)
    {
        try
        {
            var moderation = GetAll<Cuebot.Core.Chat.Moderation.ModerationService>().FirstOrDefault();
            var changed = moderation?.ApplyRetention(DateTimeOffset.UtcNow) ?? 0;
            if (changed > 0) log.Info("Moderation", $"Blanked personal details in {changed} old mod log row(s)");
        }
        catch (Exception ex)
        {
            log.Error("Moderation", "Could not open or prune the mod log", ex);
        }
    }

    private static async Task StartSafely(AppLog log, string name, Func<Task> start)
    {
        try { await start(); }
        catch (Exception ex) { log.Error(name, "Failed to start", ex); }
    }

    /// <summary>
    /// Flushes every store, then disposes all services. Safe to call more than once and from any thread: later calls
    /// return the first call's task. Callers on the UI thread should not block on it (see <see cref="ShutDown"/>).
    /// </summary>
    public ValueTask DisposeAsync()
    {
        lock (_services) _disposal ??= Task.Run(DisposeCoreAsync);
        return new ValueTask(_disposal);
    }

    /// <summary>Synchronous shutdown for the end of <c>Main</c>: runs the disposal off any UI context, with a time limit.</summary>
    public bool ShutDown(TimeSpan timeout)
    {
        try
        {
            return DisposeAsync().AsTask().Wait(timeout);
        }
        catch (AggregateException)
        {
            return true;   // disposal failed but finished; errors were logged where possible
        }
    }

    private async Task DisposeCoreAsync()
    {
        try
        {
            Get<AppLog>().Info("Cuebot", "Shutting down");
            Get<ProfileService>().Flush();
            Get<AppSettingsStore>().TrySave();
        }
        catch (ObjectDisposedException) { }
        await _services.DisposeAsync();
    }
}
