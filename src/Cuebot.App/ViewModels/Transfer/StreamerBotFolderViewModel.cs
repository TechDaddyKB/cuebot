using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.App.Shell;
using Cuebot.Core.Desktop.Clipboard;
using Cuebot.Core.Logging;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.StreamerBot.Folder;

namespace Cuebot.App.ViewModels.Transfer;

/// <summary>
/// "Everything from Streamer.bot" on the Import tab: reads its folder or a backup zip, lists what comes along next to the actions
/// and commands, and carries the import out. The items themselves are reviewed in <see cref="ImportExportViewModel"/>.
/// </summary>
public sealed class StreamerBotFolderViewModel : ObservableObject, IAsyncDisposable
{
    private readonly StreamerBotFolderImport _import;
    private readonly IClipboardService? _clipboard;
    private readonly AppLog? _log;
    private StreamerBotFolderPlan? _plan;
    private string? _foundFolder, _waitingPath;
    private string _copyStatus = "";

    public StreamerBotFolderViewModel(StreamerBotFolderImport import, IClipboardService? clipboard = null, AppLog? log = null)
    {
        (_import, _clipboard, _log) = (import, clipboard, log);
        UseFoundCommand = new AsyncRelayCommand(() => FoundFolder is { } folder ? OpenAsync(folder) : Task.CompletedTask);
        ClosedCommand = new AsyncRelayCommand(() => _waitingPath is { } path ? OpenAsync(path) : Task.CompletedTask);
        ReadAnywayCommand = new AsyncRelayCommand(() => _waitingPath is { } path ? ReadAsync(path) : Task.CompletedTask);
        DoNotReadCommand = new RelayCommand(() => SetWaiting(null));
        CopyToDoCommand = new AsyncRelayCommand(CopyToDoAsync);
        DoneCommand = new RelayCommand<string>(Done);
    }

    /// <summary>A folder was read and is ready to review.</summary>
    public event Action<StreamerBotFolderPlan>? Opened;

    /// <summary>Something to tell in the page's status line.</summary>
    public event Action<string>? Said;

    /// <summary>Looks whether Streamer.bot runs; tests replace it.</summary>
    internal Func<StreamerBotProgram> Find { get; set; } = StreamerBotProgram.Find;

    /// <summary>Reading or importing.</summary>
    public MoveWork Work { get; } = new();

    /// <summary>The folder Streamer.bot runs from, when that is certain.</summary>
    public string? FoundFolder
    {
        get => _foundFolder;
        private set
        {
            if (!SetProperty(ref _foundFolder, value)) return;
            OnPropertyChanged(nameof(HasFoundFolder));
            OnPropertyChanged(nameof(FoundText));
        }
    }

    public bool HasFoundFolder => FoundFolder is not null;
    public string FoundText => $"Found on this computer: {FoundFolder}";

    /// <summary>A folder was chosen while Streamer.bot runs: it has to be closed first.</summary>
    public bool AsksToClose => _waitingPath is not null;

    public IAsyncRelayCommand UseFoundCommand { get; }
    public IAsyncRelayCommand ClosedCommand { get; }
    public IAsyncRelayCommand ReadAnywayCommand { get; }
    public IRelayCommand DoNotReadCommand { get; }

    public ObservableCollection<StreamerBotPartViewModel> Parts { get; } = [];
    public bool HasParts => Parts.Count > 0;

    /// <summary>How many things the ticked parts bring that Cuebot has with something else in it.</summary>
    public int Clashes => Parts.Where(p => p.Include).Sum(p => p.Clashes);
    public bool HasClashes => Clashes > 0;
    public string ClashText => Clashes == 1 ? "Cuebot already has 1 of these with something else in it. Which one should it use?"
        : $"Cuebot already has {Clashes.ToString("N0", CultureInfo.CurrentCulture)} of these with something else in them. Which ones should it use?";

    public bool KeepsMine
    {
        get => _plan is not { Replace: true };
        set => SetReplace(!value);
    }

    public bool TakesTheirs
    {
        get => _plan is { Replace: true };
        set => SetReplace(value);
    }

    /// <summary>What the import left for the user; it comes back with the page until each line is done.</summary>
    public ObservableCollection<string> ToDo { get; } = [];
    public bool HasToDo => ToDo.Count > 0;
    public IAsyncRelayCommand CopyToDoCommand { get; }
    public IRelayCommand<string> DoneCommand { get; }

    public string CopyStatus
    {
        get => _copyStatus;
        private set => SetProperty(ref _copyStatus, value);
    }

    /// <summary>The page is shown: looks for a folder to offer.</summary>
    public async Task LookAsync() => FoundFolder = (await Task.Run(Find)).Folder ?? FoundFolder;   // it stays offered when Streamer.bot was closed

    /// <summary>Folders or files dropped on the page; null for one that is not on this computer.</summary>
    public Task DropAsync(IReadOnlyList<string?> paths)
    {
        if (paths.Count != 1) Said?.Invoke("Drop one folder or one zip, not several at once.");
        else return ChooseAsync(paths[0]);
        return Task.CompletedTask;
    }

    /// <summary>A picked folder or zip; null when it is not on this computer.</summary>
    public Task ChooseAsync(string? path)
    {
        if (path is not null) return OpenAsync(path);
        Said?.Invoke("Copy it to this computer first, then choose it again.");
        return Task.CompletedTask;
    }

    /// <summary>Reads the folder or zip, unless Streamer.bot runs: then it asks to close it first.</summary>
    public async Task OpenAsync(string path)
    {
        if (Work.IsOn) return;
        // A zip does not change any more, but the newest data of a folder can still be only in the program's memory.
        if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) && (await Task.Run(Find)).IsRunning)
        {
            Said?.Invoke(AsksToClose ? "Streamer.bot is still running. Look for its icon next to the clock, too." : "");
            SetWaiting(path);
            return;
        }
        await ReadAsync(path);
    }

    private async Task ReadAsync(string path)
    {
        SetWaiting(null);
        StreamerBotFolderPlan? plan = null;
        try
        {
            if (!await Work.RunAsync("Reading your Streamer.bot data", "Cuebot only reads. Nothing in Streamer.bot or Cuebot changes.", canCancel: true, (_, cancel) =>
            {
                plan = _import.Open(path, cancel);
                cancel.ThrowIfCancellationRequested();
                return Task.CompletedTask;
            }) || plan is null) return;
        }
        catch (OperationCanceledException)
        {
            Said?.Invoke("Stopped. Nothing was changed.");
            return;
        }
        catch (Exception ex) when (ex is StreamerBotFolderException or TransferFormatException)
        {
            Said?.Invoke(ex.Message);
            return;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            // Only the kind of error: its message could quote a viewer's data.
            _log?.Error("Import", $"Could not read a Streamer.bot folder ({ex.GetType().Name})");
            Said?.Invoke($"Cuebot could not read this Streamer.bot data ({ex.GetType().Name}). Nothing was changed.");
            return;
        }
        if (plan.Items is null or { Items.Count: 0 } && plan.Parts.Count == 0)
        {
            Said?.Invoke("There is nothing in it that Cuebot can bring over.");
            return;
        }
        Opened?.Invoke(plan);
    }

    /// <summary>Shows the parts of <paramref name="plan"/>; null closes them.</summary>
    internal void Show(StreamerBotFolderPlan? plan)
    {
        if (_plan is { } old && old != plan) old.Source.Dispose();   // what was taken out of a zip is not needed any more
        _plan = plan;
        Parts.Clear();
        foreach (var part in plan?.Parts ?? []) Parts.Add(new StreamerBotPartViewModel(part, RaiseParts));
        OnPropertyChanged(nameof(HasParts));
        RaiseParts();
    }

    /// <summary>Carries out the plan that is shown. Null, with nothing done, while something else runs or Cuebot closes.</summary>
    internal async Task<StreamerBotFolderResult?> ApplyAsync(ImportOptions options)
    {
        if (_plan is not { } plan) return null;
        StreamerBotFolderResult? result = null;
        await Work.RunAsync("Bringing your Streamer.bot data over",
            options.ContinueWithoutBackup ? "A lot of data can take a while. If you cancel, everything goes back to how it was."
                : "Cuebot makes a backup first. A lot of data can take a while. If you cancel, everything goes back to how it was.",
            canCancel: true, async (_, cancel) => result = await _import.ApplyAsync(plan, options, cancel).ConfigureAwait(false));
        return result;
    }

    internal void ShowToDo(IEnumerable<string> tasks)
    {
        ToDo.Clear();
        foreach (var task in tasks.Distinct()) ToDo.Add(task);
        CopyStatus = "";
        OnPropertyChanged(nameof(HasToDo));
    }

    private void Done(string? task)
    {
        if (task is null || !ToDo.Remove(task)) return;
        _import.ToDoDone(task);
        CopyStatus = "";
        OnPropertyChanged(nameof(HasToDo));
    }

    private async Task CopyToDoAsync()
    {
        if (_clipboard is not { IsAvailable: true })
        {
            CopyStatus = "The clipboard is not available.";
            return;
        }
        await _clipboard.SetTextAsync(string.Join(Environment.NewLine, ToDo.Select(t => "- " + t)));
        CopyStatus = "Copied.";
    }

    private void SetWaiting(string? path)
    {
        _waitingPath = path;
        OnPropertyChanged(nameof(AsksToClose));
    }

    private void SetReplace(bool replace)
    {
        if (_plan is null || _plan.Replace == replace) return;
        _plan.Replace = replace;
        OnPropertyChanged(nameof(KeepsMine));
        OnPropertyChanged(nameof(TakesTheirs));
    }

    private void RaiseParts()
    {
        foreach (var name in new[] { nameof(Clashes), nameof(HasClashes), nameof(ClashText), nameof(KeepsMine), nameof(TakesTheirs) }) OnPropertyChanged(name);
    }

    /// <summary>Cuebot closes: an import that runs is put back or finished first.</summary>
    public async ValueTask DisposeAsync()
    {
        await Work.CloseAsync().ConfigureAwait(false);
        _plan?.Source.Dispose();
    }
}

/// <summary>One kind of data under "Also in this folder", with its tick.</summary>
public sealed class StreamerBotPartViewModel(StreamerBotPartPlan plan, Action changed) : ObservableObject
{
    public string Title => plan.Title;
    public string Text => plan.Text;
    public int Clashes => plan.Clashes;
    public bool HasClashes => Clashes > 0;
    public string ClashText => $"{Clashes.ToString("N0", CultureInfo.CurrentCulture)} already different in Cuebot";
    public IReadOnlyList<string> Notes => plan.Notes;
    public bool HasNotes => Notes.Count > 0;
    public string NotesHeader => Notes.Count == 1 ? "1 note" : $"{Notes.Count} notes";
    public string NotesSpoken => $"{Title}: {NotesHeader}";

    public bool Include
    {
        get => plan.Include;
        set
        {
            if (plan.Include == value) return;
            plan.Include = value;
            OnPropertyChanged();
            changed();
        }
    }
}
