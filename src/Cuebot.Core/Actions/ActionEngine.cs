using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.ExceptionServices;
using Cuebot.Core.Actions.Preview;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.StreamerBot;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Actions;

/// <summary>A finished run (dashboard "recent runs"). <see cref="ActionHistory"/> has the full picture.</summary>
public sealed record ActionRunRecord(string ActionName, string Source, bool Success, TimeSpan Duration, string? Error)
{
    internal PaidTurns? Turns { get; init; }
    public Guid RunId { get; init; }
    public string Queue { get; init; } = QueueService.DefaultQueue;
    public ActionRunState State { get; init; }

    /// <summary>The action is marked "Exclude from history"; dashboards may want to hide it too.</summary>
    public bool ExcludedFromHistory { get; init; }

    public Guid ActionId { get; init; }
    public DateTimeOffset QueuedAt { get; init; }
    public DateTimeOffset? StartedAt { get; init; }
    public DateTimeOffset CompletedAt { get; init; }

    /// <summary>The run's arguments when it finished (a copy).</summary>
    public IReadOnlyDictionary<string, object?>? Arguments { get; init; }
}

/// <summary>A run is starting (after any queue wait). <see cref="Args"/> is the live dictionary: copy it before leaving the handler.</summary>
public sealed record ActionRunStart(Guid RunId, ActionDefinition Action, string Source, int Depth, DateTimeOffset QueuedAt,
    DateTimeOffset StartedAt, IReadOnlyDictionary<string, object?> Args);

/// <summary>A sub-action is about to run. <see cref="Args"/> is the live dictionary: copy it before leaving the handler.</summary>
public sealed record SubActionStart(ActionDefinition Action, SubActionDefinition Step, ISubActionHandler Handler,
    IReadOnlyDictionary<string, object?> Args);

public enum RequeueState
{
    /// <summary>The action is as it was when the run was queued.</summary>
    Ready,

    /// <summary>The action was edited since that run.</summary>
    Changed,

    /// <summary>The action was deleted.</summary>
    ActionGone,

    /// <summary>The run is no longer in the history.</summary>
    UnknownRun,
}

/// <summary>What running a past run again would do now; <see cref="CurrentHash"/> is the action's definition hash now.</summary>
public sealed record RequeueCheck(RequeueState State, ActionRunEntry? Entry, ActionDefinition? Action, string CurrentHash);

/// <summary>Matches events to triggers, queues runs and executes actions' flow trees.</summary>
public sealed class ActionEngine : IDisposable
{
    public const int MaxDepth = 16;
    private const string Source = "Actions";

    /// <summary>Arguments the engine adds to every run; Requeue drops them so the replay gets fresh ones.</summary>
    private static readonly string[] EngineArgs = ["actionName", "actionId", "runId", "runningActionId", "actionQueuedAt", "queueName"];

    /// <summary>
    /// Every argument the engine sets on a run (run bookkeeping plus the trigger's), for code that passes one run's
    /// arguments on to new runs (custom events, signals) and must not carry these over. <c>isTest</c> is not listed:
    /// it travels with the data it describes.
    /// </summary>
    public static readonly IReadOnlyList<string> RunArgumentNames =
    [
        .. EngineArgs, "triggerType", "triggerName", "triggerCategory", "triggerId", "eventType", "eventSource", "__source",
    ];

    private readonly EventBus _bus;
    private readonly ProfileService _profile;
    private readonly Registry _registry;
    private readonly GlobalVariables _globals;
    private readonly AppLog _log;
    private readonly IRandomSource _random;
    private readonly TriggerEvaluator _triggers;
    private readonly ImportedEvents _importedEvents = new();
    private readonly Func<CommandService>? _commands;
    private readonly CommandStore? _commandStore;
    private readonly ConcurrentDictionary<Guid, ActiveRun> _active = new();
    private readonly CancellationTokenSource _shutdown = new();
    private readonly bool _ownsQueues;
    private IDisposable? _subscription;

    internal Func<SourceTextServices>? TextServices { get; }

    public ActionEngine(EventBus bus, ProfileService profile, Registry registry, GlobalVariables globals, AppLog log,
        QueueService? queues = null, ActionHistory? history = null, IRandomSource? random = null, StreamLiveState? live = null,
        Func<SourceTextServices>? textServices = null, Func<CommandService>? commands = null, CommandStore? commandStore = null)
    {
        TextServices = textServices;
        (_commands, _commandStore) = (commands, commandStore);
        _triggers = new TriggerEvaluator(registry, live ?? new StreamLiveState(), log, Source);
        _bus = bus;
        _profile = profile;
        _registry = registry;
        _globals = globals;
        _log = log;
        _ownsQueues = queues is null;
        Queues = queues ?? new QueueService(profile);
        History = history ?? new ActionHistory();
        _random = random ?? SystemRandomSource.Instance;
    }

    /// <summary>Raised when any run (including nested and excluded ones) finishes, on the run's thread.</summary>
    public event Action<ActionRunRecord>? RunCompleted;

    /// <summary>Raised when any run starts executing (after its queue), on the run's thread.</summary>
    public event Action<ActionRunStart>? RunStarted;

    /// <summary>Raised before each sub-action (including flow containers) runs, on the run's thread.</summary>
    public event Action<SubActionStart>? SubActionStarting;

    public QueueService Queues { get; }
    public ActionHistory History { get; }

    /// <summary>What was decided about the latest events, for the Trigger viewer.</summary>
    public DispatchLog Decisions { get; } = new();

    public void Start() => _subscription ??= _bus.Subscribe(OnEvent);

    /// <summary>Find actions triggered by the event and start them. Returns the started runs (for tests).</summary>
    public IReadOnlyList<Task<bool>> Dispatch(BotEvent e)
    {
        var matches = new List<TriggerMatch>();
        DispatchRecorder? record = null;
        _importedEvents.Remember(e.Type, e.Args);
        var profile = _profile.Snapshot;
        foreach (var action in profile.Actions)
        {
            if (e.ReservedAction == action.Id) continue;
            var block = ActionReadiness.Of(profile, action);
            if (!action.Enabled || block is not null)
            {
                NoteHeldOff(action, action.Triggers, e, block, ref record);
                continue;
            }
            foreach (var trigger in action.Triggers)
            {
                if (!trigger.Enabled)
                {
                    NoteHeldOff(action, [trigger], e, null, ref record);
                    continue;
                }
                if (_triggers.Listener(trigger, e) is not { } type) continue;
                var outcome = _triggers.Evaluate(action, trigger, type, e, commit: true, report: null, out var match, out var detail);
                var place = (record ??= new DispatchRecorder(e)).Add(action, trigger, type, outcome, detail);
                if (match is not null) matches.Add(match with { Place = place });
            }
        }

        var start = new List<(TriggerMatch Match, Guid RunId)>();
        foreach (var (m, outcome) in TriggerEvaluator.Choose(matches))
        {
            if (outcome != DispatchOutcome.Ran)
            {
                record?.Set(m.Place, outcome, null);
                continue;
            }
            if (m.Trigger.Imported is null) Select(m);
            else
            {
                var runs = _importedEvents.Runs(m, m.Trigger.Imported.Event == 59 ? TextServices?.Invoke() : null);
                if (runs.Count == 0) record?.Set(m.Place, DispatchOutcome.HeldBack, null);
                foreach (var args in runs) Select(m with { Args = args });
            }
        }
        record?.SaveTo(Decisions);

        void Select(TriggerMatch match)
        {
            var id = Guid.NewGuid();
            record?.Set(match.Place, DispatchOutcome.Ran, id);
            start.Add((match, id));
        }

        var started = new List<Task<bool>>();
        foreach (var (m, runId) in start)
        {
            TriggerArgs.AddDerived(m.Args);
            AddTriggerArgs(m.Args, m.Type, m.Trigger, e.Type);
            started.Add(RunAsync(m.Action, m.Args, depth: 0, m.Type.DisplayName, CancellationToken.None, newRunId: runId, imported: m.Trigger.Imported,
                turns: e.KeepQueuePrice is null ? null : new PaidTurns(keepQueuePrice: e.KeepQueuePrice)));
        }
        return started;
    }

    /// <summary>Remembers the triggers that would have listened if they were on (or the action not locked). Never throws: what is off must stay harmless.</summary>
    private void NoteHeldOff(ActionDefinition action, IReadOnlyList<TriggerDefinition> triggers, BotEvent e, ActionBlock? block, ref DispatchRecorder? record)
    {
        try
        {
            foreach (var trigger in triggers)
            {
                if (_triggers.Listener(trigger, e) is not { } type) continue;
                var outcome = _triggers.Evaluate(action, trigger, type, e, commit: true, report: null, out _, out var detail, block: block);
                (record ??= new DispatchRecorder(e)).Add(action, trigger, type, outcome, detail);
            }
        }
        catch (Exception)
        {
            // Only the record misses it.
        }
    }

    /// <summary>
    /// Why this event would (or would not) start <paramref name="action"/> now, trigger by trigger, by the same rules as
    /// <see cref="Dispatch"/>. Runs nothing, publishes nothing and uses up no cooldown. Never throws, except when it is
    /// cancelled through <paramref name="limit"/>. It can take as long as that allows: not for the UI thread
    /// (<see cref="ExplainAsync"/>).
    /// </summary>
    /// <param name="only">Explain only this trigger (an action's trigger as the editor has it).</param>
    public ActionExplanation Explain(BotEvent e, ActionDefinition action, Guid? only = null, ExplainLimit? limit = null)
    {
        try
        {
            return ExplainCore(e, action, only, limit ?? new ExplainLimit());
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.Warn(Source, $"Explaining '{action.Name}' failed: {ex.Message}");
            return new ActionExplanation(action.Id, action.Name, [], []) { Error = ex.Message };
        }
    }

    /// <summary>
    /// "Check trigger match": <see cref="Explain"/> for an event made up from the test values, as the trigger's platform
    /// would send it. The event is not published.
    /// </summary>
    public ActionExplanation ExplainTest(ActionDefinition action, TriggerDefinition trigger, IReadOnlyDictionary<string, object?> args, ExplainLimit? limit = null)
    {
        var current = action.Triggers.FirstOrDefault(t => t.Id == trigger.Id) ?? trigger;
        var type = _registry.GetTrigger(current.Type)?.EventTypes.FirstOrDefault() ?? "";
        return Explain(new BotEvent(type, args), action, current.Id, limit);
    }

    /// <summary><see cref="Explain"/> on a background thread; gives up on a filter that does not come back.</summary>
    /// <exception cref="OperationCanceledException">It is no longer wanted.</exception>
    public Task<ActionExplanation> ExplainAsync(BotEvent e, ActionDefinition action, CancellationToken ct) =>
        InTimeAsync(action, () => Explain(e, action, limit: new ExplainLimit(ct)), ct);

    /// <summary><see cref="ExplainTest"/> on a background thread, like <see cref="ExplainAsync"/>.</summary>
    /// <exception cref="OperationCanceledException">It is no longer wanted.</exception>
    public Task<ActionExplanation> ExplainTestAsync(ActionDefinition action, TriggerDefinition trigger, IReadOnlyDictionary<string, object?> args, CancellationToken ct) =>
        InTimeAsync(action, () => ExplainTest(action, trigger, args, new ExplainLimit(ct)), ct);

    private static async Task<ActionExplanation> InTimeAsync(ActionDefinition action, Func<ActionExplanation> explain, CancellationToken ct)
    {
        // Ends by itself when the limit is up, unless a single filter hangs.
        try { return await Task.Run(explain, ct).WaitAsync(ExplainLimit.Default * 2, ct).ConfigureAwait(false); }
        catch (TimeoutException) { return new ActionExplanation(action.Id, action.Name, [], []) { Error = "it took too long." }; }
    }

    private ActionExplanation ExplainCore(BotEvent e, ActionDefinition action, Guid? only, ExplainLimit limit)
    {
        // The other actions count too: one of their triggers can be the narrower one. The asked one is first, so that it
        // is explained even when there is no time for all.
        var profile = _profile.Snapshot;
        var actions = profile.Actions.Where(a => a.Id != action.Id).Prepend(action).ToList();
        var skipped = false;
        var matches = new List<TriggerMatch>();
        var reports = new List<(TriggerDefinition Trigger, string Title, List<TriggerCheck> Checks, DispatchOutcome Outcome, TriggerMatch? Match)>();
        foreach (var candidate in actions)
        {
            if (candidate != action && limit.IsUp)
            {
                skipped = true;
                break;
            }
            foreach (var trigger in candidate.Triggers)
            {
                var report = candidate == action && (only is null || trigger.Id == only) ? new List<TriggerCheck>() : null;
                var type = _registry.GetTrigger(trigger.Type);
                var outcome = DispatchOutcome.UnknownTrigger;
                TriggerMatch? match = null;
                if (_triggers.Listener(trigger, e) is { } listener)
                {
                    outcome = _triggers.Evaluate(candidate, trigger, listener, e, commit: false, report, out match, out _, limit,
                        ActionReadiness.Of(profile, candidate));
                    if (match is not null) matches.Add(match);
                }
                else if (report is not null)
                {
                    if (type is null) report.Add(new(TriggerCheckKind.Event, false, $"Cuebot does not know the trigger type '{trigger.Type}'."));
                    else
                    {
                        outcome = DispatchOutcome.WrongEvent;
                        TriggerEvaluator.ReportWrongEvent(report, type, e);
                    }
                }
                if (report is not null)
                    reports.Add((trigger, type is null ? trigger.Type : $"{type.Category} › {type.DisplayName}", report, outcome, match));
            }
        }

        var chosen = TriggerEvaluator.Choose(matches).ToDictionary(c => (object)c.Match, c => c.Outcome, ReferenceEqualityComparer.Instance);
        var triggers = reports.Select(r =>
        {
            var outcome = r.Match is null ? r.Outcome : chosen[r.Match];
            if (outcome is DispatchOutcome.LessSpecific or DispatchOutcome.AlreadyStarted)
                r.Checks.Add(new(TriggerCheckKind.Specificity, outcome == DispatchOutcome.AlreadyStarted ? null : false, TriggerEvaluator.Text(outcome)));
            return new TriggerExplanation(r.Trigger.Id, r.Title, outcome, r.Checks);
        }).ToArray();

        var notes = new List<TriggerCheck>();
        if (skipped) notes.Add(new(TriggerCheckKind.Specificity, null, "There was no time to compare it with the triggers of every other action."));
        if (action.Triggers.Count == 0) notes.Add(new(TriggerCheckKind.Trigger, false, "The action has no triggers, so no event starts it."));
        if (triggers.Any(t => t.Outcome is DispatchOutcome.Ran or DispatchOutcome.AlreadyStarted)) notes.Add(QueueNote(action));
        return new ActionExplanation(action.Id, action.Name, triggers, notes);
    }

    private TriggerCheck QueueNote(ActionDefinition action)
    {
        var queue = QueueService.Normalize(action.Queue);
        return Queues.WhyWaits(queue, action.AlwaysRun, QueueService.ExclusiveKey(action)) switch
        {
            QueueHold.Paused => new(TriggerCheckKind.Queue, null, $"It would wait: the queue '{queue}' is paused."),
            QueueHold.Busy => new(TriggerCheckKind.Queue, null, $"It would wait: the queue '{queue}' runs one action at a time and is busy."),
            QueueHold.SameAction => new(TriggerCheckKind.Queue, null, "It would wait until its current run ends."),
            _ => new(TriggerCheckKind.Queue, true, $"The queue '{queue}' would start it at once."),
        };
    }

    public Task<bool> RunAsync(ActionDefinition action, IReadOnlyDictionary<string, object?>? args = null,
        CancellationToken ct = default, string source = "Manual") =>
        RunAsync(action, args, depth: 0, source, ct);

    /// <summary>
    /// A context for calling script functions outside an action run (e.g. a server request reading account details).
    /// Nothing runs: no sub-actions, no run record, no events.
    /// </summary>
    public ActionRunContext CreateDetachedContext(string name, IReadOnlyDictionary<string, object?>? args = null) =>
        new(new ActionDefinition { Name = name }, args is null
            ? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, object?>(args, StringComparer.OrdinalIgnoreCase), this, _globals, _log, depth: 0);

    public ActionDefinition? FindAction(string name) => _profile.Snapshot.FindAction(name);

    /// <summary>Why the action would be refused now (<see cref="ActionReadiness"/>), or null. For whoever acts or answers before a run starts.</summary>
    public ActionBlock? WhyBlocked(ActionDefinition action) => ActionReadiness.Of(_profile.Snapshot, action);

    public Task<bool> RunByNameAsync(string name, IReadOnlyDictionary<string, object?>? args = null,
        CancellationToken ct = default)
    {
        var action = _profile.Snapshot.FindAction(name);
        if (action is null)
        {
            _log.Warn(Source, $"No action named '{name}'");
            return Task.FromResult(false);
        }
        return RunAsync(action, args, depth: 0, "Run action", ct);
    }

    /// <summary>
    /// "Test trigger": runs the action as if <paramref name="trigger"/> had fired with <paramref name="args"/>
    /// (adds the trigger arguments like a real event, plus isTest=true). The trigger's filter is not
    /// evaluated. Pass a null trigger to test with custom arguments only. The run goes through the action's queue.
    /// </summary>
    public Task<bool> TestTriggerAsync(ActionDefinition action, TriggerDefinition? trigger,
        IReadOnlyDictionary<string, object?>? args = null, CancellationToken ct = default)
    {
        var type = trigger is null ? null : _registry.GetTrigger(trigger.Type);
        var runArgs = TestArguments(trigger, args);
        runArgs["isTest"] = true;
        return RunAsync(action, runArgs, depth: 0, $"Test: {type?.DisplayName ?? "custom arguments"}", ct);
    }

    /// <summary>The variables an event of this trigger with these values starts a run with. Runs nothing.</summary>
    public Dictionary<string, object?> TestArguments(TriggerDefinition? trigger, IReadOnlyDictionary<string, object?>? args)
    {
        var runArgs = args is null
            ? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, object?>(args, StringComparer.OrdinalIgnoreCase);
        TriggerArgs.AddDerived(runArgs);
        if (trigger is not null && _registry.GetTrigger(trigger.Type) is { } type)
            AddTriggerArgs(runArgs, type, trigger, type.EventTypes.FirstOrDefault() ?? "");
        return runArgs;
    }

    /// <summary>The variables a past run was queued with, without the ones every run gets anew.</summary>
    public static Dictionary<string, object?> ReplayArguments(ActionRunEntry entry)
    {
        var args = new Dictionary<string, object?>(entry.ArgsWhenQueued, StringComparer.OrdinalIgnoreCase);
        foreach (var key in EngineArgs) args.Remove(key);
        return args;
    }

    /// <summary>The copies a preview of this action works from (<see cref="ActionPreviewer"/>). Runs nothing.</summary>
    public PreviewRequest PreparePreview(ActionDefinition action, IReadOnlyDictionary<string, object?> variables) =>
        PreviewRequests.Create(action, Actions, _globals, variables);

    /// <summary>Every action, to pick one from (an immutable copy).</summary>
    public IReadOnlyList<ActionDefinition> Actions => _profile.Snapshot.Actions;

    /// <summary>
    /// What running a past run again would do now. The action is found by id only: another action that has since taken
    /// its name is a different action.
    /// </summary>
    public RequeueCheck CheckRequeue(Guid runId)
    {
        if (History.Find(runId) is not { } entry) return new RequeueCheck(RequeueState.UnknownRun, null, null, "");
        if (_profile.Snapshot.FindAction(entry.ActionId) is not { } action) return new RequeueCheck(RequeueState.ActionGone, entry, null, "");
        var hash = ActionDefinitionHash.Of(action);
        return new RequeueCheck(hash.Length > 0 && hash == entry.DefinitionHash ? RequeueState.Ready : RequeueState.Changed, entry, action, hash);
    }

    /// <summary>
    /// Runs a past run's action, as it is now, with the arguments that run had when it was queued. Returns false when
    /// the run is unknown (evicted from history) or its action was deleted: it never falls back to an action that only
    /// has the same name (see <see cref="CheckRequeue"/> and <see cref="RequeueAsAsync"/>).
    /// </summary>
    public Task<bool> RequeueAsync(Guid runId, CancellationToken ct = default)
    {
        var check = CheckRequeue(runId);
        if (check is { Entry: { } entry, Action: { } action }) return RequeueAsync(entry, action, ct);
        _log.Warn(Source, check.Entry is null ? "That run is no longer in the history"
            : $"Nothing was run: the action '{check.Entry.ActionName}' of that run was deleted");
        return Task.FromResult(false);
    }

    /// <summary>Runs the action the user picked with the arguments a past run had when it was queued.</summary>
    public Task<bool> RequeueAsAsync(Guid runId, Guid actionId, CancellationToken ct = default)
    {
        if (History.Find(runId) is { } entry && _profile.Snapshot.FindAction(actionId) is { } action) return RequeueAsync(entry, action, ct);
        _log.Warn(Source, "Nothing was run: that run is no longer in the history, or the chosen action was deleted");
        return Task.FromResult(false);
    }

    private Task<bool> RequeueAsync(ActionRunEntry entry, ActionDefinition action, CancellationToken ct) =>
        RunAsync(action, ReplayArguments(entry), depth: 0, "Requeue", ct);

    /// <summary>Cancels a pending or running run (e.g. "Break running" in the UI). Returns false if it already ended.</summary>
    public bool Cancel(Guid runId)
    {
        if (!_active.TryGetValue(runId, out var run)) return false;
        try
        {
            run.Cancellation.Cancel();
        }
        catch (ObjectDisposedException)
        {
            return false;
        }
        return true;
    }

    /// <summary>
    /// Cancels the runs of one action; returns how many. <paramref name="includePending"/> also cancels runs still
    /// waiting in a queue. <paramref name="keep"/> is left alone together with the runs that started it, because
    /// cancelling a parent would stop it too. The caller's own run, when targeted, is cancelled last.
    /// </summary>
    public int CancelRuns(Guid actionId, bool includePending = true, Guid? keep = null, Guid? self = null) =>
        CancelWhere(run => run.ActionId == actionId, includePending, keep, self);

    /// <summary>The same for the runs of every action.</summary>
    public int CancelAllRuns(bool includePending = true, Guid? keep = null, Guid? self = null) =>
        CancelWhere(_ => true, includePending, keep, self);

    private int CancelWhere(Func<ActiveRun, bool> wanted, bool includePending, Guid? keep, Guid? self)
    {
        var kept = new HashSet<Guid>();
        for (var id = keep; id is { } current && kept.Add(current); id = _active.TryGetValue(current, out var run) ? run.ParentRunId : null)
        {
        }
        var targets = _active
            .Where(r => wanted(r.Value) && !kept.Contains(r.Key) && (includePending || r.Value.Started))
            .OrderBy(r => r.Key == self)
            .ThenBy(r => r.Value.Started)   // waiting runs first: a queue that becomes free must not start one of them
            .Select(r => r.Key)
            .ToArray();
        return targets.Count(Cancel);
    }

    /// <summary>Runs another action from inside a run, with a copy of its arguments; the step running now is its parent.</summary>
    /// <param name="args">Start with these instead of the parent's arguments.</param>
    /// <param name="useQueue">Wait in the action's queue first. Only for a run nobody waits for: the parent may hold that queue.</param>
    /// <param name="turns">Notes the turns this run was paid for, when its caller charged for it.</param>
    /// <exception cref="ActionLockedException">The action is blocked. Thrown at once, so a caller that does not wait learns it too.</exception>
    internal Task<bool> RunNestedAsync(ActionRunContext parent, ActionDefinition action, string source, CancellationToken ct,
        IReadOnlyDictionary<string, object?>? args = null, bool useQueue = false, PaidTurns? turns = null)
    {
        if (WhyBlocked(action) is { } block) throw new ActionLockedException(block);
        var runId = Guid.NewGuid();
        parent.Trace?.Started(parent.CurrentStep, runId);
        return RunAsync(action, args ?? parent.Args, parent.Depth + 1, source, ct, parent.RunId, runId, useQueue, turns: turns ?? new(parent.Turns));
    }

    private async Task<bool> RunAsync(ActionDefinition action, IReadOnlyDictionary<string, object?>? args, int depth,
        string source, CancellationToken ct, Guid? parentRunId = null, Guid? newRunId = null, bool useQueue = false, ImportedStart? imported = null, PaidTurns? turns = null)
    {
        if (depth > MaxDepth)
        {
            throw new NestingLimitException(
                $"'{action.Name}' exceeded the maximum nesting depth of {MaxDepth}; is an action running itself?");
        }

        if (depth == 0 && _bus.IsHeld)
        {
            // An import is writing. It may have changed or removed the action, or locked it until it is read again.
            var known = _profile.Snapshot.FindAction(action.Id) is not null;
            try { await _bus.WhileHeldAsync(ct).WaitAsync(_shutdown.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return Dropped("cancelled"); }
            var now = _profile.Snapshot.FindAction(action.Id);
            if (now is null && known) return Dropped("the action was removed");
            action = now ?? action;
            if (newRunId is not null && !action.Enabled) return Dropped("the action was switched off");
            if (WhyBlocked(action) is { } locked)
            {
                _log.Warn(Source, $"Nothing was run ({source}): {locked.Message}");
                return Dropped(locked.Message);
            }
        }
        if (depth == 0 && WhyBlocked(action) is { } block)
        {
            _log.Warn(Source, $"Nothing was run ({source}): {block.Message}");
            return false;
        }

        if (imported?.Event == 252)
        {
            if (!int.TryParse(args?.GetString("duration"), out var seconds) || seconds is <= 0 or > 86400) return false;
            try { await Task.Delay(TimeSpan.FromSeconds(seconds), _globals.Text.Clock, _shutdown.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) { return false; }
            // Something else in Cuebot may have been edited meanwhile, so the snapshot is another one.
            if (_profile.Snapshot.FindAction(action.Id) is not { Enabled: true } current || !Storage.Json.Same(current, action) || WhyBlocked(current) is not null) return false;
        }
        var rules = imported?.Rules;
        var turn = depth == 0 && action.Review?.FromProfile == true && args?.GetValueOrDefault(TimerService.GroupScopeArgument) is TimerService.GroupScope;
        if (turn) rules = CommandStarts.Rules(action);
        if (args is not null && (turn || imported is not null && ImportedEvents.IsStreamersOwn(imported, args)))
            args = await ImportedEvents.AsStreamerAsync(args, TextServices?.Invoke(), ct).ConfigureAwait(false);
        RunAdmission? admission = null;
        if (rules is { } id)
        {
            if (_commands is null || _commandStore?.Find(id.ToString("D")) is not { Enabled: true } command || args is null) return false;
            var tier = imported?.Event is 20 or 21 or 220 or 221 && args.GetString("eventType") is "twitch.sub" or "twitch.resub"
                && args.GetString("tier") is "1" or "2" or "3" ? args.GetString("tier")[0] - '0' : (int?)null;
            admission = await _commands().AdmitAsync(command, action, args, ct, tier).ConfigureAwait(false);
            if (admission.WhyNot is not null) return false;
        }

        var runId = newRunId ?? Guid.NewGuid();
        var queue = QueueService.Normalize(action.Queue);
        var queuedAt = DateTimeOffset.Now;
        var runArgs = args is null
            ? new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, object?>(args, StringComparer.OrdinalIgnoreCase);
        if (admission?.Values is { } inputs)
            foreach (var (key, value) in inputs) runArgs[key] = value;
        // Streamer.bot's run arguments, with its types (Guid ids, a local DateTime); runId is Cuebot's own (text).
        runArgs["actionName"] = action.Name;
        runArgs["actionId"] = action.Id;
        runArgs["runId"] = runId.ToString();
        runArgs["runningActionId"] = runId;
        runArgs["actionQueuedAt"] = queuedAt.LocalDateTime;
        runArgs["queueName"] = queue;
        StreamerBotArgs.Set(runArgs, "isTest", false);

        var tracked = !action.ExcludeFromHistory;
        var trace = tracked ? new RunTrace() : null;
        if (tracked)
        {
            History.Add(new ActionRunEntry
            {
                RunId = runId,
                ActionId = action.Id,
                ActionName = action.Name,
                Queue = queue,
                Source = source,
                QueuedAt = queuedAt,
                Depth = depth,
                ParentRunId = parentRunId,
                Trace = trace,
                DefinitionHash = ActionDefinitionHash.Of(action),
                ArgsWhenQueued = Copy(runArgs),
            });
        }

        using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct, _shutdown.Token);
        var active = new ActiveRun(linked, action.Id, parentRunId);
        _active[runId] = active;
        IDisposable? lease = null;
        var watch = new Stopwatch();
        string? error = null;
        var state = ActionRunState.Failed;
        turns ??= new(keepQueuePrice: admission?.KeepQueuePrice);
        DateTimeOffset? startedAtValue = null;
        try
        {
            if (depth == 0 || useQueue)
            {
                // Nested runs (Run action, scripts) bypass queues unless nobody waits for them: waiting would deadlock a blocking queue.
                lease = await Queues.EnterAsync(queue, action.AlwaysRun, QueueService.ExclusiveKey(action), linked.Token).ConfigureAwait(false);
            }

            active.Started = true;
            watch.Start();
            var startedAt = DateTimeOffset.Now;
            startedAtValue = startedAt;
            if (tracked)
            {
                History.Update(runId, e => e with { State = ActionRunState.Running, StartedAt = startedAt });
            }
            RunStarted?.Invoke(new ActionRunStart(runId, action, source, depth, queuedAt, startedAt, runArgs));
            var context = new ActionRunContext(action, runArgs, this, _globals, _log, depth) { RunId = runId, Trace = trace, Turns = turns };
            trace?.Begin();
            await RunBodyAsync(context, action, linked.Token).ConfigureAwait(false);
            error = context.Failures.Summary;   // it carried on, but it did not succeed
            state = error is null ? ActionRunState.Completed : ActionRunState.Failed;
        }
        catch (Exception ex) when (depth > 0)
        {
            // Nested runs propagate so the calling action fails too; only the outermost run logs.
            var cancelled = ex is OperationCanceledException;
            error = cancelled ? "cancelled" : ex.Message;
            state = cancelled ? ActionRunState.Cancelled : ActionRunState.Failed;
            throw;
        }
        catch (OperationCanceledException)
        {
            error = "cancelled";
            state = ActionRunState.Cancelled;
        }
        catch (Exception ex)
        {
            error = ex.Message;
            _log.Error(Source, $"'{action.Name}' failed", ex);
        }
        finally
        {
            if (admission?.Ended is { } ended)
            {
                var (started, ok) = turns.End(startedAtValue.HasValue, state == ActionRunState.Completed);
                ended(started, ok);
            }
            watch.Stop();
            lease?.Dispose();
            _active.TryRemove(runId, out _);
            var completedAt = DateTimeOffset.Now;
            var after = tracked || RunCompleted is not null ? Copy(runArgs) : null;
            if (tracked)
            {
                History.Update(runId, e => e with
                {
                    State = state,
                    CompletedAt = completedAt,
                    Duration = watch.Elapsed,
                    Error = error,
                    ArgsAfterRun = after ?? Copy(runArgs),
                });
            }
            RunCompleted?.Invoke(new ActionRunRecord(action.Name, source, state == ActionRunState.Completed, watch.Elapsed, error)
            {
                RunId = runId,
                Queue = queue,
                State = state,
                ExcludedFromHistory = !tracked,
                ActionId = action.Id,
                QueuedAt = queuedAt,
                StartedAt = startedAtValue,
                Turns = turns,
                CompletedAt = completedAt,
                Arguments = after,
            });
        }
        return state == ActionRunState.Completed;

        // Whoever started it may wait for its record.
        bool Dropped(string why)
        {
            var at = DateTimeOffset.Now;
            RunCompleted?.Invoke(new ActionRunRecord(action.Name, source, false, TimeSpan.Zero, why)
            {
                RunId = newRunId ?? Guid.NewGuid(), State = ActionRunState.Cancelled, ExcludedFromHistory = true, ActionId = action.Id, QueuedAt = at, CompletedAt = at,
            });
            return false;
        }
    }

    private async Task RunBodyAsync(ActionRunContext context, ActionDefinition action, CancellationToken ct)
    {
        // Stop, and loop signals outside any loop, simply end the action.
        if (action.RandomAction) await RunRandomAsync(context, action.SubActions, ct).ConfigureAwait(false);
        else if (action.ConcurrentSubActions) await RunConcurrentlyAsync(context, action.SubActions, ct).ConfigureAwait(false);
        else await RunChainAsync(context, action.SubActions, ct).ConfigureAwait(false);
    }

    /// <summary>Failures written to the log per run that carries on: a loop could fail in every round.</summary>
    private const int LoggedFailures = 10;

    /// <summary>
    /// Runs one list of steps. In an action that carries on after a failure
    /// (<see cref="ActionDefinition.ContinueAfterFailure"/>) a failed step ends this list only: it is noted, and the
    /// caller goes on as if the list had come to its end. Stop, loop signals and cancellation pass through.
    /// </summary>
    private async Task<FlowOutcome> RunListAsync(ActionRunContext context, Func<Task<FlowOutcome>> list, CancellationToken ct)
    {
        try
        {
            return await list().ConfigureAwait(false);
        }
        catch (Exception ex) when (context.Action.ContinueAfterFailure && !ct.IsCancellationRequested && EndsOnlyItsList(ex))
        {
            var count = context.Failures.Add(ex.Message);
            if (count <= LoggedFailures) _log.Error(Source, $"A step of '{context.Action.Name}' failed; the action carries on after that list of steps", ex);
            if (count == LoggedFailures) _log.Warn(Source, $"More failures in this run of '{context.Action.Name}' are not logged");
            return FlowOutcome.Completed;
        }
    }

    /// <summary>Cancellation, an expired deadline and runaway recursion end the whole run.</summary>
    private static bool EndsOnlyItsList(Exception ex)
    {
        for (var e = ex; e is not null; e = e.InnerException)
            if (e is OperationCanceledException or TimeoutException or NestingLimitException) return false;
        return true;
    }

    /// <summary>Runs a chain in order until it ends or a step stops it / signals a loop.</summary>
    internal Task<FlowOutcome> RunChainAsync(ActionRunContext context, IReadOnlyList<SubActionDefinition> chain, CancellationToken ct) =>
        RunListAsync(context, () => RunChainCoreAsync(context, chain, ct), ct);

    private async Task<FlowOutcome> RunChainCoreAsync(ActionRunContext context, IReadOnlyList<SubActionDefinition> chain, CancellationToken ct)
    {
        var next = 0;
        var outcome = FlowOutcome.Stop;   // what a step that throws amounts to
        try
        {
            while (next < chain.Count)
            {
                var step = chain[next++];
                if (!step.Enabled)
                {
                    Skipped(context, step, "Turned off");
                    continue;
                }
                outcome = FlowOutcome.Stop;
                (outcome, var endsList) = await RunStepAsync(context, step, ct, chain.Skip(next)).ConfigureAwait(false);
                if (outcome != FlowOutcome.Completed) return outcome;
                if (!endsList) continue;
                for (; next < chain.Count; next++)
                    Skipped(context, chain[next], chain[next].Enabled ? "Needs the step before it, which could not do its work" : "Turned off");
            }
            return outcome = FlowOutcome.Completed;
        }
        finally
        {
            // Continue skips the rest of every iteration, which is no news.
            if (outcome != FlowOutcome.Continue)
            {
                for (; next < chain.Count && context.Trace is not null; next++)
                    Skipped(context, chain[next], chain[next].Enabled ? "Not reached" : "Turned off");
            }
        }
    }

    private void Skipped(ActionRunContext context, SubActionDefinition step, string why) =>
        context.Trace?.Skip(context.CurrentStep, context.Lane, step, StepName(step), why);

    /// <summary>What the step list calls a step: a group by its name, others by what they are. Never throws.</summary>
    private string StepName(SubActionDefinition step)
    {
        try
        {
            if (step.Type == GroupSubAction.Id && step.Parameters.TryGetValue("name", out var name) && name.Length is > 0 and < 100) return name;
            return _registry.GetSubAction(step.Type)?.DisplayName ?? step.Type;
        }
        catch (Exception)
        {
            return step.Type ?? "";
        }
    }

    /// <summary>Runs ONE enabled step of <paramref name="candidates"/>, picked by weight.</summary>
    internal async Task<FlowOutcome> RunRandomAsync(ActionRunContext context, IReadOnlyList<SubActionDefinition> candidates, CancellationToken ct,
        RoundMemory? memory = null, string key = "")
    {
        var enabled = candidates.Where(s => s.Enabled).ToArray();
        var pick = memory is null
            ? WeightedRandom.Pick(enabled, s => s.Weight, _random)
            : memory.Pick(key, enabled, s => s.Id.ToString(), s => s.Weight, _random);
        return pick is null ? FlowOutcome.Completed : await RunListAsync(context, async () => (await RunStepAsync(context, pick, ct).ConfigureAwait(false)).Outcome, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Runs every enabled step at once. Each gets its own copy of the arguments; afterwards the changes are merged
    /// back in step order (later steps win). A Stop or failure cancels the siblings that are still running.
    /// </summary>
    internal Task<FlowOutcome> RunConcurrentlyAsync(ActionRunContext context, IReadOnlyList<SubActionDefinition> steps, CancellationToken ct)
    {
        foreach (var step in steps)
            if (!step.Enabled) Skipped(context, step, "Turned off");
        return RunListAsync(context, () => RunForksAsync(context, steps.Where(s => s.Enabled).Select(step => (Func<ActionRunContext, CancellationToken, Task<FlowOutcome>>)
            (async (fork, token) => (await RunStepAsync(fork, step, token).ConfigureAwait(false)).Outcome)).ToArray(), ct), ct);
    }

    /// <summary>
    /// Runs every lane (a chain of steps, run in order) at once, the same way as <see cref="RunConcurrentlyAsync"/>:
    /// own argument copies merged back in lane order, and a Stop or failure in one lane cancels the others.
    /// </summary>
    internal Task<FlowOutcome> RunLanesAsync(ActionRunContext context, IReadOnlyList<IReadOnlyList<SubActionDefinition>> lanes, CancellationToken ct) =>
        RunForksAsync(context, lanes.Where(lane => lane.Any(s => s.Enabled)).Select(lane => (Func<ActionRunContext, CancellationToken, Task<FlowOutcome>>)
            ((fork, token) => RunChainAsync(fork, lane, token))).ToArray(), ct);

    /// <summary>
    /// Runs code lanes at the same time inside a run (scripts exported from "Run at the same time"), with the same
    /// rules as the step: each lane gets its own copy of the arguments, merged back in lane order afterwards, and a
    /// lane that returns false (stop the action) or fails cancels the others.
    /// </summary>
    /// <returns>False when a lane stopped the action.</returns>
    public async Task<bool> RunTogetherAsync(ActionRunContext context,
        IReadOnlyList<Func<ActionRunContext, CancellationToken, Task<bool>>> lanes, CancellationToken ct)
    {
        var outcome = await RunForksAsync(context, lanes.Select(lane => (Func<ActionRunContext, CancellationToken, Task<FlowOutcome>>)
            (async (fork, token) => await lane(fork, token).ConfigureAwait(false) ? FlowOutcome.Completed : FlowOutcome.Stop)).ToArray(), ct)
            .ConfigureAwait(false);
        return outcome != FlowOutcome.Stop;
    }

    /// <summary>The random source runs use (Random actions, random groups, weighted picks from scripts).</summary>
    internal IRandomSource Random => _random;

    private static async Task<FlowOutcome> RunForksAsync(ActionRunContext context,
        IReadOnlyList<Func<ActionRunContext, CancellationToken, Task<FlowOutcome>>> work, CancellationToken ct)
    {
        if (work.Count == 0) return FlowOutcome.Completed;

        var baseline = new Dictionary<string, object?>(context.Args, StringComparer.OrdinalIgnoreCase);
        using var siblings = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var forks = work.Select((_, i) => context.Fork(work.Count > 1 ? i + 1 : null)).ToArray();
        var tasks = work.Select((run, i) => RunForkAsync(forks[i], run)).ToArray();
        try
        {
            await Task.WhenAll(tasks).ConfigureAwait(false);
        }
        catch
        {
            // Inspected per task below.
        }

        ct.ThrowIfCancellationRequested();
        var failed = tasks.FirstOrDefault(t => t.IsFaulted);
        if (failed is not null) ExceptionDispatchInfo.Capture(failed.Exception!.InnerException!).Throw();

        foreach (var fork in forks)
        {
            foreach (var (key, value) in fork.Args)
            {
                if (!baseline.TryGetValue(key, out var old) || !Equals(old, value)) context.Args[key] = value;
            }
            foreach (var key in baseline.Keys)
            {
                if (!fork.Args.ContainsKey(key)) context.Args.Remove(key);
            }
        }

        var outcomes = tasks.Where(t => t.IsCompletedSuccessfully).Select(t => t.Result).ToArray();
        if (tasks.Any(t => t.IsCanceled) || outcomes.Contains(FlowOutcome.Stop)) return FlowOutcome.Stop;
        if (outcomes.Contains(FlowOutcome.Break)) return FlowOutcome.Break;
        return outcomes.Contains(FlowOutcome.Continue) ? FlowOutcome.Continue : FlowOutcome.Completed;

        async Task<FlowOutcome> RunForkAsync(ActionRunContext fork, Func<ActionRunContext, CancellationToken, Task<FlowOutcome>> run)
        {
            await Task.Yield();
            try
            {
                var outcome = await run(fork, siblings.Token).ConfigureAwait(false);
                if (outcome == FlowOutcome.Stop) await siblings.CancelAsync().ConfigureAwait(false);
                return outcome;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                await siblings.CancelAsync().ConfigureAwait(false);
                throw;
            }
        }
    }

    /// <summary>
    /// Runs ONE step the way the action editor would (its settings' %variables% resolved first) but not its branches:
    /// the branch it picked is returned instead, for code that runs the branch itself. Steps that run their own
    /// branches (Group, Switch, While, Run at the same time) are refused; run them with <see cref="RunStepsAsync"/>.
    /// </summary>
    internal async Task<(FlowOutcome Outcome, string? Branch)> RunSingleStepAsync(ActionRunContext context, SubActionDefinition step,
        CancellationToken ct)
    {
        if (context.Trace is not { } trace) return await RunSingleStepCoreAsync(context, step, ct).ConfigureAwait(false);
        var parent = context.CurrentStep;
        var entry = context.CurrentStep = trace.Start(parent, context.Lane, step, StepName(step));
        try
        {
            var result = await RunSingleStepCoreAsync(context, step, ct).ConfigureAwait(false);
            if (result.Branch is { } branch) trace.Took(entry, branch);
            trace.End(entry, ActionStepState.Ok, note: EndNote(result.Outcome));
            return result;
        }
        catch (Exception ex)
        {
            EndFailed(trace, entry, ex);
            throw;
        }
        finally
        {
            context.CurrentStep = parent;
        }
    }

    private static string? EndNote(FlowOutcome outcome) => outcome switch
    {
        FlowOutcome.Stop => "Stopped the action",
        FlowOutcome.Break => "Left the loop",
        FlowOutcome.Continue => "Next loop round",
        _ => null,
    };

    private static void EndFailed(RunTrace trace, RunTrace.Step entry, Exception ex)
    {
        if (ex is OperationCanceledException) trace.End(entry, ActionStepState.Cancelled);
        else trace.End(entry, ActionStepState.Failed, ex.Message);
    }

    private async Task<(FlowOutcome Outcome, string? Branch)> RunSingleStepCoreAsync(ActionRunContext context, SubActionDefinition step,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var handler = _registry.GetSubAction(step.Type)
            ?? throw new InvalidOperationException($"Unknown sub-action type '{step.Type}' (is its module installed?)");
        if (handler is IFlowContainerHandler)
        {
            throw new InvalidOperationException($"{handler.DisplayName} runs its own steps; give it to steps.runList with its branches");
        }
        SubActionStarting?.Invoke(new SubActionStart(context.Action, step, handler, context.Args));
        ModInfluence.BeforeStep(context, handler, step);
        if (context.Source is { } source) await source.PrepareAsync(context, handler, step, ct).ConfigureAwait(false);
        SubActionResult result;
        try
        {
            var values = ResolveParameters(handler, step, context);
            result = await handler.ExecuteAsync(context, values, ct).ConfigureAwait(false);
            ModInfluence.AfterStep(context, handler, step, values);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new SubActionFailedException($"{handler.DisplayName}: {ex.Message}", ex);
        }
        return result.Continue ? (FlowOutcome.Completed, result.Branch) : (result.ToOutcome(), null);
    }

    /// <summary>
    /// Runs steps (with their branches) in order inside a run, exactly as the action editor would. A failure in this list
    /// itself always reaches the code that asked for it, which decides what to do.
    /// </summary>
    internal Task<FlowOutcome> RunStepsAsync(ActionRunContext context, IReadOnlyList<SubActionDefinition> steps, CancellationToken ct) =>
        RunChainCoreAsync(context, steps, ct);

    /// <summary>How a step ended.</summary>
    /// <param name="Missed">The text of the miss the action carries on after (<see cref="SubActionDefinition.AfterMiss"/>).</param>
    private readonly record struct StepEnd(FlowOutcome Outcome, string? Missed = null);

    /// <param name="rest">The steps after it in its list, which are skipped when it misses and they need it.</param>
    /// <returns>How it ended, and whether the rest of its list is skipped.</returns>
    private async Task<(FlowOutcome Outcome, bool EndsList)> RunStepAsync(ActionRunContext context, SubActionDefinition step, CancellationToken ct,
        IEnumerable<SubActionDefinition>? rest = null)
    {
        if (_bus.IsHeld) await _bus.WhileHeldAsync(ct).ConfigureAwait(false);
        var end = await RunTracedStepAsync(context, step, ct).ConfigureAwait(false);
        if (end.Missed is not { } missed) return (end.Outcome, false);
        var endsList = step.AfterMiss == AfterMiss.EndList;
        StepMisses.ForgetResults(context, step, endsList && rest is not null ? rest.Where(s => s.Enabled) : []);
        context.Failures.Add(missed);
        if (context.Failures.IsFirstMiss(step.Id)) _log.Warn(Source, $"'{context.Action.Name}' carries on after a step that could not do its work. {missed}");
        return (end.Outcome, endsList);
    }

    private async Task<StepEnd> RunTracedStepAsync(ActionRunContext context, SubActionDefinition step, CancellationToken ct)
    {
        if (context.Trace is not { } trace) return await RunStepCoreAsync(context, step, ct).ConfigureAwait(false);
        var parent = context.CurrentStep;
        var entry = context.CurrentStep = trace.Start(parent, context.Lane, step, StepName(step));
        try
        {
            var end = await RunStepCoreAsync(context, step, ct).ConfigureAwait(false);
            if (end.Missed is { } missed) trace.End(entry, ActionStepState.Failed, missed, "Carried on");
            else trace.End(entry, ActionStepState.Ok, note: EndNote(end.Outcome));
            return end;
        }
        catch (Exception ex)
        {
            EndFailed(trace, entry, ex);
            throw;
        }
        finally
        {
            context.CurrentStep = parent;
        }
    }

    private async Task<StepEnd> RunStepCoreAsync(ActionRunContext context, SubActionDefinition step, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var handler = _registry.GetSubAction(step.Type)
            ?? throw new InvalidOperationException($"Unknown sub-action type '{step.Type}' (is its module installed?)");
        SubActionStarting?.Invoke(new SubActionStart(context.Action, step, handler, context.Args));

        ModInfluence.BeforeStep(context, handler, step);
        if (context.Source is { } source) await source.PrepareAsync(context, handler, step, ct).ConfigureAwait(false);
        if (handler is IFlowContainerHandler container)
        {
            try
            {
                return new(await container.ExecuteFlowAsync(context, new FlowStep(this, context, handler, step), ct).ConfigureAwait(false));
            }
            catch (Exception ex) when (ex is not OperationCanceledException and not SubActionFailedException)
            {
                throw new SubActionFailedException($"{handler.DisplayName}: {ex.Message}", ex);
            }
        }

        SubActionResult result;
        try
        {
            var values = ResolveParameters(handler, step, context);
            result = await handler.ExecuteAsync(context, values, ct).ConfigureAwait(false);
            ModInfluence.AfterStep(context, handler, step, values);
        }
        catch (Exception ex) when (step.AfterMiss is not null && ex.Miss() is not null && !ct.IsCancellationRequested && EndsOnlyItsList(ex))
        {
            return new(FlowOutcome.Completed, $"{handler.DisplayName}: {ex.Message}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new SubActionFailedException($"{handler.DisplayName}: {ex.Message}", ex);
        }

        if (!result.Continue) return new(result.ToOutcome());
        if (result.Branch is { } taken) context.Trace?.Took(context.CurrentStep, taken);
        if (result.Branch is not null && step.Branches.TryGetValue(result.Branch, out var branch))
        {
            return new(await RunChainAsync(context, branch, ct).ConfigureAwait(false));
        }
        return new(FlowOutcome.Completed);
    }

    private static int Climbs(string path) => path.Split('/', '\\').Count(part => part.Contains("..", StringComparison.Ordinal) && part.Trim(' ', '.').Length == 0);

    internal static ParameterValues ResolveParameters(ISubActionHandler handler, SubActionDefinition step, ActionRunContext context)
    {
        var resolved = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var d in handler.Parameters)
        {
            var raw = step.Parameters.TryGetValue(d.Key, out var v) ? v : d.DefaultValue;
            // Imported voice names are labels, never templates. Choosing a different alias in the editor
            // releases the binding and gives the step the ordinary alias behaviour again.
            if (step.Type == "speech.speak" && d.Key == "alias" && raw == step.Parameters.GetValueOrDefault("sourceAlias"))
            {
                if (!step.Parameters.TryGetValue("sourceVoiceId", out var voiceId) || !Guid.TryParse(voiceId, out _))
                    throw new InvalidOperationException("The imported voice link is damaged. Choose a voice in the Speak step.");
                resolved[d.Key] = raw;
                resolved["sourceVoiceId"] = voiceId;
                continue;
            }
            if (step.Type == "core.httpRequest" && context.Source is { } run && step.Parameters.GetValueOrDefault("sourceWeb") == "true"
                && d.Key is "url" or "headers" or "contentType")
            {
                resolved[d.Key] = new SourceTextField(run, context).Render(raw, webField: d.Key);
                continue;
            }
            if (context.Source is { } files && d.ResolveVariables && d.Key is "path" or "file" && step.Type is "core.readFile" or "core.writeFile"
                or "core.readSpecificLine" or "core.readRandomLine" or "core.readLines" or "core.runProgram" or "audio.playSound")
            {
                resolved[d.Key] = new SourceTextField(files, context).Render(raw, webField: "path");
                if (Climbs(resolved[d.Key]) > Climbs(raw)) throw new InvalidOperationException("A value in this file path would lead to another folder.");
                continue;
            }
            resolved[d.Key] = d.Kind == ParameterKind.Code || !d.ResolveVariables ? raw : d.Canonical(context.Resolve(raw));
        }
        return new ParameterValues(resolved) { CarriesOnAfterMiss = step.AfterMiss is not null };
    }

    /// <summary>
    /// The trigger's run arguments. Cuebot's own: <c>triggerType</c> (type id) and <c>eventType</c> (bus event).
    /// Streamer.bot's: <c>triggerName</c>, <c>triggerCategory</c>, <c>eventSource</c> and <c>__source</c> (its trigger
    /// code, which Streamer.bot C# sees as an <c>EventType</c>; the C# step converts it) come from the equivalent
    /// Streamer.bot trigger (<see cref="StreamerBotTriggerCatalog"/>); triggers without one report Cuebot's display name
    /// and category, the event's module as source and code 0 (EventType.None). <c>triggerId</c> is the trigger's id.
    /// </summary>
    private static void AddTriggerArgs(Dictionary<string, object?> args, ITriggerType type, TriggerDefinition? trigger, string eventType)
    {
        var sb = StreamerBotTriggerCatalog.For(type.TypeId, args, trigger?.Settings);
        args["triggerType"] = type.TypeId;
        args["triggerName"] = sb?.Name ?? type.DisplayName;
        args["triggerCategory"] = sb?.Category ?? type.Category;
        args["triggerId"] = trigger?.Id ?? Guid.Empty;
        args["eventType"] = eventType;
        args["eventSource"] = sb?.EventSource ?? eventType.Split('.')[0].ToLowerInvariant();
        args["__source"] = sb?.Code ?? 0;
    }

    private static Dictionary<string, object?> Copy(Dictionary<string, object?> args) =>
        new(args, StringComparer.OrdinalIgnoreCase);

    private void OnEvent(BotEvent e) => Dispatch(e);

    public void Dispose()
    {
        _subscription?.Dispose();
        _shutdown.Cancel();
        _shutdown.Dispose();
        if (_ownsQueues) Queues.Dispose();
    }

    /// <summary>A run that has not ended yet.</summary>
    private sealed class ActiveRun(CancellationTokenSource cancellation, Guid actionId, Guid? parentRunId)
    {
        public CancellationTokenSource Cancellation { get; } = cancellation;
        public Guid ActionId { get; } = actionId;
        public Guid? ParentRunId { get; } = parentRunId;

        /// <summary>False while it waits in a queue.</summary>
        public volatile bool Started;
    }

    /// <summary>A sub-action failed; carries "Display name: message" and is not re-wrapped by enclosing containers.</summary>
    internal sealed class SubActionFailedException(string message, Exception? inner = null) : InvalidOperationException(message, inner);

    /// <summary>Actions run each other without end; never carried on after, or every level would try again.</summary>
    internal sealed class NestingLimitException(string message) : InvalidOperationException(message);
}
