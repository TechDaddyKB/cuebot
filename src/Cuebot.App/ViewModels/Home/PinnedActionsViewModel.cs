using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Actions;
using Cuebot.Core.Logging;

namespace Cuebot.App.ViewModels.Home;

/// <summary>An action that can be pinned.</summary>
public sealed record PinChoice(Guid Id, string Display)
{
    public override string ToString() => Display;
}

/// <summary>
/// One pinned action. It stays where the streamer put it, and by its id: never another action that took the name. When
/// it cannot run, it says why.
/// </summary>
public sealed partial class PinnedActionViewModel(Guid actionId, PinnedActionsViewModel owner) : ObservableObject
{
    public Guid ActionId { get; } = actionId;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RunName), nameof(UnpinName), nameof(UpName), nameof(DownName))]
    private string _name = "";

    /// <summary>Why it cannot run now ("" when it can).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAvailable), nameof(Line), nameof(RunName))]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private string _reason = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Line))]
    private string _lastRun = "";

    [ObservableProperty] private bool _lastFailed;

    public bool IsAvailable => Reason.Length == 0;
    public string Line => IsAvailable ? LastRun : Reason;

    public string RunName => IsAvailable ? $"Run {Name}" : $"Run {Name}, not available: {Reason}";
    public string UnpinName => $"Unpin {Name}";
    public string UpName => $"Move {Name} up";
    public string DownName => $"Move {Name} down";

    [RelayCommand(CanExecute = nameof(IsAvailable))]
    private void Run() => owner.Run(this);

    [RelayCommand]
    private void Unpin() => owner.Unpin(this);

    [RelayCommand]
    private void MoveUp() => owner.Move(this, -1);

    [RelayCommand]
    private void MoveDown() => owner.Move(this, 1);
}

/// <summary>The Dashboard's pinned actions (dashboard.json, per profile).</summary>
public sealed partial class PinnedActionsViewModel : ObservableObject
{
    /// <summary>
    /// What the steps of a type need, by the start of the type: an app that is connected, or an account that is signed in
    /// (a platform's steps also work while its event connection is down).
    /// </summary>
    private static readonly IReadOnlyList<(string Prefix, string Connection, bool Connected)> Needs =
    [
        ("obs.", "OBS", true), ("vtubestudio.", "VTube Studio", true), ("twitch.", "Twitch", false), ("youtube.", "YouTube", false),
        ("kick.", "Kick", false), ("rumble.", "Rumble", false), ("spotify.", "Spotify", false),
    ];

    private readonly DashboardMemory _memory;
    private readonly ActionEngine _engine;
    private readonly IReadOnlyList<ConnectionStatusViewModel> _connections;
    private readonly AppLog _log;
    private readonly List<Guid> _recent = [];
    private readonly Dictionary<Guid, ActionRunRecord> _lastRuns = [];

    public PinnedActionsViewModel(DashboardMemory memory, ActionEngine engine, IReadOnlyList<ConnectionStatusViewModel> connections, AppLog log)
    {
        _memory = memory;
        _engine = engine;
        _connections = connections;
        _log = log;
        foreach (var id in memory.Settings.Pins.Distinct()) Items.Add(new PinnedActionViewModel(id, this));
        Refresh();
    }

    public ObservableCollection<PinnedActionViewModel> Items { get; } = [];

    public bool HasPins => Items.Count > 0;

    /// <summary>Actions not pinned yet: those run in this session first, then by name.</summary>
    public ObservableCollection<PinChoice> Choices { get; } = [];

    public bool HasChoices => Choices.Count > 0;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(PinCommand))]
    private PinChoice? _choice;

    private bool CanPin() => Choice is not null;

    /// <summary>Pins the chosen action, below the others.</summary>
    [RelayCommand(CanExecute = nameof(CanPin))]
    private void Pin()
    {
        if (Choice is not { } choice) return;
        Pin(choice.Id);
        Choice = null;
    }

    public void Pin(Guid actionId)
    {
        if (Items.Any(i => i.ActionId == actionId)) return;
        Items.Add(new PinnedActionViewModel(actionId, this));
        Save();
    }

    internal void Unpin(PinnedActionViewModel item)
    {
        Items.Remove(item);
        Save();
    }

    internal void Move(PinnedActionViewModel item, int by)
    {
        var from = Items.IndexOf(item);
        var to = from + by;
        if (from < 0 || to < 0 || to >= Items.Count) return;
        Items.Move(from, to);
        Save();
    }

    private void Save()
    {
        _memory.Settings.Pins = Items.Select(i => i.ActionId).ToList();
        _memory.Save();
        Refresh();
    }

    /// <summary>Runs what the streamer clicked, by id. Nothing else here runs anything.</summary>
    internal void Run(PinnedActionViewModel item)
    {
        Refresh();   // a connection may have dropped since
        if (!item.IsAvailable || _engine.Actions.FirstOrDefault(a => a.Id == item.ActionId) is not { } action)
        {
            _log.Warn("Actions", $"Nothing was run: '{item.Name}' is not available. {item.Reason}");
            return;
        }
        _ = _engine.RunAsync(action, source: "Run action");
    }

    /// <summary>A run finished (UI thread). Rows stay where they are.</summary>
    internal void Ran(ActionRunRecord run)
    {
        _lastRuns[run.ActionId] = run;
        if (!run.ExcludedFromHistory)
        {
            _recent.Remove(run.ActionId);
            _recent.Insert(0, run.ActionId);
            if (_recent.Count > 20) _recent.RemoveAt(_recent.Count - 1);
        }
        if (Items.FirstOrDefault(i => i.ActionId == run.ActionId) is { } item) ShowLastRun(item);
        RefreshChoices();
    }

    private void ShowLastRun(PinnedActionViewModel item)
    {
        if (!_lastRuns.TryGetValue(item.ActionId, out var run))
        {
            item.LastRun = "Not run since Cuebot started";
            return;
        }
        item.LastRun = "Last run " + run.CompletedAt.ToLocalTime().ToString("HH:mm:ss", CultureInfo.InvariantCulture) + (run.Success ? "" : " (failed)");
        item.LastFailed = !run.Success;
    }

    /// <summary>Names, reasons and choices from the actions and connections as they are now.</summary>
    public void Refresh()
    {
        var actions = _engine.Actions.GroupBy(a => a.Id).ToDictionary(g => g.Key, g => g.First());
        foreach (var item in Items)
        {
            var action = actions.GetValueOrDefault(item.ActionId);
            if (action is not null) item.Name = action.Name;
            else if (item.Name.Length == 0) item.Name = "Deleted action";
            item.Reason = ReasonFor(action);
            ShowLastRun(item);
        }
        RefreshChoices();
        OnPropertyChanged(nameof(HasPins));
    }

    private string ReasonFor(ActionDefinition? action)
    {
        if (action is null) return "This action was deleted. Unpin it, or bring it back on the Actions page.";
        if (!action.Enabled) return "This action is turned off.";
        if (_engine.WhyBlocked(action) is { } block) return block.Message;
        var steps = action.SubActions.Where(s => s.Enabled).ToList();
        if (steps.Count == 0) return "This action has no steps that are on.";
        foreach (var step in steps)
        {
            // Only steps that always run, and not those for another OBS.
            var (prefix, name, connected) = Needs.FirstOrDefault(n => step.Type.StartsWith(n.Prefix, StringComparison.Ordinal));
            if (prefix is null || step.Parameters.GetValueOrDefault("connection") is { Length: > 0 }) continue;
            if (_connections.FirstOrDefault(c => c.Name == name) is not { } connection) continue;
            if (connected && !connection.IsConnected) return $"Needs {name}, which is not connected.";
            if (!connected && !connection.IsSetUp) return $"Needs {name}, and you are not signed in to it.";
        }
        return "";
    }

    private void RefreshChoices()
    {
        var pinned = Items.Select(i => i.ActionId).ToHashSet();
        var wanted = _engine.Actions.Where(a => !pinned.Contains(a.Id))
            .OrderBy(a => _recent.IndexOf(a.Id) is var i && i < 0 ? int.MaxValue : i).ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(a => new PinChoice(a.Id, (a.Group.Length > 0 ? $"{a.Name} ({a.Group})" : a.Name) + (_recent.Contains(a.Id) ? " · run recently" : ""))).ToList();
        if (wanted.SequenceEqual(Choices)) return;
        var chosen = Choice?.Id;
        Choices.Clear();
        foreach (var c in wanted) Choices.Add(c);
        Choice = Choices.FirstOrDefault(c => c.Id == chosen);
        OnPropertyChanged(nameof(HasChoices));
    }
}
