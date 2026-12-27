using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Scripting.Compat;
using Cuebot.Server.SpeakerBot;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Server;

/// <summary>
/// The Cuebot services the servers expose. With a provider they are resolved on first use: the servers' script
/// functions and sub-actions are created while the action engine is being built, so eager resolution would loop.
/// Tests set them directly. Optional ones may be null; requests that need them return empty results.
/// </summary>
public sealed class ServerServices
{
    private readonly IServiceProvider? _provider;
    private ActionEngine? _engine;
    private ProfileService? _profile;
    private GlobalVariables? _globals;
    private EventBus? _bus;
    private AppLog? _log;
    private UserVariables? _userVariables;
    private UserRegistry? _users;
    private CommandStore? _commands;
    private ChatHub? _chat;
    private CodeTriggerRegistry? _codeTriggers;
    private ISpeakerBackend? _speaker;
    private IReadOnlyList<IConnectionStatus>? _connections;
    private Cuebot.Core.Credits.ICreditsSource? _credits;
    private Registry? _registry;
    private TimerService? _timers;
    private Cuebot.Core.Transfer.TransferService? _transfer;
    private Cuebot.Core.Scripting.ScriptApi? _scripts;
    private Mcp.IFeatureRequestSender? _featureRequests;
    private Mcp.IMediaEditor? _mediaEditor;

    public ServerServices()
    {
    }

    public ServerServices(IServiceProvider provider) => _provider = provider;

    public ActionEngine Engine { get => _engine ??= Required<ActionEngine>(); init => _engine = value; }
    public ProfileService Profile { get => _profile ??= Required<ProfileService>(); init => _profile = value; }
    public GlobalVariables Globals { get => _globals ??= Required<GlobalVariables>(); init => _globals = value; }
    public EventBus Bus { get => _bus ??= Required<EventBus>(); init => _bus = value; }
    public AppLog Log { get => _log ??= _provider?.GetService<AppLog>() ?? new AppLog(); init => _log = value; }
    public UserVariables? UserVariables { get => _userVariables ??= _provider?.GetService<UserVariables>(); init => _userVariables = value; }
    public UserRegistry? Users { get => _users ??= _provider?.GetService<UserRegistry>(); init => _users = value; }
    public CommandStore? Commands { get => _commands ??= _provider?.GetService<CommandStore>(); init => _commands = value; }
    public ChatHub? Chat { get => _chat ??= _provider?.GetService<ChatHub>(); init => _chat = value; }

    public CodeTriggerRegistry CodeTriggers
    {
        get => _codeTriggers ??= _provider?.GetService<CodeTriggerRegistry>() ?? new CodeTriggerRegistry();
        init => _codeTriggers = value;
    }

    public ISpeakerBackend? Speaker { get => _speaker ??= _provider?.GetService<ISpeakerBackend>(); init => _speaker = value; }

    /// <summary>The stream credits (wave 4) for GetCredits / TestCredits / ClearCredits.</summary>
    public Cuebot.Core.Credits.ICreditsSource? Credits
    {
        get => _credits ??= _provider?.GetService<Cuebot.Core.Credits.ICreditsSource>();
        init => _credits = value;
    }

    /// <summary>Platform connections (Twitch, YouTube, Kick, OBS...) for GetBroadcaster.</summary>
    public IReadOnlyList<IConnectionStatus> Connections
    {
        get => _connections ??= _provider?.GetServices<IConnectionStatus>().ToArray() ?? [];
        init => _connections = value;
    }

    /// <summary>Trigger and sub-action types, for the REST API / MCP catalogue and action validation.</summary>
    public Registry? Registry { get => _registry ??= _provider?.GetService<Registry>(); init => _registry = value; }

    /// <summary>Files feature requests on GitHub (MCP request_feature); the app provides it.</summary>
    public Mcp.IFeatureRequestSender? FeatureRequests
    {
        get => _featureRequests ??= _provider?.GetService<Mcp.IFeatureRequestSender>();
        init => _featureRequests = value;
    }

    /// <summary>Edits pictures and videos for the Assistant (MCP media_info, edit_image, edit_video); the app provides it.</summary>
    public Mcp.IMediaEditor? MediaEditor
    {
        get => _mediaEditor ??= _provider?.GetService<Mcp.IMediaEditor>();
        init => _mediaEditor = value;
    }

    /// <summary>Timer runtime state (REST API / MCP).</summary>
    public TimerService? Timers { get => _timers ??= _provider?.GetService<TimerService>(); init => _timers = value; }

    /// <summary>Import/export (REST API / MCP).</summary>
    public Cuebot.Core.Transfer.TransferService? Transfer
    {
        get => _transfer ??= _provider?.GetService<Cuebot.Core.Transfer.TransferService>();
        init => _transfer = value;
    }

    /// <summary>Script functions, listed by the REST API / MCP catalogue.</summary>
    public Cuebot.Core.Scripting.ScriptApi? Scripts
    {
        get => _scripts ??= _provider?.GetService<Cuebot.Core.Scripting.ScriptApi>();
        init => _scripts = value;
    }

    /// <summary>Module WebSocket endpoints served on the REST API listener (<c>/api/v1/{name}</c>), e.g. the Stream Deck plugin.</summary>
    public IReadOnlyList<Api.IApiWebSocketRoute> WebSocketRoutes
    {
        get => _webSocketRoutes ??= _provider?.GetServices<Api.IApiWebSocketRoute>().ToArray() ?? [];
        init => _webSocketRoutes = value;
    }

    private IReadOnlyList<Api.IApiWebSocketRoute>? _webSocketRoutes;

    /// <summary>Cuebot Decks, served by the HTTP server at /deck.</summary>
    public Cuebot.Core.Decks.DeckService? Decks { get => _decks ??= _provider?.GetService<Cuebot.Core.Decks.DeckService>(); init => _decks = value; }

    private Cuebot.Core.Decks.DeckService? _decks;

    /// <summary>Subathon timers and points goals (the companion app's dashboard and controls).</summary>
    public Cuebot.Core.Subathon.SubathonService? Subathon
    {
        get => _subathon ??= _provider?.GetService<Cuebot.Core.Subathon.SubathonService>();
        init => _subathon = value;
    }

    private Cuebot.Core.Subathon.SubathonService? _subathon;

    /// <summary>Streamer profiles (personas): which is open, and switching (the companion app switches through the REST API).</summary>
    public Cuebot.Core.Profiles.ProfileSwitcher? Profiles
    {
        get => _profiles ??= _provider?.GetService<Cuebot.Core.Profiles.ProfileSwitcher>();
        init => _profiles = value;
    }

    private Cuebot.Core.Profiles.ProfileSwitcher? _profiles;

    /// <summary>The mod portal's approval queue (the companion app approves mods' changes through the REST API).</summary>
    public Cuebot.Core.Portal.IPortalApprovals? Approvals
    {
        get => _approvals ??= _provider?.GetService<Cuebot.Core.Portal.IPortalApprovals>();
        init => _approvals = value;
    }

    private Cuebot.Core.Portal.IPortalApprovals? _approvals;

    /// <summary>Chat moderation and the mod log (the companion app's Chat tab moderates as the streamer).</summary>
    public Cuebot.Core.Chat.Moderation.ModerationService? Moderation
    {
        get => _moderation ??= _provider?.GetService<Cuebot.Core.Chat.Moderation.ModerationService>();
        init => _moderation = value;
    }

    private Cuebot.Core.Chat.Moderation.ModerationService? _moderation;

    /// <summary>Pronouns (GetUserPronouns; cached pronouns in Streamer.bot user payloads).</summary>
    public Cuebot.Core.Chat.Pronouns.PronounService? Pronouns
    {
        get => _pronouns ??= _provider?.GetService<Cuebot.Core.Chat.Pronouns.PronounService>();
        init => _pronouns = value;
    }

    private Cuebot.Core.Chat.Pronouns.PronounService? _pronouns;

    /// <summary>Platform and 7TV/BTTV/FFZ emotes (TwitchGetEmotes / YouTubeGetEmotes, third-party emotes in chat payloads).</summary>
    public Cuebot.Core.Chat.Emotes.EmoteService? Emotes
    {
        get => _emotes ??= _provider?.GetService<Cuebot.Core.Chat.Emotes.EmoteService>();
        init => _emotes = value;
    }

    private Cuebot.Core.Chat.Emotes.EmoteService? _emotes;

    /// <summary>Overlays, their asset files and the feed to overlay pages (the overlay server).</summary>
    public Cuebot.Core.Overlays.OverlayStore? Overlays
    {
        get => _overlays ??= _provider?.GetService<Cuebot.Core.Overlays.OverlayStore>();
        init => _overlays = value;
    }

    private Cuebot.Core.Overlays.OverlayStore? _overlays;

    public Cuebot.Core.Overlays.Wheels.WheelService? Wheels
    {
        get => _wheels ??= _provider?.GetService<Cuebot.Core.Overlays.Wheels.WheelService>();
        init => _wheels = value;
    }
    private Cuebot.Core.Overlays.Wheels.WheelService? _wheels;

    public Cuebot.Core.Overlays.OverlayLive? OverlayLive
    {
        get => _overlayLive ??= _provider?.GetService<Cuebot.Core.Overlays.OverlayLive>();
        init => _overlayLive = value;
    }
    private Cuebot.Core.Overlays.OverlayLive? _overlayLive;

    public Cuebot.Core.Overlays.AssetStore? OverlayAssets
    {
        get => _overlayAssets ??= _provider?.GetService<Cuebot.Core.Overlays.AssetStore>();
        init => _overlayAssets = value;
    }

    private Cuebot.Core.Overlays.AssetStore? _overlayAssets;

    public Cuebot.Core.Overlays.OverlayFeed? OverlayFeed
    {
        get => _overlayFeed ??= _provider?.GetService<Cuebot.Core.Overlays.OverlayFeed>();
        init => _overlayFeed = value;
    }

    private Cuebot.Core.Overlays.OverlayFeed? _overlayFeed;

    /// <summary>Pause, skip and mute for overlay alert queues (sent to pages when they connect).</summary>
    public Cuebot.Core.Overlays.OverlayAlertQueue? AlertQueue
    {
        get => _alertQueue ??= _provider?.GetService<Cuebot.Core.Overlays.OverlayAlertQueue>();
        init => _alertQueue = value;
    }

    private Cuebot.Core.Overlays.OverlayAlertQueue? _alertQueue;

    /// <summary>The latest poll and prediction from each source (sent to overlay pages when they connect).</summary>
    public Cuebot.Core.Polls.PollTracker? Polls
    {
        get => _polls ??= _provider?.GetService<Cuebot.Core.Polls.PollTracker>();
        init => _polls = value;
    }

    private Cuebot.Core.Polls.PollTracker? _polls;

    /// <summary>Cuebot's own chat polls and predictions.</summary>
    public Cuebot.Core.Polls.ChatPolls? ChatPolls
    {
        get => _chatPolls ??= _provider?.GetService<Cuebot.Core.Polls.ChatPolls>();
        init => _chatPolls = value;
    }

    private Cuebot.Core.Polls.ChatPolls? _chatPolls;

    /// <summary>Cuebot giveaways (their state is sent to overlay pages when they connect).</summary>
    public Cuebot.Core.Giveaways.Giveaways? Giveaways
    {
        get => _giveaways ??= _provider?.GetService<Cuebot.Core.Giveaways.Giveaways>();
        init => _giveaways = value;
    }

    private Cuebot.Core.Giveaways.Giveaways? _giveaways;

    /// <summary>The viewer queue (its state is sent to overlay pages when they connect).</summary>
    public Cuebot.Core.ViewerQueues.ViewerQueue? ViewerQueue
    {
        get => _viewerQueue ??= _provider?.GetService<Cuebot.Core.ViewerQueues.ViewerQueue>();
        init => _viewerQueue = value;
    }

    private Cuebot.Core.ViewerQueues.ViewerQueue? _viewerQueue;

    /// <summary>One-file overlay and widget packages.</summary>
    public Cuebot.Core.Overlays.Sharing.OverlayPackages? Packages
    {
        get => _packages ??= _provider?.GetService<Cuebot.Core.Overlays.Sharing.OverlayPackages>();
        init => _packages = value;
    }
    private Cuebot.Core.Overlays.Sharing.OverlayPackages? _packages;

    /// <summary>The community gallery (GitHub).</summary>
    public Cuebot.Core.Overlays.Sharing.OverlayGallery? Gallery
    {
        get => _gallery ??= _provider?.GetService<Cuebot.Core.Overlays.Sharing.OverlayGallery>();
        init => _gallery = value;
    }
    private Cuebot.Core.Overlays.Sharing.OverlayGallery? _gallery;

    /// <summary>Overlays in the connected StreamElements account (registered by the Donations module).</summary>
    public Cuebot.Core.Overlays.Widgets.IStreamElementsOverlaySource? StreamElementsOverlays
    {
        get => _seOverlays ??= _provider?.GetService<Cuebot.Core.Overlays.Widgets.IStreamElementsOverlaySource>();
        init => _seOverlays = value;
    }
    private Cuebot.Core.Overlays.Widgets.IStreamElementsOverlaySource? _seOverlays;

    /// <summary>Cuebot's speech (aliases, voices, settings).</summary>
    public Cuebot.Speech.SpeechService? Speech
    {
        get => _speech ??= _provider?.GetService<Cuebot.Speech.SpeechService>();
        init => _speech = value;
    }
    private Cuebot.Speech.SpeechService? _speech;

    /// <summary>Global hotkeys.</summary>
    public Cuebot.Core.Desktop.Hotkeys.HotkeyService? Hotkeys
    {
        get => _hotkeys ??= _provider?.GetService<Cuebot.Core.Desktop.Hotkeys.HotkeyService>();
        init => _hotkeys = value;
    }
    private Cuebot.Core.Desktop.Hotkeys.HotkeyService? _hotkeys;

    /// <summary>Quotes (!quote).</summary>
    public Cuebot.Core.Quotes.QuoteStore? Quotes
    {
        get => _quotes ??= _provider?.GetService<Cuebot.Core.Quotes.QuoteStore>();
        init => _quotes = value;
    }
    private Cuebot.Core.Quotes.QuoteStore? _quotes;

    /// <summary>Cuebot points (currencies, balances, leaderboards).</summary>
    public Cuebot.Core.Points.PointsService? Points
    {
        get => _points ??= _provider?.GetService<Cuebot.Core.Points.PointsService>();
        init => _points = value;
    }
    private Cuebot.Core.Points.PointsService? _points;

    /// <summary>User groups (used by command permissions, points multipliers and sub-actions).</summary>
    public GroupStore? Groups
    {
        get => _groups ??= _provider?.GetService<GroupStore>();
        init => _groups = value;
    }
    private GroupStore? _groups;

    /// <summary>The Cuebot points store.</summary>
    public Cuebot.Core.Store.PointsStore? Store
    {
        get => _store ??= _provider?.GetService<Cuebot.Core.Store.PointsStore>();
        init => _store = value;
    }

    private Cuebot.Core.Store.PointsStore? _store;

    /// <summary>Media requests (their state is sent to overlay pages when they connect).</summary>
    public Cuebot.Core.Media.MediaRequests? Media
    {
        get => _media ??= _provider?.GetService<Cuebot.Core.Media.MediaRequests>();
        init => _media = value;
    }

    private Cuebot.Core.Media.MediaRequests? _media;

    /// <summary>The streamer's currency (Spending settings), sent to overlay pages so widgets show money in it.</summary>
    public Cuebot.Core.Spending.SpendingLedger? Spending
    {
        get => _spending ??= _provider?.GetService<Cuebot.Core.Spending.SpendingLedger>();
        init => _spending = value;
    }

    private Cuebot.Core.Spending.SpendingLedger? _spending;

    /// <summary>Stream totals sent to overlay pages when they connect.</summary>
    public Cuebot.Core.Overlays.Session.SessionDataStore? SessionData
    {
        get => _sessionData ??= _provider?.GetService<Cuebot.Core.Overlays.Session.SessionDataStore>();
        init => _sessionData = value;
    }

    private Cuebot.Core.Overlays.Session.SessionDataStore? _sessionData;

    /// <summary>Custom widget code for overlay layers.</summary>
    public Cuebot.Core.Overlays.Widgets.WidgetLibrary? Widgets
    {
        get => _widgets ??= _provider?.GetService<Cuebot.Core.Overlays.Widgets.WidgetLibrary>();
        init => _widgets = value;
    }

    private Cuebot.Core.Overlays.Widgets.WidgetLibrary? _widgets;

    /// <summary>Widget code changes (to reload the overlays that use it).</summary>
    public Cuebot.Core.Overlays.Widgets.WidgetCodeStore? WidgetCode
    {
        get => _widgetCode ??= _provider?.GetService<Cuebot.Core.Overlays.Widgets.WidgetCodeStore>();
        init => _widgetCode = value;
    }

    private Cuebot.Core.Overlays.Widgets.WidgetCodeStore? _widgetCode;

    /// <summary>StreamElements' SE_API.store for widgets.</summary>
    public Cuebot.Core.Overlays.Widgets.WidgetKeyValueStore? WidgetStore
    {
        get => _widgetStore ??= _provider?.GetService<Cuebot.Core.Overlays.Widgets.WidgetKeyValueStore>();
        init => _widgetStore = value;
    }

    private Cuebot.Core.Overlays.Widgets.WidgetKeyValueStore? _widgetStore;

    /// <summary>The element library (the designer lists it and checks layers against it).</summary>
    public Cuebot.Core.Overlays.ElementStore? Elements
    {
        get => _elements ??= _provider?.GetService<Cuebot.Core.Overlays.ElementStore>();
        init => _elements = value;
    }

    private Cuebot.Core.Overlays.ElementStore? _elements;

    /// <summary>Converts emulated events for the widget editor's preview.</summary>
    public Cuebot.Core.Overlays.Events.OverlayEventBridge? OverlayBridge
    {
        get => _overlayBridge ??= _provider?.GetService<Cuebot.Core.Overlays.Events.OverlayEventBridge>();
        init => _overlayBridge = value;
    }

    private Cuebot.Core.Overlays.Events.OverlayEventBridge? _overlayBridge;

    private T Required<T>() where T : notnull =>
        _provider is null
            ? throw new InvalidOperationException($"{typeof(T).Name} was not provided")
            : _provider.GetRequiredService<T>();
}
