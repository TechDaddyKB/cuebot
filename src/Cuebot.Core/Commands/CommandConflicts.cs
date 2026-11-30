using Cuebot.Core.Actions;

namespace Cuebot.Core.Commands;

/// <summary>Who else answers a command's words, so viewers do not get two replies.</summary>
public static class CommandConflicts
{
    /// <summary>The platforms' own "Chat command" triggers (Cuebot.Twitch's and Cuebot.Rumble's CommandTriggerType) and their setting.</summary>
    private static readonly IReadOnlyDictionary<string, string> PlatformTriggers = new Dictionary<string, string>
    {
        ["twitch.command"] = "Twitch",
        ["rumble.command"] = "Rumble",
    };
    private const string ChatCommandSetting = "command";

    /// <summary>"Command triggered" for the Commands page; without a command in it, it runs for all of them.</summary>
    private const string CommandTriggered = "command.triggered";

    /// <summary>
    /// One line per word of the command that another enabled command, or an enabled action's "Chat command" trigger of a
    /// platform the command listens on, also answers (none for search patterns), and one for the enabled actions that run
    /// for every command. Whether the command itself is on does not matter.
    /// </summary>
    public static IReadOnlyList<string> Find(CommandDefinition command, IEnumerable<CommandDefinition> commands, IEnumerable<ActionDefinition> actions)
    {
        var lines = new List<string>();
        var enabledActions = actions.Where(a => a.Enabled).ToList();
        if (command.Mode != CommandMode.Regex) AddSameWords();
        var forAll = enabledActions.Where(a => a.Triggers.Any(t => t.Enabled && t.Type == CommandTriggered
            && string.IsNullOrWhiteSpace(t.Settings.GetValueOrDefault(ChatCommandSetting)))).Select(a => $"the action '{a.Name}'{InGroup(a.Group)}").ToList();
        if (forAll.Count > 0)
            lines.Add($"Every command also runs {And(forAll)}, because no command is picked in its \"Command triggered\" trigger. Pick one, or viewers may get two replies.");
        return lines;

        void AddSameWords()
        {
            var enabledCommands = commands.Where(c => c.Id != command.Id && c.Enabled && c.Mode != CommandMode.Regex).ToList();
            foreach (var word in command.Commands.Select(w => w.Trim()).Where(w => w.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var others = new List<string>();
                foreach (var other in enabledCommands)
                    if (other.Commands.Any(w => string.Equals(w.Trim(), word, StringComparison.OrdinalIgnoreCase)))
                        others.Add($"the command '{other.Name}'{InGroup(other.Group)}");
                foreach (var action in enabledActions)
                    if (action.Triggers.Any(t => t.Enabled && PlatformTriggers.TryGetValue(t.Type, out var platform) && ListensOn(platform)
                                                 && t.Settings.TryGetValue(ChatCommandSetting, out var w)
                                                 && string.Equals(w.Trim(), word, StringComparison.OrdinalIgnoreCase)))
                        others.Add($"the action '{action.Name}'{InGroup(action.Group)}");
                if (others.Count == 0) continue;
                lines.Add($"{word} is also answered by {And(others)}. Turn one off, or viewers get two replies.");
            }
        }

        bool ListensOn(string platform) => command.Sources.Count == 0 || command.Sources.Any(source =>
            source.Split(':', 2, StringSplitOptions.TrimEntries)[0] is var name && (name == "*" || string.Equals(name, platform, StringComparison.OrdinalIgnoreCase)));

        static string And(IReadOnlyList<string> names) =>
            names.Count == 1 ? names[0] : string.Join(", ", names.Take(names.Count - 1)) + " and " + names[^1];

        static string InGroup(string group) => group.Length > 0 ? $" ({group})" : "";
    }
}
