using System.Text.Json.Serialization;

namespace Cuebot.Core.Actions;

/// <summary>
/// An action is a flow tree: any enabled trigger starts it, then its sub-actions run in order.
/// A sub-action whose handler declares branches (e.g. If → True/False) owns a child list per branch;
/// the chosen branch runs before execution continues with the next sibling. The list editor and the
/// node graph editor are two views of this same structure.
/// </summary>
public sealed class ActionDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New action";
    public string Group { get; set; } = "";
    public bool Enabled { get; set; } = true;

    /// <summary>
    /// Only used when <see cref="Queue"/> is empty: when false (default) runs of this action wait for each other
    /// (one at a time); when true they overlap. Actions in a named queue follow that queue's Blocking setting instead.
    /// </summary>
    public bool Concurrent { get; set; }

    /// <summary>
    /// Name of the action queue runs wait in ("" = the built-in "Default" queue, non-blocking). JSON: "queue".
    /// Pausing a queue holds its runs as pending; a blocking queue runs one action at a time.
    /// </summary>
    public string Queue { get; set; } = "";

    /// <summary>Run only ONE random enabled top-level sub-action, chosen by <see cref="SubActionDefinition.Weight"/>. JSON: "randomAction".</summary>
    public bool RandomAction { get; set; }

    /// <summary>Run all enabled top-level sub-actions at the same time (each with its own copy of the arguments,
    /// merged back in order afterwards). Ignored when <see cref="RandomAction"/> is set. JSON: "concurrentSubActions".</summary>
    public bool ConcurrentSubActions { get; set; }

    /// <summary>Start even while the action's queue is paused. JSON: "alwaysRun".</summary>
    public bool AlwaysRun { get; set; }

    /// <summary>Keep runs out of the pending list and action history. JSON: "excludeFromHistory".</summary>
    public bool ExcludeFromHistory { get; set; }

    /// <summary>
    /// "Carry on": a step that fails ends only the list it is in (a branch, a group, one round of a loop, the action's own
    /// steps); the list around it goes on. The run still counts as failed. Off: a failed step ends the whole action.
    /// JSON: "continueAfterFailure".
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ContinueAfterFailure { get; set; }

    /// <summary>
    /// The review of an imported action; null for actions that never need one. While it is not approved the action does
    /// not start (<see cref="ActionReadiness"/>). JSON: "review".
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ActionReview? Review { get; set; }

    /// <summary>This imported action also reads dollar codes in its text.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public bool? SourceText { get; set; }

    public List<TriggerDefinition> Triggers { get; set; } = [];
    public List<SubActionDefinition> SubActions { get; set; } = [];

    /// <summary>Canvas position of the action's entry node in the graph editor.</summary>
    public NodeLayout? Layout { get; set; }
}

public sealed class TriggerDefinition
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Transfer.Profile.Import.ImportedStart? Imported { get; set; }

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Type { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public Dictionary<string, string> Settings { get; set; } = [];

    /// <summary>
    /// Range triggers only (a trigger type with a min/max setting pair, e.g. bits): when several triggers of the same
    /// type match an event, only the narrowest ranges run, unless a trigger is marked Always Run. JSON: "alwaysRun".
    /// </summary>
    public bool AlwaysRun { get; set; }

    /// <summary>Only run while live on a connected platform. JSON: "onlyWhileLive".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OnlyWhileLive { get; set; }

    /// <summary>With <see cref="OnlyWhileLive"/>: the platforms that count (null = any). JSON: "livePlatforms".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? LivePlatforms { get; set; }

    public NodeLayout? Layout { get; set; }
}

public sealed class SubActionDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Type { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public Dictionary<string, string> Parameters { get; set; } = [];

    /// <summary>Child chains keyed by branch name, for handlers that declare branches.</summary>
    public Dictionary<string, List<SubActionDefinition>> Branches { get; set; } = [];

    /// <summary>
    /// Relative chance of being picked when the parent runs ONE random child (a Random action or a random Group).
    /// Default 1; 0 or less is never picked (unless every candidate is 0, then they are equally likely). JSON: "weight".
    /// </summary>
    public double Weight { get; set; } = 1;

    public NodeLayout? Layout { get; set; }

    /// <summary>
    /// The mod portal member who last added or changed this step (docs/design/MOD_PORTAL_PLAN.md); null for the streamer's
    /// own steps. Once such a step has run, steps that run code, programs or files refuse to in the same run
    /// (<see cref="ModInfluence"/>).
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? EditedBy { get; set; }

    /// <summary>
    /// Set by the import on steps the other bot went on after: what follows a <see cref="StepMiss"/> of this step. Null (all
    /// other steps): a miss is a failure like any other. The run still counts as failed. JSON: "afterMiss".
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AfterMiss? AfterMiss { get; set; }

    /// <summary>
    /// What the ids in <see cref="Parameters"/> were called where an import found them, by id. Only shown, next to the id or
    /// instead of it, so the user can tell which one is meant. JSON: "names".
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Dictionary<string, string>? Names { get; set; }

    public List<SubActionDefinition> Branch(string name)
    {
        if (!Branches.TryGetValue(name, out var list)) Branches[name] = list = [];
        return list;
    }
}

/// <summary>Position of a node on the graph canvas. Purely presentational.</summary>
public sealed record NodeLayout(double X, double Y);

/// <summary>
/// A timed trigger source ("core.timer" events). Fires every <see cref="IntervalSeconds"/>, or after a random
/// interval between <see cref="MinIntervalSeconds"/> and <see cref="MaxIntervalSeconds"/>, or on a 5-field
/// <see cref="Cron"/> schedule (local time). Every property after <see cref="Enabled"/> is optional so older
/// actions.json files load unchanged.
/// </summary>
public sealed class TimerDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New timer";
    public int IntervalSeconds { get; set; } = 300;
    public bool Enabled { get; set; } = true;

    /// <summary>When false the timer fires once after it is enabled (or the app starts), then waits to be re-enabled.</summary>
    public bool Repeat { get; set; } = true;

    /// <summary>Pick each interval at random between the minimum and maximum instead of using <see cref="IntervalSeconds"/>.</summary>
    public bool RandomInterval { get; set; }

    public int MinIntervalSeconds { get; set; } = 60;
    public int MaxIntervalSeconds { get; set; } = 300;

    /// <summary>
    /// When above zero, a due timer only fires if this many chat messages arrived since it last fired (or was armed);
    /// otherwise that cycle is skipped.
    /// </summary>
    public int MinChatLines { get; set; }

    /// <summary>Optional cron schedule ("*/15 * * * *": minute hour day-of-month month day-of-week). Overrides the interval.</summary>
    public string? Cron { get; set; }

    /// <summary>Only run while live on a connected platform. JSON: "onlyWhileLive".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OnlyWhileLive { get; set; }

    /// <summary>With <see cref="OnlyWhileLive"/>: the platforms that count (null = any). JSON: "livePlatforms".</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? LivePlatforms { get; set; }
}

/// <summary>Everything the user builds: actions and timers. Stored in actions.json.</summary>
public sealed class BotProfile
{
    public int Version { get; set; } = 1;
    public List<ActionDefinition> Actions { get; set; } = [];
    public List<TimerDefinition> Timers { get; set; } = [];

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<TimerGroupDefinition>? TimerGroups { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<ChatGames.ChatGame>? ChatGames { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool TimerGroupsPaused { get; set; }

    /// <summary>User-created action queues (the built-in "Default" queue is implicit). JSON: "queues".</summary>
    public List<QueueDefinition> Queues { get; set; } = [];
}

/// <summary>A named action queue. Paused state is runtime-only (every queue starts resumed).</summary>
public sealed class QueueDefinition
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "New queue";

    /// <summary>When true, runs in this queue execute one at a time in arrival order. JSON: "blocking".</summary>
    public bool Blocking { get; set; }
}
