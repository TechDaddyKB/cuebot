namespace Cuebot.App.ViewModels;

/// <summary>
/// A card that can be jumped to: its <c>CollapsibleCard.CardId</c>, the page it is on, the tab that shows it ("" when the
/// page has none) and its title.
/// </summary>
public sealed record CardEntry(string Id, string Page, string Tab, string Title)
{
    /// <summary>Most streamers never need it: the simple view keeps it behind "Show more settings". The jump box always lists it.</summary>
    public bool IsExtra { get; init; }

    /// <summary>What the jump box (Ctrl+K) lists: "Stream apps › VNyan", or with the tab where the title alone is unclear.</summary>
    public string JumpText => Tab.Length == 0 || Tab == Title ? $"{Page} › {Title}" : $"{Page} › {Tab} › {Title}";
}

/// <summary>
/// Every card the pages' markup makes (cards made from data come from <see cref="PageViewModel.OwnCards"/>). Pages only
/// exist while they are shown, so the jump box needs this list; a test compares it with the cards themselves.
/// </summary>
public static class CardCatalog
{
    private const string StreamApps = "OBS & Stream Apps";
    private const string VtuberApps = "VTuber apps";
    private const string ObsTab = "OBS & Streamlabs Desktop";
    private const string ConnectionTitle = "Connection";
    private const string YouTube = "YouTube";
    private const string WebhooksPage = "Webhooks";
    private const string ServicesTab = "Services";
    private const string RelayTab = "Relay";

    public static readonly IReadOnlyList<CardEntry> All =
    [
        new("dashboard.setup", "Dashboard", "", "Get ready for your first stream"),
        new("dashboard.readiness", "Dashboard", "", "Ready to stream?"),
        new("dashboard.pins", "Dashboard", "", "Pinned actions"),
        new("timers.groups", "Timers", "", "Timer groups"),
        new("automod.try", Chat.AutoModViewModel.PageTitle, "Overview", "Try a message"),
        new("automod.platforms", Chat.AutoModViewModel.PageTitle, "Overview", "What works where"),
        new("automod.limits", Chat.AutoModViewModel.PageTitle, "Overview", "Limits"),
        new("automod.allowed-words", Chat.AutoModViewModel.PageTitle, "Rules", "Words that are always fine"),
        new("automod.strikes", Chat.AutoModViewModel.PageTitle, "Strikes", "What strikes do"),
        new("automod.people", Chat.AutoModViewModel.PageTitle, "Strikes", "Who has strikes"),
        new("assistant.setup", "Assistant", "", "AI, model and approvals"),
        new("settings.window", "Settings", "General", "Window and tray"),
        new("settings.appearance", "Settings", "General", "Appearance"),
        new("settings.profiles", "Settings", "Profiles", "Your profiles"),
        new("settings.new-profile", "Settings", "Profiles", "New profile"),
        new("settings.audio", "Settings", "Audio & text", "Audio"),
        new("settings.text", "Settings", "Audio & text", "Text formatting"),
        new("settings.about", "Settings", "About", "About Cuebot"),
        new("settings.switches", "Settings", "About", "Startup switches"),
        new("settings.shortcuts", "Settings", "About", "Keyboard shortcuts"),
        new("servers.network", "Servers", "", "Network and security"),
        new("servers.websocket", "Servers", "", "WebSocket server (Streamer.bot API)"),
        new("servers.overlays", "Servers", "", "Overlay server"),
        new("servers.http", "Servers", "", "HTTP server"),
        new("servers.udp", "Servers", "", "UDP server"),
        new("servers.speakerbot", "Servers", "", "Speaker.bot API"),
        new("servers.rest", "Servers", "", "Phone app and REST API"),
        new("servers.mcp", "Servers", "", "MCP server (AI assistants)"),
        new("servers.custom", "Servers", "", "Custom WebSocket servers"),
        new("servers.clients", "Servers", "", "WebSocket clients"),
        new("servers.remote", "Servers", "", "Remote instances"),
        new("overlays.create", OverlaysViewModel.PageTitle, "", "New overlay"),
        new("overlays.gallery", OverlaysViewModel.PageTitle, "", "Community gallery"),
        new("overlays.streamelements", OverlaysViewModel.PageTitle, "", "Your StreamElements overlays"),
        new("overlays.alertqueue", OverlaysViewModel.PageTitle, "", "Alerts"),
        new("lumia.connection", StreamApps, "Lumia Stream", ConnectionTitle),
        new("lumia.commands", StreamApps, "Lumia Stream", "Commands"),
        new("obsbot.connection", StreamApps, "OBSBOT", "OBSBOT Center (OSC)"),
        new("mtion.connection", StreamApps, "mtion", "Developer API"),
        new("tits.connection", StreamApps, "T.I.T.S.", ConnectionTitle),
        new("tits.items", StreamApps, "T.I.T.S.", "Items and triggers"),
        new("apps.meld", StreamApps, "Meld & PolyPop", "Meld Studio"),
        new("apps.polypop", StreamApps, "Meld & PolyPop", "PolyPop"),
        new("apps.veadotube", StreamApps, VtuberApps, "veadotube (mini or full)"),
        new("apps.pngtuber-remix", StreamApps, VtuberApps, "PNGTuber Remix"),
        new("apps.rahituber", StreamApps, VtuberApps, "RahiTuber"),
        new("apps.vnyan", StreamApps, VtuberApps, "VNyan"),
        new("apps.vrchat", StreamApps, VtuberApps, "VRChat (OSC)"),
        new("apps.warudo", StreamApps, VtuberApps, "Warudo"),
        new("apps.nizima", StreamApps, VtuberApps, "nizima LIVE"),
        new("apps.animaze", StreamApps, VtuberApps, "Animaze"),
        new("apps.vmc", StreamApps, VtuberApps, "VMC (VSeeFace, VMagicMirror and other 3D apps)"),
        new("obs.connection", StreamApps, ObsTab, ConnectionTitle),
        new("obs.controls", StreamApps, ObsTab, "Controls"),
        new("obs.scenes", StreamApps, ObsTab, "Scenes and sources"),
        new("obs.audio", StreamApps, ObsTab, "Audio"),
        new("obs.streamlabs", StreamApps, ObsTab, "Streamlabs Desktop"),
        new("apps.vtube-studio", "Apps & devices", "Apps & services", "VTube Studio"),
        new("apps.voicemod", "Apps & devices", "Apps & services", "Voicemod"),
        new("apps.pulsoid", "Apps & devices", "Apps & services", "Pulsoid"),
        new("apps.hyperate", "Apps & devices", "Apps & services", "HypeRate"),
        new("apps.streamloots", "Apps & devices", "Apps & services", "StreamLoots"),
        new("apps.crowd-control", "Apps & devices", "Apps & services", "Crowd Control"),
        new("discord.create", "Apps & devices", "Discord bot", "1. Create your bot"),
        new("discord.intents", "Apps & devices", "Discord bot", "2. Extra switches (only if you need them)"),
        new("discord.connect", "Apps & devices", "Discord bot", "3. Invite the bot and connect"),
        new("discord.servers", "Apps & devices", "Discord bot", "Your bot's servers"),
        new("discord.commands", "Apps & devices", "Discord bot", "Slash commands"),
        new("elgato.lights", "Apps & devices", "Lights & cameras", "Lights (Control Center)"),
        new("elgato.camera-hub", "Apps & devices", "Lights & cameras", "Camera Hub (webcams)"),
        new("elgato.studio", "Apps & devices", "Lights & cameras", "Elgato Studio"),
        new("wavelink.connection", "Apps & devices", "Wave Link", ConnectionTitle),
        new("wavelink.channels", "Apps & devices", "Wave Link", "Channels"),
        new("wavelink.meters", "Apps & devices", "Wave Link", "Level meters"),
        new("goxlr.connection", "Apps & devices", "GoXLR", ConnectionTitle),
        new("goxlr.device", "Apps & devices", "GoXLR", "Device"),
        new("donations.events", "Donations", "", "Last events"),
        new("webhooks.kofi", WebhooksPage, ServicesTab, "Ko-fi extras"),
        new("webhooks.patreon", WebhooksPage, ServicesTab, "Patreon extras"),
        new("webhooks.fourthwall", WebhooksPage, ServicesTab, "Fourthwall extras"),
        new("webhooks.shopify", WebhooksPage, ServicesTab, "Shopify extras"),
        new("webhooks.ifttt", WebhooksPage, ServicesTab, "IFTTT key"),
        new("webhooks.custom", WebhooksPage, ServicesTab, "Custom webhooks"),
        new("webhooks.events", WebhooksPage, ServicesTab, "Last events"),
        new("relay.shared", WebhooksPage, RelayTab, "The easy way: Cuebot's shared relay"),
        new("relay.own", WebhooksPage, RelayTab, "Or your own relay"),
        new("relay.urls", WebhooksPage, RelayTab, "Webhook URLs"),
        new("relay.deliveries", WebhooksPage, RelayTab, "Recent deliveries"),
        new("twitch.broadcaster", "Twitch", "Accounts", "Broadcaster account"),
        new("twitch.sign-in", "Twitch", "Accounts", "Sign in"),
        new("twitch.bot", "Twitch", "Accounts", "Bot account (optional)"),
        new("twitch.test", "Twitch", "Accounts", "Send a test message"),
        new("twitch.stream-info", "Twitch", "Channel", "Stream info"),
        new("twitch.quick", "Twitch", "Channel", "Quick actions"),
        new("twitch.poll", "Twitch", "Polls & predictions", "Poll"),
        new("twitch.prediction", "Twitch", "Polls & predictions", "Prediction"),
        new("twitch.mod-user", "Twitch", "Moderation", "User"),
        new("twitch.chat-modes", "Twitch", "Moderation", "Chat modes"),
        new("twitch.announcement", "Twitch", "Moderation", "Announcement"),
        new("twitch.scopes", "Twitch", "Settings", "Permissions (scopes)"),
        new("twitch.polling", "Twitch", "Settings", "Polling"),
        new("twitch.watched", "Twitch", "Settings", "Watched channels"),
        new("twitch.sub-counter", "Twitch", "Settings", "Sub counter"),
        new("twitch.events", "Twitch", "Settings", "Event availability"),
        new("kick.connection", "Kick", "", ConnectionTitle),
        new("kick.channel", "Kick", "", "Channel"),
        new("kick.rewards", "Kick", "", "Channel rewards"),
        new("kick.ads", "Kick", "", "Ads"),
        new("kick.sign-in", "Kick", "", "Kick app and sign-in"),
        new("kick.events", "Kick", "", "Events"),
        new("kick.test", "Kick", "", "Send a test message"),
        new("youtube.connection", YouTube, "", ConnectionTitle),
        new("youtube.accounts", YouTube, "", "Accounts"),
        new("youtube.own-app", YouTube, "", "Your own Google Cloud project"),
        new("youtube.quota", YouTube, "", "Polling and quota"),
        new("youtube.test", YouTube, "", "Send a test message"),
        new("rumble.connection", "Rumble", "", ConnectionTitle),
        new("rumble.chat", "Rumble", "", "Send chat (optional)"),
        new("rumble.moderation", "Rumble", "", "Moderation"),
        new("games.detection", "Game categories", "", "Game detection"),
        new("games.category", "Game categories", "", "Switch the stream category"),
        new("games.try", "Game categories", "", "Try it"),
        new("portal.relay", "Mod portal", "", "Let your mods help from anywhere"),
        new("portal.invite", "Mod portal", "", "Invite a mod"),
        new("portal.mods", "Mod portal", "", "Mods"),
        new("portal.changes", "Mod portal", "", "Recent changes by mods"),
        new("portal.roles", "Mod portal", "", "Roles"),
        new("speech.behaviour", SpeechViewModel.PageTitle, "Overview", "Behaviour"),
        new("speech.output", SpeechViewModel.PageTitle, "Overview", "Output and routing"),
        new("speech.read-chat", SpeechViewModel.PageTitle, "Chat & commands", "Read chat aloud"),
        new("speech.tts-command", SpeechViewModel.PageTitle, "Chat & commands", "The !tts command"),
        new("speech.speak-commands", SpeechViewModel.PageTitle, "Chat & commands", "Speaking commands"),
        new("speech.chat-moderation", SpeechViewModel.PageTitle, "Chat & commands", "Moderation"),
        new("speech.events", SpeechViewModel.PageTitle, "Events", "Speak events"),
        new("speech.event-variables", SpeechViewModel.PageTitle, "Events", "Variables"),
        new("speech.filter-profile", SpeechViewModel.PageTitle, "Filters", "Which profile applies"),
        new("speech.replacements", SpeechViewModel.PageTitle, "Filters", "Replacements"),
        new("speech.voice-ignore", SpeechViewModel.PageTitle, "Filters", "Voice ignore profiles"),
        new("speech.voicegate", SpeechViewModel.PageTitle, "VoiceGate & queue", "VoiceGate"),
        new("speech.queue", SpeechViewModel.PageTitle, "VoiceGate & queue", "Queue"),
        new("voice.wake", "Voice Control", "Wake word", "Wake word"),
        new("voice.answers", "Voice Control", "Wake word", "Questions and answers"),
        new("voice.functions", "Voice Control", "Wake word", "What it can do already"),
        new("voice.try", "Voice Control", "Wake word", "Try it"),
        new("voice.listening", "Voice Control", "Settings", "Listening"),
        new("voice.engine", "Voice Control", "Settings", "Recognition engine"),
        new("voice.model", "Voice Control", "Settings", "Whisper model"),
        new("streamdeck.usb", "Stream Deck", "", "Direct USB (no Stream Deck app)"),
        new("streamdeck.setup", "Stream Deck", "", "Set up"),
        new("streamdeck.apps", "Stream Deck", "", "Connected Stream Deck apps"),
        new("midi.new-device", InputPageViewModel.PageTitle, "MIDI", "New device settings"),
        new("midi.in", InputPageViewModel.PageTitle, "MIDI", "MIDI In"),
        new("midi.events", InputPageViewModel.PageTitle, "MIDI", "Events"),
        new("midi.out", InputPageViewModel.PageTitle, "MIDI", "MIDI Out"),
        new("midi.monitor", InputPageViewModel.PageTitle, "MIDI", "Incoming messages"),
        new("controllers.status", InputPageViewModel.PageTitle, "Game controllers", "Status"),
        new("controllers.learn", InputPageViewModel.PageTitle, "Game controllers", "Learn an input"),
        new("controllers.list", InputPageViewModel.PageTitle, "Game controllers", "Connected controllers"),
        new("music.now", "Music", "", "Now playing"),
        new("music.obs", "Music", "", "Show it in OBS"),
        new("music.spotify", "Music", "", "Spotify song requests"),
        new("media.now", "Media Requests", "", "Now playing"),
        new("media.queue", "Media Requests", "", "Queue"),
        new("media.settings", "Media Requests", "", "Settings"),
        new("scripting.python", "Scripting", "", "Python runtime"),
        new("scripting.packages", "Scripting", "", "Python packages"),
        new("scripting.output", "Scripting", "", "Output"),
        new("scripting.api", "Scripting", "", "Script API"),
        new("support.report", "Support", "Report a problem", "What went wrong?"),
        new("support.include", "Support", "Report a problem", "Include"),
        new("support.preview", "Support", "Report a problem", "Preview (exactly what will be sent)"),
        new("points.currency", "Points", "", "Names and symbol"),
        new("points.earning", "Points", "", "Earning"),
        new("points.multipliers", "Points", "", "Multipliers"),
        new("points.ranks", "Points", "", "Ranks"),
        new("points.extras", "Points", "", "Extra points for groups"),
        new("points.reset", "Points", "", "Automatic reset"),
        new("points.game-rules", "Games & Commands", "Games", "Rules"),
        new("queue.commands", "Viewer queue", "", "Chat commands"),
        new("queue.settings", "Viewer queue", "", "Settings"),
        new("points.giveaway", "Giveaways & Store", "", "Giveaway"),
        new("points.store", "Giveaways & Store", "", "Store"),
    ];

    /// <summary>The cards the simple view keeps behind "Show more settings". Nothing that is needed to get something working belongs here.</summary>
    private static readonly HashSet<string> Extras =
    [
        "scripting.packages", "scripting.api", "portal.roles", "points.multipliers", "points.extras", "points.reset",
        "speech.speak-commands", "speech.voice-ignore", "speech.event-variables",
        "voice.answers", "voice.engine", "midi.new-device", "midi.out", "midi.monitor",
        "twitch.polling", "twitch.watched", "twitch.sub-counter", "youtube.own-app", "youtube.quota", "kick.events",
        "discord.commands",
        "webhooks.kofi", "webhooks.patreon", "webhooks.fourthwall", "webhooks.shopify", "webhooks.ifttt", "webhooks.custom", "relay.own",
        "servers.websocket", "servers.http", "servers.udp", "servers.speakerbot", "servers.mcp", "servers.custom", "servers.clients",
        "servers.remote", "settings.text", "settings.switches",
    ];

    internal static IReadOnlyCollection<string> ExtraIds => Extras;

    public static bool IsExtra(string id) => Extras.Contains(id);

    private static readonly ILookup<string, CardEntry> ByPage = All.Select(c => c with { IsExtra = IsExtra(c.Id) }).ToLookup(c => c.Page);

    /// <summary>The cards on the page with this title, in order.</summary>
    public static IEnumerable<CardEntry> On(string page) => ByPage[page];
}
