using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.App.ViewModels.Transfer;

/// <summary>A task of the to-do list. Its tick is saved at once.</summary>
public sealed class MoveToDoRow(ImportToDoItem task, MovePlace? place, Func<Guid, bool, bool> setDone, Action<MovePlace> open, Action changed) : ObservableObject
{
    private bool _done = task.Done;

    public string Text => task.Text;
    public string For { get; } = task.Count switch { 0 => "", 1 => "For 1 item", var n => $"For {n.ToString("N0", CultureInfo.CurrentCulture)} items" };
    public bool HasFor => For.Length > 0;
    public bool HasPlace => place is not null;
    public string OpenText => place is null ? "" : $"Open {place.Page}";
    public string Spoken => $"{Text} {For}".TrimEnd();
    public IRelayCommand OpenCommand { get; } = new RelayCommand(() => { if (place is not null) open(place); });

    public bool Done
    {
        get => _done;
        set
        {
            if (value == _done || !setDone(task.Id, value)) return;
            SetProperty(ref _done, value);
            changed();
        }
    }
}

/// <summary>An imported action that has to be read before it may run.</summary>
public sealed class MoveApproveRow(ActionDefinition action, Action<Guid> open)
{
    public string Name => action.Name;
    public string OpenSpoken => $"Open the action {action.Name}";
    public IRelayCommand OpenCommand { get; } = new RelayCommand(() => open(action.Id));
}

public sealed class MoveReadyRow(ImportedOffItem item, Func<ImportedOffItem, Task> dismiss)
{
    public string Name => (item.Kind switch { TransferKind.Action => "Action", TransferKind.Command => "Command", _ => "Timer group" }) + " · " + item.Name;
    public string DismissSpoken => $"Keep {Name} off and remove it from this list";
    public IAsyncRelayCommand DismissCommand { get; } = new AsyncRelayCommand(() => dismiss(item));
}

/// <summary>After an import, also after a restart: its result, what is left to do, the waiting viewers, and switching, undoing or finishing.</summary>
public sealed class MoveAfterViewModel : ObservableObject, IAsyncDisposable
{
    private readonly ProfileImportService _service;
    private readonly ImportedViewers _viewers;
    private readonly ProfileService _profile;
    private readonly CommandStore _commands;
    private readonly TransferService _transfer;
    private IReadOnlyList<ImportedOffItem> _off = [];
    private MoveConfirm? _confirm;
    private string _message = "", _error = "", _advice = "";
    private int _asked;
    private Task _reading = Task.CompletedTask;
    private ProfileImportUndoLimit? _limit;
    private bool _undoCheckFailed;
    private ProfileImportFinish? _finish;

    public MoveAfterViewModel(ProfileImportService service, ImportedViewers viewers, ProfileService profile, CommandStore commands, TransferService transfer, MoveWaitingViewModel waiting)
    {
        (_service, _viewers, _profile, _commands, _transfer, Waiting) = (service, viewers, profile, commands, transfer, waiting);
        UndoCommand = new AsyncRelayCommand(AskToUndoAsync, () => CanUndo && !Work.IsOn);
        FinishCommand = new AsyncRelayCommand(AskToFinishAsync, () => CanFinish && !Work.IsOn);
        SwitchCommand = new RelayCommand(AskToSwitch, () => !Work.IsOn);
        SwitchOnCommand = new AsyncRelayCommand(SwitchOnAsync, () => ReadyCount > 0 && !Work.IsOn);
        ShowWaitingCommand = new AsyncRelayCommand(Waiting.OpenAsync);
        NewBackupCommand = new RelayCommand(() => NewBackupRequested?.Invoke());
        Work.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MoveWork.IsOn)) Raise(); };
        Waiting.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName != nameof(MoveWaitingViewModel.IsShown)) return;
            Raise();
            if (!Waiting.IsShown) _ = RefreshAsync();
        };
    }

    public event Action<MovePlace>? PlaceRequested;
    public event Action<Guid>? ActionRequested;
    public event Action? NewBackupRequested;

    public MoveWork Work { get; } = new();
    public MoveWaitingViewModel Waiting { get; }

    public MoveConfirm? Confirm
    {
        get => _confirm;
        private set
        {
            if (SetProperty(ref _confirm, value)) Raise();
        }
    }

    public bool HasConfirm => Confirm is not null;
    public bool IsOpen => Confirm is null && !Work.IsOn && !Waiting.IsShown;

    /// <summary>There is an import to look after.</summary>
    public bool HasImport { get; private set; }

    /// <summary>One line about it, for the start of the tab.</summary>
    public string Summary { get; private set; } = "";

    /// <summary>What happened last.</summary>
    public string Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    public string Error
    {
        get => _error;
        private set => SetProperty(ref _error, value);
    }

    public string Advice
    {
        get => _advice;
        private set => SetProperty(ref _advice, value);
    }

    // ---- the result, until Cuebot closes ----

    public bool HasResult => ResultRows.Count > 0;
    public IReadOnlyList<MoveStatusRow> ResultRows { get; private set; } = [];

    // ---- to do ----

    public IReadOnlyList<MoveToDoRow> ToDo { get; private set; } = [];
    public bool HasToDo => ToDo.Count > 0;
    public string ToDoText => ToDo.Count(t => !t.Done) is var left && left == 0 ? "All done" : left == 1 ? "1 thing left" : $"{N(left)} things left";

    // ---- to approve ----

    public IReadOnlyList<MoveApproveRow> ToApprove { get; private set; } = [];
    public bool HasToApprove => ToApprove.Count > 0;
    public string ApproveText => ToApprove.Count == 1 ? "1 imported action waits for you. Open it, read its steps and approve it. Until then it cannot run."
        : $"{N(ToApprove.Count)} imported actions wait for you. Open each one, read its steps and approve it. Until then it cannot run.";

    /// <summary>Approved, and still off although it was on in the other bot.</summary>
    public IReadOnlyList<MoveReadyRow> ReadyRows { get; private set; } = [];
    public int ReadyCount => ReadyRows.Count;
    public bool HasReady => ReadyCount > 0;
    public string ReadyText => ReadyCount == 1 ? "1 thing that you have approved was on in your other bot and is still off here."
        : $"{N(ReadyCount)} things that you have approved were on in your other bot and are still off here.";

    // ---- viewers ----

    public int WaitingCount { get; private set; }
    public bool HasWaiting => WaitingCount > 0;
    public string WaitingText => WaitingCount == 1 ? "1 viewer waits for their points and watch time." : $"{N(WaitingCount)} viewers wait for their points and watch time.";

    // ---- switching ----

    public bool CanSwitch { get; private set; }
    public bool HasSwitched { get; private set; }
    public string SwitchTitle => HasSwitched ? "You have switched to Cuebot" : "Stop using your other bot";
    public string SwitchText { get; private set; } = "";
    public string SwitchButton => HasSwitched ? "I still use my other bot…" : "I have switched…";

    // ---- undo and finish ----

    public bool CanUndo => _limit is not null || _undoCheckFailed;
    public bool CanFinish => _finish is not null;
    public bool HasEnd => CanUndo || CanFinish;
    public string UndoText => _undoCheckFailed
        ? "Cuebot could not check the undo. Close any other program using its files and try again."
        : _limit is { } limit
        ? $"Imported on {Date(limit.ImportedAt)}. You can undo it until {Date(limit.Ends)}. After that Cuebot deletes what it keeps for the undo. Everything you imported stays."
        : "The last import can no longer be undone.";

    /// <summary>The undo ends soon.</summary>
    public string Notice => _limit is { EndsSoon: true } limit ? $"You can undo your import only until {Date(limit.Ends)}. If you are happy with it, there is nothing to do." : "";
    public bool HasNotice => Notice.Length > 0;

    public IAsyncRelayCommand UndoCommand { get; }
    public IAsyncRelayCommand FinishCommand { get; }
    public IRelayCommand SwitchCommand { get; }
    public IAsyncRelayCommand SwitchOnCommand { get; }
    public IAsyncRelayCommand ShowWaitingCommand { get; }
    public IRelayCommand NewBackupCommand { get; }

    /// <summary>Shows what an import just did.</summary>
    internal Task ShowAsync(ProfileImportResult result)
    {
        ResultRows = MoveStatusRow.After(result.Plan);
        (Error, Advice) = ("", "");
        Message = "The import is done." + (result.Backup is null ? "" : " Cuebot made a backup of itself first, which you find under Settings > Settings > Backups.");
        return RefreshAsync();
    }

    /// <summary>The page is opened from the start of the tab.</summary>
    internal Task OpenAsync()
    {
        (Message, Error, Advice) = ("", "", "");
        return RefreshAsync();
    }

    /// <summary>Looks again at what there is. The latest call wins, and every caller waits for it.</summary>
    public Task RefreshAsync() => _reading = ReadAsync();

    /// <summary>The latest look, for whoever has to wait until the files are free.</summary>
    internal Task Reading => _reading;

    private async Task ReadAsync()
    {
        var turn = ++_asked;
        IReadOnlyList<ImportedOffItem> off = [];
        ProfileImportUndoLimit? limit = null;
        ProfileImportFinish? finish = null;
        var checkingUndo = true;
        var undoCheckFailed = false;
        await Task.Run(async () =>
        {
            try
            {
                limit = await _service.CheckUndoLimitAsync().ConfigureAwait(false);
                checkingUndo = false;
                finish = _service.PreviewFinish();
                off = await _service.AwaitingSwitchAsync().ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                // Another Cuebot has the folder, or the disk is full. It is tried again the next time.
                undoCheckFailed = checkingUndo && _service.CanRetryUndoCheck;
            }
        });
        if (turn != _asked)
        {
            await _reading;
            return;
        }
        (_limit, _finish, _undoCheckFailed) = (limit, finish, undoCheckFailed);
        WaitingCount = _viewers.WaitingCount;
        ToDo = [.. _service.ToDo.Select(task => (Task: task, Place: MovePlace.Of(task)))
            .Where(item => HasWaiting || item.Place != MovePlace.WaitingList)
            .Select(item => new MoveToDoRow(item.Task, item.Place, _service.SetDone, Go, () => OnPropertyChanged(nameof(ToDoText))))];
        ToApprove = [.. _profile.Snapshot.Actions.Where(a => a.Review is { FromProfile: true } && StepApproval.IsLocked(a)).OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
            .Select(a => new MoveApproveRow(a, id => ActionRequested?.Invoke(id)))];
        _off = off;
        ReadyRows = [.. Ready().Select(i => new MoveReadyRow(i, DismissAsync))];
        HasSwitched = _viewers.Switched is not null;
        CanSwitch = _viewers.Finished is null && (HasSwitched || finish is { Switches: true });
        SwitchText = _viewers.Switched is not { } since ? "Tell Cuebot when you no longer use your other bot. From then on the points and watch time in Cuebot count, and a later import leaves them alone."
            : $"Since {Date(since)} the points and watch time in Cuebot count. A later import leaves them alone."
                + (_viewers.Finished is null ? "" : " You finished the import, so this cannot be changed any more.");
        HasImport = _service.HasImported || limit is not null || finish is not null || WaitingCount > 0;
        Summary = string.Join(" ", new[]
        {
            limit is null ? "" : $"Imported on {Date(limit.ImportedAt)}.", HasToDo ? $"To do: {ToDoText.ToLower(CultureInfo.CurrentCulture)}." : "",
            HasToApprove ? ToApprove.Count == 1 ? "1 action waits for your approval." : $"{N(ToApprove.Count)} actions wait for your approval." : "", HasWaiting ? WaitingText : "", HasReady ? $"Ready to switch on: {N(ReadyCount)}." : "",
        }.Where(t => t.Length > 0));
        if (Summary.Length == 0) Summary = "There is nothing left to do.";
        foreach (var name in new[]
        {
            nameof(HasImport), nameof(Summary), nameof(HasResult), nameof(ResultRows), nameof(ToDo), nameof(HasToDo), nameof(ToDoText), nameof(ToApprove), nameof(HasToApprove), nameof(ApproveText),
            nameof(ReadyRows), nameof(ReadyCount), nameof(HasReady), nameof(ReadyText), nameof(WaitingCount), nameof(HasWaiting), nameof(WaitingText), nameof(CanSwitch), nameof(HasSwitched), nameof(ShowsSwitch),
            nameof(SwitchTitle), nameof(SwitchText), nameof(SwitchButton), nameof(CanUndo), nameof(CanFinish), nameof(HasEnd), nameof(UndoText), nameof(Notice), nameof(HasNotice),
        }) OnPropertyChanged(name);
        Raise();
    }

    public bool ShowsSwitch => CanSwitch || HasSwitched;

    private void Go(MovePlace place)
    {
        if (place == MovePlace.WaitingList) ShowWaitingCommand.Execute(null);
        else PlaceRequested?.Invoke(place);
    }

    // ---- switching on what was read ----

    private List<ImportedOffItem> Ready()
    {
        if (_off.Count == 0) return [];
        var actions = _profile.Snapshot.Actions;
        var byId = actions.ToDictionary(a => a.Id);
        var commands = _commands.Snapshot.Where(c => !c.Enabled).Select(c => c.Id).ToHashSet();
        var byCommand = actions.SelectMany(a => a.Triggers.Select(t => (Command: t.Settings.GetValueOrDefault("command", ""), Action: a))).Where(t => t.Command.Length > 0)
            .ToLookup(t => t.Command, t => t.Action, StringComparer.OrdinalIgnoreCase);
        var timers = _profile.Snapshot.TimerGroups.Where(g => !g.Enabled).ToDictionary(g => g.Id);
        bool Read(ActionDefinition? action) => action is not null && !StepApproval.IsLocked(action);
        return [.. _off.Where(i => i.Kind switch
        {
            TransferKind.Action => byId.GetValueOrDefault(i.Id) is { Enabled: false } action && Read(action),
            TransferKind.Command => commands.Contains(i.Id) && byCommand[i.Id.ToString("D")] is var run && run.Any() && run.All(Read),
            TransferKind.TimerGroup => timers.GetValueOrDefault(i.Id) is { } group && group.Members.All(m => m.ActionId is not { } id || Read(byId.GetValueOrDefault(id))),
            _ => false,
        })];
    }

    private Task DismissAsync(ImportedOffItem item) => TryAsync("Saving", async () =>
    {
        await _service.DismissAsync(item).ConfigureAwait(false);
        return "It stays off. You can switch it on yourself later.";
    });

    private async Task SwitchOnAsync()
    {
        try
        {
            var ready = Ready();
            var stillOff = (await _service.AwaitingSwitchAsync()).Select(i => i.Id).ToHashSet();
            ready.RemoveAll(i => !stillOff.Contains(i.Id));
            var missing = _transfer.Recheck(ready).Select(u => u.Id).ToHashSet();
            var on = await _transfer.EnableAsync([.. ready.Where(i => !missing.Contains(i.Id))]);
            Message = (on == 1 ? "1 thing is on now." : $"{N(on)} things are on now.")
                + (missing.Count == 0 ? "" : $" {(missing.Count == 1 ? "1 still needs something" : $"{N(missing.Count)} still need something")}, like a file or a connection. See the to-do list.");
        }
        catch (Exception ex) when (ex is ImportUnresolvedException or ImportProfileChangedException or ImportStaleException or ImportFailedException or IOException or UnauthorizedAccessException)
        {
            Message = "Something in your Cuebot changed meanwhile. Try again.";
        }
        await RefreshAsync();
    }

    // ---- switching, undoing, finishing ----

    private void AskToSwitch() => Confirm = HasSwitched
        ? new("Do you still use your other bot?",
            [
                "Points and watch time can then come in from a newer backup again.",
                "The next import puts the numbers of that backup in place. What your viewers earned, spent or watched in Cuebot since the first import is replaced then.",
                "Right now nothing changes.",
            ], "Yes, I still use it", () => Confirm = null, () => SwitchAsync(false))
        : new("Have you switched to Cuebot?",
            [
                "From now on the points and watch time in Cuebot count. A later import no longer changes them. Commands and everything else can still come in.",
                "If you want a last import with the newest numbers, do that first.",
                "Do not forget to turn on earning on the Points page, and to stop your other bot.",
                "A wrong click is no problem: you can take this back here until you finish the import.",
            ], "Yes, I have switched", () => Confirm = null, () => SwitchAsync(true));

    private Task SwitchAsync(bool switched) => TryAsync("Saving", () =>
    {
        _viewers.SetSwitched(switched);
        return Task.FromResult(switched ? "Good. From now on the points and watch time in Cuebot count." : "Points and watch time can come in from a newer backup again.");
    });

    private async Task AskToUndoAsync()
    {
        ProfileImportUndo? undo = null;
        await TryAsync("Looking at the import", async () =>
        {
            if (_undoCheckFailed && await _service.CheckUndoLimitAsync().ConfigureAwait(false) is null) return "";
            undo = _service.PreviewUndo();
            return "";
        });
        if (undo is not { } u) return;
        Confirm = new("Undo the import?",
            [
                u.Removed == 0 ? "" : u.Removed == 1 ? "1 imported thing is removed." : $"{N(u.Removed)} imported things are removed.",
                u.PutBack == 0 ? "" : u.PutBack == 1 ? "1 thing goes back to what it was before." : $"{N(u.PutBack)} things go back to what they were before.",
                "This counts Cuebot items. A command and its action are counted separately. Viewers are not included in these counts.",
                u.RestoresViewers ? "Points, watch time, notes and strikes of your viewers go back to what they were before the import." : "",
                .. u.Lost,
                u.RestoresViewers && _viewers.Switched > u.ImportedAt ? "You said that you have switched to Cuebot. That is taken back too." : "",
                u.Kept.Count == 0 ? "" : $"This stays, because you changed it since: {Names(u.Kept)}.",
                u.StillUsing.Count == 0 ? "" : $"These use something that goes away, so look at them afterwards: {Names(u.StillUsing)}.",
                "You can import the backup again later.",
            ], "Undo the import", () => Confirm = null, () => UndoAsync(u));
    }

    private Task UndoAsync(ProfileImportUndo expected) => TryAsync("Undoing the import", async progress =>
    {
        var undo = await _service.UndoAsync(progress, expected).ConfigureAwait(false);
        return undo is null ? "There was nothing to undo any more." : "The import was undone."
            + (undo.Kept.Count == 0 ? "" : $" This stays, because you changed it: {Names(undo.Kept)}.");
    }, clearResult: true);

    private async Task AskToFinishAsync()
    {
        ProfileImportFinish? finish = null;
        await TryAsync("Looking at the import", () =>
        {
            finish = _service.PreviewFinish();
            return Task.FromResult("");
        });
        if (finish is not { } f) return;
        Confirm = new("Finish the import for good?",
            [
                "Everything you imported stays.",
                f.ImportedAt is { } at ? $"You can no longer undo the import of {Date(at)}." : "",
                f.WaitingViewers == 0 ? "" : f.WaitingViewers == 1 ? "1 viewer still waits. What they had in your other bot is deleted, so they do not get it any more."
                    : $"{N(f.WaitingViewers)} viewers still wait. What they had in your other bot is deleted, so they do not get it any more.",
                f.Switches || HasSwitched ? "Points and watch time can never come in from a backup again. The numbers in Cuebot count." : "",
                "Cuebot deletes its working copies. Earlier Cuebot backups can still contain the waiting list, starting balances, imported points, watch time, notes and strikes. They exclude undo history. Delete them under Settings > Settings > Backups when you no longer need them.",
                "This cannot be taken back.",
            ], "Finish the import", () => Confirm = null, () => TryAsync("Finishing the import", async () =>
            {
                var done = await _service.FinishAsync(f).ConfigureAwait(false);
                return done is null ? "There was nothing to finish any more." : "The import is finished. Everything you imported stays.";
            }));
    }

    private Task TryAsync(string title, Func<Task<string>> work) => TryAsync(title, _ => work());

    private async Task TryAsync(string title, Func<IProgress<ProfileImportProgress>, Task<string>> work, bool clearResult = false)
    {
        (Message, Error, Advice) = ("", "", "");
        var said = "";
        try
        {
            if (!await Work.RunAsync(title, "You can use the rest of Cuebot. Commands, timers and points wait until this is done.", false, async (progress, _) => said = await work(progress).ConfigureAwait(false))) return;
            if (clearResult) (ResultRows, _off) = ([], []);
        }
        catch (ImportFailedException ex)
        {
            Error = ex.Message;
            Advice = MoveImportViewModel.AdviceFor(ex);
        }
        catch (Exception ex) when (ex is ImportStaleException or ImportProfileChangedException)
        {
            Error = "Something in your Cuebot changed meanwhile, so nothing was done.";
            Advice = "Try again.";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Error = "Cuebot could not do that.";
            Advice = "Check that the disk has free space and try again. If it happens again, close Cuebot and open it again: it then puts everything right.";
        }
        Message = said;
        await RefreshAsync();
    }

    private static string Names(IReadOnlyList<ImportKeptItem> items)
    {
        const int most = 8;
        return string.Join(", ", items.Take(most).Select(i => i.Name.Length > 0 ? i.Name : i.Kind)) + (items.Count > most ? $" and {N(items.Count - most)} more" : "");
    }

    private void Raise()
    {
        OnPropertyChanged(nameof(HasConfirm));
        OnPropertyChanged(nameof(IsOpen));
        UndoCommand.NotifyCanExecuteChanged();
        FinishCommand.NotifyCanExecuteChanged();
        SwitchCommand.NotifyCanExecuteChanged();
        SwitchOnCommand.NotifyCanExecuteChanged();
    }

    private static string Date(DateTimeOffset at) => at.ToLocalTime().ToString("d MMMM yyyy", CultureInfo.CurrentCulture);
    private static string N(long number) => number.ToString("N0", CultureInfo.CurrentCulture);

    public async ValueTask DisposeAsync() => await Work.CloseAsync().ConfigureAwait(false);
}
