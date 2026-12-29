using Cuebot.Core.Events;

namespace Cuebot.Core.Actions;

/// <summary>What became of one trigger for one event. Compact: the wording is made when someone looks.</summary>
public readonly record struct DispatchDecision(Guid ActionId, string ActionName, TriggerDefinition Trigger, ITriggerType Type, DispatchOutcome Outcome)
{
    private readonly object? _extra;   // one field for both: a run has no detail

    /// <summary>Why it was held back or failed.</summary>
    public string? Detail
    {
        get => _extra as string;
        init => _extra = value;
    }

    /// <summary>The run it started.</summary>
    public Guid? RunId
    {
        get => _extra as Guid?;
        init => _extra = value;
    }
}

/// <summary>The decisions for one event: every trigger that listens for it (up to <see cref="DispatchLog.MaxDecisions"/>).</summary>
public sealed class DispatchRecord(BotEvent e, IReadOnlyList<DispatchDecision> decisions, int omitted)
{
    public BotEvent Event { get; } = e;
    public IReadOnlyList<DispatchDecision> Decisions { get; } = decisions;

    /// <summary>Explaining this decision asks the trigger's filter, which can be slow.</summary>
    public static bool NeedsProbe(DispatchDecision decision) => decision.Outcome == DispatchOutcome.Filtered;

    /// <summary>Further triggers that did not start anything and were not kept.</summary>
    public int Omitted { get; } = omitted;

    /// <summary>Why a decision came out as it did, with the values compared.</summary>
    /// <remarks>Finding out takes a while for a decision that <see cref="NeedsProbe"/>: not on the UI thread.</remarks>
    public IReadOnlyList<string> Explain(DispatchDecision decision, ExplainLimit? limit = null) => decision.Outcome switch
    {
        DispatchOutcome.Filtered => FilterProbe.Explain(decision.Type, decision.Trigger, Event, limit),
        DispatchOutcome.HeldBack or DispatchOutcome.Locked when decision.Detail is { } detail => [detail],
        DispatchOutcome.Failed => [$"Checking its settings failed: {decision.Detail}"],
        _ => [TriggerEvaluator.Text(decision.Outcome)],
    };
}

/// <summary>
/// The last events that any trigger listens for and what was decided about them. Bounded, in memory, thread-safe. Events
/// nothing listens for are not kept.
/// </summary>
public sealed class DispatchLog(int capacity = DispatchLog.DefaultCapacity)
{
    public const int DefaultCapacity = 500;

    /// <summary>Decisions kept per event; the ones that started an action go first.</summary>
    public const int MaxDecisions = 40;

    private readonly int _capacity = Math.Max(1, capacity);
    private readonly object _gate = new();
    private readonly Queue<DispatchRecord> _records = new();
    private readonly Dictionary<BotEvent, DispatchRecord> _byEvent = new(ReferenceEqualityComparer.Instance);
    private DateTimeOffset _forgotten = DateTimeOffset.MinValue;

    public int Count
    {
        get { lock (_gate) return _records.Count; }
    }

    /// <summary>The decisions for an event, or null when nothing listens for it (or it was dropped: <see cref="WasDropped"/>).</summary>
    public DispatchRecord? Find(BotEvent e)
    {
        lock (_gate) return _byEvent.GetValueOrDefault(e);
    }

    /// <summary>True when an event this old may have been dropped to stay within the limit.</summary>
    public bool WasDropped(BotEvent e)
    {
        lock (_gate) return e.Time <= _forgotten;
    }

    internal void Add(DispatchRecord record)
    {
        lock (_gate)
        {
            if (!_byEvent.TryAdd(record.Event, record))
            {
                _byEvent[record.Event] = record;   // the same event dispatched again
                return;
            }
            _records.Enqueue(record);
            while (_records.Count > _capacity)
            {
                var oldest = _records.Dequeue();
                _byEvent.Remove(oldest.Event);
                if (oldest.Event.Time > _forgotten) _forgotten = oldest.Event.Time;
            }
        }
    }
}

/// <summary>Collects one dispatch's decisions within the limit. Used by one thread, which reuses the buffer (busy chats).</summary>
internal sealed class DispatchRecorder
{
    [ThreadStatic] private static List<DispatchDecision>? t_buffer;

    private readonly BotEvent _event;
    private readonly List<DispatchDecision> _decisions;
    private int _omitted;

    public DispatchRecorder(BotEvent e)
    {
        _event = e;
        _decisions = t_buffer ?? new List<DispatchDecision>(DispatchLog.MaxDecisions);
        t_buffer = null;
    }

    /// <summary>Notes a decision; returns its place for <see cref="Set"/>, or -1 when it was not kept.</summary>
    public int Add(ActionDefinition action, TriggerDefinition trigger, ITriggerType type, DispatchOutcome outcome, string? detail)
    {
        var decision = new DispatchDecision(action.Id, action.Name, trigger, type, outcome) { Detail = detail };
        if (_decisions.Count < DispatchLog.MaxDecisions)
        {
            _decisions.Add(decision);
            return _decisions.Count - 1;
        }
        _omitted++;
        if (outcome is not (DispatchOutcome.Ran or DispatchOutcome.HeldBack or DispatchOutcome.Failed)) return -1;
        var ordinary = _decisions.FindIndex(d => d.Outcome is not (DispatchOutcome.Ran or DispatchOutcome.HeldBack or DispatchOutcome.Failed));
        if (ordinary >= 0) _decisions[ordinary] = decision;
        return ordinary;
    }

    public void Set(int place, DispatchOutcome outcome, Guid? runId)
    {
        if (runId is { } id) _event.RunSelected?.Invoke(id);
        if (place < 0) return;
        _decisions[place] = runId is null ? _decisions[place] with { Outcome = outcome } : _decisions[place] with { Outcome = outcome, RunId = runId };
    }

    public void SaveTo(DispatchLog log)
    {
        if (_decisions.Count > 0) log.Add(new DispatchRecord(_event, _decisions.ToArray(), _omitted));
        _decisions.Clear();
        t_buffer = _decisions;
    }
}
