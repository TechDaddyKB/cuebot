using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Collections;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Desktop.Clipboard;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.App.ViewModels.Transfer;

/// <summary>What the tab shows.</summary>
public enum MoveReportStage { Start, Busy, Result, Import, After }

/// <summary>One of several profiles in a folder.</summary>
public sealed class MoveProfileChoice(SourceProfileChoice choice, Func<string, Task> check)
{
    public string Title { get; } = $"Changed {choice.Changed.ToLocalTime().ToString("g", CultureInfo.CurrentCulture)}, {Math.Max(1, choice.Bytes / 1024).ToString("N0", CultureInfo.CurrentCulture)} KB";
    public string FileName => choice.FileName;
    public string Label => string.IsNullOrEmpty(choice.Name) ? FileName : $"{choice.Name} · {FileName}";
    public string Spoken => $"Check the profile {Label}. {Title}";
    public IAsyncRelayCommand CheckCommand { get; } = new AsyncRelayCommand(() => check(choice.Path));
}

/// <summary>One entry of the "Show" list; null shows everything.</summary>
public sealed record MoveFilter(string Title, MoveOutcome? Outcome)
{
    public override string ToString() => Title;
}

/// <summary>
/// "Import from another bot": reads a backup, shows what would move, and leads to the import and to what comes after it.
/// Reading changes nothing in Cuebot. All of it is off the UI thread and can be cancelled.
/// </summary>
public sealed class MoveReportViewModel : ObservableObject, IAsyncDisposable
{
    private readonly SourceProfileReader _reader;
    private readonly IClipboardService? _clipboard;
    private readonly IImportLinks? _links;
    private readonly IImportAudio? _audio;
    private readonly CancellationTokenSource _shutdown = new();
    private CancellationTokenSource? _cancel;
    private Task _reading = Task.CompletedTask;
    private bool _commandsOnly;
    internal CancellationToken Stopping => _shutdown.Token;
    private MoveReport? _report;
    private IReadOnlyList<MoveItemRow> _items = [];
    private MoveReportStage _stage;
    private string _error = "", _advice = "", _status = "", _progressText = "", _search = "", _anonymous = "";
    private double _progress;
    private bool _progressIsKnown;
    private MoveFilter _filter;

    public MoveReportViewModel(SourceProfileReader reader, IClipboardService? clipboard = null, IImportLinks? links = null, IImportAudio? audio = null,
        MoveImportViewModel? import = null, MoveAfterViewModel? after = null)
    {
        _reader = reader;
        _clipboard = clipboard;
        _links = links;
        _audio = audio;
        _filter = Filters[0];
        CancelCommand = new RelayCommand(() => _cancel?.Cancel());
        CloseCommand = new RelayCommand(Close);
        ShowAnonymousCommand = new RelayCommand(() => AnonymousSummary = _report is { } report ? MoveReportText.Anonymous(report) : "");
        CloseAnonymousCommand = new RelayCommand(() => AnonymousSummary = "");
        CopyAnonymousCommand = new AsyncRelayCommand(CopyAnonymousAsync);
        ShowAllCommand = new RelayCommand(ShowAll);
        (Import, After) = (import, after);
        NextCommand = new RelayCommand(GoToImport, () => Import is not null);
        ShowAfterCommand = new AsyncRelayCommand(ShowAfterAsync);
        BackToStartCommand = new RelayCommand(BackToStart);
        if (import is not null)
        {
            import.BackRequested += () => Stage = MoveReportStage.Result;
            import.Planned += plan => { if (_report is not null && plan.Report != _report) Take(plan.Report); };
            import.SourceChanged += ReadAgainAsync;
            import.Imported += result => _ = ShowResultAsync(result);
        }
        if (after is not null) after.NewBackupRequested += BackToStart;
    }

    /// <summary>The questions and the import; null in a Cuebot that can only make the report.</summary>
    public MoveImportViewModel? Import { get; }

    /// <summary>What comes after an import.</summary>
    public MoveAfterViewModel? After { get; }

    public MoveReportStage Stage
    {
        get => _stage;
        private set
        {
            if (!SetProperty(ref _stage, value)) return;
            OnPropertyChanged(nameof(IsStart));
            OnPropertyChanged(nameof(IsBusy));
            OnPropertyChanged(nameof(IsResult));
            OnPropertyChanged(nameof(IsImport));
            OnPropertyChanged(nameof(IsAfter));
        }
    }

    public bool IsStart => Stage == MoveReportStage.Start;
    public bool IsBusy => Stage == MoveReportStage.Busy;
    public bool IsResult => Stage == MoveReportStage.Result;
    public bool IsImport => Stage == MoveReportStage.Import;
    public bool IsAfter => Stage == MoveReportStage.After;

    /// <summary>An import, an undo or something else that writes. The page stays with it.</summary>
    private bool IsWorking => Import is { Work.IsOn: true } || After is { Work.IsOn: true } or { Waiting.Work.IsOn: true };

    /// <summary>Why the backup could not be read, in plain words, and what to do about it.</summary>
    public string Error
    {
        get => _error;
        private set
        {
            if (SetProperty(ref _error, value)) OnPropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => Error.Length > 0;

    public string Advice
    {
        get => _advice;
        private set => SetProperty(ref _advice, value);
    }

    public string Status
    {
        get => _status;
        set => SetProperty(ref _status, value);
    }

    public ObservableCollection<MoveProfileChoice> Choices { get; } = [];
    public bool HasChoices => Choices.Count > 0;

    public string ProgressText
    {
        get => _progressText;
        private set => SetProperty(ref _progressText, value);
    }

    /// <summary>0 to 100, while <see cref="ProgressIsKnown"/>.</summary>
    public double Progress
    {
        get => _progress;
        private set => SetProperty(ref _progress, value);
    }

    public bool ProgressIsKnown
    {
        get => _progressIsKnown;
        private set => SetProperty(ref _progressIsKnown, value);
    }

    public MoveReport? Report => _report;

    /// <summary>The visible lines. Opening a section adds its items below it.</summary>
    public AvaloniaList<MoveRow> Rows { get; } = [];

    public IReadOnlyList<MoveFilter> Filters { get; } =
        [new("Everything", null), .. Enum.GetValues<MoveOutcome>().Select(o => new MoveFilter(MoveTexts.Title(o), o))];

    public MoveFilter Filter
    {
        get => _filter;
        set
        {
            // The list writes null back while it is being taken down.
            if (value is null || !SetProperty(ref _filter, value)) return;
            _commandsOnly = false;
            ShowRows();
        }
    }

    public string Search
    {
        get => _search;
        set
        {
            if (SetProperty(ref _search, value ?? "")) ShowRows();
        }
    }

    public bool IsFiltered => Filter.Outcome is not null || !string.IsNullOrWhiteSpace(Search);

    /// <summary>The whole anonymous summary while it is shown, so it can be read before it is copied.</summary>
    public string AnonymousSummary
    {
        get => _anonymous;
        private set
        {
            if (SetProperty(ref _anonymous, value)) OnPropertyChanged(nameof(ShowsAnonymous));
        }
    }

    public bool ShowsAnonymous => AnonymousSummary.Length > 0;

    public IRelayCommand CancelCommand { get; }
    public IRelayCommand CloseCommand { get; }
    public IRelayCommand ShowAnonymousCommand { get; }
    public IRelayCommand CloseAnonymousCommand { get; }
    public IAsyncRelayCommand CopyAnonymousCommand { get; }
    public IRelayCommand ShowAllCommand { get; }
    public IRelayCommand NextCommand { get; }
    public IAsyncRelayCommand ShowAfterCommand { get; }
    public IRelayCommand BackToStartCommand { get; }

    /// <summary>A file or folder can be dropped now.</summary>
    public bool CanDrop => IsStart || IsResult;

    /// <summary>Files or folders dropped on the page; null for one that is not on this computer.</summary>
    public Task DropAsync(IReadOnlyList<string?> paths)
    {
        if (!CanDrop || paths.Count == 0) return Task.CompletedTask;
        if (paths.Count > 1) Status = "Drop one backup file or one folder, not several at once.";
        else if (paths[0] is { } path) return CheckAsync(path);
        else Status = "Copy the file to this computer first, then choose it again.";
        return Task.CompletedTask;
    }

    /// <summary>The page is shown: what an earlier import left to do may have changed.</summary>
    public Task RefreshAsync() => After is null || IsWorking ? Task.CompletedTask : After.RefreshAsync();

    /// <summary>Reads a backup file, a profile file or a folder and shows the report.</summary>
    public Task CheckAsync(string path) => CheckAsync(path, null);

    /// <param name="again">Not null when the backup changed before its import: what to say on the import page, which opens at once.</param>
    private async Task CheckAsync(string path, string? again)
    {
        if (IsWorking) return;
        Close();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Stopping);
        _cancel = cancel;
        ProgressText = "Starting…";
        ProgressIsKnown = false;
        Stage = MoveReportStage.Busy;
        var progress = new LatestProgress(p => { if (_cancel == cancel) ShowProgress(p); });
        var answers = Import?.LastAnswers ?? new();
        try
        {
            // Finish deleting the previous copy before starting another. Shutdown can await this
            // worker without waiting for a continuation on the window's dispatcher.
            var previous = _reading;
            var read = Task.Run(async () =>
            {
                await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                cancel.Token.ThrowIfCancellationRequested();
                // Taken first, so a change while it is read is seen later.
                var stamp = Import is null ? null : MoveSourceStamp.Of(path, cancel.Token);
                using var profile = await _reader.ReadAsync(path, progress, cancel.Token).ConfigureAwait(false);
                var viewers = new ViewerProgress(progress, profile.Report[SourceSection.Viewers].Read);
                if (Import is null || stamp is null)
                    return (Report: MoveReportBuilder.Build(profile, viewers, cancel.Token, _audio?.Inventory(), links: _links), Plan: null, Stamp: null);
                var plan = Import.FirstPlan(profile, answers, viewers, cancel.Token);
                return (plan.Report, Plan: (ProfileImportPlan?)plan, Stamp: (MoveSourceStamp?)stamp);
            });
            _reading = read;
            var (report, plan, stamp) = await read;
            cancel.Token.ThrowIfCancellationRequested();
            if (_cancel != cancel) return;
            if (plan is not null && stamp is not null) Import!.Open(plan, answers, stamp, again ?? "");
            Take(report);
            Stage = again is null ? MoveReportStage.Result : MoveReportStage.Import;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_cancel != cancel) return;
            if (ex is SourceProfileException { Failure: SourceProfileFailure.SeveralProfiles } && !cancel.IsCancellationRequested)
                await FindChoicesAsync(path, cancel);
            if (_cancel != cancel) return;
            Stage = MoveReportStage.Start;
            if (cancel.IsCancellationRequested || ex is OperationCanceledException)
                Status = "Stopped. Nothing in your Cuebot has been changed.";
            else if (ex is SourceProfileException problem)
            {
                if (!HasChoices)
                {
                    Error = problem.Message;
                    Advice = AdviceFor(problem.Failure);
                }
            }
            else
            {
                Error = "Cuebot could not make the report.";
                Advice = "Please report this on the Support page. Nothing in your Cuebot has been changed.";
            }
        }
        finally
        {
            progress.Stop();
            if (_cancel == cancel)
            {
                _cancel = null;
                _reading = Task.CompletedTask;
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _shutdown.Cancel();
        await _reading.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        _shutdown.Dispose();
    }

    /// <summary>The report as a file for the streamer: a web page or plain text.</summary>
    public string? FileContent(bool html) => _report is { } report ? html ? MoveReportText.Html(report) : MoveReportText.Text(report) : null;

    internal async Task SaveAsync(string fileName, Func<Task<Stream>> open)
    {
        var html = fileName.EndsWith(".html", StringComparison.OrdinalIgnoreCase);
        if (!html && !fileName.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
        {
            Status = "Choose a name ending in .html or .txt for the report.";
            return;
        }
        if (OperatingSystem.IsWindows() && IsReservedWindowsName(fileName))
        {
            Status = "That name is reserved by Windows. Choose a different name for the report.";
            return;
        }
        if (FileContent(html) is not { } content) return;
        try
        {
            await using (var stream = await open())
            {
                if (stream.CanSeek) stream.SetLength(0);
                await using var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false));
                await writer.WriteAsync(content);
            }
            Status = "Report saved. It includes your command names, so keep it private.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status = "Could not save the report. Choose a folder you can write to and try again.";
        }
    }

    private static bool IsReservedWindowsName(string fileName)
    {
        var stem = fileName[..fileName.IndexOf('.')].TrimEnd(' ').ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL"
            || (stem.Length == 4 && (stem[..3] is "COM" or "LPT")
                && stem[3] is (>= '1' and <= '9') or '¹' or '²' or '³');
    }

    /// <summary>Opens or closes a section, an item or a task.</summary>
    public void Toggle(MoveRow row)
    {
        if (row is MoveItemRow { CanOpen: false } or MoveTaskRow { CanOpen: false } || row is not MoveFoldRow fold) return;
        fold.IsOpen = !fold.IsOpen;
        if (row is not MoveGroupRow group) return;
        var at = Rows.IndexOf(group);
        if (at < 0) return;
        if (group.IsOpen) Rows.InsertRange(at + 1, group.Items);
        else Rows.RemoveRange(at + 1, group.Items.Count);
    }

    private void Take(MoveReport report)
    {
        _report = report;
        if (ShowsAnonymous) AnonymousSummary = MoveReportText.Anonymous(report);
        Status = "";
        _items = [.. report.Items.Select(i => new MoveItemRow(i))];
        ShowRows();
    }

    private void GoToImport()
    {
        if (!IsResult || Import is null) return;
        Stage = MoveReportStage.Import;
        _ = Import.PlanAsync();   // Cuebot may have changed while the report was read
    }

    private Task ReadAgainAsync(string path) => CheckAsync(path, "The backup changed since you chose it, so nothing was imported yet. Cuebot read it again. Check the list and press Import again.");

    private Task ShowResultAsync(ProfileImportResult result)
    {
        Close();
        Stage = MoveReportStage.After;
        return After!.ShowAsync(result);
    }

    private Task ShowAfterAsync()
    {
        if (After is null || IsWorking) return Task.CompletedTask;
        Close();
        Stage = MoveReportStage.After;
        return After.OpenAsync();
    }

    private void BackToStart()
    {
        if (IsWorking) return;
        Close();
        _ = RefreshAsync();
    }

    private void Close()
    {
        _cancel?.Cancel();
        Import?.Close();
        _report = null;
        _items = [];
        Rows.Clear();
        AnonymousSummary = Error = Advice = Status = "";
        Choices.Clear();
        OnPropertyChanged(nameof(HasChoices));
        ShowAll();
        Stage = MoveReportStage.Start;
    }

    private void ShowAll()
    {
        Search = "";
        Filter = Filters[0];
    }

    private void ShowRows()
    {
        OnPropertyChanged(nameof(IsFiltered));
        if (_report is not { } report) return;
        var rows = new List<MoveRow>();
        var search = Search.Trim();
        var found = _items.Where(i => (!_commandsOnly || MoveReport.IsCommand(i.Item.Group)) && (Filter.Outcome is not { } outcome || i.Item.Outcome == outcome) && (search.Length == 0 || i.Matches(search))).ToList();
        if (IsFiltered)
        {
            rows.Add(new MoveHeadingRow(found.Count == 0 ? "Nothing here fits. Press Show all to see everything again."
                : $"{found.Sum(i => i.Item.Count).ToString("N0", CultureInfo.CurrentCulture)} of {(_commandsOnly ? report.Commands() : report.Items.Sum(i => i.Count)).ToString("N0", CultureInfo.CurrentCulture)} {(_commandsOnly ? "commands, timers and events" : "items")}"));
        }
        else
        {
            rows.Add(new MoveTopRow(report, outcome =>
            {
                SetProperty(ref _filter, Filters.First(f => f.Outcome == outcome), nameof(Filter));
                _commandsOnly = true;
                ShowRows();
            }));
            rows.AddRange(report.Warnings.Select(w => new MoveTextRow(w, isWarning: true)));
            rows.Add(new MoveHeadingRow(report.Tasks.Count == 0 ? "To do: nothing" : "To do"));
            rows.AddRange(report.Tasks.Select((t, i) => new MoveTaskRow(t, i == 0 || report.Tasks[i - 1].Kind != t.Kind)));
            if (report.Voices.Count > 0)
            {
                rows.Add(new MoveHeadingRow("Voices"));
                rows.AddRange(report.Voices.Select(voice => new MoveVoiceRow(voice, ListenAsync)));
            }
            rows.Add(new MoveHeadingRow("Everything found"));
        }
        foreach (var group in found.GroupBy(i => i.Item.Group))
        {
            var row = new MoveGroupRow(group.Key, [.. group]) { IsOpen = IsFiltered };
            rows.Add(row);
            if (row.IsOpen) rows.AddRange(row.Items);
        }
        if (!IsFiltered)
        {
            AddTexts("Not known to Cuebot", report.Unknown);
            AddTexts("Good to know", report.Notes);
            rows.Add(new MoveHeadingRow("Did Cuebot count everything?"));
            rows.Add(new MoveTextRow(report.NotAccountedFor == 0 ? $"Yes. All {report.Totals.Sum(t => t.Found).ToString("N0", CultureInfo.CurrentCulture)} entries found in the backup are in this report."
                : $"No. Not accounted for: {report.NotAccountedFor.ToString("N0", CultureInfo.CurrentCulture)}. This is a mistake in Cuebot.", report.NotAccountedFor != 0));
        }
        Rows.Clear();
        Rows.AddRange(rows);

        void AddTexts(string title, IReadOnlyList<string> texts)
        {
            if (texts.Count == 0) return;
            rows.Add(new MoveHeadingRow(title));
            rows.AddRange(texts.Select(t => new MoveTextRow(t)));
        }
    }

    private async Task FindChoicesAsync(string path, CancellationTokenSource cancel)
    {
        try
        {
            var choices = await Task.Run(() => _reader.Find(path, cancel.Token));
            if (cancel.IsCancellationRequested || _cancel != cancel) return;
            foreach (var choice in choices) Choices.Add(new MoveProfileChoice(choice, CheckAsync));
        }
        catch (Exception ex) when (ex is SourceProfileException or OperationCanceledException)
        {
            // An archive with several profiles: its message says what to do.
        }
        OnPropertyChanged(nameof(HasChoices));
    }

    private async Task CopyAnonymousAsync()
    {
        if (!ShowsAnonymous) return;
        if (_clipboard is not { IsAvailable: true })
        {
            Status = "The clipboard is not available. Select the text and copy it yourself.";
            return;
        }
        try
        {
            await _clipboard.SetTextAsync(AnonymousSummary);
            Status = "Copied. It was not sent anywhere.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status = "Could not copy. Select the text and copy it yourself.";
        }
    }

    private async Task ListenAsync(ImportedVoice voice)
    {
        if (_audio is null) return;
        try
        {
            await _audio.ListenAsync(voice, Stopping);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Status = "Cuebot could not play this voice. Check it under Audio > Text to Speech > Engines.";
        }
    }

    private void ShowProgress(SourceReadProgress progress)
    {
        if (!IsBusy) return;
        var what = progress.Stage switch
        {
            SourceReadStage.Copying => "Making a private copy to read from",
            SourceReadStage.Settings => "Reading settings",
            SourceReadStage.Commands => "Reading commands",
            SourceReadStage.Quotes => "Reading quotes",
            SourceReadStage.Viewers => "Reading viewers",
            _ => "Reading viewers not seen yet",
        };
        ProgressIsKnown = progress.Total is > 0;
        Progress = progress.Total is > 0 and var total ? Math.Min(100, 100.0 * progress.Done / total) : 0;
        ProgressText = progress.Stage is SourceReadStage.Copying or SourceReadStage.Settings || progress.Done == 0 ? what + "…"
            : what + ": " + progress.Done.ToString("N0", CultureInfo.CurrentCulture) + (progress.Total is > 0 ? " of " + progress.Total.Value.ToString("N0", CultureInfo.CurrentCulture) : "");
    }

    private static string AdviceFor(SourceProfileFailure failure) => failure switch
    {
        SourceProfileFailure.NotFound => "Check that the file or folder is still there and that you can open it, then choose it again.",
        SourceProfileFailure.NotAProfile => "Choose the backup file the other bot made (it ends in .miubackup), or the folder with its .miu3 and .db3 files.",
        SourceProfileFailure.SeveralProfiles => "",
        SourceProfileFailure.Incomplete => "The easiest way is a backup made by the other bot: that one file has everything.",
        SourceProfileFailure.InUse => "Or choose a backup file: that works while the other bot is open.",
        SourceProfileFailure.TooLarge => "Check that you chose a file the other bot made. A new backup can be smaller.",
        SourceProfileFailure.Unsafe => "Make a new backup in the other bot and do not change or repack the file. Do not use a file from someone you do not know.",
        _ => "",   // the message itself says what to do
    } is { Length: > 0 } advice ? advice + " Nothing in your Cuebot has been changed." : "Nothing in your Cuebot has been changed.";

    /// <summary>Passes on the newest progress only: many reports between two frames are one update.</summary>
    private sealed class LatestProgress(Action<SourceReadProgress> show) : IProgress<SourceReadProgress>
    {
        private readonly Lock _lock = new();
        private SourceReadProgress _latest;
        private bool _waiting, _stopped;

        public void Report(SourceReadProgress value)
        {
            lock (_lock)
            {
                _latest = value;
                if (_waiting || _stopped) return;
                _waiting = true;
            }
            Avalonia.Threading.Dispatcher.UIThread.Post(Flush, Avalonia.Threading.DispatcherPriority.Background);
        }

        public void Stop()
        {
            lock (_lock) _stopped = true;
        }

        private void Flush()
        {
            SourceReadProgress value;
            lock (_lock)
            {
                _waiting = false;
                if (_stopped) return;
                value = _latest;
            }
            show(value);
        }
    }

    private sealed class ViewerProgress(LatestProgress progress, long total) : IProgress<long>
    {
        public void Report(long value) => progress.Report(new SourceReadProgress(SourceReadStage.Viewers, value, total));
    }
}
