using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using static Cuebot.Core.Transfer.StreamerBot.Folder.StreamerBotSettingsImport;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>Says which settings have no place in Cuebot, so that nothing disappears silently. It writes nothing.</summary>
internal sealed class StreamerBotLeftoversPart : IStreamerBotPart
{
    public string Id => "other-settings";
    public int Order => 80;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var settings = source.Json(StreamerBotSource.Settings);
        List<string> notes = [], toDo = [];
        if (settings is not null)
        {
            notes.Add("The look of Streamer.bot (window, tabs, colors, masked variables), its log, backup and update settings and its defaults for new items stay out: Cuebot has its own.");
            if (Block("twitch") is not null || Block("youTube") is not null || Block("kick") is not null)
                notes.Add("Fine-tuning of Twitch, YouTube and Kick (how often viewers are listed, when first words start over, emote pyramids, gift bombs, YouTube tags) stays out: Cuebot decides these its own way.");
            if (SbJson.Num(settings, "volume") is { } volume && volume is not (1 or 100))
                notes.Add("Streamer.bot's main volume stays out: Cuebot has a volume for every sound step.");
        }
        if (SbJson.Bool(settings, "audioUseSystemDefault") == false && SbJson.Str(settings, "defaultAudioDevice") is { Length: > 0 })
            toDo.Add("Streamer.bot played sounds on a device you chose. Cuebot uses the default device of your computer: choose another one in the sound steps that need it.");
        if (IsOn("speakerbot")) notes.Add("The connection to Speaker.bot stays out: Cuebot speaks by itself. Set up voices in \"Text to Speech\".");
        if (IsOn("streamDeckSettings")) toDo.Add("Set up your Stream Deck in \"Stream Deck\". Cuebot has its own plugin, so buttons made for Streamer.bot need a new one.");
        if (Block("elgatoSettings") is { } elgato && new[] { "waveLinkAutoConnect", "cameraHubAutoConnect", "streamDeckMcpAutoConnect" }.Any(k => SbJson.Bool(elgato, k) == true))
            toDo.Add("Connect Wave Link, your cameras and lights in \"Apps & devices\" if you use them.");
        if (IsOn("streamfog")) notes.Add("Streamfog stays out: Cuebot has no connection to it.");
        if (Many(source.Json(StreamerBotSource.Hotkeys), "hotKeys") is > 0 and var hotkeys)
            notes.Add($"{Count(hotkeys, "hotkey", "hotkeys")} in the file of an old version stay out. Streamer.bot now keeps hotkeys as triggers, and those come over with the actions.");
        if (Many(Block("compilerSettings"), "commonReferences") is > 0 and var references)
            toDo.Add($"Streamer.bot added {Count(references, "extra library", "extra libraries")} to all C# code. Add them under References in the steps that need them.");
        if (Many(settings, "disabledSubActions") + Many(settings, "disabledTriggers") is > 0 and var blocked)
            notes.Add($"{Count(blocked, "kind of step or trigger", "kinds of steps and triggers")} you had blocked in Streamer.bot can be used in Cuebot.");
        if (notes.Count + toDo.Count == 0) return null;
        return new StreamerBotPartPlan
        {
            Title = "Other settings", Text = "Cuebot lists what you still have to set up yourself.", Notes = notes,
            Write = _ => Task.FromResult(new StreamerBotPartDone([], () => Task.CompletedTask, toDo)),
        };

        JsonObject? Block(string name) => SbJson.Obj(settings, name);
        bool IsOn(string name) => SbJson.Bool(Block(name), "autoConnect", "autoStart") == true;
        static int Many(JsonObject? from, string list) => SbJson.Arr(from, list)?.Count ?? 0;
    }
}

/// <summary>
/// The checklist of sign-ins. Streamer.bot's own ones are never read, so the services in use are told from settings, tables and actions.
/// Accounts that are signed in already are not on it. It writes nothing.
/// </summary>
internal sealed class StreamerBotSignInsPart(ProfileService profile, Func<IEnumerable<ImportAccount>> accounts) : IStreamerBotPart
{
    // Service, its page, its block in settings.json, its database, the kind of steps and triggers that belong to it.
    private static readonly (string Service, string Page, string? Block, string? Database, string Prefix)[] Services =
    [
        ("Twitch", "Twitch", "twitch", StreamerBotSource.TwitchDb, "twitch"), ("YouTube", "YouTube", "youTube", StreamerBotSource.YouTubeDb, "youtube"),
        ("Kick", "Kick", "kick", StreamerBotSource.KickDb, "kick"), ("StreamElements", "Donations", null, null, "streamelements"),
        ("Streamlabs", "Donations", null, null, "streamlabs"), ("TipeeeStream", "Donations", "tipeeeStream", null, "tipeeestream"),
        ("TreatStream", "Donations", "treatStream", null, "treatstream"), ("Pally.gg", "Donations", "pallygg", null, "pally"),
        ("DonorDrive", "Donations", "donorDrives", null, "donordrive"), ("Discord bot", "Apps & devices", null, null, "discord"),
    ];

    // These send their events to an address of Cuebot, which has to be entered at each of them.
    private static readonly (string Service, string Prefix)[] Webhooks =
        [("Ko-fi", "kofi"), ("Patreon", "patreon"), ("Fourthwall", "fourthwall"), ("Shopify", "shopify"), ("Throne", "throne"), ("Buy Me a Coffee", "buymeacoffee")];

    public string Id => "sign-ins";
    public int Order => 89;

    public StreamerBotPartPlan? Plan(StreamerBotSource source) => new()
    {
        Title = "Sign-ins",
        Text = "Cuebot lists where you have to sign in again. Streamer.bot's sign-ins are never read or copied.",
        Notes = source.Tables(StreamerBotSource.TrovoDb).Any() ? ["Trovo stays out: Cuebot does not support it."] : [],
        Write = write => Task.FromResult(new StreamerBotPartDone([], () => Task.CompletedTask, ToDo(source, write))),
    };

    private List<string> ToDo(StreamerBotSource source, StreamerBotWrite write)
    {
        var snapshot = profile.Snapshot;
        var kinds = write.Ids.Values.Select(snapshot.FindAction).OfType<ActionDefinition>()
            .SelectMany(a => a.Triggers.Select(t => t.Type).Concat(TransferReferences.Walk(a.SubActions).Where(s => !IsWebhook(s.Type)).Select(s => s.Type)))
            .Select(t => t.Split('.')[0]).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var done = accounts().Where(a => a.SignedIn()).Select(a => a.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        List<string> toDo = [];
        foreach (var (service, page, block, database, prefix) in Services)
        {
            var settings = block is null ? null : StreamerBotNames.Settings(source, block);
            var used = kinds.Contains(prefix) || SbJson.Bool(settings, "autoConnect") == true || SbJson.Arr(settings, "settings") is { Count: > 0 } || database is not null && source.Tables(database).Any();
            if (used && !done.Contains(service)) toDo.Add(service == "Discord bot" ? $"Set up your Discord bot in \"{page}\"." : $"Sign in to {service} in \"{page}\".");
        }
        toDo.AddRange(Webhooks.Where(w => kinds.Contains(w.Prefix)).Select(w => $"Set up {w.Service} in \"Webhooks\"."));
        if (SbJson.Bool(StreamerBotNames.Settings(source, "youTube"), "botAutoConnect") == true && !done.Contains("YouTube bot")) toDo.Add("Sign in to your YouTube bot account in \"YouTube\".");
        // Most messages of Streamer.bot say "use the bot account", also when there is none: then Cuebot sends them with the own account too.
        if (!done.Contains("Twitch bot") && UsesTwitchBot(source))
            toDo.Add("If you had a bot account on Twitch, sign in to it in \"Twitch\", too. Without it, your own account writes the messages.");
        return toDo;
    }

    private static bool UsesTwitchBot(StreamerBotSource source) => SbJson.Objects(SbJson.Arr(source.Json(StreamerBotSource.Actions), "actions")).Any(UsesTwitchBot);

    private static bool UsesTwitchBot(JsonObject at) => SbJson.Int(at, "type") is 10 or 560 && SbJson.Bool(at, "useBot") == true || SbJson.Objects(SbJson.Arr(at, "subActions")).Any(UsesTwitchBot);

    // These need only an address, which came over with the step.
    private static bool IsWebhook(string type) => type.StartsWith("discord.", StringComparison.OrdinalIgnoreCase) && type.Contains("webhook", StringComparison.OrdinalIgnoreCase);
}
