using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Actions;

namespace Cuebot.App.ViewModels.Actions;

/// <summary>One risky step the streamer has to read and tick before the action can be approved.</summary>
public sealed partial class StepApprovalViewModel(StepToApprove step, string name, string unseen, ActionReviewViewModel owner) : ObservableObject
{
    public StepToApprove Step { get; } = step;
    public string Name { get; } = name;
    public string Reason { get; } = StepApproval.Reason(step.Kind, step.LayerMode);

    /// <summary>What reading the step cannot tell (a value filled in when it runs, a file outside Cuebot); empty when nothing.</summary>
    public string Unseen { get; } = unseen;

    public bool HasUnseen => Unseen.Length > 0;
    public string ReadName => $"I have read {Name}";
    public string ShowName => $"Show {Name}";

    [ObservableProperty] private bool _isRead;

    partial void OnIsReadChanged(bool value) => owner.ApproveCommand.NotifyCanExecuteChanged();

    [RelayCommand]
    private void Show() => owner.Show(this);
}

/// <summary>
/// The lock of an imported action, or of an action that runs one: why it does not start, and the way to approve it. Every
/// step that can do harm is approved by itself. Approving keeps to what is shown: a step changed since is asked about again.
/// </summary>
public sealed partial class ActionReviewViewModel(ActionDefinition definition, Registry registry, ProfileService profile) : ObservableObject
{
    [GeneratedRegex(@"%[A-Za-z_~][^%\r\n]*%|~[A-Za-z_][^~\r\n]*~")]
    private static partial Regex Variable();
    [GeneratedRegex(@"\$\p{L}[\p{L}\p{Nd}_]*(?::[0-9]+\w*)?|%[A-Za-z_~][^%\r\n]*%|~[A-Za-z_][^~\r\n]*~")]
    private static partial Regex VariableOrOldCode();
    private ActionBlock? _block;

    /// <summary>A view should bring this step into view.</summary>
    public event Action<Guid>? ShowStepRequested;

    /// <summary>A view should open this action, which is the locked one.</summary>
    public event Action<Guid>? OpenActionRequested;

    public ObservableCollection<StepApprovalViewModel> Steps { get; } = [];

    /// <summary>The action does not start, because of itself or of an action it runs.</summary>
    public bool IsBlocked => _block is not null;

    /// <summary>It is this action that needs the approval.</summary>
    public bool IsLocked => _block is { IsDependent: false };

    public bool IsDependent => _block is { IsDependent: true };
    public bool HasSteps => Steps.Count > 0;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ToggleText))]
    private bool _expanded = true;

    public string ToggleText => Expanded ? "Hide" : "Review";

    [RelayCommand]
    private void Toggle() => Expanded = !Expanded;

    public string Title => _block switch
    {
        null => "",
        { IsDependent: true } b => $"Locked: it runs '{b.LockedName}'",
        { Approved: true } => "Locked: a step needs your approval",
        _ => "Locked: read this imported action first",
    };

    public string Text => _block switch
    {
        null => "",
        { IsDependent: true } b => $"'{b.LockedName}' came from an import and is not approved yet. This action does not start until it is.",
        _ when HasSteps => "Tick each step you trust. Approve lets the whole action run even if files or variables like a viewer’s message change.",
        _ => "Read every step first. Approve lets the whole action run.",
    };

    /// <summary>For the badge in the list.</summary>
    public string Tip => _block?.Message ?? "";

    public string OpenText => _block is { IsDependent: true } b ? $"Open '{b.LockedName}'" : "";

    /// <summary>Reads the state again (UI thread, after every change of the profile). Ticks stay on steps that did not change.</summary>
    public void Refresh()
    {
        var block = ActionReadiness.Of(profile.Snapshot, definition);
        var pending = block is { IsDependent: false } ? StepApproval.Pending(definition) : [];
        if (block == _block && pending.SequenceEqual(Steps.Select(s => s.Step))) return;
        if (block != _block) Expanded = true;
        _block = block;
        var read = Steps.Where(s => s.IsRead).Select(s => (s.Step.StepId, s.Step.Hash)).ToHashSet();
        Steps.Clear();
        foreach (var step in pending)
            Steps.Add(new StepApprovalViewModel(step, registry.GetSubAction(step.Type)?.DisplayName ?? step.Type, Unseen(step), this)
            {
                IsRead = read.Contains((step.StepId, step.Hash)),
            });
        OnPropertyChanged(string.Empty);   // everything here follows from the block
        ApproveCommand.NotifyCanExecuteChanged();
    }

    private string Unseen(StepToApprove step)
    {
        if (Find(definition.SubActions, step.StepId) is not { } found || registry.GetSubAction(step.Type) is not { } handler) return "";
        var values = handler.Parameters.Where(p => p.ResolveVariables && p.Kind != ParameterKind.Code)
            .Select(p => found.Parameters.GetValueOrDefault(p.Key) ?? p.DefaultValue);
        var pattern = definition.SourceText == true ? VariableOrOldCode() : Variable();
        var names = values.SelectMany(v => pattern.Matches(v ?? "").Select(m => m.Value)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        var notes = new List<string>();
        if (names.Length > 0)
            notes.Add($"Filled in only when it runs: {string.Join(", ", names)}. It may come from a viewer, so you cannot see here what it will be.");
        if (step.Kind is StepApprovalKind.Program or StepApprovalKind.File || found.Parameters.GetValueOrDefault("references") is { Length: > 0 })
            notes.Add("The file or program is outside Cuebot: what is in it can change after you approve.");
        return string.Join(" ", notes);

        static SubActionDefinition? Find(IEnumerable<SubActionDefinition> steps, Guid id)
        {
            foreach (var candidate in steps)
            {
                if (candidate.Id == id) return candidate;
                if (Find(candidate.Branches.Values.SelectMany(b => b), id) is { } inner) return inner;
            }
            return null;
        }
    }

    private bool CanApprove => IsLocked && Steps.All(s => s.IsRead);

    [RelayCommand(CanExecute = nameof(CanApprove))]
    private void Approve()
    {
        if (!CanApprove) return;
        StepApproval.Approve(definition, Steps.Select(s => s.Step.Hash).ToArray());
        profile.NotifyChanged();   // not an edit: undo keeps the approval, and steps it brings back are checked on their own
        Refresh();
    }

    [RelayCommand]
    private void OpenLocked()
    {
        if (_block is { IsDependent: true } b) OpenActionRequested?.Invoke(b.LockedId);
    }

    internal void Show(StepApprovalViewModel item)
    {
        Expanded = false;
        ShowStepRequested?.Invoke(item.Step.StepId);
    }
}
