namespace Cuebot.StreamApps;

/// <summary>Persisted stream-app configuration (streamapps.json). Tokens are secrets and not in the file.</summary>
public sealed class StreamAppsSettings
{
    public MeldStudioSettings Meld { get; set; } = new();
    public PolyPopSettings PolyPop { get; set; } = new();
    public TitsSettings Tits { get; set; } = new();
    public LumiaSettings Lumia { get; set; } = new();
    public ObsbotSettings Obsbot { get; set; } = new();
    public MtionSettings Mtion { get; set; } = new();
    public VeadotubeSettings Veadotube { get; set; } = new();
    public VnyanSettings Vnyan { get; set; } = new();
    public VrchatSettings Vrchat { get; set; } = new();
    public WarudoSettings Warudo { get; set; } = new();
    public PngtuberRemixSettings PngtuberRemix { get; set; } = new();
    public AnimazeSettings Animaze { get; set; } = new();
    public VmcSettings Vmc { get; set; } = new();
    public NizimaSettings Nizima { get; set; } = new();
    public RahituberSettings Rahituber { get; set; } = new();
}

public sealed class MeldStudioSettings
{
    /// <summary>Shown as <c>meldStudio.name</c> in trigger arguments.</summary>
    public string Name { get; set; } = "Meld Studio";

    /// <summary>Stable id of this connection (<c>meldStudio.id</c>); created on first use.</summary>
    public string ConnectionId { get; set; } = "";

    /// <summary>The PC running Meld Studio. Meld always listens on 127.0.0.1; it listens on all interfaces once Settings →
    /// Advanced → WebChannel Server → "Allow remote connections" is on.</summary>
    public string Host { get; set; } = "127.0.0.1";

    /// <summary>Meld Studio's WebChannel port: fixed at 13376 today ("may be configurable in the future").</summary>
    public int Port { get; set; } = 13376;

    public bool AutoConnect { get; set; }

    /// <summary>Reconnect (with backoff) when Meld closes or is not running yet.</summary>
    public bool AutoReconnect { get; set; } = true;

    /// <summary>Register for <c>gainUpdated</c> on every track (fast mute/fader updates; "Track gain changed" events).</summary>
    public bool ObserveTrackGain { get; set; } = true;
}

/// <summary>How Cuebot talks to PolyPop's community WebSocket plugin.</summary>
public enum PolyPopMode
{
    /// <summary>Cuebot listens; the plugin (a websocket client) connects to it. This is how the published plugin works.</summary>
    Server,

    /// <summary>Cuebot connects to a websocket server at Address:Port/Endpoint (for plugin builds that listen instead).</summary>
    Client,
}

public sealed class PolyPopSettings
{
    public PolyPopMode Mode { get; set; } = PolyPopMode.Server;

    /// <summary>Server: the address to listen on (127.0.0.1 = this PC only). Client: the host to connect to.</summary>
    public string Address { get; set; } = "127.0.0.1";

    /// <summary>
    /// The plugin's own default, because plugin 1.1 connects again every 5 seconds after its port was changed, until
    /// PolyPop restarts. It was 9652 (as in Streamer.bot) up to 1.1.1; a saved number stays.
    /// </summary>
    public int Port { get; set; } = DefaultPort;

    public const int DefaultPort = 38031;

    public string Endpoint { get; set; } = "/";

    /// <summary>Start listening (or connecting) when Cuebot starts.</summary>
    public bool AutoStart { get; set; }
}
