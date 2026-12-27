using Cuebot.Core;
using Cuebot.Core.Chat;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays;
using Cuebot.Server;

namespace Cuebot.App.ViewModels.Home;

/// <summary>
/// The checks of the open profile: chat on each platform that is set up, OBS when it is used, and each overlay. They read
/// what the services already know. Only OBS is asked something (its current scene, read-only): when the streamer asks, and
/// once after it connects.
/// </summary>
public sealed class StreamChecks : IDisposable
{
    /// <summary>A chat message, or OBS's answer, older than this no longer counts as proof.</summary>
    public static readonly TimeSpan ChatStale = TimeSpan.FromMinutes(60);
    public static readonly TimeSpan ObsStale = TimeSpan.FromMinutes(5);

    /// <summary>Overlay pages say something every 25 seconds.</summary>
    public static readonly TimeSpan OverlayStale = TimeSpan.FromSeconds(90);

    public static readonly TimeSpan ObsTimeout = TimeSpan.FromSeconds(5);

    public static readonly IReadOnlyList<string> ChatPlatforms = ["Twitch", "YouTube", "Kick", "Rumble"];

    private sealed class ChatProof
    {
        public DateTimeOffset? Last;
        public bool BeforeDrop;
        public bool WasConnected;
    }

    private readonly IReadOnlyList<ConnectionStatusViewModel> _connections;
    private readonly Func<CancellationToken, Task<string?>>? _askObs;
    private readonly OverlayStore? _overlays;
    private readonly ServerManager? _servers;
    private readonly TimeProvider _time;
    private readonly AppLog? _log;
    private readonly Dictionary<string, ChatProof> _chat = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _reconnectFailed = [];
    private readonly IDisposable? _subscription;
    private int _obsSession;
    private bool _obsWasConnected;
    private DateTimeOffset? _obsAnswered;
    private DateTimeOffset? _obsAsked;
    private bool _obsFailed;
    private string _obsProblem = "";
    private string _obsScene = "";
    private Task? _asking;

    public StreamChecks(IReadOnlyList<ConnectionStatusViewModel> connections, EventBus? bus = null,
        Func<CancellationToken, Task<string?>>? askObs = null, OverlayStore? overlays = null, ServerManager? servers = null,
        TimeProvider? time = null, AppLog? log = null)
    {
        _connections = connections;
        _askObs = askObs;
        _overlays = overlays;
        _servers = servers;
        _time = time ?? TimeProvider.System;
        _log = log;
        foreach (var platform in ChatPlatforms) _chat[platform] = new ChatProof();
        _subscription = bus?.Subscribe(OnEvent);
        ConnectionsChanged();
    }

    /// <summary>Opens a page or a card ("twitch.sign-in"), set by the window.</summary>
    public Action<string> OpenCard { get; set; } = _ => { };

    public Action<string> OpenPage { get; set; } = _ => { };

    /// <summary>The platform picked in the checklist, for a profile that is signed in to none.</summary>
    public Func<string> Platform { get; init; } = () => "";

    /// <summary>Copies an overlay's link.</summary>
    public Func<Overlay, Task>? CopyLink { get; set; }

    /// <summary>Raised (on any thread) when something a check reads changed.</summary>
    public event Action? Changed;

    /// <summary>The id of the check that stands in for chat until a platform is signed in.</summary>
    public const string NoChatYet = "chat";

    /// <summary>Where a connection is set up: its sign-in card.</summary>
    public static string CardOf(string connection) => connection switch
    {
        "Twitch" => "twitch.sign-in",
        "YouTube" => "youtube.accounts",
        "Kick" => "kick.sign-in",
        "Rumble" => "rumble.connection",
        "Spotify" => "music.spotify",
        _ => "obs.connection",
    };

    private ConnectionStatusViewModel? Find(string name) => _connections.FirstOrDefault(c => c.Name == name);

    private void OnEvent(BotEvent e)
    {
        if (e.Type != ChatHub.MessageEvent || !_chat.TryGetValue(e.Args.GetValueOrDefault("platform") as string ?? "", out var proof)) return;
        // What Cuebot made up itself proves nothing.
        if (IsTest(e.Args) || e.Args.GetValueOrDefault(ChatHub.PlatformArgsKey) is IReadOnlyDictionary<string, object?> source && IsTest(source)) return;
        bool news;
        lock (_chat)
        {
            news = proof.Last is null || proof.BeforeDrop;
            proof.Last = _time.GetUtcNow();
            proof.BeforeDrop = false;
        }
        if (news) Changed?.Invoke();

        static bool IsTest(IReadOnlyDictionary<string, object?> args) => args.GetValueOrDefault("isTest") is true;
    }

    /// <summary>A connection changed (UI thread): what was proven before a drop is stale, and OBS is asked again once it is back.</summary>
    public void ConnectionsChanged()
    {
        lock (_chat)
        {
            foreach (var (platform, proof) in _chat)
            {
                var connected = Find(platform)?.IsConnected == true;
                if (proof.WasConnected && !connected && proof.Last is not null) proof.BeforeDrop = true;
                proof.WasConnected = connected;
                if (connected) _reconnectFailed.Remove(platform);
            }
        }
        var obs = Find("OBS")?.IsConnected == true;
        if (obs == _obsWasConnected) return;
        _obsWasConnected = obs;
        _obsSession++;
        _obsFailed = false;
        _obsAsked = null;   // nothing is proven about the new session
        if (!obs) return;
        _reconnectFailed.Remove("OBS");
        _ = AskObsAsync();
    }

    // ---- OBS ----

    /// <summary>Asks OBS for its current scene. One question at a time; never throws.</summary>
    public Task AskObsAsync()
    {
        if (_askObs is null || Find("OBS")?.IsConnected != true) return Task.CompletedTask;
        if (_asking is { IsCompleted: false } running) return running;
        return _asking = AskAsync();
    }

    private async Task AskAsync()
    {
        var session = _obsSession;
        string? scene = null;
        var problem = "";
        try
        {
            using var limit = new CancellationTokenSource(ObsTimeout);
            scene = await _askObs!(limit.Token).WaitAsync(ObsTimeout);
        }
        catch (Exception ex) when (ex is OperationCanceledException or TimeoutException)
        {
            problem = $"No reply within {ObsTimeout.TotalSeconds:0} seconds.";
        }
        catch (Exception ex)
        {
            problem = "OBS answered with an error.";
            _log?.Debug("OBS", "The readiness check failed: " + ex.Message);
        }
        if (session != _obsSession) return;   // it dropped or came back meanwhile: this answer is about another session
        _obsAsked = _time.GetUtcNow();
        _obsFailed = problem.Length > 0;
        _obsProblem = problem;
        if (!_obsFailed)
        {
            _obsAnswered = _obsAsked;
            _obsScene = scene ?? "";
        }
        Changed?.Invoke();
    }

    // ---- The checks ----

    /// <summary>The checks of the profile as it is set up now, always in the same order.</summary>
    public IReadOnlyList<ReadinessCheck> All()
    {
        var checks = new List<ReadinessCheck>();
        var chats = ChatPlatforms.Where(p => Find(p) is { InUse: true }).ToList();
        foreach (var platform in chats) checks.Add(new("chat." + platform.ToLowerInvariant(), platform + " chat", () => Chat(platform)));
        if (chats.Count == 0)
            checks.Add(new(NoChatYet, "Chat", () => new CheckResult(CheckState.Unverified,
                "Sign in to the platform you stream on. Chat commands and alerts need it.", FixLabel: "Sign in", Fix: Do(() => OpenCard(CardOf(ChatPlatforms.Contains(Platform()) ? Platform() : ChatPlatforms[0]))))));
        if (Find("OBS") is { InUse: true }) checks.Add(new("obs", "OBS", Obs));
        foreach (var overlay in _overlays?.All() ?? [])
            checks.Add(new("overlay." + overlay.Id.ToString("N"), "Overlay: " + overlay.Name, () => OverlayResult(overlay)));
        return checks;
    }

    private static Func<Task> Do(Action action) => () =>
    {
        action();
        return Task.CompletedTask;
    };

    private CheckResult Chat(string platform)
    {
        var c = Find(platform)!;
        DateTimeOffset? last;
        bool beforeDrop;
        lock (_chat) (last, beforeDrop) = (_chat[platform].Last, _chat[platform].BeforeDrop);
        if (!c.IsConnected)
        {
            var blocks = $"{platform} commands and alerts do not run.";
            if (c.IsRetrying) return new(CheckState.Blocked, $"Trying to connect again. Until then, {blocks}", last);
            if (c.IsConnecting) return new(CheckState.Unverified, $"Connecting. Until then, {blocks}", last);
            return !c.IsSetUp
                ? new(CheckState.Blocked, $"Not signed in. {blocks}", last, "Sign in", Do(() => OpenCard(CardOf(platform))))
                : new(CheckState.Blocked, Because(c, blocks), last, ReconnectLabel(platform), Reconnect(c));
        }
        if (last is not { } at)
            return new(CheckState.Unverified, "Connected, but no chat message has arrived yet. Write one in your chat.", null, "Open Chat", Do(() => OpenPage("Chat")));
        if (beforeDrop)
            return new(CheckState.Stale, "Connected again, but no chat message has arrived since.", at, "Open Chat", Do(() => OpenPage("Chat")));
        if (_time.GetUtcNow() - at > ChatStale)
            return new(CheckState.Stale, "Connected, but the last chat message is old.", at, "Open Chat", Do(() => OpenPage("Chat")));
        return new(CheckState.Passing, "Connected, and chat messages arrive.", at);
    }

    private CheckResult Obs()
    {
        var c = Find("OBS")!;
        const string blocks = "Scene switching and every other OBS step do not work.";
        if (!c.IsConnected)
        {
            if (c.IsRetrying) return new(CheckState.Blocked, $"Trying to connect again. Until then: {blocks}", _obsAnswered);
            if (c.IsConnecting) return new(CheckState.Unverified, $"Connecting. Until then: {blocks}", _obsAnswered);
            return new(CheckState.Blocked, Because(c, blocks), _obsAnswered, ReconnectLabel("OBS"), Reconnect(c));
        }
        if (_obsFailed) return new(CheckState.Blocked, $"{_obsProblem} {blocks}", _obsAsked, "Check again", AskObsAsync);
        if (_obsAnswered is not { } at || _obsAsked is null) return new(CheckState.Unverified, "Connected, but not asked for its scene yet.", null, "Check now", AskObsAsync);
        if (_time.GetUtcNow() - at > ObsStale) return new(CheckState.Stale, "It answered, but that was a while ago.", at, "Check again", AskObsAsync);
        return new(CheckState.Passing, _obsScene.Length > 0 ? $"OBS answers. It showed the scene \"{_obsScene}\" when asked." : "OBS answers.", at);
    }

    private CheckResult OverlayResult(Overlay overlay)
    {
        var sighting = _servers?.OverlayPresence.Of(overlay.Id) ?? default;
        var server = _servers?.Statuses.FirstOrDefault(s => s.Kind == ServerKind.Overlays);
        if (_servers is not null && server is { Running: false })
            return new(CheckState.Blocked, "The overlay server is not running, so OBS shows nothing of it.", sighting.LastHeard, "Start server", StartOverlayServerAsync);
        if (sighting.LastHeard is not { } at)
            return new(CheckState.Unverified, "Its page has not connected since Cuebot started.", null, "Copy link", Copy());
        if (sighting.Open == 0)
            return new(CheckState.Stale, "Its page was connected, but is not now.", at, "Copy link", Copy());
        if (_time.GetUtcNow() - at > OverlayStale)
            return new(CheckState.Stale, "Its page is connected, but has gone quiet.", at, "Copy link", Copy());
        return new(CheckState.Passing, "Its page is connected.", at);

        Func<Task> Copy() => () => CopyLink?.Invoke(overlay) ?? Task.CompletedTask;
    }

    /// <summary>Turns the overlay server on (and keeps it on) and starts it now.</summary>
    public async Task StartOverlayServerAsync()
    {
        if (_servers is null) return;
        if (!_servers.Settings.Overlays.Enabled)
        {
            _servers.Settings.Overlays.Enabled = true;
            _servers.SaveSettings();
        }
        await _servers.RestartAsync(ServerKind.Overlays);
        Changed?.Invoke();
    }

    private static string Because(ConnectionStatusViewModel c, string blocks) =>
        c.IsError && c.Message.Length > 0 ? $"{c.Message.TrimEnd('.')}. {blocks}" : $"Not connected. {blocks}";

    private string ReconnectLabel(string name) => _reconnectFailed.Contains(name) ? $"Open {name}" : "Reconnect";

    /// <summary>Connects again; when that fails, the button becomes the way to the service's own page.</summary>
    private Func<Task> Reconnect(ConnectionStatusViewModel c) => async () =>
    {
        if (_reconnectFailed.Contains(c.Name))
        {
            OpenCard(CardOf(c.Name));
            return;
        }
        if (await c.TryConnectAsync() is not null) _reconnectFailed.Add(c.Name);
        Changed?.Invoke();
    };

    public void Dispose() => _subscription?.Dispose();
}
