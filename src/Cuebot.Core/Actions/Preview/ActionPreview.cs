using System.Globalization;

namespace Cuebot.Core.Actions.Preview;

/// <summary>
/// What a preview works from: copies only, taken before it starts (<see cref="PreviewRequests"/>). It holds no service,
/// handler, connection or delegate, so nothing in this namespace has anything it could act on.
/// </summary>
public sealed class PreviewRequest
{
    public required ActionDefinition Action { get; init; }

    /// <summary>Every action, for steps that run another one.</summary>
    public ActionDefinition[] Actions { get; init; } = [];

    /// <summary>The variables the run would start with.</summary>
    public Dictionary<string, object?> Variables { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The global variables as they are now.</summary>
    public Dictionary<string, object?> Globals { get; init; } = new(StringComparer.OrdinalIgnoreCase);

    public DateTimeOffset Now { get; init; }
    public CultureInfo Culture { get; init; } = CultureInfo.InvariantCulture;

    /// <summary>The queue the run would wait in, for %queueName%.</summary>
    public string Queue { get; init; } = "";
}

public enum PreviewState
{
    /// <summary>Logic Cuebot worked out: it has no effect outside the action.</summary>
    Shown,

    /// <summary>An effect the step would have; it did not happen.</summary>
    Planned,

    /// <summary>The step is not on the list of steps that can be previewed.</summary>
    NotPreviewed,

    /// <summary>Turned off, or the action ends before it.</summary>
    Skipped,

    /// <summary>The step's settings make it fail.</summary>
    WouldFail,
}

/// <summary>One line of a preview, in the order the steps would start.</summary>
public sealed record PreviewStep
{
    public required int Number { get; init; }
    public required Guid StepId { get; init; }

    /// <summary>The action the step belongs to (another one inside Run action).</summary>
    public required Guid ActionId { get; init; }
    public required string Type { get; init; }

    /// <summary>The step's own name (a group's); null for others.</summary>
    public string? Name { get; init; }
    public PreviewState State { get; init; }

    /// <summary>What it would do, with the variables filled in.</summary>
    public string Text { get; init; } = "";
    public string? Note { get; init; }

    /// <summary>The branch it takes, when that is certain.</summary>
    public string? Branch { get; init; }

    /// <summary>The choice of the step around it that leads here, when several are possible ("True", "One of 3").</summary>
    public string? Choice { get; init; }

    /// <summary>It depends on something the preview does not know.</summary>
    public bool MayRun { get; init; }

    /// <summary>How often a loop goes round; null for other steps.</summary>
    public string? Rounds { get; init; }
    public int Depth { get; init; }
    public int? ParentNumber { get; init; }
    public int? Lane { get; init; }
}

/// <summary>A finished preview. It lives in memory only: no history entry, trace or log line is made for it.</summary>
public sealed record ActionPreview(Guid ActionId, string ActionName, IReadOnlyList<PreviewStep> Steps)
{
    /// <summary>Why the preview ends early; null when it is complete.</summary>
    public string? Problem { get; init; }

    /// <summary>Lines left out because a preview lists <see cref="PreviewLimits.Steps"/> at most.</summary>
    public int Omitted { get; init; }

    /// <summary>The global variables it read, as they were when it started.</summary>
    public IReadOnlyList<string> GlobalsRead { get; init; } = [];

    public bool HasUnpreviewed => Steps.Any(s => s.State == PreviewState.NotPreviewed);
}

/// <summary>What keeps a preview small, whatever the action looks like.</summary>
public static class PreviewLimits
{
    /// <summary>Listed lines.</summary>
    public const int Steps = 200;

    /// <summary>Steps worked out in all, listed or not.</summary>
    public const int Work = 3000;

    /// <summary>Rounds of one loop followed one by one.</summary>
    public const int Rounds = 50;

    /// <summary>Steps inside steps (and inside the actions they run).</summary>
    public const int Nesting = 100;

    /// <summary>Characters of one text.</summary>
    public const int Text = 20_000;

    /// <summary>Variables a preview keeps.</summary>
    public const int Variables = 2000;

    public static readonly TimeSpan Time = TimeSpan.FromSeconds(3);
    internal static readonly TimeSpan Pattern = TimeSpan.FromMilliseconds(250);
}
