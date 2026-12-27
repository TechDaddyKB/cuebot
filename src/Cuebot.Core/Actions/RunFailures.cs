namespace Cuebot.Core.Actions;

/// <summary>What failed in a run that carried on. Thread-safe: lanes that run at the same time share it.</summary>
internal sealed class RunFailures
{
    private readonly object _gate = new();
    private string? _first;
    private int _count;
    private readonly HashSet<Guid> _missed = [];

    /// <summary>
    /// The viewer did not get what they asked for, though nothing broke: a step says so, and what the command cost them
    /// goes back whatever its rules say about failures.
    /// </summary>
    public bool GiveBackCost { get; set; }

    /// <summary>Notes a failure; returns how many there are now.</summary>
    public int Add(string message)
    {
        lock (_gate)
        {
            _first ??= message;
            return ++_count;
        }
    }

    /// <summary>True for the first miss of a step in this run; a loop would say it in every round.</summary>
    public bool IsFirstMiss(Guid stepId)
    {
        lock (_gate) return _missed.Add(stepId);
    }

    /// <summary>The run's error: the first failure and how many more there were. Null when nothing failed.</summary>
    public string? Summary
    {
        get
        {
            lock (_gate)
            {
                if (_first is null) return null;
                return _count == 1 ? $"{_first} (carried on)" : FormattableString.Invariant($"{_first} (carried on; {_count} failures in all)");
            }
        }
    }
}
