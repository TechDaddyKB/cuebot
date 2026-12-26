using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core;

namespace Cuebot.App.ViewModels.Home;

/// <summary>How a check came out.</summary>
public enum CheckState
{
    /// <summary>It was measured, not long ago, and works.</summary>
    Passing,

    /// <summary>It does not work now.</summary>
    Blocked,

    /// <summary>It worked, but that was a while ago or before something changed.</summary>
    Stale,

    /// <summary>Nothing has been measured yet.</summary>
    Unverified,
}

/// <summary>What a check found: what to say, and the one thing that helps ("" when nothing needs help).</summary>
public sealed record CheckResult(CheckState State, string Detail, DateTimeOffset? CheckedAt = null, string FixLabel = "", Func<Task>? Fix = null);

/// <summary>A check of the profile, from what Cuebot knows already. Evaluating it never asks a service anything.</summary>
/// <param name="Id">Stable: the row keeps its place by it, and a check left out is remembered by it.</param>
public sealed record ReadinessCheck(string Id, string Name, Func<CheckResult> Evaluate);

/// <summary>One row of the panel. It stays the same object in the same place while its check is required.</summary>
public sealed partial class ReadinessRowViewModel(string id) : ObservableObject
{
    public string Id { get; } = id;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName), nameof(FixName))]
    private string _name = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(IsPassing), nameof(IsBlocked), nameof(IsStale), nameof(AccessibleName))]
    private CheckState _state = CheckState.Unverified;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _detail = "";

    /// <summary>"checked 24 s ago", or that it was never checked.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _checked = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFix), nameof(FixName))]
    private string _fixLabel = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(FixCommand))]
    private bool _isFixing;

    internal Func<Task>? FixAction { get; set; }

    /// <summary>In words anybody knows.</summary>
    public string StateText => State switch
    {
        CheckState.Passing => "Ready",
        CheckState.Blocked => "Not working",
        CheckState.Stale => "Check again",
        _ => "Not checked yet",
    };

    public bool IsPassing => State == CheckState.Passing;
    public bool IsBlocked => State == CheckState.Blocked;
    public bool IsStale => State == CheckState.Stale;
    public bool HasFix => FixLabel.Length > 0;
    public string FixName => $"{FixLabel}: {Name}";
    public string AccessibleName => $"{Name}: {StateText}. {Detail} {Checked}".Trim();

    private bool CanFix() => !IsFixing;

    [RelayCommand(CanExecute = nameof(CanFix))]
    private async Task Fix()
    {
        if (FixAction is not { } fix) return;
        IsFixing = true;
        try { await fix(); }
        finally { IsFixing = false; }
    }
}

/// <summary>A check in the "Choose checks" list.</summary>
public sealed partial class CheckChoiceViewModel(ReadinessCheck check, bool required, Action<string, bool> changed) : ObservableObject
{
    public string Id => check.Id;
    public string Name => check.Name;

    [ObservableProperty] private bool _required = required;

    partial void OnRequiredChanged(bool value) => changed(check.Id, value);
}

/// <summary>
/// Is this profile ready for a stream? Each required check says in words whether it passes, is blocked, is stale or was
/// never verified, when that was, and one thing to do about it. Nothing here runs an action or goes live, and nothing is
/// polled: checks read what Cuebot knows, and OBS is asked one read-only question on demand.
/// </summary>
public sealed partial class ReadinessViewModel : ObservableObject
{
    private readonly DashboardMemory _memory;
    private readonly Func<IReadOnlyList<ReadinessCheck>> _checks;
    private readonly Func<Task>? _probe;
    private readonly TimeProvider _time;
    private string _choiceKey = "";

    /// <param name="memory">Remembers which checks are required.</param>
    /// <param name="checks">The checks of this profile as it is set up now, in a fixed order.</param>
    /// <param name="probe">Asks what can be asked cheaply (OBS's current scene); for "Refresh checks".</param>
    /// <param name="time">The clock (tests).</param>
    public ReadinessViewModel(DashboardMemory memory, Func<IReadOnlyList<ReadinessCheck>> checks, Func<Task>? probe = null, TimeProvider? time = null)
    {
        _memory = memory;
        _checks = checks;
        _probe = probe;
        _time = time ?? TimeProvider.System;
        Update();
    }

    public ObservableCollection<ReadinessRowViewModel> Rows { get; } = [];
    public ObservableCollection<CheckChoiceViewModel> Choices { get; } = [];

    public bool HasRows => Rows.Count > 0;

    /// <summary>Something was set up that can be checked. Before that the card stays folded: the checklist says what to do.</summary>
    public bool HasStarted => Rows.Any(r => r.Id != StreamChecks.NoChatYet);
    public bool HasChoices => Choices.Count > 0;

    [ObservableProperty] private string _summary = "";

    /// <summary>What is blocked, for the card's header ("" when nothing is).</summary>
    [ObservableProperty] private string _problem = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RefreshCommand))]
    private bool _isChecking;

    private bool CanRefresh() => !IsChecking;

    /// <summary>"Refresh checks": asks OBS for its current scene, then looks at everything again.</summary>
    [RelayCommand(CanExecute = nameof(CanRefresh))]
    private async Task Refresh()
    {
        IsChecking = true;
        try
        {
            if (_probe is not null) await _probe();
        }
        finally
        {
            IsChecking = false;
            Update();
        }
    }

    /// <summary>Looks at the checks again from what is known (UI thread). Rows keep their place.</summary>
    public void Update()
    {
        var all = _checks();
        RefreshChoices(all);
        var required = all.Where(c => !_memory.Settings.IgnoredChecks.Contains(c.Id)).ToList();
        Rows.SyncTo(required.Select(c => Rows.FirstOrDefault(r => r.Id == c.Id) ?? new ReadinessRowViewModel(c.Id)).ToArray());
        var now = _time.GetUtcNow();
        for (var i = 0; i < required.Count; i++)
        {
            var (row, result) = (Rows[i], required[i].Evaluate());
            row.Name = required[i].Name;
            row.State = result.State;
            row.Detail = result.Detail;
            row.Checked = result.CheckedAt is { } at ? "Checked " + Ago(now - at) + "." : "Never checked.";
            row.FixAction = result.Fix;
            row.FixLabel = result.Fix is null ? "" : result.FixLabel;
        }
        var passing = Rows.Count(r => r.IsPassing);
        Summary = Rows.Count == 0 ? "No checks chosen" : !HasStarted ? "Sign in first" : $"{passing} of {Rows.Count} ready";
        var blocked = Rows.Where(r => r.IsBlocked).Select(r => r.Name).ToList();
        Problem = blocked.Count == 0 ? "" : $"{Summary}, not working: {string.Join(", ", blocked)}";
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(HasStarted));
    }

    private void RefreshChoices(IReadOnlyList<ReadinessCheck> all)
    {
        var key = string.Join('\n', all.Select(c => $"{c.Id}|{c.Name}"));
        if (key == _choiceKey) return;
        _choiceKey = key;
        Choices.Clear();
        foreach (var check in all) Choices.Add(new CheckChoiceViewModel(check, !_memory.Settings.IgnoredChecks.Contains(check.Id), Require));
        OnPropertyChanged(nameof(HasChoices));
    }

    private void Require(string id, bool required)
    {
        _memory.Settings.IgnoredChecks.Remove(id);
        if (!required) _memory.Settings.IgnoredChecks.Add(id);
        _memory.Save();
        Update();
    }

    internal static string Ago(TimeSpan age) => age.TotalSeconds < 5 ? "just now"
        : age.TotalSeconds < 60 ? $"{(int)age.TotalSeconds} s ago"
        : age.TotalMinutes < 60 ? $"{(int)age.TotalMinutes} min ago"
        : $"{(int)age.TotalHours} h ago";
}
