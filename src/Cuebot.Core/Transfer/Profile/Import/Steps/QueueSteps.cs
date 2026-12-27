using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Commands;
using Cuebot.Core.ViewerQueues;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>
/// Steps about the viewer queue. The other bot answered viewers by itself, so here the answers are steps of their own,
/// which the streamer can change. What it did after somebody joined or was taken is an action with a trigger.
/// </summary>
internal sealed class QueueSteps : ISourceStepTranslator
{
    private const string NotIn = "Not in the queue.";
    private const string InIt = "Place %queuePosition% in the queue.";

    public IReadOnlyCollection<string> Kinds { get; } = ["GameQueueActionModel"];

    public StepTranslation Translate(SourceStep step, SourceStepContext context)
    {
        var fields = step.Fields;
        switch (fields.Integer("ActionType", -1))
        {
            case 0: return Join(JoinQueueStep.Back);
            case 9: return Join(JoinQueueStep.Front);
            case 1:
                var position = About("viewerQueue.position");
                position.Branches[QueuePositionStep.Waiting] = [Say(InIt)];
                position.Branches[QueuePositionStep.NotWaiting] = [Say(NotIn)];
                return StepTranslation.Of(position);
            case 2:
                var list = context.Make("viewerQueue.get", ("count", "5"));
                list.Branches[GetQueueStep.Somebody] = [Say("Waiting: %queueTotal%. Next up: %queueUsers%")];
                list.Branches[GetQueueStep.Nobody] = [Say("Nobody is waiting.")];
                return StepTranslation.Of(list);
            case 3: return StepTranslation.Of(About("viewerQueue.leave"));
            case 4: return Take(TakeFromQueueStep.First);
            case 5: return Take(TakeFromQueueStep.RandomOne);
            case 6:
                var groups = Groups(fields, context.Settings, out var problem);
                if (problem is not null) return StepTranslation.NotYet(problem);
                return Take(TakeFromQueueStep.First, string.Join(", ", groups));
            case 7: return Open(OpenQueueStep.Switch);
            case 8: return StepTranslation.Of(context.Make("viewerQueue.clear"));
            case 10: return Open(OpenQueueStep.Open);
            case 11: return Open(OpenQueueStep.Close);
            default: return StepTranslation.NotYet("Cuebot does not know what it does to the queue.");
        }

        StepTranslation Join(string place)
        {
            var join = About("viewerQueue.join", ("place", place));
            var why = context.Make(SwitchSubAction.Id, ("input", "%queueReason%"), ("cases", "alreadyIn\nclosed"));
            why.Branches["alreadyIn"] = [Say(InIt)];
            why.Branches["closed"] = [Say("The queue is closed.")];
            why.Branches[SwitchSubAction.Default] = [Say("No place in the queue this time.")];
            join.Branches[JoinQueueStep.NotJoined] = [why];
            return StepTranslation.Of(join);
        }

        // Nobody in the group: the other bot took the first one then, and so does Cuebot.
        StepTranslation Take(string pick, string group = "") =>
            StepTranslation.Of(group.Length == 0 ? context.Make("viewerQueue.take", ("pick", pick)) : context.Make("viewerQueue.take", ("pick", pick), ("group", group)));

        // Opening and closing sent everybody away there.
        StepTranslation Open(string mode) => StepTranslation.Of(context.Make("viewerQueue.open", ("mode", mode), ("empty", StepTexts.Yes)));

        SubActionDefinition About(string type, params (string Key, string Value)[] settings)
        {
            var made = context.Make(type, settings);
            if (context.Text(fields.Text("TargetUsername")).Trim() is { Length: > 0 } name) made.Parameters["userName"] = name;
            return made;
        }

        SubActionDefinition Say(string message) => context.Make("chat.send", ("sameAsTrigger", StepTexts.Yes), ("message", message));
    }

    internal static string? Problem(SourceStep step)
    {
        var mode = step.Fields.Integer("ActionType", -1);
        if (mode is < 0 or > 11) return "Cuebot does not know what it does to the queue.";
        if (mode != 6) return null;
        Groups(step.Fields, SourceFields.Empty, out var problem);
        return problem;
    }

    /// <summary>What the report and the import say about a step that comes over.</summary>
    internal static string? Difference(SourceStep step, SourceFields settings) =>
        step.Kind == "GameQueueActionModel" && step.Fields.Integer("ActionType", -1) == 6 && settings.Flag(CommandRulesImport.ExactRoles)
        && Groups(step.Fields, settings, out _).Any(g => g is BuiltInGroups.Subscribers or BuiltInGroups.SubscribersT2)
            ? "Cuebot also picks subscribers of higher tiers here." : null;

    /// <summary>Whom "the first of a role" picks from; none for everybody.</summary>
    private static IReadOnlyList<string> Groups(SourceFields step, SourceFields settings, out string? problem)
    {
        problem = null;
        var role = step.Map("RoleRequirement");
        if (role.Count == 0) return [];
        if (role.Choice("StreamingPlatform") is { Number: not (0 or ViewerAccounts.EveryPlatform) })
        {
            problem = "It only picks viewers of one platform. Cuebot cannot do that.";
            return [];
        }
        var groups = CommandRulesImport.GroupsOf(role, settings.Flag(CommandRulesImport.ExactRoles), exactTier: false, out var why);
        if (why is not null) problem = "Cuebot has no group for the viewers it picks. Choose one on the Viewer queue step yourself.";
        return groups;
    }
}
