namespace Cuebot.App.ViewModels;

/// <summary>
/// Other words the jump box (Ctrl+K) finds a page by: the name it had before, and what people call what it does.
/// </summary>
public static class PageSearch
{
    /// <summary>What a page was called up to version 1.1.1, by its name now. Going to the old name still works.</summary>
    public static IReadOnlyDictionary<string, string> Former { get; } = new Dictionary<string, string>
    {
        ["Chat Commands"] = "Commands",
        [SpeechViewModel.PageTitle] = "Speech",
        [InputPageViewModel.PageTitle] = "Input",
        ["Phone & Web Decks"] = "Decks",
        ["OBS & Stream Apps"] = "Stream apps",
        [Extras.StreamDataViewModel.PageTitle] = "Stream Data",
    };

    private static readonly Dictionary<string, string[]> Words = new()
    {
        ["Dashboard"] = ["home", "start", "setup", "activity", "events"],
        ["History"] = ["what happened", "runs", "why"],
        ["Assistant"] = ["AI", "ChatGPT", "Claude", "help me"],
        ["Chat"] = ["messages", "moderate", "ban", "timeout"],
        ["Chat Commands"] = ["reply", "answer", "!discord", "bot command"],
        ["Timers"] = ["reminder", "repeat", "schedule", "every few minutes"],
        ["Users & Groups"] = ["viewers", "regulars", "watch time", "hours", "moderators", "roles", "permissions"],
        [Chat.AutoModViewModel.PageTitle] = ["automod", "bad words", "blocked words", "banned words", "links", "spam", "caps", "strikes", "filter", "permit"],
        [ModPortalViewModel.PageTitle] = ["invite moderators"],
        ["Actions"] = ["alert sound", "play a sound", "follow", "subscribe", "trigger", "channel points", "redeem", "automation"],
        ["Queues"] = ["wait", "one at a time"],
        ["Variables"] = ["counter", "death counter", "globals"],
        ["Watchers"] = ["file", "process", "game started"],
        ["Scripting"] = ["C#", "code", "script"],
        [OverlaysViewModel.PageTitle] = ["alerts", "chat box", "browser source", "goal bar", "labels"],
        [Extras.SubathonGoalsViewModel.PageTitle] = ["countdown", "timer"],
        [Extras.TopSpendersViewModel.PageTitle] = ["leaderboard", "donators", "supporters"],
        ["Credits"] = ["end credits", "thank viewers"],
        [Extras.StreamDataViewModel.PageTitle] = ["latest follower", "reset totals", "test events"],
        [SpeechViewModel.PageTitle] = ["TTS", "voices", "read chat aloud", "read out loud"],
        [MusicViewModel.PageTitle] = ["Spotify", "song", "now playing"],
        [MediaRequestsViewModel.PageTitle] = ["song requests", "YouTube videos"],
        ["Voice Control"] = ["microphone", "speak", "wake word"],
        ["Points"] = ["currency", "loyalty"],
        [Extras.PointsCommandsViewModel.PageTitle] = ["gamble", "slots", "leaderboard"],
        [Extras.ChatGamesViewModel.PageTitle] = ["heist", "steal", "duel", "slots", "spin", "bets"],
        [Extras.ViewerQueueViewModel.PageTitle] = ["play with viewers", "line", "waiting list", "!join"],
        [Extras.GiveawaysStoreViewModel.PageTitle] = ["raffle", "prize", "shop"],
        ["Phone & Web Decks"] = ["buttons", "tablet"],
        ["Hotkeys"] = ["keyboard", "shortcut", "key press"],
        [InputPageViewModel.PageTitle] = ["gamepad", "controller", "piano"],
        ["Twitch"] = ["sign in", "stream title", "game", "polls", "raids", "rewards", "clips"],
        ["YouTube"] = ["sign in", "stream title"],
        ["Kick"] = ["sign in", "stream title"],
        ["OBS & Stream Apps"] = ["scenes", "Streamlabs Desktop", "VTuber"],
        ["Apps & devices"] = ["lights", "Hue", "Discord", "mixer", "Wave Link", "VTube Studio", "VTuber"],
        ["Donations"] = ["tips", "Streamlabs", "StreamElements", "Ko-fi", "Buy Me a Coffee"],
        ["Webhooks"] = ["Patreon", "Shopify", "IFTTT"],
        ["Servers"] = ["phone app", "pairing", "API", "WebSocket"],
        ["Settings"] = ["theme", "zoom", "profiles", "backup", "language", "start with"],
        ["Import / Export"] = ["Streamer.bot", "share", "move", "another bot", "miubackup"],
        ["Support"] = ["update", "report a problem", "logs", "what's new"],
    };

    /// <summary>Whether the page went, or goes, by exactly this name.</summary>
    public static bool IsNamed(string title, string text) =>
        Former.TryGetValue(title, out var former) && string.Equals(former, text.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether the jump box lists this entry (a page's title, a card's path or a profile) for what was typed.</summary>
    public static bool Matches(string? search, string entry)
    {
        var text = search?.Trim() ?? "";
        return text.Length == 0 || entry.Contains(text, StringComparison.OrdinalIgnoreCase) || IsNamed(entry, text)
               // One or two letters are in nearly everything.
               || text.Length > 2 && Words.TryGetValue(entry, out var words) && words.Any(w => w.Contains(text, StringComparison.OrdinalIgnoreCase))
               || text.Length == 2 && Words.TryGetValue(entry, out words) && words.Any(w => w.Equals(text, StringComparison.OrdinalIgnoreCase));
    }

    internal static IEnumerable<string> Pages => Words.Keys.Concat(Former.Keys);
}
