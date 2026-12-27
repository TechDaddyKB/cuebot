using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Commands;

namespace Cuebot.Core.ViewerQueues;

/// <summary>The ready-made chat commands of the Viewer queue page. They are ordinary commands and actions once made.</summary>
public static class QueueStarters
{
    public static IReadOnlyList<CommandStarter> List { get; } =
    [
        new("queue-join", new("c0b00010-57a7-4e00-8a00-0000000000c1"), new("c0b00010-57a7-4e00-8a00-0000000000a1"),
            "!join", "Join queue", "Gives the viewer a place in the queue, and says why when that did not work.")
        {
            Steps = _ => [Branches("viewerQueue.join",
                (JoinQueueStep.Joined, [CommandStarters.Say("%user%, you are number %queuePosition% in the queue.")]),
                (JoinQueueStep.NotJoined, [WhyNot()]))],
            Samples = new Dictionary<string, string> { ["queuePosition"] = "3", ["queueTotal"] = "3" },
        },
        new("queue-leave", new("c0b00011-57a7-4e00-8a00-0000000000c1"), new("c0b00011-57a7-4e00-8a00-0000000000a1"),
            "!leave", "Leave queue", "Takes the viewer out of the queue.")
        {
            Steps = _ => [Branches("viewerQueue.leave",
                (LeaveQueueStep.Left, [CommandStarters.Say("%user% left the queue.")]),
                (LeaveQueueStep.WasNotIn, [CommandStarters.Say("%user%, you are not in the queue.")]))],
        },
        new("queue-position", new("c0b00012-57a7-4e00-8a00-0000000000c1"), new("c0b00012-57a7-4e00-8a00-0000000000a1"),
            "!position", "Queue position", "Tells the viewer which number they are.")
        {
            Steps = _ => [Branches("viewerQueue.position",
                (QueuePositionStep.Waiting, [CommandStarters.Say("%user%, you are number %queuePosition% of %queueTotal%.")]),
                (QueuePositionStep.NotWaiting, [CommandStarters.Say("%user%, you are not in the queue.")]))],
            Samples = new Dictionary<string, string> { ["queuePosition"] = "2", ["queueTotal"] = "7" },
        },
        new("queue-list", new("c0b00013-57a7-4e00-8a00-0000000000c1"), new("c0b00013-57a7-4e00-8a00-0000000000a1"),
            "!queue", "Show queue", "Says who is next and how many are waiting.")
        {
            Steps = _ => [Branches("viewerQueue.get",
                (GetQueueStep.Somebody, [CommandStarters.Say("Waiting: %queueTotal%. Next up: %queueList%")]),
                (GetQueueStep.Nobody, [CommandStarters.Say("Nobody is waiting.")]))],
            Samples = new Dictionary<string, string> { ["queueTotal"] = "7", ["queueList"] = "1. PixelPanda, 2. NightOwlNora, 3. CozyCass" },
        },
    ];

    /// <summary>The branches in which a step did not do what it was asked.</summary>
    internal static bool IsRefusal(string branch) =>
        branch is JoinQueueStep.NotJoined or LeaveQueueStep.WasNotIn or QueuePositionStep.NotWaiting or GetQueueStep.Nobody;

    private static SubActionDefinition WhyNot()
    {
        var step = CommandStarters.Step(SwitchSubAction.Id, ("input", "%queueReason%"), ("cases", "alreadyIn\nclosed\nfull"));
        step.Branches["alreadyIn"] = [CommandStarters.Say("%user%, you already have place %queuePosition%.")];
        step.Branches["closed"] = [CommandStarters.Say("%user%, the queue is closed.")];
        step.Branches["full"] = [CommandStarters.Say("%user%, the queue is full.")];
        step.Branches[SwitchSubAction.Default] = [CommandStarters.Say("%user%, you cannot join this queue right now.")];
        return step;
    }

    private static SubActionDefinition Branches(string type, params (string Name, List<SubActionDefinition> Steps)[] branches)
    {
        var step = CommandStarters.Step(type);
        foreach (var (name, steps) in branches) step.Branches[name] = steps;
        return step;
    }
}
