using Cuebot.Core.Actions;

namespace Cuebot.Core.Transfer;

/// <summary>
/// Which imported actions the user should read before switching them on: those with steps that run code or programs,
/// press keys or write files, and those that run or switch on such an action. Running an action works while it is
/// switched off, so an action that runs one counts the same as the one it runs.
/// </summary>
internal static class ImportReview
{
    private static readonly HashSet<string> Reaches = new(StringComparer.OrdinalIgnoreCase)
        { "core.runAction", "core.setActionState", "core.setActionGroupState" };

    /// <summary>Action → why it needs a review; actions without a reason are left out. Switched-off steps count too.</summary>
    public static Dictionary<ActionDefinition, string> Reasons(IReadOnlyList<ActionDefinition> actions)
    {
        var reasons = new Dictionary<ActionDefinition, string>(ReferenceEqualityComparer.Instance);
        foreach (var action in actions)
            if (OwnReason(action) is { } reason) reasons[action] = reason;
        if (reasons.Count == 0) return reasons;

        for (var changed = true; changed;)
        {
            changed = false;
            foreach (var action in actions)
            {
                if (reasons.ContainsKey(action)) continue;
                if (TransferReferences.Walk(action.SubActions).Any(s => Reaches.Contains(s.Type) && MayReach(s, actions, reasons)))
                {
                    reasons[action] = "Runs or switches on an imported action that needs a review.";
                    changed = true;
                }
            }
        }
        return reasons;
    }

    private static string? OwnReason(ActionDefinition action)
    {
        foreach (var step in TransferReferences.Walk(action.SubActions))
        {
            if (step.Type.StartsWith("code.", StringComparison.OrdinalIgnoreCase)) return "Runs script code on your computer.";
            if (step.Type.Equals("core.runProgram", StringComparison.OrdinalIgnoreCase)) return "Runs a program on your computer.";
            if (step.Type.StartsWith("input.", StringComparison.OrdinalIgnoreCase)) return "Presses keys or moves the mouse.";
            if (step.Type.Equals("core.writeFile", StringComparison.OrdinalIgnoreCase)
                || step.Type.Equals("core.deleteFile", StringComparison.OrdinalIgnoreCase)) return "Changes files on your computer.";
        }
        return null;
    }

    /// <summary>A target only known at run time (a variable, a group) could be any action of the import.</summary>
    private static bool MayReach(SubActionDefinition step, IReadOnlyList<ActionDefinition> actions, Dictionary<ActionDefinition, string> reasons)
    {
        if (!step.Parameters.TryGetValue("action", out var target) || !TransferReferences.IsLiteral(target)) return true;
        target = target.Trim();
        return actions.Any(a => reasons.ContainsKey(a)
            && (string.Equals(a.Name.Trim(), target, StringComparison.OrdinalIgnoreCase) || (Guid.TryParse(target, out var id) && a.Id == id)));
    }
}
