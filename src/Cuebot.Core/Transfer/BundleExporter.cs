using System.Text.Json;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Transfer;

/// <summary>What to put in an export.</summary>
public sealed class ExportSelection
{
    public HashSet<Guid> ActionIds { get; } = [];
    public HashSet<Guid> CommandIds { get; } = [];
    public HashSet<Guid> TimerIds { get; } = [];
    public HashSet<Guid> ChatGameIds { get; } = [];
    public HashSet<Guid> TimerGroupIds { get; } = [];

    /// <summary>Global variables to include (by name).</summary>
    public HashSet<string> GlobalNames { get; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Also include what the selected actions use: actions they run (transitively), their queues, and the commands and
    /// timers their triggers and steps name. Default on, so an import works on its own.
    /// </summary>
    public bool IncludeDependencies { get; set; } = true;

    public TransferHeader Header { get; set; } = new();
}

/// <summary>Builds a <see cref="TransferBundle"/> from the current profile. Pure: copies, never edits.</summary>
public static class BundleExporter
{
    public static TransferBundle Create(ProfileSnapshot profile, IReadOnlyList<CommandDefinition> commands,
        IReadOnlyList<GlobalVariableInfo> globals, ExportSelection selection)
    {
        var actions = profile.Actions.Where(a => selection.ActionIds.Contains(a.Id)).ToList();
        var commandIds = new HashSet<Guid>(selection.CommandIds);
        var timerIds = new HashSet<Guid>(selection.TimerIds);
        var queues = new List<QueueDefinition>();
        var games = profile.ChatGames.Where(g => selection.ChatGameIds.Contains(g.Id)).ToList();
        var groups = profile.TimerGroups.Where(g => selection.TimerGroupIds.Contains(g.Id)).ToList();

        if (selection.IncludeDependencies)
        {
            var seen = actions.Select(a => a.Id).ToHashSet();
            void AddMembers(TimerGroupDefinition group)
            {
                foreach (var member in group.Members)
                    if (member.ActionId is { } id && profile.FindAction(id) is { } action && seen.Add(id))
                        actions.Add(action);
            }

            void AddReplies(ChatGames.ChatGame game)
            {
                foreach (var reply in game.Replies())
                    if (reply.ActionId is Guid id && profile.FindAction(id) is { } action && seen.Add(id)) actions.Add(action);
            }
            foreach (var game in games) AddReplies(game);
            foreach (var group in groups) AddMembers(group);
            for (var i = 0; i < actions.Count; i++)
            {
                foreach (var (kind, value) in TransferReferences.Find(actions[i]))
                {
                    switch (kind)
                    {
                        case TransferKind.Action:
                            if (profile.FindAction(value) is { } target && seen.Add(target.Id)) actions.Add(target);
                            break;
                        case TransferKind.Queue:
                            if (profile.FindQueue(value) is { } queue && queues.All(q => q.Id != queue.Id)) queues.Add(queue);
                            break;
                        case TransferKind.Command:
                            if (FindCommand(commands, value) is { } command) commandIds.Add(command.Id);
                            break;
                        case TransferKind.Timer:
                            if (FindTimer(profile.Timers, value) is { } timer) timerIds.Add(timer.Id);
                            break;
                        case TransferKind.ChatGame:
                            if (profile.ChatGames.FirstOrDefault(g => string.Equals(g.Name, value, StringComparison.OrdinalIgnoreCase))
                                is { } game && !games.Contains(game))
                            {
                                games.Add(game);
                                AddReplies(game);
                            }
                            break;
                        case TransferKind.TimerGroup:
                            if (TimerGroupDefinition.Find(profile.TimerGroups, value) is { } group && !groups.Contains(group))
                            {
                                groups.Add(group);
                                AddMembers(group);
                            }
                            break;
                    }
                }
            }
        }

        // Who gets the file has to read it for themselves.
        var copies = actions.Select(Json.Clone).ToList();
        foreach (var copy in copies) copy.Review = ActionReview.Unapproved(copy.Review);

        var header = Json.Clone(selection.Header);
        if (header.Generator.Length == 0) header.Generator = "Cuebot " + AppVersion.Current;
        return new TransferBundle
        {
            Header = header,
            Actions = copies,
            Queues = queues.Select(Json.Clone).ToList(),
            Commands = commands.Where(c => commandIds.Contains(c.Id)).Select(Json.Clone).ToList(),
            Timers = profile.Timers.Where(t => timerIds.Contains(t.Id)).Select(Json.Clone).ToList(),
            ChatGames = games.Count > 0 ? games.Select(Json.Clone).ToList() : null,
            TimerGroups = groups.Count > 0 ? groups.Select(Json.Clone).ToList() : null,
            Globals = globals.Where(g => selection.GlobalNames.Contains(g.Name))
                .Select(g => new TransferGlobal { Name = g.Name, Value = JsonSerializer.SerializeToElement(g.Value, Json.Options), Persisted = g.Persisted })
                .ToList(),
        };
    }

    internal static CommandDefinition? FindCommand(IEnumerable<CommandDefinition> commands, string idOrName) =>
        Guid.TryParse(idOrName, out var id)
            ? commands.FirstOrDefault(c => c.Id == id)
            : commands.FirstOrDefault(c => string.Equals(c.Name, idOrName, StringComparison.OrdinalIgnoreCase));

    internal static TimerDefinition? FindTimer(IEnumerable<TimerDefinition> timers, string idOrName) =>
        Guid.TryParse(idOrName, out var id)
            ? timers.FirstOrDefault(t => t.Id == id)
            : timers.FirstOrDefault(t => string.Equals(t.Name, idOrName, StringComparison.OrdinalIgnoreCase));
}
