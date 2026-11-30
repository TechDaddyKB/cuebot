using System.Globalization;
using Avalonia;
using Cuebot.Core.Actions;

namespace Cuebot.App.ViewModels.History;

/// <summary>One step in a run's timeline.</summary>
public sealed record RunStepRow(int Number, Guid StepId, int Depth, string Name, string Detail, string Error, ActionStepState State, string Duration, Guid? ChildRun)
{
    public Thickness Indent => new(Math.Min(Depth, 8) * 14, 0, 0, 0);
    public bool HasDetail => Detail.Length > 0;
    public bool HasError => Error.Length > 0;
    public bool HasChildRun => ChildRun is not null;
    public bool IsOk => State == ActionStepState.Ok;
    public bool IsBad => State is ActionStepState.Failed or ActionStepState.Cancelled;
    public bool IsRunning => State == ActionStepState.Running;

    public string StateText => State switch
    {
        ActionStepState.Ok => "Passed",
        _ => State.ToString(),
    };

    public static RunStepRow From(ActionStepRun s)
    {
        var parts = new List<string>();
        if (s.Lane is { } lane) parts.Add($"lane {lane}");
        if (s.Branch is { } branch) parts.Add($"took {branch}");
        if (s.Iterations > 0) parts.Add(s.Iterations == 1 ? "ran once" : $"ran {s.Iterations} times");
        if (s.ChildRuns.Count > 1) parts.Add($"started {s.ChildRuns.Count} runs");
        if (s.Note is { } note) parts.Add(note);
        return new RunStepRow(s.Number, s.StepId, s.Depth, s.Name, string.Join(" · ", parts), s.Error ?? "", s.State, Text(s.Duration),
            s.ChildRuns.Count > 0 ? s.ChildRuns[^1] : null);
    }

    private static string Text(TimeSpan? duration) => duration switch
    {
        null => "",
        { TotalMilliseconds: < 1000 } d => $"{d.TotalMilliseconds:0} ms",
        { TotalSeconds: < 60 } d => string.Create(CultureInfo.InvariantCulture, $"{d.TotalSeconds:0.00} s"),
        { } d => d.ToString(@"m\:ss", CultureInfo.InvariantCulture),
    };

    /// <summary>The step a failed run stopped at: the innermost failed one. Null when none failed.</summary>
    public static ActionStepRun? FailedStep(IReadOnlyList<ActionStepRun> steps)
    {
        var listed = steps.Select(s => s.Number).ToHashSet();
        var at = steps.LastOrDefault(s => s.State == ActionStepState.Failed && (s.ParentNumber is not { } p || !listed.Contains(p)));
        while (at is not null)
        {
            var inner = steps.Where(s => s.State == ActionStepState.Failed && s.ParentNumber == at.Number).ToArray();
            if (inner.Length == 0) return at;
            // The container repeats the error of the step that failed it.
            at = inner.LastOrDefault(s => s.Error == at.Error) ?? inner[^1];
        }
        return null;
    }

    /// <summary>The step's id, then the ids of the steps around it (for steps a script made up, which no action contains).</summary>
    public static IReadOnlyList<Guid> Path(IReadOnlyList<ActionStepRun> steps, ActionStepRun step)
    {
        var path = new List<Guid>();
        for (var at = step; at is not null; at = steps.FirstOrDefault(s => s.Number == at.ParentNumber)) path.Add(at.StepId);
        return path;
    }
}
