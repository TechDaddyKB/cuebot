namespace Cuebot.Core.Commands;

/// <summary>One place per message for commands that opt in. Choose before checking permissions or charging.</summary>
internal sealed record CommandCandidate(CommandDefinition Command, CommandMatch Match, bool Personal, bool Wildcard)
{
    public static bool OwnerMatches(CommandRouting routing, IReadOnlyDictionary<string, object?> chat)
    {
        if (routing.OwnerPlatform is null && routing.OwnerId is null) return true;
        return !string.IsNullOrWhiteSpace(routing.OwnerPlatform) && !string.IsNullOrWhiteSpace(routing.OwnerId)
            && string.Equals(chat.GetString("platform"), routing.OwnerPlatform, StringComparison.OrdinalIgnoreCase)
            && string.Equals(chat.GetString("userId"), routing.OwnerId, StringComparison.Ordinal);
    }

    public static CommandCandidate? Choose(CommandCandidate? winner, CommandDefinition command, string text)
    {
        var routing = command.ExtraRules!.Routing!;
        var wildcard = command.Location == CommandLocation.Anywhere;
        text = text.Trim();
        foreach (var alias in command.Commands)
        {
            if (string.IsNullOrWhiteSpace(alias)) continue;
            var match = command.Mode == CommandMode.Regex
                ? CommandMatcher.Match(text, alias, command.Mode, command.Location, command.CaseSensitive)
                : Literal(text, alias, command.Location, routing.AutoPrefix, command.CaseSensitive);
            if (match is null) continue;
            var candidate = new CommandCandidate(command, match, routing.OwnerId is not null, wildcard);
            if (winner is null || candidate.Precedes(winner)) winner = candidate;
            if (wildcard) break;
        }
        return winner;
    }

    private bool Precedes(CommandCandidate other)
    {
        if (Personal != other.Personal) return Personal;
        if (Wildcard != other.Wildcard) return !Wildcard;
        if (Wildcard) return false; // first wildcard in stored order
        var shortest = Command.ExtraRules!.Routing!.ShortestFirst && other.Command.ExtraRules!.Routing!.ShortestFirst;
        var length = Match.Matched.Length.CompareTo(other.Match.Matched.Length);
        if (length != 0) return shortest ? length < 0 : length > 0;
        if (Command.Location != other.Command.Location) return Command.Location == CommandLocation.Exact;
        return true; // last duplicate wins
    }

    internal static CommandMatch? Literal(string text, string alias, CommandLocation location, bool autoPrefix, bool sensitive)
    {
        if (string.IsNullOrWhiteSpace(alias)) return null;
        if (location == CommandLocation.Anywhere)
        {
            for (var i = text.IndexOf(alias, StringComparison.OrdinalIgnoreCase); i >= 0;
                i = text.IndexOf(alias, i + 1, StringComparison.OrdinalIgnoreCase))
            {
                var end = i + alias.Length;
                if ((i > 0 && !char.IsWhiteSpace(text[i - 1])) || (end < text.Length && !char.IsWhiteSpace(text[end]))) continue;
                var words = text[end..].Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
                return new(alias, string.Join(' ', words), words) { Matched = text[i..end] };
            }
            return null;
        }

        var trigger = autoPrefix && !alias.StartsWith('!') ? "!" + alias : alias;
        var comparison = sensitive ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (!text.StartsWith(trigger, comparison)) return null;
        var suffix = text[trigger.Length..];
        if (suffix.Length == 0) return new(trigger, "", []) { Matched = text };
        if (location != CommandLocation.Start || suffix[0] != ' ') return null;
        var input = suffix[1..];
        return new(trigger, input, input.Split(' ')) { Matched = text[..trigger.Length] };
    }
}
