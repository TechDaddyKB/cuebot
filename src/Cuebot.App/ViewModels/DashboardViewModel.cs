using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Logging;
using Cuebot.App.ViewModels.History;

namespace Cuebot.App.ViewModels;

public sealed partial class ConnectionStatusViewModel : ObservableObject
{
    private readonly IConnectionStatus _status;

    private bool _wasActive;

    public ConnectionStatusViewModel(IConnectionStatus status)
    {
        _status = status;
        _wasActive = IsActive;
        NoteFailure();
        status.StatusChanged += () =>
        {
            NoteFailure();   // now: a retry may already be running when the UI thread gets to look
            Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                _wasActive |= IsActive;
                OnPropertyChanged(string.Empty);
                Changed?.Invoke();
            });
        };
    }

    private volatile bool _failed;

    private void NoteFailure()
    {
        var state = _status.State;
        if (state == ConnectionState.Error) _failed = true;
        else if (state == ConnectionState.Connected) _failed = false;
    }

    /// <summary>Trying again after it failed: it has not worked since.</summary>
    public bool IsRetrying => IsConnecting && _failed;

    /// <summary>Raised on the UI thread after the status changed.</summary>
    public event Action? Changed;

    public string Name => _status.Name;
    public string State => _status.State.ToString();
    public string Message => _status.StatusMessage;
    public bool IsConnected => _status.State == ConnectionState.Connected;
    public bool IsError => _status.State == ConnectionState.Error;
    public bool IsConnecting => _status.State == ConnectionState.Connecting;

    /// <summary>An account is signed in, a key is saved, or it connects by itself.</summary>
    public bool IsSetUp => _status.IsSetUp;

    /// <summary>Set up, active now, or active at some point this session (so a drop stays visible).</summary>
    public bool InUse => IsActive || _wasActive || IsSetUp;

    /// <summary>Set up, not connected, and something a button can connect.</summary>
    public bool CanConnect => _status is IConnectable && IsSetUp && !IsConnected && !IsConnecting;

    /// <summary>Connected, connecting or failing: something the user set up.</summary>
    public bool IsActive => _status.State != ConnectionState.Disconnected;

    private static readonly TimeSpan ConnectLimit = TimeSpan.FromSeconds(30);
    internal static readonly TimeSpan SettleLimit = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Connects, as the service's own Connect button does. Returns what went wrong in words that hold no keys (the
    /// service's status), or null.
    /// </summary>
    public async Task<string?> TryConnectAsync(TimeProvider? time = null)
    {
        var problem = await ConnectAndSettleAsync(time ?? TimeProvider.System);
        if (problem is not null) _failed = true;
        return problem;
    }

    private async Task<string?> ConnectAndSettleAsync(TimeProvider time)
    {
        if (_status is not IConnectable connectable) return "It connects by itself.";
        // An error from before says nothing about this try.
        var news = !IsError;
        void OnNews() => news = true;
        _status.StatusChanged += OnNews;
        try
        {
            return await ConnectAndSettleAsync(connectable, () => IsError && news, time);
        }
        finally
        {
            _status.StatusChanged -= OnNews;
        }
    }

    private async Task<string?> ConnectAndSettleAsync(IConnectable connectable, Func<bool> failed, TimeProvider time)
    {
        try
        {
            using var limit = new CancellationTokenSource(ConnectLimit);
            await connectable.ConnectAsync(limit.Token).WaitAsync(ConnectLimit);
        }
        catch (Exception ex)
        {
            if (IsConnected) return null;
            return IsError && Message.Length > 0 ? Message
                : ex is OperationCanceledException or TimeoutException ? "It did not answer in time."
                : "It could not connect. The Log tab says more.";
        }
        // Some connect in the background after this returned, and say "Disconnected" until they do (Spotify).
        for (var waited = TimeSpan.Zero; !IsConnected && !failed() && waited < SettleLimit; waited += TimeSpan.FromMilliseconds(100))
            await Task.Delay(TimeSpan.FromMilliseconds(100), time);
        return IsConnected ? null
            : IsError ? Message.Length > 0 ? Message : "It could not connect."
            : IsConnecting ? "It is still connecting." : "It did not connect.";
    }
}

/// <summary>The optional parts of the Dashboard; tests of one part leave out the others.</summary>
public sealed class DashboardParts
{
    public Home.DashboardMemory Memory { get; init; } = new();
    public Home.SetupChecklistViewModel? Setup { get; init; }
    public Home.StreamChecks? Checks { get; init; }
    public TimeProvider? Time { get; init; }
}

/// <summary>What is connected and ready, what just happened, and the actions the streamer pinned.</summary>
public sealed partial class DashboardViewModel : PageViewModel
{
    private const int MaxRows = 500;

    /// <param name="parts">Makes the parts that need the connections' view models.</param>
    public DashboardViewModel(AppLog log, ActionEngine engine, IEnumerable<IConnectionStatus> connections,
        Func<IReadOnlyList<ConnectionStatusViewModel>, DashboardParts>? parts = null) : base("Dashboard")
    {
        _log = log;
        Connections = connections.Select(c => new ConnectionStatusViewModel(c)).ToArray();
        var made = parts?.Invoke(Connections) ?? new DashboardParts();
        Setup = made.Setup;
        _checks = made.Checks ?? new Home.StreamChecks(Connections);
        Readiness = new Home.ReadinessViewModel(made.Memory, _checks.All, _checks.AskObsAsync, made.Time);
        Pins = new Home.PinnedActionsViewModel(made.Memory, engine, Connections, log);
        Feed = new Home.EventFeedViewModel(engine);
        Feed.EventCounted += Count;
        foreach (var c in Connections) c.Changed += OnConnectionChanged;
        _checks.Changed += () => OnUi(RefreshState);
        RefreshSidebar();
        foreach (var entry in log.Recent()) AddLog(entry);
        log.EntryAdded += entry => OnUi(() => AddLog(entry));
        engine.RunCompleted += run => OnUi(() => AddRun(run));
    }

    private readonly Home.StreamChecks _checks;
    private readonly AppLog _log;
    private DateOnly _today = DateOnly.FromDateTime(DateTime.Now);

    public IReadOnlyList<ConnectionStatusViewModel> Connections { get; }

    /// <summary>The first-run checklist (null in tests without one).</summary>
    public Home.SetupChecklistViewModel? Setup { get; }

    /// <summary>Ready for a stream? The checks of this profile.</summary>
    public Home.ReadinessViewModel Readiness { get; }

    /// <summary>The actions the streamer pinned.</summary>
    public Home.PinnedActionsViewModel Pins { get; }

    /// <summary>What just happened, one row for each real event.</summary>
    public Home.EventFeedViewModel Feed { get; }

    /// <summary>
    /// The connections in use (the top bar's chips and every count), so two dozen services that were never set up don't
    /// crowd the window. The Dashboard's Connections tab shows all of them.
    /// </summary>
    public ObservableCollection<ConnectionStatusViewModel> SidebarConnections { get; } = [];

    public bool HasSidebarConnections => SidebarConnections.Count > 0;

    /// <summary>Chips with names fit the top bar up to this many; more are shown as small badges (name in the tooltip).</summary>
    public const int FullChips = 4;

    /// <summary>The top bar shows small badges instead of named chips (more than <see cref="FullChips"/> connections).</summary>
    public bool CompactChips => SidebarConnections.Count > FullChips;

    public bool FullChipsShown => HasSidebarConnections && !CompactChips;

    private void OnConnectionChanged()
    {
        _checks.ConnectionsChanged();
        RefreshState();
    }

    /// <summary>Everything that is read from connections, actions, overlays and settings, again (UI thread).</summary>
    public void RefreshState()
    {
        RefreshSidebar();
        Readiness.Update();
        Pins.Refresh();
        Setup?.Refresh();
    }

    public override void OnEntered() => RefreshState();

    /// <summary>Shown again because the streamer asked for it.</summary>
    [RelayCommand]
    private void ShowSetup()
    {
        if (Setup is null) return;
        Setup.Refresh();
        Setup.IsShown = true;
    }

    private void RefreshSidebar()
    {
        var wanted = Connections.Where(c => c.InUse).ToList();
        if (!wanted.SequenceEqual(SidebarConnections))
        {
            SidebarConnections.Clear();
            foreach (var c in wanted) SidebarConnections.Add(c);
            OnPropertyChanged(nameof(HasSidebarConnections));
            OnPropertyChanged(nameof(CompactChips));
            OnPropertyChanged(nameof(FullChipsShown));
        }
        OnPropertyChanged(nameof(ConnectedCount));
        OnPropertyChanged(nameof(ConnectedNumber));
        OnPropertyChanged(nameof(ConnectedWords));
        OnPropertyChanged(nameof(ConnectionsDetail));
        OnPropertyChanged(nameof(ConnectionsBad));
        ConnectAllCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(ShowConnectAll));
        OnPropertyChanged(nameof(ConnectAllLine));
    }

    // ===== Status tiles =====

    /// <summary>"2 of 3 you use".</summary>
    public string ConnectedCount => ConnectedNumber + ConnectedWords;

    public string ConnectedNumber => SidebarConnections.Count == 0 ? "None" : $"{SidebarConnections.Count(c => c.IsConnected)} of {SidebarConnections.Count}";
    public string ConnectedWords => SidebarConnections.Count == 0 ? " yet" : " you use";

    public string ConnectionsDetail => SidebarConnections.Count(c => c.IsError) switch
    {
        0 when SidebarConnections.Count == 0 => "Nothing is set up yet",
        0 when SidebarConnections.All(c => c.IsConnected) => "Everything you use is connected",
        0 => "Not connected: " + string.Join(", ", SidebarConnections.Where(c => !c.IsConnected).Select(c => c.Name)),
        1 => "Error: " + SidebarConnections.First(c => c.IsError).Name,
        var n => $"{n} connections have errors",
    };

    public bool ConnectionsBad => SidebarConnections.Any(c => c.IsError);

    /// <summary>Something that is set up could be connected.</summary>
    public bool ShowConnectAll => IsConnectingAll || Connections.Any(c => c.CanConnect);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowConnectAll))]
    [NotifyCanExecuteChangedFor(nameof(ConnectAllCommand))]
    private bool _isConnectingAll;

    /// <summary>How "Connect all" went ("" before).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectAllLine))]
    private string _connectAllResult = "";

    /// <summary>Beside the button: how it went, or what it would connect.</summary>
    public string ConnectAllLine => ConnectAllResult.Length > 0 ? ConnectAllResult
        : "Set up, but not connected: " + string.Join(", ", Connections.Where(c => c.CanConnect).Select(c => c.Name));

    [ObservableProperty] private bool _connectAllFailed;

    private bool CanConnectAll() => !IsConnectingAll && Connections.Any(c => c.CanConnect);

    /// <summary>Connects everything that is set up and not connected, and says what did not work.</summary>
    [RelayCommand(CanExecute = nameof(CanConnectAll))]
    private async Task ConnectAll()
    {
        IsConnectingAll = true;
        ConnectAllResult = "Connecting…";
        ConnectAllFailed = false;
        try
        {
            var wanted = Connections.Where(c => c.CanConnect).ToList();
            var problems = await Task.WhenAll(wanted.Select(async c => (c.Name, Problem: await c.TryConnectAsync())));
            var failed = problems.Where(p => p.Problem is not null).ToList();
            ConnectAllFailed = failed.Count > 0;
            ConnectAllResult = failed.Count == 0
                ? wanted.Count == 1 ? $"{wanted[0].Name} is connected." : $"All {wanted.Count} are connected."
                : $"{wanted.Count - failed.Count} of {wanted.Count} connected. " + string.Join(" ", failed.Select(p => $"{p.Name}: {p.Problem!.TrimEnd('.')}."));
        }
        finally
        {
            IsConnectingAll = false;
            RefreshState();
        }
    }

    [ObservableProperty] private int _runsToday;
    [ObservableProperty] private int _failedToday;
    public string RunsDetail => FailedToday == 0 ? "No failures" : FailedToday == 1 ? "1 failed" : $"{FailedToday} failed";
    public bool HasFailures => FailedToday > 0;
    partial void OnFailedTodayChanged(int value)
    {
        OnPropertyChanged(nameof(RunsDetail));
        OnPropertyChanged(nameof(HasFailures));
    }

    [ObservableProperty] private int _eventsToday;
    [ObservableProperty] private string _eventsDetail = "None yet";

    [ObservableProperty] private int _warnings;
    [ObservableProperty] private int _errors;
    public int ProblemCount => Warnings + Errors;
    public bool HasErrors => Errors > 0;
    public string ProblemsDetail => (Warnings, Errors) switch
    {
        (0, 0) => "Nothing logged",
        (_, 0) => Warnings == 1 ? "1 warning in the log" : $"{Warnings} warnings in the log",
        (0, _) => Errors == 1 ? "1 error in the log" : $"{Errors} errors in the log",
        _ => $"{Errors} errors, {Warnings} warnings",
    };
    partial void OnWarningsChanged(int value) => RefreshProblemTile();
    partial void OnErrorsChanged(int value) => RefreshProblemTile();
    private void RefreshProblemTile()
    {
        OnPropertyChanged(nameof(ProblemCount));
        OnPropertyChanged(nameof(ProblemsDetail));
        OnPropertyChanged(nameof(HasErrors));
    }

    /// <summary>The "today" counters start again after midnight.</summary>
    private void RollDay()
    {
        var now = DateOnly.FromDateTime(DateTime.Now);
        if (now == _today) return;
        _today = now;
        RunsToday = FailedToday = EventsToday = 0;
        EventsDetail = "None yet";
    }

    // ===== Activity =====

    /// <summary>An event from the bus (fed by the History page's trigger viewer).</summary>
    public void AddEvent(TriggerEventRow row) => Feed.Add(row);

    private void Count(Cuebot.Core.Events.BotEvent e)
    {
        RollDay();
        EventsToday++;
        EventsDetail = "Last at " + e.Time.ToLocalTime().ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
    }

    private void AddLog(LogEntry entry)
    {
        if (entry.Level == LogLevel.Warning) Warnings++;
        else if (entry.Level >= LogLevel.Error) Errors++;
        Append(Log, entry);
    }

    private void AddRun(ActionRunRecord run)
    {
        RollDay();
        RunsToday++;
        if (!run.Success) FailedToday++;
        Append(Runs, run, atTop: true);
        OnPropertyChanged(nameof(HasRuns));
        Pins.Ran(run);
        Feed.RunFinished(run.RunId);
    }

    public ObservableCollection<LogEntry> Log { get; } = [];
    public ObservableCollection<ActionRunRecord> Runs { get; } = [];
    public bool HasRuns => Runs.Count > 0;

    [ObservableProperty] private bool _showDebug;

    /// <summary>The Activity card's tab: 0 is Events, <see cref="LogTab"/> the log.</summary>
    [ObservableProperty] private int _activityTab;

    public const int LogTab = 1;

    [RelayCommand]
    private void ClearLog()
    {
        Log.Clear();
        Warnings = Errors = 0;
    }

    private static void Append<T>(ObservableCollection<T> rows, T row, bool atTop = false)
    {
        if (atTop) rows.Insert(0, row);
        else rows.Add(row);
        while (rows.Count > MaxRows) rows.RemoveAt(atTop ? rows.Count - 1 : 0);
    }
}
