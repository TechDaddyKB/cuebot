using System.Diagnostics;

namespace Cuebot.Core.Actions;

public enum ActionStepState
{
    Running,
    Ok,
    Failed,

    /// <summary>Turned off, or the run ended before it.</summary>
    Skipped,
    Cancelled,
}

/// <summary>One step of a run, in the order they started. Holds no settings or variable values.</summary>
public sealed record ActionStepRun
{
    /// <summary>1 for the run's first step; steps dropped by the limit leave gaps.</summary>
    public required int Number { get; init; }

    /// <summary>The step's id in the action (steps a script makes up have an id no action contains).</summary>
    public required Guid StepId { get; init; }
    public required string Type { get; init; }
    public required string Name { get; init; }
    public ActionStepState State { get; init; }

    /// <summary>Time from the start of the run until the step started.</summary>
    public TimeSpan StartedAfter { get; init; }
    public TimeSpan? Duration { get; init; }
    public string? Error { get; init; }

    /// <summary>Why it was skipped, that it stopped the action, or what the step had to say.</summary>
    public string? Note { get; init; }

    /// <summary>The branch it took (True, False, a Switch case...); null for steps without a choice.</summary>
    public string? Branch { get; init; }

    /// <summary>How often a loop ran its steps (0 for other steps).</summary>
    public int Iterations { get; init; }

    /// <summary>0 for the action's own steps, 1 for the steps inside one of those, and so on.</summary>
    public int Depth { get; init; }

    /// <summary>The <see cref="Number"/> of the step this one ran inside.</summary>
    public int? ParentNumber { get; init; }

    /// <summary>1, 2... for steps that ran at the same time as others: which lane.</summary>
    public int? Lane { get; init; }

    /// <summary>The runs of other actions this step started; each has its own steps.</summary>
    public IReadOnlyList<Guid> ChildRuns { get; init; } = [];
}

/// <summary>
/// The steps of one run, kept in memory with its history entry. Thread-safe (parallel lanes write at once) and bounded:
/// when full, the oldest finished steps of the second half make room, so the start, the end and every failure stay.
/// </summary>
internal sealed class RunTrace
{
    public const int MaxSteps = 100;
    public const int MaxChildRuns = 10;
    private const int MaxErrorLength = 500;

    private readonly object _gate = new();
    private long _startedAt = Stopwatch.GetTimestamp();
    private readonly List<Step> _steps = [];
    private int _count;

    /// <summary>Steps that are no longer listed.</summary>
    public int Omitted
    {
        get { lock (_gate) return _count - _steps.Count; }
    }

    /// <summary>The run leaves its queue: times count from here.</summary>
    public void Begin()
    {
        lock (_gate) _startedAt = Stopwatch.GetTimestamp();
    }

    public Step Start(Step? parent, int? lane, SubActionDefinition definition, string name)
    {
        lock (_gate) return AddLocked(parent, lane, definition, name, ActionStepState.Running, null);
    }

    public void End(Step step, ActionStepState state, string? error = null, string? note = null)
    {
        var elapsed = Stopwatch.GetElapsedTime(step.StartedAt);
        lock (_gate)
        {
            step.State = state;
            step.Duration = elapsed;
            step.Error = error is { Length: > MaxErrorLength } ? error[..(MaxErrorLength - 3)] + "..." : error;
            step.Note = note ?? step.Note;
        }
    }

    public void Skip(Step? parent, int? lane, SubActionDefinition definition, string name, string note)
    {
        lock (_gate) AddLocked(parent, lane, definition, name, ActionStepState.Skipped, note);
    }

    public void Took(Step? step, string branch)
    {
        if (step is null) return;
        lock (_gate) step.Branch = branch;
    }

    /// <summary>What there is to know about how the running step went.</summary>
    public void Note(Step? step, string note)
    {
        if (step is null) return;
        lock (_gate) step.Note = note;
    }

    public void Iterated(Step? step)
    {
        if (step is null) return;
        lock (_gate) step.Iterations++;
    }

    public void Started(Step? step, Guid childRun)
    {
        if (step is null) return;
        lock (_gate)
        {
            step.Children ??= [];
            if (step.Children.Count < MaxChildRuns) step.Children.Add(childRun);
        }
    }

    public IReadOnlyList<ActionStepRun> Snapshot()
    {
        lock (_gate)
        {
            return _steps.Select(s => new ActionStepRun
            {
                Number = s.Number, StepId = s.StepId, Type = s.Type, Name = s.Name, State = s.State,
                StartedAfter = Stopwatch.GetElapsedTime(_startedAt, s.StartedAt), Duration = s.Duration, Error = s.Error, Note = s.Note,
                Branch = s.Branch, Iterations = s.Iterations, Depth = s.Depth, ParentNumber = s.Parent?.Number, Lane = s.Lane,
                ChildRuns = s.Children is { } children ? [.. children] : [],
            }).ToArray();
        }
    }

    private Step AddLocked(Step? parent, int? lane, SubActionDefinition definition, string name, ActionStepState state, string? note)
    {
        var step = new Step(++_count, definition.Id, definition.Type, name, parent, lane) { State = state, Note = note };
        if (_steps.Count >= MaxSteps)
        {
            var place = _steps.FindIndex(MaxSteps / 2, s => s.State is ActionStepState.Ok or ActionStepState.Skipped or ActionStepState.Cancelled);
            if (place < 0) return step;   // nothing to drop: this one is followed but not listed
            _steps.RemoveAt(place);
        }
        _steps.Add(step);
        return step;
    }

    internal sealed class Step(int number, Guid stepId, string type, string name, Step? parent, int? lane)
    {
        public int Number { get; } = number;
        public Guid StepId { get; } = stepId;
        public string Type { get; } = type;
        public string Name { get; } = name;
        public Step? Parent { get; } = parent;
        public int? Lane { get; } = lane;
        public int Depth { get; } = parent is null ? 0 : parent.Depth + 1;
        public long StartedAt { get; } = Stopwatch.GetTimestamp();
        public ActionStepState State { get; set; }
        public TimeSpan? Duration { get; set; }
        public string? Error { get; set; }
        public string? Note { get; set; }
        public string? Branch { get; set; }
        public int Iterations { get; set; }
        public List<Guid>? Children { get; set; }
    }
}
