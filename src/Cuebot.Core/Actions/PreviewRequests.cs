using Cuebot.Core.Actions.Preview;

namespace Cuebot.Core.Actions;

/// <summary>Takes the copies a preview works from. Reading them is all the app does for a preview; the preview itself sees only the copies.</summary>
public static class PreviewRequests
{
    /// <param name="variables">The variables the run would start with (<see cref="ActionEngine.TestArguments"/>, <see cref="ActionEngine.ReplayArguments"/>).</param>
    public static PreviewRequest Create(ActionDefinition action, IReadOnlyList<ActionDefinition> actions, GlobalVariables globals, IReadOnlyDictionary<string, object?> variables) =>
        new()
        {
            Action = Copy(action),
            Actions = actions.Select(Copy).ToArray(),
            Variables = new Dictionary<string, object?>(variables, StringComparer.OrdinalIgnoreCase),
            Globals = globals.Snapshot().ToDictionary(g => g.Name, g => g.Value, StringComparer.OrdinalIgnoreCase),
            Now = globals.Text.LocalNow(),
            Culture = globals.Text.Culture,
            Queue = QueueService.DefaultQueue,
        };

    private static ActionDefinition Copy(ActionDefinition a) => new()
    {
        Id = a.Id, Name = a.Name, Enabled = a.Enabled, Queue = a.Queue, RandomAction = a.RandomAction, ConcurrentSubActions = a.ConcurrentSubActions,
        ContinueAfterFailure = a.ContinueAfterFailure, SourceText = a.SourceText,
        SubActions = [.. a.SubActions.Select(Copy)],
    };

    private static SubActionDefinition Copy(SubActionDefinition s) => new()
    {
        Id = s.Id, Type = s.Type, Enabled = s.Enabled, Weight = s.Weight, EditedBy = s.EditedBy, AfterMiss = s.AfterMiss, Names = s.Names,
        Parameters = new Dictionary<string, string>(s.Parameters),
        Branches = s.Branches.ToDictionary(b => b.Key, b => b.Value.Select(Copy).ToList()),
    };
}
