using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Actions;

namespace Cuebot.App.ViewModels.History;

/// <summary>An action to run instead of a deleted one.</summary>
public sealed record RerunChoice(Guid Id, string Display);

/// <summary>
/// "Run current action with these variables" (History and Queues): runs at once when the action is as it was, asks first
/// when it changed since that run, and asks which action to run when it was deleted. Nothing is picked by name.
/// </summary>
public sealed partial class RerunPromptViewModel(ActionEngine engine, Action<string> status) : ObservableObject
{
    private ActionRunEntry? _entry;

    /// <summary>The definition the user was warned about; another edit after that asks again.</summary>
    private string _warnedHash = "";

    [ObservableProperty] private bool _isOpen;
    [ObservableProperty] private string _message = "";

    /// <summary>The action was deleted: the user picks another one.</summary>
    [ObservableProperty] private bool _isPicking;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConfirmCommand))]
    private RerunChoice? _choice;

    public ObservableCollection<RerunChoice> Choices { get; } = [];

    public Task StartAsync(ActionRunEntry entry)
    {
        Close();
        _entry = entry;
        var check = engine.CheckRequeue(entry.RunId);
        switch (check.State)
        {
            case RequeueState.Ready:
                return RunAsync(() => engine.RequeueAsync(entry.RunId), check.Action!, check.Action!.Name);
            case RequeueState.Changed:
                AskAboutChange(check);
                break;
            case RequeueState.ActionGone:
                AskForAction(entry);
                break;
            default:
                status("That run is no longer in the history.");
                break;
        }
        return Task.CompletedTask;
    }

    private void AskAboutChange(RequeueCheck check)
    {
        _warnedHash = check.CurrentHash;
        Message = $"This action changed since that run. '{check.Action!.Name}' will run as it is now.";
        Open(picking: false);
    }

    private void AskForAction(ActionRunEntry entry)
    {
        Choices.Clear();
        foreach (var action in engine.Actions.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase))
            Choices.Add(new RerunChoice(action.Id, action.Group.Length > 0 ? $"{action.Name} ({action.Group})" : action.Name));
        Message = $"The action of this run, '{entry.ActionName}', was deleted. To use its variables, choose another action to run.";
        Open(picking: true);
    }

    private void Open(bool picking)
    {
        status("");
        Choice = null;   // never preselected: an action with the old name is still a different action
        IsPicking = picking;
        IsOpen = true;
        ConfirmCommand.NotifyCanExecuteChanged();
    }

    private bool CanConfirm => IsOpen && (!IsPicking || Choice is not null);

    // Completes when the new run ends (it may wait in a paused queue), so allow another one meanwhile.
    [RelayCommand(CanExecute = nameof(CanConfirm), AllowConcurrentExecutions = true)]
    private Task Confirm()
    {
        if (_entry is not { } entry) return Task.CompletedTask;
        if (IsPicking)
        {
            if (Choice is not { } choice) return Task.CompletedTask;
            Close();
            return RunAsync(() => engine.RequeueAsAsync(entry.RunId, choice.Id), engine.Actions.FirstOrDefault(a => a.Id == choice.Id), choice.Display);
        }
        var check = engine.CheckRequeue(entry.RunId);
        if (check.State == RequeueState.Changed && check.CurrentHash == _warnedHash)
        {
            Close();
            return RunAsync(() => engine.RequeueAsync(entry.RunId), check.Action!, check.Action!.Name);
        }
        return StartAsync(entry);   // edited again or deleted meanwhile
    }

    [RelayCommand]
    private void Cancel() => Close();

    /// <summary>Another run was selected: the question was about the old one.</summary>
    public void CloseUnless(Guid runId)
    {
        if (_entry?.RunId != runId) Close();
    }

    private void Close()
    {
        IsOpen = false;
        _entry = null;
        ConfirmCommand.NotifyCanExecuteChanged();
    }

    private async Task RunAsync(Func<Task<bool>> run, ActionDefinition? action, string name)
    {
        if (action is not null && engine.WhyBlocked(action) is { } block)
        {
            status(block.Message);
            return;
        }
        status($"Started '{name}' as it is now, with the variables of that run.");
        try
        {
            if (!await run()) status($"'{name}' did not finish. The Dashboard log says why.");
        }
        catch (OperationCanceledException)
        {
            // Cancelled from here or by clearing its queue; the history shows it.
        }
    }
}
