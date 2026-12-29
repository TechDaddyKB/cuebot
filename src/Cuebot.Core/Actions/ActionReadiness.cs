using System.Runtime.CompilerServices;
using Cuebot.Core.Commands;
using Cuebot.Core.Store;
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
        return blocks.Actions.TryGetValue(action, out var block) ? block : blocks.Find(action);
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

    /// <summary>
    /// Why a store item may not be sold now, or null: a switched-on action that waits for this item is blocked, or every
    /// action that would answer the purchase is. Ask before taking points, stock or a cooldown.
    /// </summary>
    public static ActionBlock? OfPurchase(ProfileSnapshot profile, string item, bool needsApproval)
    {
        ActionBlock? forAnyItem = null;
        var answered = false;
        foreach (var action in profile.Actions.Where(a => a.Enabled))
            foreach (var trigger in action.Triggers.Where(t => t.Enabled && (Is(t, StoreEvents.Redeemed) || (needsApproval && Is(t, StoreEvents.Pending)))))
            {
                var wanted = trigger.Settings.GetValueOrDefault("item")?.Trim() ?? "";
                if (wanted.Length > 0 && !wanted.Equals(item, StringComparison.OrdinalIgnoreCase)) continue;
                if (Of(profile, action) is not { } block) answered = true;
                else if (wanted.Length > 0) return block;
                else forAnyItem ??= block;
            }
        return answered ? null : forAnyItem;

        static bool Is(TriggerDefinition trigger, string type) => string.Equals(trigger.Type, type, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Worked out once per snapshot, which never changes.</summary>
    private sealed class Blocks
    {
        private readonly ProfileSnapshot _profile;
        private readonly bool _hasLocks;

        public Blocks(ProfileSnapshot profile)
        {
            _profile = profile;
            var pending = new Queue<ActionDefinition>();
            foreach (var action in profile.Actions)
            {
                if (action.Review is null) continue;
                Actions[action] = Own(action);
                if (Actions[action] is not null) pending.Enqueue(action);
            }
            if (pending.Count == 0) return;
            _hasLocks = true;

            // Follow the callers once, even for long chains and cycles. Cache the clear results too.
            var callers = new Dictionary<ActionDefinition, List<ActionDefinition>>();
            foreach (var action in profile.Actions)
            {
                if (Actions.GetValueOrDefault(action) is not null) continue;
                Actions[action] = null;
                foreach (var target in Targets(action.SubActions))
                {
                    if (!callers.TryGetValue(target, out var list)) callers[target] = list = [];
                    list.Add(action);
                }
            }
            while (pending.TryDequeue(out var action))
            {
                var block = Actions[action]!;
                if (action.Enabled)
                    foreach (var trigger in action.Triggers)
                        if (trigger.Enabled && string.Equals(trigger.Type, CommandService.TriggeredEvent, StringComparison.OrdinalIgnoreCase)
                            && trigger.Settings.GetValueOrDefault("command")?.Trim() is { Length: > 0 } command) Commands.TryAdd(command, block);
                if (!callers.TryGetValue(action, out var parents)) continue;
                foreach (var parent in parents)
                {
                    if (Actions[parent] is not null) continue;
                    Actions[parent] = block with { ActionId = parent.Id, ActionName = parent.Name };
                    pending.Enqueue(parent);
                }
            }
        }

        public Dictionary<ActionDefinition, ActionBlock?> Actions { get; } = new(ReferenceEqualityComparer.Instance);

        /// <summary>Command name or id → why it is held back.</summary>
        public Dictionary<string, ActionBlock> Commands { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>For an action that may not be in the snapshot (an edited copy, steps run once).</summary>
        public ActionBlock? Find(ActionDefinition action)
        {
            if (Own(action) is { } own) return own;
            if (!_hasLocks) return null;
            foreach (var target in Targets(action.SubActions))
                if (Actions.GetValueOrDefault(target) is { } block)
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
