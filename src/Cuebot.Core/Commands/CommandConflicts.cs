using Cuebot.Core.Actions;

namespace Cuebot.Core.Commands;

/// <summary>Who else answers a command's words, so viewers do not get two replies.</summary>
public static class CommandConflicts
{
    /// <summary>The type id of the Twitch "Chat command" trigger (Cuebot.Twitch's CommandTriggerType) and its setting.</summary>
    private const string ChatCommandTrigger = "twitch.command";
    private const string ChatCommandSetting = "command";

    /// <summary>
    /// One line per word of the command that another enabled command, or an enabled action's Twitch "Chat command"
    /// trigger, also answers. Empty for search patterns. Whether the command itself is on does not matter.
    /// </summary>
    public static IReadOnlyList<string> Find(CommandDefinition command, IEnumerable<CommandDefinition> commands, IEnumerable<ActionDefinition> actions)
    {
        var lines = new List<string>();
        if (command.Mode == CommandMode.Regex) return lines;
        var enabledCommands = commands.Where(c => c.Id != command.Id && c.Enabled && c.Mode != CommandMode.Regex).ToList();
        var enabledActions = actions.Where(a => a.Enabled).ToList();
        foreach (var word in command.Commands.Select(w => w.Trim()).Where(w => w.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var others = new List<string>();
            foreach (var other in enabledCommands)
                if (other.Commands.Any(w => string.Equals(w.Trim(), word, StringComparison.OrdinalIgnoreCase)))
                    others.Add($"the command '{other.Name}'{InGroup(other.Group)}");
            foreach (var action in enabledActions)
                if (action.Triggers.Any(t => t.Enabled && t.Type == ChatCommandTrigger
                                             && t.Settings.TryGetValue(ChatCommandSetting, out var w)
                                             && string.Equals(w.Trim(), word, StringComparison.OrdinalIgnoreCase)))
                    others.Add($"the action '{action.Name}'{InGroup(action.Group)}");
            if (others.Count == 0) continue;
            var list = others.Count == 1 ? others[0] : string.Join(", ", others.Take(others.Count - 1)) + " and " + others[^1];
            lines.Add($"{word} is also answered by {list}. Turn one off, or viewers get two replies.");
        }
        return lines;

        static string InGroup(string group) => group.Length > 0 ? $" ({group})" : "";
    }
}
