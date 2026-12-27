using System.Collections.Concurrent;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Scripting;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Scripting;
using Cuebot.Scripting.Compat;
using Cuebot.Server.SpeakerBot;

namespace Cuebot.Server.Tests;

/// <summary>Real core services (engine, variables, users, commands, chat) with fakes for chat sending and speech.</summary>
internal sealed class TestBot : IAsyncDisposable
{
    public TestBot(ServerSettings? settings = null, TestBotOptions? options = null)
    {
        options ??= new TestBotOptions();
        Bus = new EventBus(Log);
        Profile = new ProfileService(null, Log);
        Globals = new GlobalVariables(null, Log);
        UserVariables = new UserVariables(null, Log);
        Users = new UserRegistry(null, Bus, Log);
        Groups = new GroupStore(null, Log, Bus);
        Commands = new CommandStore(null, Log);
        Chat = new ChatHub(Bus, Log, [ChatAdapter], [Sender]);
        ModLog = new Cuebot.Core.Chat.Moderation.ModLog(Path.Combine(Path.GetTempPath(), $"cuebot-modlog-{Guid.NewGuid():N}.db"));
        Moderation = new Cuebot.Core.Chat.Moderation.ModerationService(
            new Cuebot.Core.Chat.Moderation.ChatModerationService([Moderator], []), ModLog, Chat);
        CodeTriggers = new CodeTriggerRegistry();

        Api = new ScriptApi([new CoreScriptFunctions(), new VariableScriptFunctions(UserVariables), Functions, .. options.Functions]);
        Scripts = new CSharpScriptEngine(Api, new CphServices(new LateProvider(this)));
        Registry = new Registry([Capture, new CSharpCodeSubAction(Scripts), new LogSubAction(), new IfSubAction(), new DelaySubAction(), new RunActionSubAction(Profile)],
            [.. PlatformTriggers, .. options.Triggers], [new CodeTriggerProvider(CodeTriggers), new CommandTriggers(Commands), new CoreTriggers(Profile)]);
        Timers = new TimerService(Profile, Bus);
        Transfer = new Cuebot.Core.Transfer.TransferService(Profile, Commands, Globals, () => Registry);
        Engine = new ActionEngine(Bus, Profile, Registry, Globals, Log);
        Engine.Start();
        Engine.RunCompleted += r => Runs.Enqueue(r);

        Services = new ServerServices
        {
            Engine = Engine, Profile = Profile, Globals = Globals, Bus = Bus, Log = Log, UserVariables = UserVariables,
            Users = Users, Commands = Commands, Chat = Chat, CodeTriggers = CodeTriggers, Speaker = Speaker,
            Credits = Credits, Registry = Registry, Timers = Timers, Transfer = Transfer, Scripts = Api,
            Connections = [Twitch, new FakeConnection("YouTube", ConnectionState.Disconnected), new FakeConnection("Donations", ConnectionState.Disconnected, setUp: true), Obs],
            Pronouns = options.Pronouns, Emotes = options.Emotes?.Invoke(Bus, Log),
            Wheels = options.WheelPaths is { } paths ? new(paths, Log, Elements, Bus, OverlayFeed, () => Engine) : null,
            Overlays = Overlays, OverlayLive = OverlayLive, OverlayAssets = OverlayAssets, OverlayFeed = OverlayFeed, SessionData = SessionData, Spending = Spending,
            Widgets = Widgets, WidgetCode = WidgetCode, WidgetStore = WidgetStore, OverlayBridge = OverlayBridge, Elements = Elements,
            AlertQueue = AlertQueue, Polls = Polls, ChatPolls = ChatPolls, Giveaways = Giveaways, Store = Store, Media = Media, ViewerQueue = ViewerQueue,
            Quotes = Quotes, Points = Points, Groups = Groups, Packages = Packages, Gallery = Gallery, StreamElementsOverlays = StreamElements,
            Speech = Speech, Hotkeys = Hotkeys, Decks = Decks, Subathon = Subathon, Approvals = Approvals, Moderation = Moderation,
            Profiles = Profiles, FeatureRequests = FeatureRequests, MediaEditor = MediaEditor,
        };
        Emotes = Services.Emotes;
        Manager = new ServerManager(null, Services);
        if (settings is not null) Copy(settings, Manager.Settings);
        Bus.Subscribe(e => Events.Enqueue(e));
    }

    /// <summary>Stand-ins for some platform modules' triggers, so GetEvents lists their events as in the app.</summary>
    internal static readonly ITriggerType[] PlatformTriggers =
    [
        .. new[]
        {
            "twitch.chatMessage", "twitch.follow", "twitch.sub", "twitch.resub", "twitch.subGift", "twitch.giftBomb",
            "twitch.cheer", "twitch.raid", "twitch.rewardRedemption", "twitch.emoteModeOn", "youtube.chatMessage",
            "youtube.superChat", "youtube.newSponsor", "kick.chatMessage", "kick.subscription", "users.firstWords",
            "slobs.streamStarted", "obs.streamStarted", "tits.itemHit", "pulsoid.heartRate",
        }.Select(t => (ITriggerType)new EventTriggerType(t, "Test", t, t)),
    ];

    public AppLog Log { get; } = new();
    public Cuebot.Core.Overlays.OverlayStore Overlays { get; } = new(null, new AppLog());
    private Cuebot.Core.Overlays.OverlayLive? _live;
    public Cuebot.Core.Overlays.OverlayLive OverlayLive => _live ??= new(Overlays, Widgets, Bus);
    public Cuebot.Core.Overlays.AssetStore OverlayAssets { get; } = new(null);
    public Cuebot.Core.Overlays.ElementStore Elements { get; } = new(null, new AppLog());
    public Cuebot.Core.Overlays.Widgets.WidgetCodeStore WidgetCode { get; } = new(null);
    public Cuebot.Core.Overlays.Widgets.WidgetKeyValueStore WidgetStore { get; } = new(null, new AppLog());
    public Cuebot.Core.Overlays.Widgets.WidgetLibrary Widgets => _widgets ??= new(Overlays, Elements, WidgetCode);
    private Cuebot.Core.Overlays.Widgets.WidgetLibrary? _widgets;
    public Cuebot.Core.Overlays.Events.OverlayEventBridge OverlayBridge => _overlayBridge ??= new(Bus, OverlayFeed, [], Log);
    private Cuebot.Core.Overlays.Events.OverlayEventBridge? _overlayBridge;
    public Cuebot.Core.Overlays.OverlayAlertQueue AlertQueue => _alertQueue ??= new(OverlayFeed);
    public Cuebot.Core.Polls.PollTracker Polls => _polls ??= new(Bus, OverlayFeed, [], Log);
    private Cuebot.Core.Polls.PollTracker? _polls;

    /// <summary>Cuebot chat polls, without points (predictions answer that points are needed).</summary>
    public Cuebot.Core.Polls.ChatPolls ChatPolls => _chatPolls ??= new(null, Log, Bus, Polls);
    private Cuebot.Core.Polls.ChatPolls? _chatPolls;

    public Cuebot.Core.Overlays.Sharing.OverlayPackages Packages => _packages ??= new(Overlays, Elements, WidgetCode, OverlayAssets, Widgets);
    private Cuebot.Core.Overlays.Sharing.OverlayPackages? _packages;

    /// <summary>The community gallery, served from <see cref="GalleryFiles"/> (path → bytes) instead of GitHub.</summary>
    public Dictionary<string, byte[]> GalleryFiles { get; } = new(StringComparer.Ordinal);
    public Cuebot.Core.Overlays.Sharing.OverlayGallery Gallery =>
        _gallery ??= new(new HttpClient(new GalleryHandler(GalleryFiles)), new Uri("https://gallery.test/"));
    private Cuebot.Core.Overlays.Sharing.OverlayGallery? _gallery;

    /// <summary>A StreamElements account with the overlays in <see cref="FakeStreamElements.Overlays"/>.</summary>
    public FakeStreamElements StreamElements { get; } = new();

    /// <summary>A connection that connect_service can start and stop.</summary>
    public FakeConnectable Obs { get; } = new("OBS");
    public FakeConnection Twitch { get; } = new("Twitch", ConnectionState.Connected);

    /// <summary>Speech with one fake engine ("fake": voices Ann and Bob) and no audio output; settings in a temp file.</summary>
    public Cuebot.Speech.SpeechService Speech => _speech ??= new(
        new Cuebot.Core.Storage.JsonFile<Cuebot.Speech.SpeechSettings>(Path.Combine(Path.GetTempPath(), $"cuebot-speech-{Guid.NewGuid():N}.json"), Log),
        [new FakeVoices()], new SilentPlayer(), Bus, Log);
    private Cuebot.Speech.SpeechService? _speech;

    public Cuebot.Core.Desktop.Hotkeys.HotkeyService Hotkeys => _hotkeys ??= new(null, new Cuebot.Core.Desktop.Hotkeys.UnavailableGlobalHotkeys("test"), Bus, Log);
    private Cuebot.Core.Desktop.Hotkeys.HotkeyService? _hotkeys;

    public Cuebot.Core.Decks.DeckService Decks => _decks ??= new(null, Bus, Log);
    private Cuebot.Core.Decks.DeckService? _decks;

    public Cuebot.Core.Quotes.QuoteStore Quotes => _quotes ??= new(null, Log, Bus);
    private Cuebot.Core.Quotes.QuoteStore? _quotes;

    public Cuebot.Core.Points.PointsService Points => _points ??= new(UserVariables, null, Bus, Log);
    private Cuebot.Core.Points.PointsService? _points;
    public Cuebot.Core.Giveaways.Giveaways Giveaways => _giveaways ??= new(null, Log, Bus, OverlayFeed, Points);
    private Cuebot.Core.Giveaways.Giveaways? _giveaways;
    public Cuebot.Core.Store.PointsStore Store => _store ??= new(null, Log, Bus, Points, OverlayFeed, profile: Profile);

    /// <summary>Media requests; video ids starting with "ok" exist (titled "Video " + id), any other is refused.</summary>
    public Cuebot.Core.Media.MediaRequests Media => _media ??= new(null, Log, Bus, OverlayFeed, new FakeMediaLookup(), Points);
    private Cuebot.Core.Media.MediaRequests? _media;

    public Cuebot.Core.ViewerQueues.ViewerQueue ViewerQueue => _viewerQueue ??= new(null, Log, Bus, OverlayFeed);
    private Cuebot.Core.ViewerQueues.ViewerQueue? _viewerQueue;
    private Cuebot.Core.Store.PointsStore? _store;
    private Cuebot.Core.Overlays.OverlayAlertQueue? _alertQueue;
    public Cuebot.Core.Overlays.OverlayFeed OverlayFeed => _overlayFeed ??= new Cuebot.Core.Overlays.OverlayFeed(Log);
    private Cuebot.Core.Overlays.OverlayFeed? _overlayFeed;
    public Cuebot.Core.Overlays.Session.SessionDataStore SessionData => _sessionData ??= new(null, Log, Bus, OverlayFeed, null,
        sources: [new Cuebot.Core.Subathon.SubathonSessionData(Subathon, TimeProvider.System), new Cuebot.Core.Spending.SpendingSessionData(Spending)]);

    /// <summary>Purchases kept in memory; exchange rates never answer (US dollars need none).</summary>
    public Cuebot.Core.Spending.SpendingLedger Spending => _spending ??= new(null, null, Bus, Log, new NoRates());
    private Cuebot.Core.Spending.SpendingLedger? _spending;
    private sealed class NoRates : Cuebot.Core.Spending.IExchangeRateSource
    {
        public Task<Cuebot.Core.Spending.ExchangeRateTable?> FetchAsync(string baseCurrency, CancellationToken ct) =>
            Task.FromResult<Cuebot.Core.Spending.ExchangeRateTable?>(null);
    }

    public Cuebot.Core.Subathon.SubathonService Subathon => _subathon ??= new(null, Chat, Bus, Log);
    private Cuebot.Core.Subathon.SubathonService? _subathon;
    private Cuebot.Core.Overlays.Session.SessionDataStore? _sessionData;
    public Cuebot.Core.Chat.Emotes.EmoteService? Emotes { get; }
    public Cuebot.Core.Credits.CreditsCollector Credits => _credits ??= new Cuebot.Core.Credits.CreditsCollector(null, Bus, Log);
    private Cuebot.Core.Credits.CreditsCollector? _credits;
    public EventBus Bus { get; }
    public ProfileService Profile { get; }
    public GlobalVariables Globals { get; }
    public UserVariables UserVariables { get; }
    public UserRegistry Users { get; }
    public GroupStore Groups { get; }
    public CommandStore Commands { get; }
    public ChatHub Chat { get; }
    public CodeTriggerRegistry CodeTriggers { get; }
    public ScriptApi Api { get; }
    public CSharpScriptEngine Scripts { get; }
    public Registry Registry { get; }
    public TimerService Timers { get; }
    public Cuebot.Core.Transfer.TransferService Transfer { get; }
    public ActionEngine Engine { get; }
    /// <summary>Streamer profiles; tests attach a catalog (none by default, as in a Cuebot without profiles).</summary>
    public Cuebot.Core.Profiles.ProfileSwitcher Profiles => _profiles ??= new(new LateProvider(this), Points, Bus, Log);
    private Cuebot.Core.Profiles.ProfileSwitcher? _profiles;

    /// <summary>The mod portal's approval queue, as the REST API sees it.</summary>
    public FakeApprovals Approvals { get; } = new();

    public ServerServices Services { get; }

    public FakeFeatureRequests FeatureRequests { get; } = new();

    public FakeMediaEditor MediaEditor { get; } = new();
    public ServerManager Manager { get; }
    public FakeSender Sender { get; } = new();

    /// <summary>Turns "test.chat" events into Twitch chat messages (see <see cref="FakeChatAdapter"/>).</summary>
    public FakeChatAdapter ChatAdapter { get; } = new();
    public FakeModerator Moderator { get; } = new();
    public Cuebot.Core.Chat.Moderation.ModLog ModLog { get; }
    public Cuebot.Core.Chat.Moderation.ModerationService Moderation { get; }
    public FakeSpeaker Speaker { get; } = new();
    public FakeFunctions Functions { get; } = new();
    public CaptureSubAction Capture { get; } = new();
    public ConcurrentQueue<BotEvent> Events { get; } = new();
    public ConcurrentQueue<ActionRunRecord> Runs { get; } = new();

    private static void Copy(ServerSettings from, ServerSettings to)
    {
        to.AllowLan = from.AllowLan;
        to.AllowedOrigins = from.AllowedOrigins;
        to.AllowLocalFiles = from.AllowLocalFiles;
        to.WebSocket = from.WebSocket;
        to.Http = from.Http;
        to.Udp = from.Udp;
        to.SpeakerBot = from.SpeakerBot;
        to.CustomServers = from.CustomServers;
        to.CustomClients = from.CustomClients;
        to.Api = from.Api;
        to.Mcp = from.Mcp;
        to.Overlays = from.Overlays;
    }

    /// <summary>Adds an action that ends with a capture step (optionally after a C# step and with triggers).</summary>
    public ActionDefinition AddAction(string name, string? csharp = null, params TriggerDefinition[] triggers)
    {
        var action = new ActionDefinition { Name = name, Group = "Tests", Concurrent = true };
        action.Triggers.AddRange(triggers);
        if (csharp is not null)
        {
            action.SubActions.Add(new SubActionDefinition { Type = "code.csharp", Parameters = { ["code"] = csharp, ["timeoutSeconds"] = "30" } });
        }
        action.SubActions.Add(new SubActionDefinition { Type = CaptureSubAction.Id });
        Profile.Profile.Actions.Add(action);
        Profile.NotifyChanged();
        return action;
    }

    public async Task<ActionRunRecord> WaitForRunAsync(string actionName, TimeSpan? timeout = null)
    {
        var deadline = DateTime.UtcNow + (timeout ?? TimeSpan.FromSeconds(15));
        while (DateTime.UtcNow < deadline)
        {
            var run = Runs.FirstOrDefault(r => r.ActionName == actionName);
            if (run is not null) return run;
            await Task.Delay(20);
        }
        throw new TimeoutException($"'{actionName}' did not run");
    }

    public async Task<BotEvent> WaitForEventAsync(string type, Func<BotEvent, bool>? match = null)
    {
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            var e = Events.FirstOrDefault(x => x.Type == type && (match?.Invoke(x) ?? true));
            if (e is not null) return e;
            await Task.Delay(20);
        }
        throw new TimeoutException($"No '{type}' event");
    }

    public async ValueTask DisposeAsync()
    {
        await Manager.DisposeAsync();
        Emotes?.Dispose();
        _subathon?.Dispose();
        _live?.Dispose();
        Services.Wheels?.Dispose();
        Overlays.Dispose();
        OverlayAssets.Dispose();
        Elements.Dispose();
        WidgetCode.Dispose();
        WidgetStore.Dispose();
        _sessionData?.Dispose();
        _quotes?.Dispose();
        if (_speech is not null) await _speech.DisposeAsync();
        _hotkeys?.Dispose();
        _decks?.Dispose();
        _overlayBridge?.Dispose();
        Scripts.Dispose();
        Engine.Dispose();
        Timers.Dispose();
        Moderation.Dispose();
        var modLogPath = ModLog.Path;
        ModLog.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        try { File.Delete(modLogPath); } catch (IOException) { }
        Chat.Dispose();
        Users.Dispose();
        Profile.Dispose();
        Globals.Dispose();
        Log.Dispose();
    }

    /// <summary>A tiny service provider so CphServices resolves the engine lazily, like in the app.</summary>
    private sealed class LateProvider(TestBot bot) : IServiceProvider
    {
        public object? GetService(Type serviceType) =>
            serviceType == typeof(ActionEngine) ? bot.Engine
            : serviceType == typeof(ProfileService) ? bot.Profile
            : serviceType == typeof(Registry) ? bot.Registry
            : serviceType == typeof(EventBus) ? bot.Bus
            : serviceType == typeof(GlobalVariables) ? bot.Globals
            : serviceType == typeof(UserVariables) ? bot.UserVariables
            : serviceType == typeof(UserRegistry) ? bot.Users
            : serviceType == typeof(GroupStore) ? bot.Groups
            : serviceType == typeof(CommandStore) ? bot.Commands
            : serviceType == typeof(ChatHub) ? bot.Chat
            : serviceType == typeof(AppLog) ? bot.Log
            : serviceType == typeof(CodeTriggerRegistry) ? bot.CodeTriggers
            : null;
    }
}

/// <summary>Optional extras: more script functions and trigger types, pronoun and emote services.</summary>
internal sealed class TestBotOptions
{
    public AppPaths? WheelPaths { get; init; }
    public IReadOnlyList<IScriptFunctionProvider> Functions { get; init; } = [];
    public IReadOnlyList<ITriggerType> Triggers { get; init; } = [];
    public Cuebot.Core.Chat.Pronouns.PronounService? Pronouns { get; init; }
    public Func<EventBus, AppLog, Cuebot.Core.Chat.Emotes.EmoteService>? Emotes { get; init; }
}

internal sealed class CaptureSubAction : ISubActionHandler
{
    public const string Id = "test.capture";
    public string TypeId => Id;
    public string Category => "Test";
    public string DisplayName => "Capture";
    public IReadOnlyList<ParameterDescriptor> Parameters => [];
    public ConcurrentDictionary<string, Dictionary<string, object?>> ByAction { get; } = new();

    public Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues parameters, CancellationToken ct)
    {
        ByAction[context.Action.Name] = new Dictionary<string, object?>(context.Args, StringComparer.OrdinalIgnoreCase);
        return Task.FromResult(SubActionResult.Next);
    }
}

internal sealed class FakeSender : IChatSender
{
    public string Platform => "Twitch";
    public bool CanSend => true;

    /// <summary>A bot account is signed in.</summary>
    public bool CanSendAsBot { get; set; }
    public ConcurrentQueue<string> Sent { get; } = new();
    public ConcurrentQueue<(string Text, ChatSendOptions Options)> SentWithOptions { get; } = new();

    public Task SendAsync(string text, CancellationToken ct = default)
    {
        Sent.Enqueue(text);
        return Task.CompletedTask;
    }

    public Task SendAsync(string text, ChatSendOptions options, CancellationToken ct = default)
    {
        SentWithOptions.Enqueue((text, options));
        return SendAsync(text, ct);
    }
}

internal sealed class FakeConnection(string name, ConnectionState state, bool setUp = false) : IConnectionStatus
{
    public string Name => name;
    public bool IsSetUp => setUp;
    public ConnectionState State => state;
    public string StatusMessage => state.ToString();
    public event Action? StatusChanged;

    /// <summary>Says the status changed (as a sign-in or a reconnect would), without changing <see cref="State"/>.</summary>
    public void RaiseStatusChanged() => StatusChanged?.Invoke();
}

/// <summary>Script functions standing in for platform modules (obs.request, speech.speak).</summary>
internal sealed class FakeFunctions : IScriptFunctionProvider
{
    public ConcurrentQueue<(string Name, string Args)> Calls { get; } = new();

    public IEnumerable<ScriptFunction> GetFunctions() =>
    [
        new("obs.request", "fake", ["requestType", "requestData"], (_, a, _) =>
        {
            Calls.Enqueue(("obs.request", a.GetRawText()));
            object? result = a.GetString("requestType") switch
            {
                "GetCurrentProgramScene" => new { currentProgramSceneName = "Main" },
                "GetSceneItemId" => new { sceneItemId = 7 },
                _ => new { },
            };
            return Task.FromResult<object?>(result);
        }),
        new("speech.speak", "fake", ["text", "alias"], (_, a, _) =>
        {
            Calls.Enqueue(("speech.speak", a.GetRawText()));
            return Task.FromResult<object?>(null);
        }),
    ];
}

internal sealed class FakeMediaLookup : Cuebot.Core.Media.IMediaLookup
{
    public Task<(string Title, string Author)?> FindAsync(string videoId, CancellationToken ct) =>
        Task.FromResult<(string, string)?>(videoId.StartsWith("ok", StringComparison.Ordinal) ? ("Video " + videoId, "Channel") : null);
}

internal sealed class FakeSpeaker : ISpeakerBackend
{
    public bool Enabled { get; set; } = true;
    public bool Paused { get; set; }
    public bool EventsEnabled { get; set; } = true;
    public int QueueLength => 0;
    public string? CurrentText => null;
    public IReadOnlyList<string> Aliases => ["Narrator", "Robot"];
    public ConcurrentQueue<string> Log { get; } = new();

    public Task<SpeakerSpeakResult> SpeakAsync(string text, string? alias, bool badWordFilter, bool wait, bool silent, CancellationToken ct)
    {
        Log.Enqueue($"speak:{alias}:{text}:{badWordFilter}:{wait}:{silent}");
        return Task.FromResult(new SpeakerSpeakResult(true, wait ? 1500 : 0, silent ? "speech.wav" : ""));
    }

    public void Stop() => Log.Enqueue("stop");

    public bool SpeakNext()
    {
        Log.Enqueue("next");
        return true;
    }
    public void Clear() => Log.Enqueue("clear");
    public bool SetMode(string mode) => mode is "all" or "command";
    public bool ActivateVoiceGateProfile(string profile) => profile == "Mic";
    public bool ActivateIgnoreProfile(string profile) => true;
    public void SetNickname(string platform, string userName, string nickname) => Log.Enqueue($"nick:{userName}:{nickname}");
    public void SetUserVoice(string platform, string userId, string userName, string alias) => Log.Enqueue($"voice:{userName}:{alias}");
    public void SetRegular(string platform, string userId, string userName, bool regular) => Log.Enqueue($"reg:{userName}:{regular}");
    public bool StickyRandom { get; set; } = true;
    public ConcurrentDictionary<string, bool> EventStates { get; } = new(StringComparer.OrdinalIgnoreCase) { ["Follow"] = true, ["Merch"] = true };
    public string? AssignLastVoice(string platform, string userName)
    {
        Log.Enqueue($"assign:{userName}");
        return userName.Equals("ann", StringComparison.OrdinalIgnoreCase) ? "ann voice" : null;
    }

    public bool? IsEventEnabled(string name) => EventStates.TryGetValue(name, out var on) ? on : null;

    public bool SetEventEnabled(string name, bool enabled)
    {
        if (!EventStates.ContainsKey(name)) return false;
        EventStates[name] = enabled;
        return true;
    }

    public Task<IReadOnlyList<SpeakerVoice>> GetVoicesAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<SpeakerVoice>>([new SpeakerVoice("fake", "v1", "Voice One", "en-US")]);
}

internal sealed class GalleryHandler(Dictionary<string, byte[]> files) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct) =>
        Task.FromResult(files.TryGetValue(request.RequestUri!.AbsolutePath.TrimStart('/'), out var bytes)
            ? new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) }
            : new HttpResponseMessage(System.Net.HttpStatusCode.NotFound));
}

public sealed class FakeStreamElements : Cuebot.Core.Overlays.Widgets.IStreamElementsOverlaySource
{
    public bool HasToken { get; set; } = true;
    public Dictionary<string, System.Text.Json.Nodes.JsonObject> Overlays { get; } = [];

    public Task<IReadOnlyList<Cuebot.Core.Overlays.Widgets.StreamElementsOverlaySummary>> ListOverlaysAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Cuebot.Core.Overlays.Widgets.StreamElementsOverlaySummary>>(
            [.. Overlays.Select(o => new Cuebot.Core.Overlays.Widgets.StreamElementsOverlaySummary(o.Key, o.Value["name"]!.GetValue<string>(), 1920, 1080))]);

    public Task<System.Text.Json.Nodes.JsonObject> GetOverlayAsync(string id, CancellationToken ct) =>
        Task.FromResult((System.Text.Json.Nodes.JsonObject)Overlays[id].DeepClone());

    /// <summary>StreamElements chatbot counters (null for unknown ones, like a missing token).</summary>
    public Dictionary<string, double> Counters { get; } = [];

    public Task<double?> GetBotCounterAsync(string name, CancellationToken ct) =>
        Task.FromResult<double?>(Counters.TryGetValue(name, out var value) ? value : null);
}

public sealed class FakeConnectable(string name) : IConnectable
{
    public string Name => name;
    public ConnectionState State { get; private set; } = ConnectionState.Disconnected;
    public string StatusMessage => State.ToString();
    public event Action? StatusChanged;

    public Task ConnectAsync(CancellationToken ct = default)
    {
        State = ConnectionState.Connected;
        StatusChanged?.Invoke();
        return Task.CompletedTask;
    }

    public Task DisconnectAsync()
    {
        State = ConnectionState.Disconnected;
        StatusChanged?.Invoke();
        return Task.CompletedTask;
    }
}

internal sealed class FakeVoices : Cuebot.Speech.ITtsEngine
{
    public string Id => "fake";
    public string DisplayName => "Fake";
    public bool IsAvailable => true;
    public string? UnavailableReason => null;

    public Task<IReadOnlyList<Cuebot.Speech.VoiceInfo>> GetVoicesAsync(CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<Cuebot.Speech.VoiceInfo>>([new("ann", "Ann", "en-US"), new("bob", "Bob", "en-GB")]);

    public Task<Cuebot.Speech.SynthesizedAudio> SynthesizeAsync(Cuebot.Speech.SynthesisRequest request, CancellationToken ct) =>
        throw new NotSupportedException();
}

internal sealed class SilentPlayer : Cuebot.Speech.IAudioPlayer
{
    public Task PlayAsync(byte[] audio, Cuebot.Speech.PlaybackOptions options, CancellationToken ct) => Task.CompletedTask;
    public IReadOnlyList<Cuebot.Speech.AudioDevice> GetOutputDevices() => [];
}

/// <summary>Records feature requests instead of filing GitHub issues.</summary>
internal sealed class FakeFeatureRequests : Cuebot.Server.Mcp.IFeatureRequestSender
{
    public List<(string Title, string Body)> Sent { get; } = [];

    public string? FailWith { get; set; }

    public Task<Cuebot.Server.Mcp.FeatureRequestResult> SendAsync(string title, string body, CancellationToken ct = default)
    {
        if (FailWith is { } error) return Task.FromResult(new Cuebot.Server.Mcp.FeatureRequestResult(false, "", 0, error, "https://github.com/x/y/issues/new?title=t"));
        Sent.Add((title, body));
        return Task.FromResult(new Cuebot.Server.Mcp.FeatureRequestResult(true, $"https://github.com/x/y/issues/{40 + Sent.Count}", 40 + Sent.Count, ""));
    }
}

/// <summary>Writes a marker file instead of editing (the real editor is tested in Cuebot.Portal.Tests).</summary>
internal sealed class FakeMediaEditor : Cuebot.Server.Mcp.IMediaEditor
{
    public System.Text.Json.Nodes.JsonObject? LastVideoOptions { get; private set; }

    public Task<System.Text.Json.Nodes.JsonObject> InfoAsync(string source, CancellationToken ct) =>
        Task.FromResult(new System.Text.Json.Nodes.JsonObject { ["kind"] = "image", ["source"] = source });

    public string OutputFor(string source, string? output, string format, bool video)
    {
        if (!Path.IsPathFullyQualified(source)) throw new ArgumentException("Give the full path of the file.");
        return Path.Combine(Path.GetDirectoryName(source)!, (output ?? Path.GetFileNameWithoutExtension(source) + "-edited") + "." + format);
    }

    public Task<System.Text.Json.Nodes.JsonObject> EditImageAsync(string source, string? output, string format, System.Text.Json.Nodes.JsonArray steps,
        bool overwrite, CancellationToken ct)
    {
        var target = OutputFor(source, output, format, false);
        File.WriteAllText(target, "edited");
        return Task.FromResult(new System.Text.Json.Nodes.JsonObject { ["output"] = target });
    }

    public Task<System.Text.Json.Nodes.JsonObject> EditVideoAsync(string source, string? output, string format, System.Text.Json.Nodes.JsonObject options,
        bool overwrite, CancellationToken ct)
    {
        LastVideoOptions = (System.Text.Json.Nodes.JsonObject)options.DeepClone();
        return Task.FromResult(new System.Text.Json.Nodes.JsonObject { ["output"] = OutputFor(source, output, format, true) });
    }
}

/// <summary>A Twitch chat adapter for "test.chat" events: {id, user, userId, message, roles?}.</summary>
internal sealed class FakeChatAdapter : IChatEventAdapter
{
    public const string EventType = "test.chat";
    public string Platform => "Twitch";

    public ChatMessage? ToChatMessage(BotEvent e) => e.Type != EventType ? null
        : ChatMessage.Create("Twitch", e.Args.GetString("id"), e.Args.GetString("user"), e.Args.GetString("userId"), e.Args.GetString("message"), e.Time)
            with { Roles = Enum.TryParse<ChatRoles>(e.Args.GetString("roles"), out var roles) ? roles : ChatRoles.None };

    public FeedItem? ToFeedItem(BotEvent e) => null;

    public static BotEvent Message(string id, string user, string userId, string message, string roles = "None") =>
        new(EventType, new Dictionary<string, object?> { ["id"] = id, ["user"] = user, ["userId"] = userId, ["message"] = message, ["roles"] = roles });
}

/// <summary>A Twitch moderator that records each request; Kick-like whole-minute timeouts and a website-only pin.</summary>
internal sealed class FakeModerator : Cuebot.Core.Chat.Moderation.IChatModerator
{
    public string Platform => "Twitch";
    public Cuebot.Core.Chat.Moderation.ChatModerationActions Available => Cuebot.Core.Chat.Moderation.ChatModerationActions.DeleteMessage
        | Cuebot.Core.Chat.Moderation.ChatModerationActions.Timeout | Cuebot.Core.Chat.Moderation.ChatModerationActions.Ban;
    public ConcurrentQueue<Cuebot.Core.Chat.Moderation.ModerationRequest> Requests { get; } = new();

    public Cuebot.Core.Chat.Moderation.ModerationCapability Capability(Cuebot.Core.Chat.Moderation.ModerationAction action) => action switch
    {
        Cuebot.Core.Chat.Moderation.ModerationAction.Timeout => Cuebot.Core.Chat.Moderation.ModerationCapability.Works(action) with
        {
            State = Cuebot.Core.Chat.Moderation.ModerationToolState.Closest, Note = "Whole minutes",
            DurationUnit = TimeSpan.FromMinutes(1), MaxDuration = TimeSpan.FromDays(7),
        },
        Cuebot.Core.Chat.Moderation.ModerationAction.Delete or Cuebot.Core.Chat.Moderation.ModerationAction.Ban
            or Cuebot.Core.Chat.Moderation.ModerationAction.Unban or Cuebot.Core.Chat.Moderation.ModerationAction.Warn =>
            Cuebot.Core.Chat.Moderation.ModerationCapability.Works(action),
        Cuebot.Core.Chat.Moderation.ModerationAction.Pin =>
            Cuebot.Core.Chat.Moderation.ModerationCapability.Website(action, "https://example.test/mod", "Pin on the website"),
        _ => Cuebot.Core.Chat.Moderation.ModerationCapability.NotAvailable(action, "Not on this platform"),
    };

    public Task<Cuebot.Core.Chat.Moderation.ModerationOutcome> ExecuteAsync(Cuebot.Core.Chat.Moderation.ModerationRequest request, CancellationToken ct = default)
    {
        Requests.Enqueue(request);
        var applied = request.Duration is { } d ? Capability(request.Action).Apply(d) : (TimeSpan?)null;
        return Task.FromResult(Cuebot.Core.Chat.Moderation.ModerationOutcome.Done(applied));
    }

    public Task DeleteMessageAsync(string messageId, CancellationToken ct = default) => Task.CompletedTask;
    public Task TimeoutAsync(string userId, string userName, TimeSpan duration, string? reason, CancellationToken ct = default) => Task.CompletedTask;
    public Task BanAsync(string userId, string userName, string? reason, CancellationToken ct = default) => Task.CompletedTask;
}
