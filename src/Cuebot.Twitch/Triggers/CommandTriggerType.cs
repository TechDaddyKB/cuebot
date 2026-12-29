using System.Globalization;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;

namespace Cuebot.Twitch.Triggers;

/// <summary>
/// Chat command trigger ("!hello"): matching, permission level and cooldowns. On a match it adds
/// <c>command</c>, <c>input</c>, <c>rawInput</c>, <c>input0..inputN</c> and <c>inputCount</c>.
/// </summary>
internal sealed class CommandTriggerType(CooldownTracker cooldowns) : IStatefulTriggerType
{
    public const string Id = "twitch.command";

    public string TypeId => Id;
    public string Category => TwitchTriggers.Category;
    public string DisplayName => "Chat command";
    public IReadOnlyCollection<string> EventTypes { get; } = [TwitchEventTypes.ChatMessage];

    public IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("command", "Command") { DefaultValue = "!hello" },
        new("match", "Match", ParameterKind.Choice)
        {
            DefaultValue = CommandMatcher.StartsWithChoice,
            Choices = [CommandMatcher.StartsWithChoice, CommandMatcher.ExactChoice],
        },
        new("permission", "Who can use it", ParameterKind.Choice) { DefaultValue = "Everyone", Choices = ChatRoles.Choices },
        new("globalCooldown", "Global cooldown (seconds)", ParameterKind.Number) { DefaultValue = "0" },
        new("userCooldown", "Per-user cooldown (seconds)", ParameterKind.Number) { DefaultValue = "0" },
        new("caseSensitive", "Case sensitive", ParameterKind.Boolean) { DefaultValue = "false" },
    ];

    public bool Matches(BotEvent e, TriggerDefinition trigger, ParameterValues settings, IDictionary<string, object?> args) =>
        Matches(e, trigger, settings, args, commit: true, out _);

    public bool Matches(BotEvent e, TriggerDefinition trigger, ParameterValues settings, IDictionary<string, object?> args, bool commit, out string? heldBack)
    {
        heldBack = null;
        var message = e.Args.GetString("message");
        var mode = CommandMatcher.ParseMode(settings["match"]);
        var match = CommandMatcher.Match(message, settings["command"], mode, settings.GetBool("caseSensitive"))
            ?? CommandMatcher.Match(Cuebot.Core.Commands.ChatArgs.CommandText(e.Args), settings["command"], mode, settings.GetBool("caseSensitive"));   // a reply
        if (match is null) return false;
        if (ChatRoles.Of(e.Args) < ChatRoles.Parse(settings["permission"])) return false;
        if (!cooldowns.TryStart(trigger.Id, e.Args.GetString("userId"),
                Seconds(settings.GetDouble("globalCooldown")), Seconds(settings.GetDouble("userCooldown")), commit, out heldBack))
            return false;

        args["command"] = match.Command;
        args["input"] = match.Input;
        args["rawInput"] = message;
        for (var i = 0; i < match.Words.Count; i++) args["input" + i.ToString(CultureInfo.InvariantCulture)] = match.Words[i];
        args["inputCount"] = match.Words.Count;
        return true;
    }

    private static TimeSpan Seconds(double value) => value > 0 ? TimeSpan.FromSeconds(value) : TimeSpan.Zero;
}
