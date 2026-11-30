using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;

namespace Cuebot.App.ViewModels.History;

/// <summary>One event seen on the event bus, with the trigger types that listen for it.</summary>
public sealed class TriggerEventRow(BotEvent e, IReadOnlyList<ITriggerType> triggers)
{
    public BotEvent Event { get; } = e;
    public string Type => Event.Type;
    public string Time => Event.Time.ToLocalTime().ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
    public IReadOnlyList<ITriggerType> TriggerTypes { get; } = triggers;

    /// <summary>
    /// "Twitch › Chat message": the trigger named after the event when there is one, else the first listening trigger
    /// (see TriggersFor), or the raw type when no trigger listens.
    /// </summary>
    public string Title => TriggerTypes.Count == 0 ? Event.Type : $"{TriggerTypes[0].Category} › {TriggerTypes[0].DisplayName}";

    public string Preview
    {
        get
        {
            var text = string.Join(" · ", Event.Args.Take(4).Select(p => $"{p.Key}={VariableResolver.Format(p.Value)}"));
            text = text.ReplaceLineEndings(" ");
            return text.Length > 120 ? text[..117] + "..." : text;
        }
    }
}

/// <summary>What an event did with one trigger of one action.</summary>
public sealed partial class DispatchDecisionRow(Guid actionId, string actionName, string triggerName, string outcome, string detail, bool ran, Guid? runId) : ObservableObject
{
    public Guid ActionId { get; } = actionId;
    public string ActionName { get; } = actionName;
    public string TriggerName { get; } = triggerName;
    public string Outcome { get; } = outcome;
    public bool Ran { get; } = ran;
    public Guid? RunId { get; } = runId;
    public bool HasRun => RunId is not null;

    /// <summary>Why; filled in a moment later when finding out takes time.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetail))]
    private string _detail = detail;

    public bool HasDetail => Detail.Length > 0;
}

/// <summary>An action to check against the selected event.</summary>
public sealed record ActionChoice(Guid Id, string Display);

/// <summary>One trigger type offered by "Create action from this trigger".</summary>
public sealed record TriggerTypeOption(string Display, ITriggerType Type);

/// <summary>
/// Trigger Viewer: a live list of events published on the event bus (newest first, bounded), with their arguments,
/// search, pause and clear, and "Create action from this trigger".
/// </summary>
public sealed partial class TriggerViewerViewModel : ObservableObject
{
    public const int Capacity = 500;

    private readonly Registry _registry;
    private readonly ActionEngine? _engine;
    private readonly LinkedList<TriggerEventRow> _all = new();
    private readonly Dictionary<string, IReadOnlyList<ITriggerType>> _byEventType = new(StringComparer.Ordinal);

    public TriggerViewerViewModel(EventBus bus, Registry registry, ActionEngine? engine = null)
    {
        _registry = registry;
        _engine = engine;
        bus.Subscribe(e => Ui(() => Add(e)));
    }

    public ObservableCollection<TriggerEventRow> Events { get; } = [];
    public ObservableCollection<NameValueRow> Args { get; } = [];
    public ObservableCollection<TriggerTypeOption> TriggerOptions { get; } = [];

    /// <summary>What the selected event started, and why the other actions did not run.</summary>
    public ObservableCollection<DispatchDecisionRow> Decisions { get; } = [];

    /// <summary>Every action, for "Check another action".</summary>
    public ObservableCollection<ActionChoice> ActionChoices { get; } = [];

    /// <summary>How the chosen action fares with the selected event now.</summary>
    public ObservableCollection<TriggerCheckRow> Checks { get; } = [];

    /// <summary>Every event as it arrives, paused or not (the Dashboard's activity feed).</summary>
    public event Action<TriggerEventRow>? Seen;

    /// <summary>Raised by "Create action from this trigger"; the main window creates the action and opens it.</summary>
    public event Action<ITriggerType>? CreateActionRequested;

    /// <summary>Raised to show an action on the Actions page.</summary>
    public event Action<Guid>? OpenActionRequested;

    /// <summary>Raised to show a run on the Action history tab.</summary>
    public event Action<Guid>? ShowRunRequested;

    [ObservableProperty] private string _search = "";
    [ObservableProperty] private bool _isPaused;
    [ObservableProperty] private int _totalSeen;
    [ObservableProperty] private int _ignoredWhilePaused;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelection), nameof(HasTriggerOptions), nameof(SelectedSummary), nameof(SelectedTitle))]
    private TriggerEventRow? _selectedEvent;

    [ObservableProperty] private TriggerTypeOption? _selectedTrigger;
    [ObservableProperty] private string _decisionsSummary = "";
    [ObservableProperty] private ActionChoice? _checkedAction;
    [ObservableProperty] private string _checkSummary = "";

    public bool HasSelection => SelectedEvent is not null;
    public string SelectedTitle => SelectedEvent?.Title ?? "";
    public bool HasTriggerOptions => TriggerOptions.Count > 0;

    public string SelectedSummary => SelectedEvent is not { } e
        ? ""
        : e.TriggerTypes.Count == 0
            ? $"{e.Type} at {e.Time} · no trigger listens for this event"
            : $"{e.Type} at {e.Time} · {e.TriggerTypes.Count} trigger type(s) listen for it";

    public string Summary => IsPaused
        ? $"Paused · {IgnoredWhilePaused} event(s) ignored"
        : TotalSeen == 0
            ? "Waiting for events: chat messages, follows, OBS scene changes, timers and everything else that can trigger an action."
            : $"{Events.Count} shown · {TotalSeen} seen (the last {Capacity} are kept)";

    partial void OnSearchChanged(string value) => ApplyFilter();
    partial void OnIsPausedChanged(bool value) => OnPropertyChanged(nameof(Summary));
    partial void OnIgnoredWhilePausedChanged(int value) => OnPropertyChanged(nameof(Summary));
    partial void OnTotalSeenChanged(int value) => OnPropertyChanged(nameof(Summary));

    partial void OnSelectedEventChanged(TriggerEventRow? value)
    {
        Args.Clear();
        TriggerOptions.Clear();
        if (value is not null)
        {
            foreach (var p in value.Event.Args.OrderBy(p => p.Key, StringComparer.OrdinalIgnoreCase))
                Args.Add(new NameValueRow(p.Key, VariableResolver.Format(p.Value)));
            foreach (var t in value.TriggerTypes) TriggerOptions.Add(new TriggerTypeOption($"{t.Category} › {t.DisplayName}", t));
        }
        SelectedTrigger = TriggerOptions.FirstOrDefault();
        OnPropertyChanged(nameof(HasTriggerOptions));
        ShowDecisions();
    }

    private CancellationTokenSource _explaining = new();
    private CancellationTokenSource _checking = new();

    /// <summary>The last explanations asked for (tests wait for it).</summary>
    internal Task Explaining { get; private set; } = Task.CompletedTask;

    /// <summary>Ends the explanations no longer wanted.</summary>
    private static CancellationToken Restart(ref CancellationTokenSource source)
    {
        var older = source;
        source = new CancellationTokenSource();
        var ct = source.Token;
        older.Cancel();
        older.Dispose();
        return ct;
    }

    /// <summary>Finds out why on a background thread: a trigger's filter can be slow, and it is asked many times.</summary>
    private static async Task ExplainAsync(DispatchRecord record, IReadOnlyList<(DispatchDecision Decision, DispatchDecisionRow Row)> rows, CancellationToken ct)
    {
        var limit = new ExplainLimit(ct);
        try
        {
            foreach (var (decision, row) in rows)
            {
                var why = await Task.Run(() => limit.IsUp ? null : record.Explain(decision, limit), ct).WaitAsync(ExplainLimit.Default * 2, ct);
                if (why is not null) row.Detail = string.Join("\n", why);
            }
        }
        catch (OperationCanceledException) { }   // another event is selected
        catch (TimeoutException) { }   // a filter that does not come back: the rows say what is known
    }

    private void ShowDecisions()
    {
        var ct = Restart(ref _explaining);
        Decisions.Clear();
        ActionChoices.Clear();
        CheckedAction = null;
        DecisionsSummary = "";
        if (SelectedEvent is not { } row || _engine is null) return;
        foreach (var action in _engine.Actions.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase))
            ActionChoices.Add(new ActionChoice(action.Id, action.Group.Length > 0 ? $"{action.Name} ({action.Group})" : action.Name));
        try
        {
            if (_engine.Decisions.Find(row.Event) is not { } record)
            {
                DecisionsSummary = (_engine.Decisions.WasDropped(row.Event) ? "What happened with this event is no longer kept."
                    : "No action has a trigger for this event.") + CommandNote(row.Event);
                return;
            }
            var slow = new List<(DispatchDecision, DispatchDecisionRow)>();
            foreach (var d in record.Decisions.OrderBy(d => d.Outcome == DispatchOutcome.Ran ? 0 : 1))
            {
                var ran = d.Outcome == DispatchOutcome.Ran;
                var probe = DispatchRecord.NeedsProbe(d);
                var decided = new DispatchDecisionRow(d.ActionId, d.ActionName, $"{d.Type.Category} › {d.Type.DisplayName}",
                    ran ? "Ran" : d.Outcome == DispatchOutcome.AlreadyStarted ? "Already started" : "Did not run",
                    ran ? RunText(d.RunId) : probe ? "The trigger's settings do not match this event." : string.Join("\n", record.Explain(d)), ran, ran ? d.RunId : null);
                Decisions.Add(decided);
                if (probe) slow.Add((d, decided));
            }
            Explaining = ExplainAsync(record, slow, ct);
            var count = record.Decisions.Count(d => d.Outcome == DispatchOutcome.Ran);
            DecisionsSummary = (count == 0 ? "This event started no action." : count == 1 ? "This event started 1 action." : $"This event started {count} actions.")
                               + (record.Omitted > 0 ? $" {record.Omitted} more triggers that did not match are not listed." : "") + CommandNote(row.Event);
        }
        catch (Exception ex)
        {
            DecisionsSummary = $"What happened could not be read: {ex.Message}";
        }
    }

    private string RunText(Guid? runId) => runId is { } id && _engine?.History.Find(id) is { } run
        ? run.State == ActionRunState.Pending
            ? $"It is waiting in the queue '{run.Queue}'{(_engine.Queues.IsPaused(run.Queue) ? ", which is paused" : "")}."
            : run.Error is { Length: > 0 } error ? $"{run.State}: {error}" : run.State.ToString()
        : "The action was started.";

    /// <summary>A command that was held back never becomes a "Command triggered" event; its own event says why.</summary>
    private static string CommandNote(BotEvent e) => e.Type switch
    {
        Cuebot.Core.Commands.CommandService.CooldownEvent =>
            $" The command was on cooldown ({VariableResolver.Format(e.Args.GetValueOrDefault("remaining"))} s left), so \"Command triggered\" actions did not run.",
        Cuebot.Core.Commands.CommandService.DeniedEvent =>
            " This viewer may not use the command, so \"Command triggered\" actions did not run.",
        _ => "",
    };

    partial void OnCheckedActionChanged(ActionChoice? value)
    {
        var ct = Restart(ref _checking);
        Checks.Clear();
        CheckSummary = "";
        if (value is null || SelectedEvent is not { } row || _engine?.Actions.FirstOrDefault(a => a.Id == value.Id) is not { } action) return;
        Explaining = CheckAsync(_engine, row.Event, action, ct);
    }

    private async Task CheckAsync(ActionEngine engine, BotEvent e, ActionDefinition action, CancellationToken ct)
    {
        try
        {
            var explanation = await engine.ExplainAsync(e, action, ct);
            if (!ct.IsCancellationRequested) CheckSummary = TriggerCheckRow.Fill(Checks, explanation);
        }
        catch (OperationCanceledException) { }   // another one is checked
    }

    [RelayCommand]
    private void OpenDecisionAction(DispatchDecisionRow? row)
    {
        if (row is not null) OpenActionRequested?.Invoke(row.ActionId);
    }

    [RelayCommand]
    private void ShowDecisionRun(DispatchDecisionRow? row)
    {
        if (row?.RunId is { } run) ShowRunRequested?.Invoke(run);
    }

    private static void Ui(Action action)
    {
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) action();
        else Avalonia.Threading.Dispatcher.UIThread.Post(action);
    }

    /// <summary>Records an event (UI thread).</summary>
    internal void Add(BotEvent e)
    {
        var row = new TriggerEventRow(e, TriggersFor(e.Type));
        Seen?.Invoke(row);
        if (IsPaused)
        {
            IgnoredWhilePaused++;
            return;
        }
        _all.AddFirst(row);
        TotalSeen++;
        if (Matches(row)) Events.Insert(0, row);
        while (_all.Count > Capacity)
        {
            var oldest = _all.Last!.Value;
            _all.RemoveLast();
            Events.Remove(oldest);
        }
        OnPropertyChanged(nameof(Summary));
    }

    /// <summary>Selects an event (the Dashboard's "Why"), also one that was not listed because the list was paused or cleared.</summary>
    internal void Show(BotEvent e)
    {
        if (_all.FirstOrDefault(r => ReferenceEquals(r.Event, e)) is not { } row)
        {
            row = new TriggerEventRow(e, TriggersFor(e.Type));
            var at = _all.First;
            while (at is not null && at.Value.Event.Time > e.Time) at = at.Next;
            if (at is null) _all.AddLast(row);
            else _all.AddBefore(at, row);
        }
        if (!Matches(row)) Search = "";
        ApplyFilter();
        SelectedEvent = row;
    }

    private IReadOnlyList<ITriggerType> TriggersFor(string eventType)
    {
        if (!_byEventType.TryGetValue(eventType, out var list))
            // The trigger named after the event comes first: a Twitch chat message is "Twitch › Chat message", not one of
            // the triggers that also listen to it ("Chat command", Kick's platform-filtered "First words"…).
            _byEventType[eventType] = list = _registry.Triggers.Where(t => t.EventTypes.Contains(eventType))
                .OrderBy(t => string.Equals(t.TypeId, eventType, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ToArray();
        return list;
    }

    private bool Matches(TriggerEventRow row)
    {
        var q = Search.Trim();
        if (q.Length == 0) return true;
        return row.Type.Contains(q, StringComparison.OrdinalIgnoreCase)
               || row.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
               || row.Event.Args.Any(p => p.Key.Contains(q, StringComparison.OrdinalIgnoreCase)
                                          || VariableResolver.Format(p.Value).Contains(q, StringComparison.OrdinalIgnoreCase));
    }

    private void ApplyFilter()
    {
        var selected = SelectedEvent;
        Events.SyncTo(_all.Where(Matches).ToArray());
        SelectedEvent = selected is not null && Events.Contains(selected) ? selected : null;
        OnPropertyChanged(nameof(Summary));
    }

    [RelayCommand]
    private void TogglePause()
    {
        IsPaused = !IsPaused;
        if (!IsPaused) IgnoredWhilePaused = 0;
    }

    [RelayCommand]
    private void Clear()
    {
        _all.Clear();
        Events.Clear();
        SelectedEvent = null;
        TotalSeen = 0;
        IgnoredWhilePaused = 0;
        OnPropertyChanged(nameof(Summary));
    }

    [RelayCommand]
    private void CreateAction()
    {
        if (SelectedTrigger is { } option) CreateActionRequested?.Invoke(option.Type);
    }
}
