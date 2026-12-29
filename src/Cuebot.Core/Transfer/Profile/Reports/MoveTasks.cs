using Cuebot.Core.Transfer.Profile.Destinations;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>Collects what the streamer has to do. The same thing for many items is one task that lists them.</summary>
internal sealed class MoveTasks
{
    /// <summary>Services of the other bot that Cuebot cannot connect to, so asking for a sign-in would be useless.</summary>
    private static readonly HashSet<string> NotInCuebot = new(StringComparer.OrdinalIgnoreCase)
    {
        "Tiltify", "Rainmaker", "Infinite Album", "Pixel Chat", "OvrStream", "Streamfog", "Velum Avatars", "Velum Studio", "Uberduck", "ElevenLabs", "ResponsiveVoice",
    };

    private readonly Dictionary<(MoveTaskKind, string), HashSet<string>> _tasks = [];

    public static bool CanConnect(string service) => !NotInCuebot.Contains(service);

    public void Add(MoveTaskKind kind, string text, string item = "")
    {
        if (!_tasks.TryGetValue((kind, text), out var items)) _tasks[(kind, text)] = items = new(StringComparer.Ordinal);
        if (item.Length > 0) items.Add(item);
    }

    /// <summary>What a rule that needs the streamer asks for.</summary>
    public void Add(ProfileDestinationEntry entry, string reason, string item, bool isSetting)
    {
        var arg = entry.ReasonArg ?? "";
        var (kind, text) = entry.Reason switch
        {
            "action_group_switch" => (MoveTaskKind.Review, "Read each step that switches a group of commands and approve it."),
            "action_sound" => (MoveTaskKind.Review, "Read each sound step and approve it."),
            "setting_pick_audio_or_file" => (MoveTaskKind.PickFile, "Pick your notification sounds and sound devices again."),
            "obs_screenshot" => (MoveTaskKind.PickFile, "Choose where OBS saves its screenshots."),
            "field_counter_file" => (MoveTaskKind.PickFile, "Choose the text files your counters write to."),
            "action_needs_key" or "setting_speech_region" or "secret_credential" => (MoveTaskKind.EnterKey, $"Enter your {arg} key or password again."),
            "action_secret_stream_key" => (MoveTaskKind.EnterKey, "Enter your stream key in your streaming app. Cuebot never takes it over."),
            "action_needs_review" => (MoveTaskKind.Review, $"Read each {arg} step and approve it."),
            "warudo_message" => (MoveTaskKind.Review, "Read the messages you send to Warudo."),
            "widget_pane" or "setting_overlay_collection" => (MoveTaskKind.Review, "Read the code of your own overlay widgets before you turn them on."),
            "setting_hotkeys_needs_review" => (MoveTaskKind.Review, "Check your hotkeys, so they do not clash with this PC."),
            "action_recreate_reward" => (MoveTaskKind.Rewards, Rewards(arg)),
            "record_command_reward_twitch" => (MoveTaskKind.Rewards, Rewards("Twitch")),
            "record_command_reward_kick" => (MoveTaskKind.Rewards, Rewards("Kick")),
            "record_command_webhook" => (MoveTaskKind.WebLinks, "Copy the new web link of each web link command into the service that uses it."),
            "event_reconnect_service" or "setting_service_toggle_reconnect" or "setting_service_port_reconnect" or "secret_oauth_token" => (MoveTaskKind.SignIn, Connect(arg)),
            "secret_address" => (MoveTaskKind.SignIn, reason),
            "setting_discord_server" => (MoveTaskKind.SignIn, Connect("Discord")),
            "setting_donordrive_reconnect" => (MoveTaskKind.SignIn, Connect("DonorDrive")),
            "setting_patreon_reconnect" => (MoveTaskKind.SignIn, Connect("Patreon")),
            _ => (MoveTaskKind.Look, reason),
        };
        // "Connect Streamlabs" says it all; the name of its setting adds nothing.
        Add(kind, text, isSetting && kind == MoveTaskKind.SignIn ? "" : item);
    }

    public static string Connect(string service) => $"Connect {service} again in Cuebot, if you still use it.";

    public IReadOnlyList<MoveTask> Finish() =>
        [.. _tasks.Select(t => new MoveTask(t.Key.Item1, t.Key.Item2, [.. t.Value])).OrderBy(t => t.Kind).ThenByDescending(t => t.Items.Count).ThenBy(t => t.Text, StringComparer.Ordinal)];

    private static string Rewards(string platform) => $"Make your {platform} rewards again in Cuebot if the other bot made them. Cuebot can only change rewards it made.";
}
