using System.Runtime.CompilerServices;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer;

namespace Cuebot.Core.Actions;

/// <summary>Why an action may not start: it, or an action it runs, waits for the streamer's approval.</summary>
public sealed record ActionBlock(Guid ActionId, string ActionName, Guid LockedId, string LockedName, bool Approved)
{
    /// <summary>The action itself is fine; an action it runs is locked.</summary>
    public bool IsDependent => ActionId != LockedId;

    public string Message => (IsDependent ? $"'{ActionName}' runs '{LockedName}', which is locked. "
        : Approved ? $"'{ActionName}' is locked: a step that needs your approval was added or changed. "
        : $"'{ActionName}' is locked: it was imported and nobody approved it yet. ") + $"Open '{LockedName}' on the Actions page, read it and approve it.";
}

/// <summary>A run was refused because of <see cref="Block"/>. Nothing was started.</summary>
public sealed class ActionLockedException(ActionBlock block) : InvalidOperationException(block.Message)
{
    public ActionBlock Block { get; } = block;
}

/// <summary>
/// Whether an action may start at all. The engine refuses a blocked action on every way in; whoever charges something,
/// uses up a cooldown or answers "done" asks here first. Changes nothing and never blocks an action without a review
/// (<see cref="ActionDefinition.Review"/>) that runs no action with one.
/// </summary>
public static class ActionReadiness
{
    private static readonly ConditionalWeakTable<ProfileSnapshot, Blocks> Cache = [];

    /// <summary>Why the action may not start now, or null. Knows the actions it runs by name or id, not names made of variables.</summary>
    public static ActionBlock? Of(ProfileSnapshot profile, ActionDefinition action)
    {
        var blocks = Cache.GetValue(profile, static p => new Blocks(p));
        return blocks.Actions.GetValueOrDefault(action) ?? blocks.Find(action);
    }

    /// <summary>
    /// Why the command may not run now, or null: an action that is on and has a trigger for exactly this command is
    /// blocked. Ask before checking cooldowns, counting the use or charging for it.
    /// </summary>
    public static ActionBlock? OfCommand(ProfileSnapshot profile, CommandDefinition command)
    {
        var commands = Cache.GetValue(profile, static p => new Blocks(p)).Commands;
        return commands.Count == 0 ? null : commands.GetValueOrDefault(command.Name.Trim()) ?? commands.GetValueOrDefault(command.Id.ToString());
    }

    /// <summary>Worked out once per snapshot, which never changes.</summary>
    private sealed class Blocks
    {
        private readonly ProfileSnapshot _profile;

        public Blocks(ProfileSnapshot profile)
        {
            _profile = profile;
            foreach (var action in profile.Actions)
                if (Own(action) is { } own) Actions[action] = own;
            if (Actions.Count == 0) return;
            for (var changed = true; changed;)
            {
                changed = false;
                foreach (var action in profile.Actions)
                {
                    if (Actions.ContainsKey(action) || Find(action) is not { } block) continue;
                    Actions[action] = block;
                    changed = true;
                }
            }
            foreach (var (action, block) in Actions)
                if (action.Enabled)
                    foreach (var trigger in action.Triggers)
                        if (trigger.Enabled && string.Equals(trigger.Type, CommandService.TriggeredEvent, StringComparison.OrdinalIgnoreCase)
                            && trigger.Settings.GetValueOrDefault("command")?.Trim() is { Length: > 0 } command) Commands.TryAdd(command, block);
        }

        public Dictionary<ActionDefinition, ActionBlock> Actions { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Command name or id → why it is held back.</summary>
        public Dictionary<string, ActionBlock> Commands { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>For an action that may not be in the snapshot (an edited copy, steps run once).</summary>
        public ActionBlock? Find(ActionDefinition action)
        {
            if (Own(action) is { } own) return own;
            if (Actions.Count == 0) return null;
            foreach (var target in Targets(action.SubActions))
                if (Actions.TryGetValue(target, out var block))
                    return block with { ActionId = action.Id, ActionName = action.Name };
            return null;
        }

        private static ActionBlock? Own(ActionDefinition action) =>
            StepApproval.IsLocked(action) ? new ActionBlock(action.Id, action.Name, action.Id, action.Name, action.Review!.Approved) : null;

        /// <summary>The actions these steps would run: switched-on "Run action" steps that name one.</summary>
        private IEnumerable<ActionDefinition> Targets(IEnumerable<SubActionDefinition?>? steps)
        {
            foreach (var step in steps ?? [])
            {
                if (step is not { Enabled: true }) continue;
                if (string.Equals(step.Type, "core.runAction", StringComparison.OrdinalIgnoreCase)
                    && step.Parameters.TryGetValue("action", out var name) && TransferReferences.IsLiteral(name)
                    && _profile.FindAction(name) is { } target
                    && (target.Enabled || !bool.TryParse(step.Parameters.GetValueOrDefault("skipDisabled"), out var skips) || !skips))
                    yield return target;
                foreach (var inner in (step.Branches ?? []).Values.SelectMany(Targets)) yield return inner;
            }
        }
    }
}
