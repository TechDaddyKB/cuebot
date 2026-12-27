using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Points;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Core.ViewerQueues;

/// <summary>What the queue steps share: which viewer they are about, and the variables every one of them sets.</summary>
public abstract class QueueStepBase(ViewerQueue queue) : ISubActionHandler
{
    private const int LongestInput = 500;

    protected ViewerQueue Queue => queue;
    public abstract string TypeId { get; }
    public string Category => ViewerQueueFeatures.Category;
    public abstract string DisplayName { get; }
    public virtual IReadOnlyList<ParameterDescriptor> Parameters => [];
    public virtual IReadOnlyList<string> Branches => [];
    public abstract Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct);

    /// <summary>%queuePosition% (0 = not in the queue), %queueTotal%, %queueOpen%, and %queueReason% when something did not work.</summary>
    protected SubActionResult Result(ActionRunContext context, int position, string reason, string? branch = null)
    {
        context.Args["queuePosition"] = position;
        context.Args["queueTotal"] = queue.Total;
        context.Args["queueOpen"] = queue.IsOpen;
        context.Args["queueReason"] = reason;
        return branch is null ? SubActionResult.Next : SubActionResult.TakeBranch(branch);
    }

    /// <summary>The viewer the step names; without a name or id, whoever started the action. Null when no such viewer is known.</summary>
    protected QueuedViewer? Viewer(ActionRunContext context, ParameterValues p, UserRegistry? users)
    {
        var args = (IReadOnlyDictionary<string, object?>)context.Args;
        var platform = UserVariables.NormalizePlatform(ExtrasText.Clean(p["platform"]));
        var id = ExtrasText.Clean(p["userId"]);
        var name = ExtrasText.Clean(p["userName"]).TrimStart('@');
        var here = UserVariables.PlatformFromArgs(args) ?? "";
        if (platform.Length == 0) platform = here;
        if (id.Length == 0 && name.Length == 0)
        {
            id = args.GetString("userId");
            var login = args.GetString("userName") is { Length: > 0 } n ? n : args.GetString("user");
            if (id.Length == 0 || login.Length == 0 || here.Length == 0 || platform != here) return null;
            var input = args.GetString("rawInput");
            return QueuedViewer.Of(platform, id, login, args.GetString("user"), ChatArgs.RolesOf(args),
                input.Length > LongestInput ? input[..LongestInput] : input);
        }
        if (id.Length == 0 && queue.FindByName(platform, name) is { } waiting) return waiting;
        if (platform.Length == 0) return null;
        if (id.Length == 0) id = users?.MatchingIds(platform, name) is [var one] ? one : "";
        if (id.Length == 0) return null;
        var known = users?.Names(platform, id);
        return QueuedViewer.Of(platform, id, known?.UserName is { Length: > 0 } real ? real : name.Length > 0 ? name : id,
            known?.DisplayName ?? "", known?.Roles ?? ChatRoles.None);
    }

    protected const string UnknownViewer = "unknownViewer";
    protected const string NotInQueue = "notInQueue";
}

public sealed class JoinQueueStep(ViewerQueue queue, UserRegistry? users = null) : QueueStepBase(queue)
{
    public const string Joined = "Joined";
    public const string NotJoined = "Not joined";
    internal const string Back = "At the end";
    internal const string Front = "At the front";

    // Check before charging so that even a crash in a step before the join leaves a refundable receipt.
    internal static bool CanRun(IEnumerable<ActionDefinition> targets, ProfileSnapshot? profile)
    {
        var pending = new Stack<ActionDefinition>(targets);
        var seen = new HashSet<Guid>();
        while (pending.TryPop(out var action))
        {
            if (!seen.Add(action.Id)) continue;
            foreach (var step in BuiltIn.ActionPaths.Flatten(action.SubActions).Where(s => s.Enabled))
            {
                if (string.Equals(step.Type, "viewerQueue.join", StringComparison.OrdinalIgnoreCase)) return true;
                if (string.Equals(step.Type, "core.runAction", StringComparison.OrdinalIgnoreCase)
                    && !string.Equals(step.Parameters.GetValueOrDefault("wait"), "false", StringComparison.OrdinalIgnoreCase)
                    && step.Parameters.TryGetValue("action", out var name) && profile?.FindAction(name) is { } nested)
                    pending.Push(nested);
            }
        }
        return false;
    }

    public override string TypeId => "viewerQueue.join";
    public override string DisplayName => "Join the viewer queue";
    public override IReadOnlyList<string> Branches { get; } = [Joined, NotJoined];
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("place", "Where", ParameterKind.Choice) { DefaultValue = Back, Choices = [Back, Front] },
        .. PointsParameters.User(),
        new("ignoreRules", "Also when closed or full", ParameterKind.Boolean)
        {
            DefaultValue = "false", Help = "Ticked: they get a place even when the queue is closed, full or not for them",
        },
    ];

    public override async Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        QueueJoin? join = null;
        try
        {
            if (Viewer(context, p, users) is { } viewer)
                join = await Queue.JoinAsync(viewer, p["place"] == Front, p.GetBool("ignoreRules"), ct, context.Turns.KeepQueuePrice).ConfigureAwait(false);
        }
        finally
        {
            // A place outlives this action, even when a later step fails or the streamer stops the run.
            if (join is { Joined: true }) context.Turns.Accept();
            else context.Turns.Refuse();
        }
        return Result(context, join?.Position ?? 0, join?.Reason ?? UnknownViewer, join is { Joined: true } ? Joined : NotJoined);
    }
}

public sealed class LeaveQueueStep(ViewerQueue queue, UserRegistry? users = null) : QueueStepBase(queue)
{
    public const string Left = "Left";
    public const string WasNotIn = "Was not in it";

    public override string TypeId => "viewerQueue.leave";
    public override string DisplayName => "Leave the viewer queue";
    public override IReadOnlyList<string> Branches { get; } = [Left, WasNotIn];
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } = PointsParameters.User();

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var viewer = Viewer(context, p, users);
        var had = viewer is null ? 0 : Queue.Leave(viewer);
        return Task.FromResult(Result(context, had, had > 0 ? "" : viewer is null ? UnknownViewer : NotInQueue, had > 0 ? Left : WasNotIn));
    }
}

public sealed class QueuePositionStep(ViewerQueue queue, UserRegistry? users = null) : QueueStepBase(queue)
{
    public const string Waiting = "In the queue";
    public const string NotWaiting = "Not in it";

    public override string TypeId => "viewerQueue.position";
    public override string DisplayName => "Get a place in the viewer queue";
    public override IReadOnlyList<string> Branches { get; } = [Waiting, NotWaiting];
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } = PointsParameters.User();

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var viewer = Viewer(context, p, users);
        var at = viewer is null ? 0 : Queue.PositionOf(viewer);
        return Task.FromResult(Result(context, at, at > 0 ? "" : viewer is null ? UnknownViewer : NotInQueue, at > 0 ? Waiting : NotWaiting));
    }
}

/// <summary>Who waits: %queueList% to read out, %queueUsers% to mention, and each name on its own.</summary>
public sealed class GetQueueStep(ViewerQueue queue) : QueueStepBase(queue)
{
    public const string Somebody = "Somebody waits";
    public const string Nobody = "Nobody waits";

    public override string TypeId => "viewerQueue.get";
    public override string DisplayName => "Get the viewer queue";
    public override IReadOnlyList<string> Branches { get; } = [Somebody, Nobody];
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } =
        [new("count", "How many names", ParameterKind.Number) { DefaultValue = "5" }];

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var shown = Queue.Viewers.Take(Math.Clamp(p.GetInt("count", 5), 1, ViewerQueue.MostShown)).ToArray();
        context.Args["queueList"] = string.Join(", ", shown.Select((v, i) => $"{ChatArgs.Invariant(i + 1)}. {v.ShownName}"));
        context.Args["queueUsers"] = Mentions(shown);
        for (var i = 0; i < shown.Length; i++) context.Args["queueUser" + ChatArgs.Invariant(i + 1)] = shown[i].ShownName;
        for (var i = shown.Length + 1; i <= ViewerQueue.MostShown; i++) context.Args.Remove("queueUser" + ChatArgs.Invariant(i));
        return Task.FromResult(Result(context, 0, "", shown.Length > 0 ? Somebody : Nobody));
    }

    internal static string Mentions(IEnumerable<QueuedViewer> viewers) => string.Join(' ', viewers.Select(v => "@" + v.UserName));
}

/// <summary>Picks who plays. Their details are in %queueUser%, %queueUserName%... because %user% stays whoever ran the action.</summary>
public sealed class TakeFromQueueStep(ViewerQueue queue) : QueueStepBase(queue)
{
    public const string Taken = "Taken";
    public const string Nobody = "Nobody";
    internal const string First = "The first";
    internal const string RandomOne = "A random one";

    public override string TypeId => "viewerQueue.take";
    public override string DisplayName => "Take the next from the viewer queue";
    public override IReadOnlyList<string> Branches { get; } = [Taken, Nobody];
    public override IReadOnlyList<ParameterDescriptor> Parameters => _parameters ??=
    [
        new("pick", "Who", ParameterKind.Choice) { DefaultValue = First, Choices = [First, RandomOne] },
        new("group", "Only from this group")
        {
            Help = "Empty = everyone. For more groups put commas between them: @Subscribers, @VIPs", Suggestions = () => Queue.Groups,
        },
        new("strict", "Take nobody when none of them waits", ParameterKind.Boolean)
        {
            DefaultValue = "false", Help = "Not ticked: it then picks from everyone",
        },
    ];
    private IReadOnlyList<ParameterDescriptor>? _parameters;

    public override async Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var turn = await Queue.TakeAsync(p["pick"] == RandomOne ? QueuePick.Random : QueuePick.First, ExtrasText.Clean(p["group"]), p.GetBool("strict"), ct)
            .ConfigureAwait(false);
        context.Args["queueUser"] = turn?.Viewer.ShownName ?? "";
        context.Args["queueUserName"] = turn?.Viewer.UserName ?? "";
        context.Args["queueUserId"] = turn?.Viewer.UserId ?? "";
        context.Args["queuePlatform"] = turn is null ? "" : AccountLinks.DisplayName(turn.Viewer.Platform);
        context.Args["queueInput"] = turn?.Viewer.Input ?? "";
        return Result(context, turn?.Position ?? 0, turn is null ? "empty" : "", turn is null ? Nobody : Taken);
    }
}

public sealed class MoveInQueueStep(ViewerQueue queue, UserRegistry? users = null) : QueueStepBase(queue)
{
    internal static readonly string[] Ways = ["One place up", "One place down", "To the front", "To the end"];

    public override string TypeId => "viewerQueue.move";
    public override string DisplayName => "Move a viewer in the queue";
    public override IReadOnlyList<string> Branches { get; } = ["Moved", LeaveQueueStep.WasNotIn];
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("move", "Where to", ParameterKind.Choice) { DefaultValue = Ways[2], Choices = Ways },
        .. PointsParameters.User("%input0%"),
    ];

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        var viewer = Viewer(context, p, users);
        var way = Array.IndexOf(Ways, p["move"]) switch { 0 => QueueMove.Up, 1 => QueueMove.Down, 3 => QueueMove.Back, _ => QueueMove.Front };
        var at = viewer is not null && Queue.IdOf(viewer) is { } id ? Queue.Move(id, way) : 0;
        return Task.FromResult(Result(context, at, at > 0 ? "" : viewer is null ? UnknownViewer : NotInQueue, Branches[at > 0 ? 0 : 1]));
    }
}

public sealed class ClearQueueStep(ViewerQueue queue) : QueueStepBase(queue)
{
    public override string TypeId => "viewerQueue.clear";
    public override string DisplayName => "Empty the viewer queue";

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        context.Args["queueCleared"] = Queue.Clear();
        return Task.FromResult(Result(context, 0, ""));
    }
}

public sealed class OpenQueueStep(ViewerQueue queue) : QueueStepBase(queue)
{
    internal const string Open = "Open";
    internal const string Close = "Close";
    internal const string Switch = "Switch";

    public override string TypeId => "viewerQueue.open";
    public override string DisplayName => "Open or close the viewer queue";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("mode", "Do", ParameterKind.Choice) { DefaultValue = Open, Choices = [Open, Close, Switch], Help = "Switch opens a closed queue and closes an open one" },
        new("empty", "Empty it too", ParameterKind.Boolean) { DefaultValue = "false" },
    ];

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues p, CancellationToken ct)
    {
        Queue.SetOpen(p["mode"] switch { Close => false, Switch => !Queue.IsOpen, _ => true }, p.GetBool("empty"));
        return Task.FromResult(Result(context, 0, ""));
    }
}
