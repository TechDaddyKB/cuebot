using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Storage;
using Cuebot.Scripting.Compat;
using Cuebot.Server.Custom;
using Cuebot.Server.Hosting;
using Cuebot.Server.Http;
using Cuebot.Server.Overlays;
using Cuebot.Server.SpeakerBot;
using Cuebot.Server.StreamerBot;
using Cuebot.Server.Udp;

namespace Cuebot.Server;

/// <summary>Which built-in server a status or restart refers to.</summary>
public enum ServerKind { WebSocket, Http, Udp, SpeakerBotWebSocket, SpeakerBotUdp, Api, Overlays }

/// <summary>State of one built-in server, for the UI.</summary>
public sealed record ServerStatus(ServerKind Kind, string Name, bool Enabled, bool Running, string Address, int Port, int Clients, string Message);

/// <summary>
/// Owns Cuebot's local API servers: starts the enabled ones, restarts them when settings change, forwards bus events
/// to WebSocket clients (in order, off the publishing thread) and reports status. Everything is off until enabled.
/// </summary>
public sealed class ServerManager : IAsyncDisposable
{
    private const string LogSource = "Servers";

    private readonly JsonFile<ServerSettings>? _file;
    private readonly ServerSettings _memorySettings = new();
    private readonly ServerServices _services;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Channel<Func<Task>> _outbox = Channel.CreateUnbounded<Func<Task>>(new UnboundedChannelOptions { SingleReader = true });
    private readonly Dictionary<ServerKind, string> _errors = [];
    private readonly Dictionary<ServerKind, IPAddress> _bound = [];
    private Dictionary<Guid, string> _actionSignatures = [];
    private Dictionary<Guid, string> _commandSignatures = [];
    private SpeakerBotApi? _speakerApi;
    private Task? _pump;
    private IDisposable? _subscription;
    private bool _started;

    private void WarnWebSocket(string message) => _services.Log.Warn(LogSource, $"WebSocket server: {message}");

    /// <summary>The Cuebot services the servers work on (the Assistant's undo reads actions and commands through them).</summary>
    public ServerServices Services => _services;

    public ServerManager(JsonFile<ServerSettings>? file, ServerServices services)
    {
        _file = file;
        _services = services;
        Requests = new StreamerBotRequests(services);
        WebSocket = new StreamerBotWebSocketServer(Settings.WebSocket, Requests, Origins, WarnWebSocket);
        Http = new HttpApiServer(() => Settings, Requests, services.Decks);
        CustomServers = new CustomWebSocketServers(() => Settings, services.Bus, services.Log);
        CustomClients = new CustomWebSocketClients(() => Settings, services.Bus, services.Log);
        CustomServers.Changed += RaiseChanged;
        CustomClients.Changed += RaiseChanged;
        ApiOperations = new Cuebot.Server.Api.ApiOperations(services, () => Statuses) { OverlayLink = OverlayUrl };
        Mcp = new Cuebot.Server.Mcp.McpServer(ApiOperations, services, () => Settings.Mcp);
        Pairing = new Cuebot.Server.Api.ApiPairing(() => Settings, SaveSettings, text => _services.Log.Info(LogSource, text));
        Api = new Cuebot.Server.Api.ApiServer(() => Settings, services, ApiOperations, Mcp, Pairing);
        Overlays = new OverlayServer(() => Settings, services, OverlayPresence);
        MigrateSettings();
    }

    /// <summary>
    /// servers.json version 2: the MCP server starts with Cuebot (127.0.0.1, bearer token, destructive tools still need
    /// confirmation) so AI tools and the Assistant page can use it. Version 1 files had it off only because that was the
    /// default, so it is switched on once; turning it off on the Servers page sticks. Version 3 does the same for the
    /// overlay server (127.0.0.1, a token per overlay), which OBS browser sources need. In-memory settings are left alone.
    /// </summary>
    private void MigrateSettings()
    {
        if (_file is null || Settings.Version >= ServerSettings.CurrentVersion) return;
        if (Settings.Version < 2)
        {
            Settings.Mcp.Enabled = true;
            _services.Log.Info(LogSource, "The MCP server now starts with Cuebot (local only, token required); turn it off on the Servers page");
        }
        if (Settings.Version < 3)
        {
            Settings.Overlays.Enabled = true;
            _services.Log.Info(LogSource, "The overlay server now starts with Cuebot (local only, a token per overlay); turn it off on the Servers page");
        }
        Settings.Version = ServerSettings.CurrentVersion;
        SaveSettings();
    }

    /// <summary>Raised (from any thread) when a server starts, stops or its clients change.</summary>
    public event Action? StatusChanged;

    /// <summary>Raised (from any thread) when an import changed the settings.</summary>
    public event Action? SettingsImported;

    internal void RaiseSettingsImported() => SettingsImported?.Invoke();

    /// <summary>Live settings; call <see cref="SaveSettings"/> after changing them and <see cref="ApplyAsync"/> to restart.</summary>
    public ServerSettings Settings => _file?.Value ?? _memorySettings;

    public StreamerBotRequests Requests { get; }
    public StreamerBotWebSocketServer WebSocket { get; private set; }
    public HttpApiServer Http { get; private set; }
    public UdpJsonListener? Udp { get; private set; }
    public SpeakerBotWebSocketServer? SpeakerBotWebSocket { get; private set; }
    public UdpJsonListener? SpeakerBotUdp { get; private set; }
    public CustomWebSocketServers CustomServers { get; }
    public CustomWebSocketClients CustomClients { get; }

    /// <summary>The REST API (<c>/api/v1</c>) and MCP (<c>/mcp</c>) listener.</summary>
    public Cuebot.Server.Api.ApiServer Api { get; private set; }

    /// <summary>Programs on this computer that connect after a click on Allow, without the API token.</summary>
    public Cuebot.Server.Api.ApiPairing Pairing { get; }

    /// <summary>The operations behind the REST API and the MCP tools.</summary>
    public Cuebot.Server.Api.ApiOperations ApiOperations { get; }

    /// <summary>The MCP server (protocol handling; served by <see cref="Api"/>).</summary>
    public Cuebot.Server.Mcp.McpServer Mcp { get; }

    /// <summary>The overlay server (OBS browser sources).</summary>
    public OverlayServer Overlays { get; private set; }

    /// <summary>When each overlay's page was last heard from (kept when the overlay server restarts).</summary>
    public OverlayPresence OverlayPresence { get; } = new();

    public void SaveSettings() => _file?.ScheduleSave();

    /// <summary>The API/MCP bearer token, generated (and saved) when there is none yet.</summary>
    public string EnsureApiToken()
    {
        if (string.IsNullOrWhiteSpace(Settings.Api.Token))
        {
            Settings.Api.Token = Cuebot.Server.Api.ApiToken.Generate();
            SaveSettings();
        }
        return Settings.Api.Token;
    }

    /// <summary>Replaces the API/MCP token; clients using the old one get 401 from the next request on.</summary>
    public string RegenerateApiToken()
    {
        Settings.Api.Token = Cuebot.Server.Api.ApiToken.Generate();
        SaveSettings();
        _services.Log.Info(LogSource, "API token regenerated");
        return Settings.Api.Token;
    }

    /// <summary>Base URL of the API/MCP listener as clients on this computer reach it (http://127.0.0.1:7475).</summary>
    public string ApiBaseUrl => BaseUrl(ServerKind.Api, Api.IsRunning ? Api.Port : Settings.Api.Port);

    /// <summary>Base URL of the overlay server as OBS on this computer reaches it (http://127.0.0.1:7476).</summary>
    public string OverlayBaseUrl => BaseUrl(ServerKind.Overlays, Overlays.IsRunning ? Overlays.Port : Settings.Overlays.Port);

    [SuppressMessage("Security", "S5332", Justification = "The listener speaks only HTTP, and the address is for programs on this computer: 127.0.0.1 or one of its own, so the traffic stays on it.")]
    private string BaseUrl(ServerKind kind, int port)
    {
        IPAddress? bound;
        lock (_errors) bound = _bound.GetValueOrDefault(kind);
        var host = bound is not null && !IPAddress.Any.Equals(bound) && !IPAddress.IPv6Any.Equals(bound)
            ? (bound.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? $"[{bound}]" : bound.ToString())
            : "127.0.0.1";
        return $"http://{host}:{port}";
    }

    /// <summary>The deck token (<see cref="HttpServerSettings.DeckToken"/>), generated (and saved) when there is none yet.</summary>
    public string EnsureDeckToken()
    {
        if (string.IsNullOrWhiteSpace(Settings.Http.DeckToken))
        {
            Settings.Http.DeckToken = Cuebot.Server.Api.ApiToken.Generate();
            SaveSettings();
            _services.Log.Info(LogSource, "Decks now need a token from other devices; the deck links and the phone pairing code include it");
        }
        return Settings.Http.DeckToken;
    }

    /// <summary>Replaces the deck token; phones and deck links from other devices need the new one.</summary>
    public string RegenerateDeckToken()
    {
        Settings.Http.DeckToken = Cuebot.Server.Api.ApiToken.Generate();
        SaveSettings();
        _services.Log.Info(LogSource, "Deck token regenerated");
        return Settings.Http.DeckToken;
    }

    /// <summary>The WebSocket server can run actions and asks nobody on this computer for a password.</summary>
    public bool WebSocketIsOpen => Settings.WebSocket.Enabled && !Settings.WebSocket.AuthenticationEnabled;

    /// <summary>The WebSocket server asks for a password that cannot be read right now, so it refuses what needs it.</summary>
    public bool WebSocketPasswordLocked => Settings.WebSocket is { AuthenticationEnabled: true, Password.Length: 0 } && SecretsLocked;

    /// <summary>The WebSocket server's password was gone, so this run of Cuebot made a new one.</summary>
    public bool WebSocketPasswordReplaced { get; private set; }

    /// <summary>Stored passwords and tokens cannot be read until Cuebot starts again.</summary>
    public bool SecretsLocked => _file?.SecretsLocked == true;

    /// <summary>
    /// A server that asks for a password needs one: when it is gone (settings from another computer come without their
    /// secrets) a new one is made. One that only cannot be read right now is kept and comes back with its key.
    /// </summary>
    private void EnsureWebSocketPassword()
    {
        if (Settings.WebSocket is not { AuthenticationEnabled: true, Password.Length: 0 } ws) return;
        if (SecretsLocked)
        {
            WarnWebSocket("the password cannot be read right now, so requests that need it are refused. Start Cuebot again once its key can be read, or type a password on the Servers page.");
            return;
        }
        ws.Password = StreamerBotAuth.NewPassword();
        WebSocketPasswordReplaced = true;
        SaveSettings();
        WarnWebSocket("it asks for a password but had none, so a new one was made. Copy it from the Servers page into the overlays and tools that connect.");
    }

    /// <summary>
    /// Switches the Streamer.bot WebSocket server on. One that was off and has no password gets a random one, required
    /// from then on. A server that is already running keeps working as it is: its clients may not know a password.
    /// Returns whether a password was made.
    /// </summary>
    public bool EnableWebSocket()
    {
        var isNew = !Settings.WebSocket.Enabled && !WebSocket.IsRunning;
        Settings.WebSocket.Enabled = true;
        // A password that is only out of reach may belong to a server whose authentication is off on purpose.
        var made = isNew && Settings.WebSocket.Password.Length == 0
            && !(SecretsLocked && SecretJson.WasUnreadable(Settings.WebSocket, nameof(StreamerBotWebSocketSettings.Password))) && RequireWebSocketPassword();
        SaveSettings();
        return made;
    }

    /// <summary>
    /// Turns WebSocket authentication on, with a random password when there is none (then true). Never logged. While
    /// secrets are out of reach none is made: it would be gone at the next start, or stand in for the real one.
    /// </summary>
    public bool RequireWebSocketPassword()
    {
        var made = Settings.WebSocket.Password.Length == 0 && !SecretsLocked;
        if (made) Settings.WebSocket.Password = StreamerBotAuth.NewPassword();
        Settings.WebSocket.AuthenticationEnabled = true;
        SaveSettings();
        return made;
    }

    /// <summary>
    /// The phone pairing link for <paramref name="host"/> (an address from <see cref="Api.PairingLink.LanAddresses"/>).
    /// Makes the API and deck tokens when missing. It holds the API token: show it only when asked.
    /// </summary>
    public string PairingLink(string host) => Cuebot.Server.Api.PairingLink.Build(Environment.MachineName, host,
        Settings.Api.Port, Settings.Http.Port, EnsureApiToken(), EnsureDeckToken(), StreamerBot.StreamerBotRequests.InstanceId);

    /// <summary>What stops a phone on the network from using the companion app, in plain words; empty when it can.</summary>
    public IReadOnlyList<string> PairingProblems()
    {
        var problems = new List<string>();
        if (!Settings.Api.Enabled) problems.Add("Turn on the REST API (the app reads the dashboard and runs actions through it).");
        if (!Settings.Http.Enabled) problems.Add("Turn on the HTTP server (decks are served by it).");
        if (!Settings.AllowLan) problems.Add("Turn on \"Allow LAN connections\" so other devices can connect.");
        LocalOnly("REST API", Settings.Api.Address);
        LocalOnly("HTTP server", Settings.Http.Address);
        return problems;

        void LocalOnly(string server, string address)
        {
            try
            {
                if (IPAddress.IsLoopback(NetworkPolicy.BindAddress(address, true, out _)))
                    problems.Add($"Set the {server} address to 0.0.0.0 (127.0.0.1 only answers this computer).");
            }
            catch (FormatException)
            {
                problems.Add($"The {server} address \"{address}\" is not an IP address; use 0.0.0.0.");
            }
        }
    }

    /// <summary>The browser source URL for an overlay.</summary>
    public string OverlayUrl(Cuebot.Core.Overlays.Overlay overlay) => OverlayBaseUrl + OverlayServer.PathFor(overlay);

    /// <summary>The widget editor's token, generated (and saved) when there is none yet.</summary>
    public string EnsureEditorToken()
    {
        if (string.IsNullOrWhiteSpace(Settings.Overlays.EditorToken))
        {
            Settings.Overlays.EditorToken = Cuebot.Server.Api.ApiToken.Generate();
            SaveSettings();
        }
        return Settings.Overlays.EditorToken;
    }

    /// <summary>
    /// Replaces the designer and widget editor token: links with the old one stop working, and designer or editor tabs
    /// that are still open can no longer save. Overlay links are not changed.
    /// </summary>
    public string RegenerateEditorToken()
    {
        Settings.Overlays.EditorToken = Cuebot.Server.Api.ApiToken.Generate();
        SaveSettings();
        _services.Log.Info(LogSource, "Designer and widget editor token regenerated");
        return Settings.Overlays.EditorToken;
    }

    /// <summary>The web designer for an overlay (opened in the browser from the Overlays page).</summary>
    public string DesignerUrl(Guid overlayId) =>
        $"{OverlayBaseUrl}/design/{overlayId:D}?editor={Uri.EscapeDataString(EnsureEditorToken())}";

    /// <summary>The web editor for one widget layer (opened in the browser from the Overlays page).</summary>
    public string EditorUrl(Guid overlayId, Guid layerId) =>
        $"{OverlayBaseUrl}/edit/{overlayId:D}/{layerId:D}?editor={Uri.EscapeDataString(EnsureEditorToken())}";

    private OriginRules Origins() => Settings.OriginRules();

    public IReadOnlyList<ServerStatus> Statuses
    {
        get
        {
            var s = Settings;
            return
            [
                Status(ServerKind.WebSocket, "WebSocket server (Streamer.bot API)", s.WebSocket.Enabled, WebSocket.IsRunning,
                    WebSocket.IsRunning ? WebSocket.Port : s.WebSocket.Port, WebSocket.Clients.Count),
                Status(ServerKind.Http, "HTTP server", s.Http.Enabled, Http.IsRunning, Http.IsRunning ? Http.Port : s.Http.Port, 0),
                Status(ServerKind.Udp, "UDP server", s.Udp.Enabled, Udp is not null, Udp?.Port ?? s.Udp.Port, 0),
                Status(ServerKind.SpeakerBotWebSocket, "Speaker.bot WebSocket API", s.SpeakerBot.WebSocketEnabled,
                    SpeakerBotWebSocket?.IsRunning == true, SpeakerBotWebSocket?.Port is > 0 ? SpeakerBotWebSocket.Port : s.SpeakerBot.WebSocketPort,
                    SpeakerBotWebSocket?.ClientCount ?? 0),
                Status(ServerKind.SpeakerBotUdp, "Speaker.bot UDP API", s.SpeakerBot.UdpEnabled, SpeakerBotUdp is not null,
                    SpeakerBotUdp?.Port ?? s.SpeakerBot.UdpPort, 0),
                Status(ServerKind.Api, "REST API and MCP server", s.Api.Enabled || s.Mcp.Enabled, Api.IsRunning,
                    Api.IsRunning ? Api.Port : s.Api.Port, 0),
                Status(ServerKind.Overlays, "Overlay server", s.Overlays.Enabled, Overlays.IsRunning,
                    Overlays.IsRunning ? Overlays.Port : s.Overlays.Port, Overlays.ClientCount),
            ];
        }
    }

    /// <summary>Why a server could not start, or null.</summary>
    public string? ErrorOf(ServerKind kind)
    {
        lock (_errors) return _errors.GetValueOrDefault(kind);
    }

    private ServerStatus Status(ServerKind kind, string name, bool enabled, bool running, int port, int clients)
    {
        string message, address;
        lock (_errors)
        {
            address = _bound.TryGetValue(kind, out var a) ? a.ToString() : "";
            message = _errors.GetValueOrDefault(kind) ?? (running ? "Running" : enabled ? "Not running" : "Off");
        }
        return new ServerStatus(kind, name, enabled, running, address, port, clients, message);
    }

    /// <summary>Starts the enabled servers and event forwarding. Never throws; failures are logged and shown in the status.</summary>
    public async Task StartAsync(CancellationToken ct = default)
    {
        if (!_started)
        {
            _started = true;
            _pump = Task.Run(PumpAsync, CancellationToken.None);
            _subscription = _services.Bus.Subscribe(OnEvent);
            _services.Engine.RunCompleted += OnRunCompleted;
            _services.Engine.RunStarted += OnRunStarted;
            _services.Engine.SubActionStarting += OnSubActionStarting;
            _services.Profile.Changed += OnProfileChanged;
            if (_services.Commands is { } commands) commands.Changed += OnCommandsChanged;
            _actionSignatures = ActionSignatures();
            _commandSignatures = CommandSignatures();
        }
        if (Settings.AllowLan) EnsureDeckToken();
        await ApplyAsync(ct).ConfigureAwait(false);
        await CustomServers.StartAutoAsync(ct).ConfigureAwait(false);
        await CustomClients.ConnectAutoAsync(ct).ConfigureAwait(false);
    }

    /// <summary>(Re)starts every built-in server according to the current settings.</summary>
    public async Task ApplyAsync(CancellationToken ct = default)
    {
        foreach (var kind in Enum.GetValues<ServerKind>()) await RestartAsync(kind, ct).ConfigureAwait(false);
    }

    public async Task RestartAsync(ServerKind kind, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await StopCoreAsync(kind).ConfigureAwait(false);
            if (IsEnabled(kind)) await StartCoreAsync(kind, ct).ConfigureAwait(false);
        }
        finally
        {
            _gate.Release();
        }
        RaiseChanged();
    }

    private bool IsEnabled(ServerKind kind) => kind switch
    {
        ServerKind.WebSocket => Settings.WebSocket.Enabled,
        ServerKind.Http => Settings.Http.Enabled,
        ServerKind.Udp => Settings.Udp.Enabled,
        ServerKind.SpeakerBotWebSocket => Settings.SpeakerBot.WebSocketEnabled,
        ServerKind.SpeakerBotUdp => Settings.SpeakerBot.UdpEnabled,
        ServerKind.Api => Settings.Api.Enabled || Settings.Mcp.Enabled,
        ServerKind.Overlays => Settings.Overlays.Enabled,
        _ => false,
    };

    /// <summary>
    /// The name a listener has in the log. The API listener also carries MCP and starts when either is on, so it says
    /// which ones it serves.
    /// </summary>
    internal string ListenerName(ServerKind kind) => kind != ServerKind.Api ? kind.ToString() : (Settings.Api.Enabled, Settings.Mcp.Enabled) switch
    {
        (true, true) => "REST API and MCP",
        (true, false) => "REST API",
        _ => "MCP (REST API off)",
    };

    private async Task StartCoreAsync(ServerKind kind, CancellationToken ct)
    {
        var s = Settings;
        var configured = kind switch
        {
            ServerKind.WebSocket => s.WebSocket.Address,
            ServerKind.Http => s.Http.Address,
            ServerKind.Udp => s.Udp.Address,
            ServerKind.Api => s.Api.Address,
            ServerKind.Overlays => s.Overlays.Address,
            _ => s.SpeakerBot.Address,
        };
        try
        {
            var address = NetworkPolicy.BindAddress(configured, s.AllowLan, out var downgraded);
            if (downgraded) _services.Log.Warn(LogSource, $"{ListenerName(kind)}: LAN access is off, listening on 127.0.0.1 instead of {configured}");
            switch (kind)
            {
                case ServerKind.WebSocket:
                    EnsureWebSocketPassword();
                    WebSocket = new StreamerBotWebSocketServer(s.WebSocket, Requests, Origins, WarnWebSocket);
                    WebSocket.ClientsChanged += RaiseChanged;
                    await WebSocket.StartAsync(address, ct).ConfigureAwait(false);
                    break;
                case ServerKind.Http:
                    if (s.AllowLan) EnsureDeckToken();
                    Http = new HttpApiServer(() => Settings, Requests, _services.Decks);
                    await Http.StartAsync(address, ct).ConfigureAwait(false);
                    break;
                case ServerKind.Udp:
                    Udp = UdpJsonListener.Start(address, s.Udp.Port, "UDP server", OnUdpDoAction, _services.Log);
                    break;
                case ServerKind.SpeakerBotWebSocket:
                    SpeakerBotWebSocket = new SpeakerBotWebSocketServer(s.SpeakerBot, SpeakerApi(), Origins,
                        message => _services.Log.Warn(LogSource, $"Speaker.bot WebSocket API: {message}"));
                    SpeakerBotWebSocket.ClientsChanged += RaiseChanged;
                    await SpeakerBotWebSocket.StartAsync(address, ct).ConfigureAwait(false);
                    break;
                case ServerKind.SpeakerBotUdp:
                    var api = SpeakerApi();
                    SpeakerBotUdp = UdpJsonListener.Start(address, s.SpeakerBot.UdpPort, "Speaker.bot UDP", m => api.HandleCommandAsync(m), _services.Log);
                    break;
                case ServerKind.Api:
                    EnsureApiToken();
                    Api = new Cuebot.Server.Api.ApiServer(() => Settings, _services, ApiOperations, Mcp, Pairing);
                    await Api.StartAsync(address, ct).ConfigureAwait(false);
                    break;
                case ServerKind.Overlays:
                    Overlays = new OverlayServer(() => Settings, _services, OverlayPresence);
                    Overlays.ClientsChanged += RaiseChanged;
                    await Overlays.StartAsync(address, ct).ConfigureAwait(false);
                    break;
            }
            lock (_errors)
            {
                _errors.Remove(kind);
                _bound[kind] = address;
            }
            _services.Log.Info(LogSource, $"{ListenerName(kind)} listening on {address}:{PortOf(kind)}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            await StopCoreAsync(kind).ConfigureAwait(false);
            var message = ex is IOException or System.Net.Sockets.SocketException
                ? $"Could not listen (is port {PortSetting(kind)}{(kind == ServerKind.Overlays ? $" or {s.Overlays.WidgetPort}" : "")} in use?): {ex.Message}"
                : ex.Message;
            lock (_errors) _errors[kind] = message;
            _services.Log.Error(LogSource, $"{kind} failed to start", ex);
        }
    }

    private int PortOf(ServerKind kind) => kind switch
    {
        ServerKind.WebSocket => WebSocket.Port,
        ServerKind.Http => Http.Port,
        ServerKind.Udp => Udp?.Port ?? 0,
        ServerKind.SpeakerBotWebSocket => SpeakerBotWebSocket?.Port ?? 0,
        ServerKind.Api => Api.Port,
        ServerKind.Overlays => Overlays.Port,
        _ => SpeakerBotUdp?.Port ?? 0,
    };

    private int PortSetting(ServerKind kind) => kind switch
    {
        ServerKind.WebSocket => Settings.WebSocket.Port,
        ServerKind.Http => Settings.Http.Port,
        ServerKind.Udp => Settings.Udp.Port,
        ServerKind.SpeakerBotWebSocket => Settings.SpeakerBot.WebSocketPort,
        ServerKind.Api => Settings.Api.Port,
        ServerKind.Overlays => Settings.Overlays.Port,
        _ => Settings.SpeakerBot.UdpPort,
    };

    private SpeakerBotApi SpeakerApi() =>
        _speakerApi ??= new SpeakerBotApi(_services.Speaker ?? throw new InvalidOperationException("Speech is not available"), _services.Log);

    private async Task StopCoreAsync(ServerKind kind)
    {
        switch (kind)
        {
            case ServerKind.WebSocket:
                WebSocket.ClientsChanged -= RaiseChanged;
                await WebSocket.DisposeAsync().ConfigureAwait(false);
                break;
            case ServerKind.Http:
                await Http.DisposeAsync().ConfigureAwait(false);
                break;
            case ServerKind.Udp:
                if (Udp is { } udp) await udp.DisposeAsync().ConfigureAwait(false);
                Udp = null;
                break;
            case ServerKind.SpeakerBotWebSocket:
                if (SpeakerBotWebSocket is { } sws) await sws.DisposeAsync().ConfigureAwait(false);
                SpeakerBotWebSocket = null;
                break;
            case ServerKind.SpeakerBotUdp:
                if (SpeakerBotUdp is { } sudp) await sudp.DisposeAsync().ConfigureAwait(false);
                SpeakerBotUdp = null;
                break;
            case ServerKind.Api:
                await Api.DisposeAsync().ConfigureAwait(false);
                break;
            case ServerKind.Overlays:
                Overlays.ClientsChanged -= RaiseChanged;
                await Overlays.DisposeAsync().ConfigureAwait(false);
                break;
        }
        lock (_errors) _bound.Remove(kind);
    }

    private Task OnUdpDoAction(System.Text.Json.JsonElement message)
    {
        var request = StreamerBotRequests.Str(message, "request", "DoAction");
        if (!request.Equals("DoAction", StringComparison.OrdinalIgnoreCase))
        {
            _services.Log.Warn("UDP server", $"Ignored UDP request '{request}' (only DoAction is supported)");
            return Task.CompletedTask;
        }
        try
        {
            Requests.DoAction(message, "UDP");
        }
        catch (RequestException ex)
        {
            _services.Log.Warn("UDP server", ex.Message);
        }
        return Task.CompletedTask;
    }

    // ---- Event forwarding -----------------------------------------------------------------------------------------

    private void OnEvent(BotEvent e)
    {
        if (WebSocket.IsRunning) Enqueue(() => WebSocket.PublishAsync(e));
        if (SpeakerBotWebSocket is { IsRunning: true } speaker) Enqueue(() => speaker.PublishAsync(e));
    }

    private static readonly StreamerBotEventName RawAction = new("Raw", "Action");
    private static readonly StreamerBotEventName RawSubAction = new("Raw", "SubAction");
    private static readonly StreamerBotEventName RawActionCompleted = new("Raw", "ActionCompleted");

    /// <summary>Raw.Action: <c>{id (run), actionId, name, arguments}</c>, as documented.</summary>
    private void OnRunStarted(ActionRunStart run)
    {
        if (!WebSocket.IsRunning || run.Action.ExcludeFromHistory || !WebSocket.HasSubscribers(RawAction)) return;
        var data = new JsonObject
        {
            ["id"] = run.RunId.ToString(),
            ["actionId"] = run.Action.Id.ToString(),
            ["name"] = run.Action.Name,
            ["source"] = run.Source,
            ["queuedAt"] = run.QueuedAt.ToString("o"),
            ["startedAt"] = run.StartedAt.ToString("o"),
            ["arguments"] = Arguments(run.Args),   // copied now: the run keeps changing its args
        };
        SendEvent(RawAction, data);
    }

    /// <summary>Raw.SubAction: <c>{parentId, parentName, type, id (run), actionId (sub-action), name, arguments}</c>.</summary>
    private void OnSubActionStarting(SubActionStart step)
    {
        if (!WebSocket.IsRunning || step.Action.ExcludeFromHistory || !WebSocket.HasSubscribers(RawSubAction)) return;
        var data = new JsonObject
        {
            ["parentId"] = step.Action.Id.ToString(),
            ["parentName"] = step.Action.Name,
            ["type"] = SubActionCode(step.Step.Type),
            ["cuebotType"] = step.Step.Type,
            ["id"] = step.Args.GetValueOrDefault("runId")?.ToString() ?? "",
            ["actionId"] = step.Step.Id.ToString(),
            ["name"] = step.Handler.DisplayName,
            ["enabled"] = step.Step.Enabled,
            ["arguments"] = Arguments(step.Args),
        };
        SendEvent(RawSubAction, data);
    }

    /// <summary>
    /// Raw.ActionCompleted: Streamer.bot's fields (<c>id</c>, <c>actionId</c>, <c>name</c>, <c>duration</c> in ms,
    /// <c>queuedAt</c>/<c>startedAt</c>/<c>completedAt</c>, <c>success</c>, <c>excludeFromHistory</c>, <c>arguments</c>)
    /// plus Cuebot's (<c>actionName</c>, <c>runId</c>, <c>source</c>, <c>state</c>, <c>error</c>).
    /// </summary>
    private void OnRunCompleted(ActionRunRecord run)
    {
        if (!WebSocket.IsRunning || run.ExcludedFromHistory || !WebSocket.HasSubscribers(RawActionCompleted)) return;
        var data = new JsonObject
        {
            ["id"] = run.RunId.ToString(),
            ["actionId"] = run.ActionId.ToString(),
            ["name"] = run.ActionName,
            ["duration"] = run.Duration.TotalMilliseconds,
            ["queuedAt"] = run.QueuedAt.ToString("o"),
            ["startedAt"] = (run.StartedAt ?? run.QueuedAt).ToString("o"),
            ["completedAt"] = run.CompletedAt.ToString("o"),
            ["success"] = run.Success,
            ["excludeFromHistory"] = run.ExcludedFromHistory,
            ["arguments"] = run.Arguments is null ? new JsonObject() : Arguments(run.Arguments),
            ["actionName"] = run.ActionName,
            ["runId"] = run.RunId.ToString(),
            ["source"] = run.Source,
            ["state"] = run.State.ToString(),
            ["error"] = run.Error,
        };
        SendEvent(RawActionCompleted, data);
    }

    /// <summary>A snapshot of a run's arguments (the engine's <c>runId</c> also as Streamer.bot's <c>runningActionId</c>).</summary>
    private static JsonObject Arguments(IReadOnlyDictionary<string, object?> args)
    {
        var data = StreamerBotEnvelope.Data(args);
        if (data["runningActionId"] is null && data["runId"] is { } runId) data["runningActionId"] = runId.DeepClone();
        return data;
    }

    private static Dictionary<string, string>? _subActionCodes;

    /// <summary>Streamer.bot's numeric sub-action type for a Cuebot type (from the import table), or 0 when none is known.</summary>
    private static int SubActionCode(string cuebotType)
    {
        _subActionCodes ??= Cuebot.Core.Transfer.StreamerBot.StreamerBotMappingTable.Default.SubActions
            .GroupBy(r => r.TargetType, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, Code: g.SelectMany(r => r.TypeKeys).FirstOrDefault(k => k.Length > 0 && k.All(char.IsAsciiDigit))))
            .Where(x => x.Code is not null)
            .ToDictionary(x => x.Key, x => x.Code!, StringComparer.OrdinalIgnoreCase);
        return _subActionCodes.TryGetValue(cuebotType, out var code) && int.TryParse(code, out var n) ? n : 0;
    }

    private void SendEvent(StreamerBotEventName name, JsonObject data)
    {
        var message = StreamerBotEnvelope.Create(name, data, DateTimeOffset.Now);
        Enqueue(() => WebSocket.SendEventAsync(name, message));
    }

    private void OnProfileChanged()
    {
        var now = ActionSignatures();
        var before = Interlocked.Exchange(ref _actionSignatures, now);
        if (!WebSocket.IsRunning) return;
        var names = _services.Profile.Snapshot.Actions.ToDictionary(a => a.Id, a => a.Name);
        foreach (var (type, id) in Diff(before, now)) SendApplicationEvent("Application", type.Replace("*", "Action"), ActionEntry(id, names));
    }

    private void OnCommandsChanged()
    {
        var now = CommandSignatures();
        var before = Interlocked.Exchange(ref _commandSignatures, now);
        if (!WebSocket.IsRunning) return;
        var names = (_services.Commands?.All() ?? []).ToDictionary(c => c.Id, c => c.Name);
        foreach (var (type, id) in Diff(before, now)) SendApplicationEvent("Application", type.Replace("*", "Command"), Entry(id, names));
    }

    private static Dictionary<string, object?> Entry(Guid id, Dictionary<Guid, string> names) =>
        new() { ["id"] = id.ToString(), ["name"] = names.GetValueOrDefault(id) ?? "" };

    /// <summary>Application.Action*: <c>{id, name, group, enabled}</c> (group and enabled while the action exists).</summary>
    private Dictionary<string, object?> ActionEntry(Guid id, Dictionary<Guid, string> names)
    {
        var entry = Entry(id, names);
        if (_services.Profile.Snapshot.FindAction(id) is { } action)
        {
            entry["group"] = action.Group;
            entry["enabled"] = action.Enabled;
        }
        return entry;
    }

    /// <summary>"*Added" / "*Deleted" / "*Updated" per id between two signature maps.</summary>
    internal static IEnumerable<(string Type, Guid Id)> Diff(Dictionary<Guid, string> before, Dictionary<Guid, string> after)
    {
        foreach (var (id, sig) in after)
        {
            if (!before.TryGetValue(id, out var old)) yield return ("*Added", id);
            else if (old != sig) yield return ("*Updated", id);
        }
        foreach (var id in before.Keys.Where(id => !after.ContainsKey(id))) yield return ("*Deleted", id);
    }

    private Dictionary<Guid, string> ActionSignatures() =>
        _services.Profile.Snapshot.Actions.GroupBy(a => a.Id)
            .ToDictionary(g => g.Key, g => System.Text.Json.JsonSerializer.Serialize(g.First(), Json.Options));

    private Dictionary<Guid, string> CommandSignatures() =>
        (_services.Commands?.All() ?? []).GroupBy(c => c.Id)
            .ToDictionary(g => g.Key, g => System.Text.Json.JsonSerializer.Serialize(g.First(), Json.Options));

    private void SendApplicationEvent(string source, string type, Dictionary<string, object?> data)
    {
        var name = new StreamerBotEventName(source, type);
        var message = StreamerBotEnvelope.Create(name, StreamerBotEnvelope.Data(data), DateTimeOffset.Now);
        Enqueue(() => WebSocket.SendEventAsync(name, message));
    }

    private void Enqueue(Func<Task> send) => _outbox.Writer.TryWrite(send);

    private async Task PumpAsync()
    {
        await foreach (var send in _outbox.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            try
            {
                await send().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _services.Log.Warn(LogSource, $"Could not forward an event: {ex.Message}");
            }
        }
    }

    private void RaiseChanged() => StatusChanged?.Invoke();

    /// <summary>The dock URLs served by the HTTP server.</summary>
    public IReadOnlyList<(string Name, string Url)> DockUrls
    {
        get
        {
            var host = _bound.TryGetValue(ServerKind.Http, out var a) && !IPAddress.Any.Equals(a) && !IPAddress.IPv6Any.Equals(a)
                ? (a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetworkV6 ? $"[{a}]" : a.ToString())
                : "127.0.0.1";
            var port = Http.IsRunning ? Http.Port : Settings.Http.Port;
            return [("Chat dock", $"http://{host}:{port}/feed/chat"), ("Activity dock", $"http://{host}:{port}/feed/events")];
        }
    }

    public async ValueTask DisposeAsync()
    {
        _subscription?.Dispose();
        if (_started)
        {
            _services.Engine.RunCompleted -= OnRunCompleted;
            _services.Engine.RunStarted -= OnRunStarted;
            _services.Engine.SubActionStarting -= OnSubActionStarting;
            _services.Profile.Changed -= OnProfileChanged;
            if (_services.Commands is { } commands) commands.Changed -= OnCommandsChanged;
        }
        if (WebSocket.IsRunning)
        {
            // Misc.StreamerbotExiting, sent directly: the outbox pump is about to stop.
            var exiting = new StreamerBotEventName("Misc", "StreamerbotExiting");
            try
            {
                await WebSocket.SendEventAsync(exiting, StreamerBotEnvelope.Create(exiting, new JsonObject(), DateTimeOffset.Now))
                    .WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is TimeoutException or System.Net.WebSockets.WebSocketException or ObjectDisposedException)
            {
            }
        }
        foreach (var kind in Enum.GetValues<ServerKind>()) await StopCoreAsync(kind).ConfigureAwait(false);
        await CustomServers.DisposeAsync().ConfigureAwait(false);
        await CustomClients.DisposeAsync().ConfigureAwait(false);
        _outbox.Writer.TryComplete();
        if (_pump is not null) await _pump.ConfigureAwait(false);
        _gate.Dispose();
    }
}
