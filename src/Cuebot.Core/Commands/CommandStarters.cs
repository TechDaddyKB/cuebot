using Cuebot.Core.Actions;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Commands;

/// <summary>
/// A ready-made chat command: the command and the action it runs. Both ids are fixed, so a profile never gets the same
/// starter twice, however often it is made.
/// </summary>
public sealed record CommandStarter(string Id, Guid CommandId, Guid ActionId, string Word, string Title, string Description)
{
    /// <summary>The steps of the action, made new each time.</summary>
    public required Func<string, List<SubActionDefinition>> Steps { get; init; }

    /// <summary>The message of a starter whose text can be typed before it is made ("" for the others).</summary>
    public string Message { get; init; } = "";

    /// <summary>Connections it needs, by name ("Twitch"); all of them must be set up.</summary>
    public IReadOnlyList<string> Needs { get; init; } = [];

    /// <summary>Platforms the command listens to; empty = every chat.</summary>
    public IReadOnlyList<string> Sources { get; init; } = [];

    public ChatPermission MinimumRole { get; init; } = ChatPermission.Everyone;
    public double UserCooldownSeconds { get; init; } = 5;

    /// <summary>What a sample viewer types after the word.</summary>
    public string SampleInput { get; init; } = "";

    /// <summary>Made-up values for what its steps would look up, for the preview.</summary>
    public IReadOnlyDictionary<string, string> Samples { get; init; } = new Dictionary<string, string>();
}

/// <summary>One message a starter would write: when, and the text with sample values.</summary>
public sealed record StarterPreviewLine(string When, string Text);

/// <summary>What is needed and not there yet, in plain words; <see cref="Connection"/> is the connection to set up ("" for none).</summary>
public sealed record StarterMissing(string Connection, string Text);

/// <summary>
/// Makes commands from starters: the command and its action together, both off. They are previewed here without sending
/// anything, and switched on together only when the streamer says so.
/// </summary>
public sealed class CommandStarters(ProfileService profile, CommandStore commands, Registry registry,
    Func<IEnumerable<IConnectionStatus>>? connections = null, Func<string, string?>? globals = null, Func<Media.MediaRequests?>? media = null,
    Func<Giveaways.Giveaways?>? giveaways = null)
{
    public const string Group = "Starters";

    /// <summary>The viewer the previews pretend wrote the command.</summary>
    public const string SampleViewer = "CozyCass";

    private const string Send = "chat.send";

    // Once: they live as long as Cuebot, and a late look at them may come while it closes.
    private readonly Lazy<Media.MediaRequests?> _media = new(() => media?.Invoke());
    private readonly Lazy<Giveaways.Giveaways?> _giveaways = new(() => giveaways?.Invoke());
    private readonly Lazy<IReadOnlyList<IConnectionStatus>> _connections = new(() => connections?.Invoke().ToArray() ?? []);

    /// <summary>The checklist's first command.</summary>
    public static readonly CommandStarter Hello = new("hello", new("c0b00001-57a7-4e00-8a00-0000000000c1"), new("c0b00001-57a7-4e00-8a00-0000000000a1"),
        "!hello", "Hello", "Says hello to the viewer who typed it.")
    {
        Message = "Hello %user%, welcome in!",
        Steps = message => [Say(message)],
    };

    /// <summary>The templates of the Commands page.</summary>
    public static readonly IReadOnlyList<CommandStarter> Templates =
    [
        new("uptime", new("c0b00002-57a7-4e00-8a00-0000000000c1"), new("c0b00002-57a7-4e00-8a00-0000000000a1"),
            "!uptime", "Uptime", "Says how long you have been live on Twitch.")
        {
            Needs = ["Twitch"], Sources = ["Twitch"],
            Steps = _ =>
            [
                Step("twitch.getStreamInfo", ("user", "")),
                If("%isLive%", "equals", "true",
                    [Say("Live for $math(floor(%uptimeSeconds% / 3600))$ h $math(floor(%uptimeSeconds% / 60) - floor(%uptimeSeconds% / 3600) * 60)$ min.")],
                    [Say("The stream is offline right now.")]),
            ],
            Samples = new Dictionary<string, string> { ["isLive"] = "true", ["uptimeSeconds"] = "5025" },
        },
        new("so", new("c0b00003-57a7-4e00-8a00-0000000000c1"), new("c0b00003-57a7-4e00-8a00-0000000000a1"),
            "!so", "Shout-out", "Mods type !so and a name; chat gets a link to that Twitch channel and its last game.")
        {
            Needs = ["Twitch"], Sources = ["Twitch"], MinimumRole = ChatPermission.Moderator, UserCooldownSeconds = 0, SampleInput = "PixelPanda",
            Steps = _ =>
            [
                If("input0", "exists", "",
                [
                    Step("twitch.getUserInfo", ("user", "%input0%")),
                    If("%targetFound%", "equals", "true",
                        [Say("Go follow %targetUser% at https://twitch.tv/%targetUserName% - last seen playing %targetGame%!")],
                        [Say("There is no Twitch channel called %input0%.")]),
                ],
                [Say("Type !so and a name, like !so bob.")]),
            ],
            Samples = new Dictionary<string, string>
            {
                ["targetFound"] = "true", ["targetUser"] = "PixelPanda", ["targetUserName"] = "pixelpanda", ["targetGame"] = "Stardew Valley",
            },
        },
        new("followage", new("c0b00004-57a7-4e00-8a00-0000000000c1"), new("c0b00004-57a7-4e00-8a00-0000000000a1"),
            "!followage", "Follow age", "Tells a viewer how long they have followed you on Twitch.")
        {
            Needs = ["Twitch"], Sources = ["Twitch"],
            Steps = _ =>
            [
                Step("twitch.getFollowAge", ("user", "")),
                If("%isFollowing%", "equals", "true",
                    [Say("%user% has been following for %followAge%.")],
                    [Say("%user% does not follow yet.")]),
            ],
            Samples = new Dictionary<string, string> { ["isFollowing"] = "true", ["followAge"] = "2 years, 3 months" },
        },
        new("sr", new("c0b00005-57a7-4e00-8a00-0000000000c1"), new("c0b00005-57a7-4e00-8a00-0000000000a1"),
            "!sr", "Song request", "Puts the song a viewer asks for in your Spotify queue.")
        {
            Needs = ["Spotify"], UserCooldownSeconds = 30, SampleInput = "bohemian rhapsody",
            Steps = _ =>
            [
                If("input0", "exists", "", [AddToQueue()], [Say("Type !sr and a song, like !sr bohemian rhapsody.")]),
            ],
            Samples = new Dictionary<string, string>
            {
                ["spotify.title"] = "Bohemian Rhapsody", ["spotify.artist"] = "Queen", ["spotify.error"] = "No song found",
            },
        },
        new("points", new("c0b00006-57a7-4e00-8a00-0000000000c1"), new("c0b00006-57a7-4e00-8a00-0000000000a1"),
            "!points", "Points", "Tells a viewer how many points they have, in your own words.")
        {
            Steps = _ => [Step("points.get", ("userName", "")), Say("%user% has %pointsFormatted% and is number %pointsRank%.")],
            Samples = new Dictionary<string, string> { ["pointsFormatted"] = "500 Points", ["pointsRank"] = "3" },
        },
        new("quote", new("c0b00007-57a7-4e00-8a00-0000000000c1"), new("c0b00007-57a7-4e00-8a00-0000000000a1"),
            "!quote", "Quote", "Writes a random quote, or the one with the number the viewer types.")
        {
            Steps = _ =>
            [
                Step("quotes.get", ("id", "%input0%"), ("fireShown", "false")),
                If("%quoteFound%", "equals", "true",
                    [Say("#%quoteId%: \"%quote%\" - %quoteUser%")],
                    [Say("There are no quotes yet.")]),
            ],
            Samples = new Dictionary<string, string>
            {
                ["quoteFound"] = "true", ["quoteId"] = "12", ["quote"] = "I meant to do that", ["quoteUser"] = "NightOwlNora",
            },
        },
    ];

    public static IReadOnlyList<CommandStarter> All { get; } = [Hello, .. Templates, .. ViewerQueues.QueueStarters.List];

    /// <summary>The starter a command or an action was made from.</summary>
    public static CommandStarter? Of(Guid id) => All.FirstOrDefault(s => s.CommandId == id || s.ActionId == id);

    internal static SubActionDefinition Step(string type, params (string Key, string Value)[] parameters) =>
        new() { Type = type, Parameters = parameters.ToDictionary(p => p.Key, p => p.Value) };

    internal static SubActionDefinition Say(string message) =>
        Step(Send, ("platform", "All"), ("message", message), ("sameAsTrigger", "true"));

    private static SubActionDefinition If(string left, string op, string right, List<SubActionDefinition> yes, List<SubActionDefinition> no)
    {
        var step = Step("core.if", ("left", left), ("operator", op), ("right", right));
        step.Branches[BuiltIn.IfSubAction.True] = yes;
        step.Branches[BuiltIn.IfSubAction.False] = no;
        return step;
    }

    private static SubActionDefinition AddToQueue()
    {
        var step = Step("spotify.addToQueue", ("song", "%rawInput%"));
        step.Branches["Added"] = [Say("Added %spotify.title% by %spotify.artist%.")];
        step.Branches["Not added"] = [Say("%user%, that did not work: %spotify.error%")];
        return step;
    }

    // ---- what is there ----

    public CommandDefinition? CommandOf(CommandStarter starter) => commands.Get(starter.CommandId);

    public ActionDefinition? ActionOf(CommandStarter starter) => profile.Snapshot.FindAction(starter.ActionId);

    /// <summary>The command and the action are both there.</summary>
    public bool IsMade(CommandStarter starter) => CommandOf(starter) is not null && ActionOf(starter) is not null;

    /// <summary>Both are there and on.</summary>
    public bool IsOn(CommandStarter starter) => CommandOf(starter)?.Enabled == true && ActionOf(starter)?.Enabled == true;

    /// <summary>What this starter needs and this Cuebot (or this profile) does not have yet.</summary>
    public IReadOnlyList<StarterMissing> Missing(CommandStarter starter)
    {
        var missing = new List<StarterMissing>();
        foreach (var type in Types(starter.Steps(starter.Message)).Append(Send).Distinct())
            if (registry.GetSubAction(type) is null) missing.Add(new("", $"This Cuebot has no '{type}' step."));
        foreach (var name in starter.Needs)
            if (_connections.Value.FirstOrDefault(c => c.Name == name) is not { IsSetUp: true }) missing.Add(new(name, $"Needs {name}, and you are not signed in to it."));
        return missing;
    }

    private static IEnumerable<string> Types(IEnumerable<SubActionDefinition> steps) =>
        steps.SelectMany(s => Types(s.Branches.Values.SelectMany(b => b)).Prepend(s.Type));

    /// <summary>Who else would answer its word once it is on.</summary>
    public IReadOnlyList<string> Conflicts(CommandStarter starter, string? word = null)
    {
        var command = CommandOf(starter) ?? new CommandDefinition { Id = starter.CommandId, Commands = [word ?? starter.Word] };
        var lines = CommandConflicts.Find(command, commands.Snapshot, profile.Snapshot.Actions.Where(a => a.Id != starter.ActionId));
        if (_media.Value?.Settings is { Open: true } requests && command.Commands.Contains(requests.Command, StringComparer.OrdinalIgnoreCase))
            lines = [.. lines, $"{requests.Command} is also answered by Media Requests, which are open. Close them or change their word, or viewers get two replies."];
        if (_giveaways.Value is { Status: Giveaways.Giveaways.OpenStatus } giveaway && giveaway.Snapshot()?["command"]?.GetValue<string>() is { } join
            && command.Commands.Contains(join, StringComparer.OrdinalIgnoreCase))
            lines = [.. lines, $"{join} also enters the giveaway that is open now. Use another word for one of them, or viewers join both."];
        return lines;
    }

    // ---- make, preview, switch on ----

    /// <summary>
    /// Makes the command and its action together, both off. What is already there stays exactly as it is; only a missing
    /// half is added. Returns false when there was nothing to make.
    /// </summary>
    /// <exception cref="InvalidOperationException">Something it needs is missing.</exception>
    /// <exception cref="ArgumentException">The word or the message is empty.</exception>
    public async Task<bool> CreateAsync(CommandStarter starter, string? word = null, string? message = null)
    {
        word = word?.Trim() ?? starter.Word;
        message = message?.Trim() ?? starter.Message;
        if (word.Length == 0 || word.Any(char.IsWhiteSpace)) throw new ArgumentException("Type one word, like !hello.");
        if (starter.Message.Length > 0 && message.Length == 0) throw new ArgumentException("Type what Cuebot should write.");
        if (IsMade(starter)) return false;
        if (Missing(starter) is [var missing, ..]) throw new InvalidOperationException(missing.Text);

        var commandExists = CommandOf(starter) is not null;
        var actionExists = false;
        await profile.EditAsync(p =>
        {
            actionExists = p.Actions.Any(a => a.Id == starter.ActionId);
            if (!actionExists) p.Actions.Add(NewAction(starter, message, p.Actions));
        }).ConfigureAwait(false);
        if (!commandExists)
        {
            try
            {
                commands.Save(NewCommand(starter, word));
            }
            catch when (!actionExists)
            {
                // Never half a starter: the action alone would look made and do nothing.
                await profile.EditAsync(p => p.Actions.RemoveAll(a => a.Id == starter.ActionId)).ConfigureAwait(false);
                throw;
            }
        }
        return true;
    }

    /// <summary>Switches the command and its action on (or off) together. Runs nothing.</summary>
    public async Task SetEnabledAsync(CommandStarter starter, bool enabled)
    {
        if (!IsMade(starter)) return;
        await profile.SetActionEnabledAsync(starter.ActionId, enabled).ConfigureAwait(false);
        commands.SetEnabled(starter.CommandId, enabled);
    }

    private CommandDefinition NewCommand(CommandStarter starter, string word) => new()
    {
        Id = starter.CommandId,
        Name = Unique(starter.Title, commands.Snapshot.Select(c => c.Name)),
        Group = Group,
        Description = starter.Description,
        Enabled = false,
        Commands = [word],
        Sources = [.. starter.Sources],
        MinimumRole = starter.MinimumRole,
        UserCooldownSeconds = starter.UserCooldownSeconds,
    };

    private static ActionDefinition NewAction(CommandStarter starter, string message, IEnumerable<ActionDefinition> others) => new()
    {
        Id = starter.ActionId,
        Name = Unique($"{starter.Title} command", others.Select(a => a.Name)),
        Group = Group,
        Enabled = false,
        Triggers = [new TriggerDefinition { Type = "command.triggered", Settings = { ["command"] = starter.CommandId.ToString() } }],
        SubActions = starter.Steps(message),
    };

    private static string Unique(string name, IEnumerable<string> taken)
    {
        var names = taken.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = name;
        for (var i = 2; names.Contains(result); i++) result = $"{name} {i}";
        return result;
    }

    /// <summary>
    /// What it would write in chat, with a made-up viewer. Read from the action as it is now (so edits show), or from
    /// <paramref name="message"/> before it is made. Only fills in text: no step runs and nothing is sent.
    /// </summary>
    public IReadOnlyList<StarterPreviewLine> Preview(CommandStarter starter, string? message = null)
    {
        var steps = ActionOf(starter)?.SubActions ?? starter.Steps(message ?? starter.Message);
        var command = CommandOf(starter);
        var word = command?.Commands.FirstOrDefault() ?? starter.Word;
        var args = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
        {
            ["user"] = SampleViewer, ["userName"] = SampleViewer.ToLowerInvariant(), ["displayName"] = SampleViewer,
            ["platform"] = starter.Sources.Count > 0 ? starter.Sources[0] : "Twitch",
            ["command"] = word, ["message"] = $"{word} {starter.SampleInput}".Trim(), ["rawInput"] = starter.SampleInput, ["input"] = starter.SampleInput,
        };
        var words = starter.SampleInput.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < words.Length; i++) args["input" + i] = words[i];
        foreach (var (name, value) in starter.Samples) args[name] = value;

        var lines = new List<StarterPreviewLine>();
        if (command is { Reply.Length: > 0 }) lines.Add(new("", Text(command.Reply)));
        Collect(steps, "");
        return lines;

        void Collect(IEnumerable<SubActionDefinition> list, string when)
        {
            foreach (var step in list)
            {
                if (!step.Enabled) continue;
                if (step.Type == Send && step.Parameters.GetValueOrDefault("message") is { Length: > 0 } text) lines.Add(new(when, Text(text)));
                foreach (var (branch, children) in step.Branches)
                    Collect(children, when == Otherwise || branch is BuiltIn.IfSubAction.False or "Not added" || ViewerQueues.QueueStarters.IsRefusal(branch) ? Otherwise : when);
            }
        }

        string Text(string template) => VariableResolver.Resolve(template, args, globals);
    }

    /// <summary>When a preview line is written only if something is missing or did not work.</summary>
    public const string Otherwise = "Otherwise";
}
