using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Desktop.Clipboard;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.StreamerBot.Folder;

namespace Cuebot.App.ViewModels.Transfer;

/// <summary>
/// "Import / Export": read a whole Streamer.bot folder, or paste or open a Cuebot or Streamer.bot import string, review it as a tree (include checkboxes,
/// conflict markers, add as copy / overwrite / skip), settle what it needs (OBS scenes, files, voices, accounts), import,
/// then pick what to switch on (all automation comes in off). The review stays until it is closed. The export tab builds a
/// Cuebot string or .cuebot file from selected actions, commands, timers and global variables.
/// </summary>
public sealed class ImportExportViewModel : PageViewModel
{
    private readonly TransferService _transfer;
    private readonly ProfileService _profile;
    private readonly CommandStore _commands;
    private readonly GlobalVariables _globals;
    private readonly IClipboardService? _clipboard;
    private ImportPlan? _plan;
    private StreamerBotFolderPlan? _folderPlan;
    private ImportChanges? _imported;
    private string _importText = "";
    private string _importStatus = "";
    private string _previewHeader = "";
    private string _exportStatus = "";
    private string _exportString = "";
    private bool _includeDependencies = true;
    private bool _importing;
    private int _selectedTab;

    public const int ImportTab = 0;
    public const int ExportTab = 1;
    public const int OtherBotTab = 2;

    /// <summary>The Import or the Export tab, so the Import and Export shortcuts open the right one.</summary>
    public int SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (!SetProperty(ref _selectedTab, value)) return;
            if (value != OtherBotTab && OtherBot is { IsBusy: true }) OtherBot.CancelCommand.Execute(null);
            OnPropertyChanged(nameof(ShowsIntro));
        }
    }

    /// <summary>The page's own words are about Cuebot and Streamer.bot exports; the other tab has its own.</summary>
    public bool ShowsIntro => SelectedTab != OtherBotTab;

    /// <summary>"Import from another bot": the report on a backup. Null hides the tab.</summary>
    public MoveReportViewModel? OtherBot { get; }

    /// <summary>"Bring everything from Streamer.bot". Null hides it.</summary>
    public StreamerBotFolderViewModel? Folder { get; }

    public ImportExportViewModel(TransferService transfer, ProfileService profile, CommandStore commands, GlobalVariables globals,
        IClipboardService? clipboard = null, MoveReportViewModel? otherBots = null, StreamerBotFolderViewModel? folder = null) : base("Import / Export")
    {
        _transfer = transfer;
        _profile = profile;
        _commands = commands;
        _globals = globals;
        _clipboard = clipboard;
        OtherBot = otherBots;
        Folder = folder;
        if (folder is not null)
        {
            folder.Opened += ShowFolder;
            folder.Said += text => ImportStatus = text;
            folder.Work.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MoveWork.IsOn)) OnPropertyChanged(nameof(IsWorking));
            };
        }
        PreviewCommand = new RelayCommand(Preview);
        ImportCommand = new AsyncRelayCommand(ImportAsync, () => HasPlan && !_importing);
        ImportWithoutBackupCommand = new AsyncRelayCommand(() => ImportAsync(withoutBackup: true), () => HasPlan && !_importing);
        CancelImportCommand = new RelayCommand(CancelImport);
        EnableCommand = new AsyncRelayCommand(EnableAsync, () => EnableItems.Any(i => i.IsSelected));
        EnableAnywayCommand = new AsyncRelayCommand(() => EnableAsync(EnableChoice.Anyway));
        EnableReadyCommand = new AsyncRelayCommand(() => EnableAsync(EnableChoice.OnlyReady));
        CancelEnableCommand = new RelayCommand(() => EnableProblem = null);
        CheckAgainCommand = new RelayCommand(CheckAgain);
        LeaveOffCommand = new RelayCommand(LeaveOff);
        ClearImportCommand = new RelayCommand(ClearImport);
        OverwriteAllCommand = new RelayCommand(() => SetClashes("Overwrite"));
        SkipAllCommand = new RelayCommand(() => SetClashes("Skip"));
        PasteCommand = new AsyncRelayCommand(PasteAsync);
        BuildExportCommand = new RelayCommand(BuildExport);
        CopyExportCommand = new AsyncRelayCommand(CopyExportAsync);
        RefreshExportCommand = new RelayCommand(RefreshExportLists);
        _profile.Changed += () => OnUi(RefreshExportLists);
        _commands.Changed += () => OnUi(RefreshExportLists);
        RefreshExportLists();
    }

    // ---------------- import ----------------

    public string ImportText
    {
        get => _importText;
        set => SetProperty(ref _importText, value);
    }

    public string ImportStatus
    {
        get => _importStatus;
        set => SetProperty(ref _importStatus, value);
    }

    /// <summary>"Name · by Author · Streamer.bot" for the loaded preview.</summary>
    public string PreviewHeader
    {
        get => _previewHeader;
        private set => SetProperty(ref _previewHeader, value);
    }

    public bool HasPlan => _plan is not null || _folderPlan is not null;

    /// <summary>The actions, commands and timers under review. Null also for a Streamer.bot folder that has none.</summary>
    public ImportPlan? Plan => _plan;
    public bool HasItems => _plan is not null;

    /// <summary>Some of it is here already, so one press can choose for all of it.</summary>
    public bool HasItemClashes => _plan?.Items.Any(i => i.HasConflict) == true;
    public IRelayCommand OverwriteAllCommand { get; }
    public IRelayCommand SkipAllCommand { get; }

    private void SetClashes(string mode)
    {
        foreach (var group in PreviewGroups) group.SetClashes(mode);
        RefreshNeeds();
    }

    /// <summary>A whole Streamer.bot folder is under review, so the box for a code is not needed.</summary>
    public bool IsFolder => _folderPlan is not null;

    /// <summary>Nothing is under review or reported: the page offers the Streamer.bot folder first.</summary>
    public bool ShowsFolderStart => Folder is not null && !HasReport;

    public MoveWork? FolderWork => Folder?.Work;

    /// <summary>A Streamer.bot folder is read or imported.</summary>
    public bool IsWorking => Folder is { Work.IsOn: true };

    public ObservableCollection<ImportGroupViewModel> PreviewGroups { get; } = [];
    public ObservableCollection<string> ReportMapped { get; } = [];
    public ObservableCollection<string> ReportPlaceholders { get; } = [];
    public ObservableCollection<string> ReportWarnings { get; } = [];
    public bool HasPlaceholders => ReportPlaceholders.Count > 0;
    public bool HasReportWarnings => ReportWarnings.Count > 0;
    public bool HasMapped => ReportMapped.Count > 0;

    /// <summary>What the last import did ("Imported: ...", renames, the backup); kept until the next preview.</summary>
    public ObservableCollection<string> ResultLines { get; } = [];
    public bool HasResult => ResultLines.Count > 0;

    /// <summary>There is a report to read: of the preview, or of the import just made.</summary>
    public bool HasReport => HasPlan || HasResult;

    /// <summary>What came in switched off, to pick from; what needs a review first starts unticked.</summary>
    public ObservableCollection<EnableItemViewModel> EnableItems { get; } = [];
    public bool HasEnableItems => EnableItems.Count > 0;

    /// <summary>What the import needs and does not find, or was told to replace. The first <see cref="MaxNeeds"/> of them.</summary>
    public ObservableCollection<DependencyViewModel> Needs { get; } = [];
    public bool HasNeeds => Needs.Count > 0;

    /// <summary>"3 missing, 1 not checked, 12 found".</summary>
    public string NeedsSummary
    {
        get => _needsSummary;
        private set => SetProperty(ref _needsSummary, value);
    }

    private string _needsSummary = "";
    internal const int MaxNeeds = 100;

    /// <summary>The actions just imported that still need something, one line each.</summary>
    public ObservableCollection<string> UnresolvedLines { get; } = [];
    public bool HasUnresolved => UnresolvedLines.Count > 0;

    /// <summary>What the ticked items still need, while Cuebot asks whether to switch them on anyway; else null.</summary>
    public string? EnableProblem
    {
        get => _enableProblem;
        private set
        {
            if (SetProperty(ref _enableProblem, value)) OnPropertyChanged(nameof(HasEnableProblem));
        }
    }

    public bool HasEnableProblem => _enableProblem is not null;
    private string? _enableProblem;

    /// <summary>Why the backup before the import failed, while Cuebot asks whether to import anyway; else null.</summary>
    public string? BackupProblem
    {
        get => _backupProblem;
        private set
        {
            if (SetProperty(ref _backupProblem, value)) OnPropertyChanged(nameof(HasBackupProblem));
        }
    }

    public bool HasBackupProblem => _backupProblem is not null;
    private string? _backupProblem;

    public IRelayCommand PreviewCommand { get; }
    public IAsyncRelayCommand ImportCommand { get; }
    public IAsyncRelayCommand ImportWithoutBackupCommand { get; }
    public IRelayCommand CancelImportCommand { get; }
    public IAsyncRelayCommand EnableCommand { get; }
    public IAsyncRelayCommand EnableAnywayCommand { get; }
    public IAsyncRelayCommand EnableReadyCommand { get; }
    public IRelayCommand CancelEnableCommand { get; }
    public IRelayCommand CheckAgainCommand { get; }
    public IRelayCommand LeaveOffCommand { get; }
    public IRelayCommand ClearImportCommand { get; }
    public IAsyncRelayCommand PasteCommand { get; }

    /// <summary>Loads text from an opened file and previews it.</summary>
    public void LoadText(string text, string source)
    {
        ImportText = text;
        Preview();
        if (HasPlan) ImportStatus = $"Loaded {source}. " + ImportStatus;
    }

    public void Preview()
    {
        ImportPlan plan;
        try
        {
            plan = _transfer.Preview(ImportText);
        }
        catch (TransferFormatException ex)
        {
            // The report of an import that is in stays; nothing replaced it.
            if (HasPlan)
            {
                ClearPreview();
                ClearReport();
            }
            ImportStatus = "Cannot import: " + ex.Message;
            RaisePlanChanged();
            return;
        }
        Show(plan, null);
    }

    private void ShowFolder(StreamerBotFolderPlan folder)
    {
        ImportText = "";
        Show(folder.Items, folder);
    }

    private void Show(ImportPlan? plan, StreamerBotFolderPlan? folder)
    {
        ClearPreview();
        ClearReport();
        _plan = plan;
        _folderPlan = folder;
        Folder?.Show(folder);
        if (plan is not null) ShowItems(plan);
        if (folder is not null)
        {
            PreviewHeader = (folder.Source.IsZip ? "From your Streamer.bot zip" : "From your Streamer.bot folder")
                + (folder.Source.SavedAt is { } saved ? $" · last saved {saved.ToLocalTime():d MMMM yyyy}" : "");
            if (folder.Parts.Count > 0) ImportStatus = (plan is null ? "" : ImportStatus + " ") + "Look at Also in this folder, too.";
        }
        RaisePlanChanged();
    }

    private void ShowItems(ImportPlan plan)
    {
        var header = plan.Bundle.Header;
        PreviewHeader = string.Join(" · ", new[]
        {
            header.Name.Length > 0 ? header.Name : "Untitled import",
            header.Author.Length > 0 ? "by " + header.Author : "",
            header.BundleVersion.Length > 0 ? "v" + header.BundleVersion : "",
            plan.Source == PayloadKind.StreamerBot ? "from Streamer.bot" : "Cuebot bundle",
        }.Where(s => s.Length > 0)) + (header.Description.Length > 0 ? "\n" + header.Description : "");

        foreach (var (kind, title) in new[]
                 {
                     (TransferKind.Action, "Actions"), (TransferKind.Queue, "Queues"), (TransferKind.Command, "Commands"),
                     (TransferKind.Timer, "Timers"), (TransferKind.TimerGroup, "Timer groups"), (TransferKind.ChatGame, "Chat games"), (TransferKind.Global, "Global variables"),
                 })
        {
            var items = plan.Of(kind).Select(i => new ImportItemViewModel(i)).ToList();
            if (items.Count > 0) PreviewGroups.Add(new ImportGroupViewModel(title, items, RefreshNeeds));
        }
        RefreshNeeds();
        foreach (var line in plan.Report.Mapped) ReportMapped.Add(line);
        foreach (var p in plan.Report.Placeholders) ReportPlaceholders.Add($"{p.ActionName}: {p.ItemKind} type {p.OriginalType}");
        foreach (var w in plan.Report.Warnings) ReportWarnings.Add(w);
        var conflicts = plan.Items.Count(i => i.HasConflict);
        ImportStatus = $"{plan.Items.Count} item(s) ready to import" + (conflicts > 0 ? $", {conflicts} conflict(s): yours stay as they are unless you choose Overwrite" : "")
                       + (ReportPlaceholders.Count > 0 ? $", {ReportPlaceholders.Count} placeholder(s)" : "")
                       + (Needs.Any(n => n.IsUnresolved) ? ". Look at What it needs before you import" : "") + ".";
    }

    public Task ImportAsync() => ImportAsync(withoutBackup: false);

    private async Task ImportAsync(bool withoutBackup)
    {
        if (!HasPlan) return;
        var isFolder = IsFolder;
        _importing = true;
        BackupProblem = null;
        NotifyImport();
        try
        {
            var options = new ImportOptions { ContinueWithoutBackup = withoutBackup };
            StreamerBotFolderResult? folder = null;
            if (isFolder && (folder = await Folder!.ApplyAsync(options)) is null) return;
            var changes = folder?.Items ?? await _transfer.ApplyAsync(_plan!, options);
            var hadItems = HasItems;
            ClearPreview();   // the report stays, to read what still needs a look
            ImportStatus = hadItems ? "Imported: " + changes.Summary + "." : "Imported your Streamer.bot data.";
            ResultLines.Add(ImportStatus);
            foreach (var line in folder?.Lines ?? []) ResultLines.Add(line);
            Folder?.ShowToDo(folder?.ToDo ?? []);
            if (changes.Renamed.Count > 0) ResultLines.Add("Renamed: " + string.Join("; ", changes.Renamed));
            if (changes.Backup is { } backup) ResultLines.Add($"A backup of what you had before is in Settings > Backups ({backup}).");
            else if (withoutBackup) ResultLines.Add("No backup was made before this import.");
            _imported = changes;
            foreach (var item in changes.Unresolved) UnresolvedLines.Add(Line(item));
            ShowEnableItems(changes.SwitchedOff);
            if (HasEnableItems) ImportStatus += " Everything that starts by itself is switched off. Pick what to switch on under Enable imported items.";
        }
        catch (ImportBackupException ex)
        {
            BackupProblem = ex.Message + (isFolder ? " Import anyway? Without a backup you cannot go back to how it was."
                : " Import anyway? Things you chose to overwrite cannot be brought back without a backup.");
            ImportStatus = "Not imported yet: the backup failed.";
        }
        catch (ImportFailedException ex) when (ex is { RolledBack: true, InnerException: OperationCanceledException })
        {
            ImportStatus = "Stopped. Nothing was imported; everything is as it was before.";
        }
        catch (Exception ex) when (ex is ImportFailedException or ImportProfileChangedException)
        {
            ImportStatus = ex.Message;
        }
        finally
        {
            _importing = false;
            RaisePlanChanged();
        }
    }

    private void ShowEnableItems(IReadOnlyCollection<ImportedOffItem> items)
    {
        EnableItems.Clear();
        var rows = items.Select(i => new EnableItemViewModel(i)).ToList();
        var starts = _transfer.StartedBy(items);
        foreach (var row in rows)
        {
            row.Starts = [.. rows.Where(r => r.Item.Kind == TransferKind.Action && starts[row.Item.Id].Contains(r.Item.Id))];
            // A command that starts something Cuebot cannot do yet would only be silent in chat.
            if (row.StartsNothing) row.IsSelected = false;
        }
        foreach (var row in rows)
        {
            row.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(EnableItemViewModel.IsSelected)) return;
                EnableProblem = null;   // it asked about other ticks
                foreach (var starter in EnableItems.Where(r => r.Starts.Contains(row)))
                {
                    if (row.IsSelected && starter.CanTickItself) starter.IsSelected = true;
                    else if (starter.StartsNothing) starter.IsSelected = false;
                    starter.RaiseNote();
                }
                EnableCommand.NotifyCanExecuteChanged();
            };
            EnableItems.Add(row);
        }
    }

    /// <summary>The page is shown: what an earlier import left off is offered again, until it is on or the user leaves it off.</summary>
    public void ShowWaiting()
    {
        if (HasReport || _importing) return;
        if (Folder is { HasToDo: false }) Folder.ShowToDo(_transfer.ToDo);
        if (HasEnableItems) return;
        var waiting = _transfer.Waiting();
        if (waiting.Count == 0) return;
        var needs = _transfer.Recheck(waiting);
        ShowEnableItems([.. waiting]);
        ShowNeeds(needs);
        RaisePlanChanged();
    }

    private void ShowNeeds(IReadOnlyList<ImportUnresolvedItem> now)
    {
        UnresolvedLines.Clear();
        foreach (var item in now) UnresolvedLines.Add(Line(item));
        foreach (var row in EnableItems)
        {
            var before = row.HasNeeds;
            row.Needs = now.FirstOrDefault(u => u.Id == row.Item.Id)?.Needs ?? [];
            if (row.HasNeeds && !before) row.IsSelected = false;
            else if (!row.HasNeeds && before && row.CanTickItself && !row.StartsNothing) row.IsSelected = true;   // it only waited for this
        }
    }

    private void CancelImport()
    {
        BackupProblem = null;
        ImportStatus = "Not imported. Nothing was changed.";
    }

    private enum EnableChoice { Ask, OnlyReady, Anyway }

    private Task EnableAsync() => EnableAsync(EnableChoice.Ask);

    private async Task EnableAsync(EnableChoice choice)
    {
        EnableProblem = null;
        var picked = EnableItems.Where(i => i.IsSelected).Select(i => i.Item).ToList();
        try
        {
            if (choice == EnableChoice.OnlyReady)
            {
                var waiting = _transfer.Recheck(picked).Select(u => u.Id).ToHashSet();
                picked.RemoveAll(i => waiting.Contains(i.Id));
                // Nor what only starts one that stays off.
                var on = picked.Select(i => i.Id).ToHashSet();
                picked.RemoveAll(i => EnableItems.First(r => r.Item == i).Starts is { Count: > 0 } starts && starts.All(s => EnableItems.Contains(s) && !on.Contains(s.Item.Id)));
            }
            if (picked.Count == 0)
            {
                if (choice == EnableChoice.OnlyReady) ImportStatus = "Nothing was switched on: everything you ticked still needs something.";
                return;
            }
            var count = await _transfer.EnableAsync(picked, evenUnresolved: choice == EnableChoice.Anyway);
            ImportStatus = $"Switched on {count} imported item(s).";
        }
        catch (ImportUnresolvedException ex)
        {
            EnableProblem = "Not everything these need is there, so they may do nothing or fail:\n" + string.Join("\n", ex.Items.Take(10).Select(Line))
                + (ex.Items.Count > 10 ? $"\nand {ex.Items.Count - 10} more" : "");
            ImportStatus = "Nothing was switched on yet: choose under Enable imported items.";
            return;
        }
        catch (Exception ex) when (ex is IOException or InvalidOperationException)
        {
            ImportStatus = "Could not switch on the imported items: " + ex.Message;
            return;
        }
        ResultLines.Add(ImportStatus);
        foreach (var row in EnableItems.Where(i => picked.Contains(i.Item)).ToList())
        {
            EnableItems.Remove(row);
            row.IsOn = true;
        }
        foreach (var row in EnableItems) row.RaiseNote();
        RaisePlanChanged();
    }

    private static string Line(ImportUnresolvedItem item) =>
        $"{item.Name}: {string.Join(", ", item.Needs.Take(5))}" + (item.Needs.Count > 5 ? $" and {item.Needs.Count - 5} more" : "");

    /// <summary>Looks again: at what the preview needs, or at what the imported items still need.</summary>
    private void CheckAgain()
    {
        if (HasPlan)
        {
            RefreshNeeds();
        }
        else
        {
            ShowNeeds(_imported is { } imported ? _transfer.Recheck(imported) : _transfer.Recheck([.. EnableItems.Select(r => r.Item)]));
        }
        RaisePlanChanged();
    }

    /// <summary>Works out again what the import needs; rows that are still there keep their place.</summary>
    private void RefreshNeeds()
    {
        if (_plan is not { } plan) return;
        var all = _transfer.Dependencies(plan);
        var unresolved = all.Count(d => d.IsUnresolved);
        var shown = all.Where(d => d.IsUnresolved || d.MappedTo is not null || d.Key.Kind == DependencyKind.Script)
            .OrderBy(d => d.Key.Kind == DependencyKind.Script).ToList();
        var rows = Needs.ToDictionary(n => n.Key);
        for (var i = 0; i < Math.Min(shown.Count, MaxNeeds); i++)
        {
            if (rows.Remove(shown[i].Key, out var row))
            {
                row.Show(shown[i]);
                if (Needs.IndexOf(row) is var at && at != i) Needs.Move(at, i);
            }
            else
            {
                Needs.Insert(i, new DependencyViewModel(shown[i], (key, to) =>
                {
                    plan.Map(key, to);
                    if (_plan == plan) RefreshNeeds();
                }));
            }
        }
        foreach (var gone in rows.Values) Needs.Remove(gone);

        var missing = all.Count(d => d.IsUnresolved && d.State == DependencyState.Missing);
        NeedsSummary = string.Join(", ", new[]
        {
            missing > 0 ? $"{missing} missing" : "",
            unresolved - missing > 0 ? $"{unresolved - missing} not checked" : "",
            $"{all.Count(d => d.State == DependencyState.Present)} found",
        }.Where(t => t.Length > 0)) + (shown.Count > MaxNeeds ? $". The first {MaxNeeds} are listed; more follow as you settle these." : ".");

        var perItem = TransferService.Unresolved(plan, all);
        foreach (var item in PreviewGroups.SelectMany(g => g.Items).Where(i => i.Item.Kind == TransferKind.Action))
            item.Needs = perItem.GetValueOrDefault(item.Item.SourceId ?? Guid.Empty) ?? [];
        OnPropertyChanged(nameof(HasNeeds));
    }

    private void LeaveOff()
    {
        _transfer.LeaveOff(EnableItems.Select(r => r.Item));
        EnableItems.Clear();
        EnableProblem = null;
        ImportStatus = "Left switched off. You can switch them on later on the Actions, Commands and Timers pages.";
        ResultLines.Add(ImportStatus);
        RaisePlanChanged();
    }

    private void NotifyImport()
    {
        ImportCommand.NotifyCanExecuteChanged();
        ImportWithoutBackupCommand.NotifyCanExecuteChanged();
        EnableCommand.NotifyCanExecuteChanged();
    }

    private void ClearImport()
    {
        ImportText = "";
        ImportStatus = "";
        ClearPreview();
        ClearReport();
        RaisePlanChanged();
    }

    private async Task PasteAsync()
    {
        if (_clipboard is not { IsAvailable: true }) return;
        if (await _clipboard.GetTextAsync() is { Length: > 0 } text)
        {
            ImportText = text;
            Preview();
        }
    }

    private void ClearPreview()
    {
        _plan = null;
        _folderPlan = null;
        Folder?.Show(null);
        PreviewHeader = "";
        PreviewGroups.Clear();
        Needs.Clear();
        NeedsSummary = "";
        BackupProblem = null;
    }

    private void ClearReport()
    {
        ReportMapped.Clear();
        ReportPlaceholders.Clear();
        ReportWarnings.Clear();
        ResultLines.Clear();
        Folder?.ShowToDo([]);
        UnresolvedLines.Clear();
        _imported = null;
        EnableItems.Clear();
        EnableProblem = null;
    }

    private void RaisePlanChanged()
    {
        OnPropertyChanged(nameof(HasPlan));
        OnPropertyChanged(nameof(Plan));
        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(HasItemClashes));
        OnPropertyChanged(nameof(IsFolder));
        OnPropertyChanged(nameof(ShowsFolderStart));
        OnPropertyChanged(nameof(HasPlaceholders));
        OnPropertyChanged(nameof(HasReportWarnings));
        OnPropertyChanged(nameof(HasMapped));
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(HasReport));
        OnPropertyChanged(nameof(HasEnableItems));
        OnPropertyChanged(nameof(HasNeeds));
        OnPropertyChanged(nameof(HasUnresolved));
        NotifyImport();
    }

    // ---------------- export ----------------

    public ObservableCollection<ExportChoiceViewModel> ExportActions { get; } = [];
    public ObservableCollection<ExportChoiceViewModel> ExportCommands { get; } = [];
    public ObservableCollection<ExportChoiceViewModel> ExportTimers { get; } = [];
    public ObservableCollection<ExportChoiceViewModel> ExportTimerGroups { get; } = [];
    public ObservableCollection<ExportChoiceViewModel> ExportChatGames { get; } = [];
    public ObservableCollection<ExportChoiceViewModel> ExportGlobals { get; } = [];

    public string ExportName
    {
        get => _exportName;
        set => SetProperty(ref _exportName, value);
    }

    public string ExportAuthor
    {
        get => _exportAuthor;
        set => SetProperty(ref _exportAuthor, value);
    }

    public string ExportDescription
    {
        get => _exportDescription;
        set => SetProperty(ref _exportDescription, value);
    }

    public string ExportVersion
    {
        get => _exportVersion;
        set => SetProperty(ref _exportVersion, value);
    }

    private string _exportName = "";
    private string _exportAuthor = "";
    private string _exportDescription = "";
    private string _exportVersion = "";

    public bool IncludeDependencies
    {
        get => _includeDependencies;
        set => SetProperty(ref _includeDependencies, value);
    }

    /// <summary>The last built import string.</summary>
    public string ExportString
    {
        get => _exportString;
        private set => SetProperty(ref _exportString, value);
    }

    public string ExportStatus
    {
        get => _exportStatus;
        set => SetProperty(ref _exportStatus, value);
    }

    public IRelayCommand BuildExportCommand { get; }
    public IAsyncRelayCommand CopyExportCommand { get; }
    public IRelayCommand RefreshExportCommand { get; }

    public ExportSelection Selection()
    {
        var selection = new ExportSelection
        {
            IncludeDependencies = IncludeDependencies,
            Header = new TransferHeader
            {
                Name = ExportName.Trim(), Author = ExportAuthor.Trim(), Description = ExportDescription.Trim(), BundleVersion = ExportVersion.Trim(),
            },
        };
        foreach (var a in ExportActions.Where(c => c.IsSelected)) selection.ActionIds.Add(a.Id);
        foreach (var c in ExportCommands.Where(c => c.IsSelected)) selection.CommandIds.Add(c.Id);
        foreach (var t in ExportTimers.Where(c => c.IsSelected)) selection.TimerIds.Add(t.Id);
        foreach (var g in ExportTimerGroups.Where(c => c.IsSelected)) selection.TimerGroupIds.Add(g.Id);
        foreach (var g in ExportChatGames.Where(c => c.IsSelected)) selection.ChatGameIds.Add(g.Id);
        foreach (var g in ExportGlobals.Where(c => c.IsSelected)) selection.GlobalNames.Add(g.Name);
        return selection;
    }

    public void BuildExport()
    {
        var bundle = _transfer.Export(Selection());
        if (bundle.IsEmpty)
        {
            ExportString = "";
            ExportStatus = "Select at least one action, command, timer, timer group, chat game or global variable.";
            return;
        }
        ExportString = TransferCodec.Encode(bundle);
        ExportStatus = $"{bundle.Actions.Count} action(s), {bundle.Queues.Count} queue(s), {bundle.Commands.Count} command(s), "
                       + $"{bundle.Timers.Count} timer(s), "
                       + (bundle.TimerGroups is { Count: > 0 } groups ? $"{groups.Count} timer group(s), " : "")
                       + (bundle.ChatGames is { Count: > 0 } games ? $"{games.Count} chat game(s), " : "")
                       + $"{bundle.Globals.Count} global(s) · {ExportString.Length:N0} characters.";
    }

    /// <summary>Indented bundle JSON for a .cuebot file, or null when nothing is selected.</summary>
    public string? ExportFileContent()
    {
        var bundle = _transfer.Export(Selection());
        if (bundle.IsEmpty)
        {
            ExportStatus = "Select at least one action, command, timer, timer group, chat game or global variable.";
            return null;
        }
        return TransferCodec.ToJson(bundle);
    }

    public void ReportSaved(string fileName) => ExportStatus = $"Saved {fileName}.";

    private async Task CopyExportAsync()
    {
        if (ExportString.Length == 0) BuildExport();
        if (ExportString.Length == 0) return;
        if (_clipboard is not { IsAvailable: true })
        {
            ExportStatus = "The clipboard is not available; select the text and copy it instead.";
            return;
        }
        await _clipboard.SetTextAsync(ExportString);
        ExportStatus = "Copied the import string to the clipboard.";
    }

    private void RefreshExportLists()
    {
        var snapshot = _profile.Snapshot;
        Sync(ExportActions, snapshot.Actions.OrderBy(a => a.Group).ThenBy(a => a.Name).Select(a => (a.Id, a.Name, a.Group)));
        Sync(ExportCommands, _commands.Snapshot.OrderBy(c => c.Group).ThenBy(c => c.Name).Select(c => (c.Id, c.Name, c.Group)));
        Sync(ExportTimers, snapshot.Timers.OrderBy(t => t.Name).Select(t => (t.Id, t.Name, "")));
        Sync(ExportTimerGroups, snapshot.TimerGroups.OrderBy(g => g.Name).Select(g => (g.Id, g.Name, "")));
        Sync(ExportChatGames, snapshot.ChatGames.OrderBy(g => g.Name).Select(g => (g.Id, g.Name, "")));
        Sync(ExportGlobals, _globals.Snapshot().OrderBy(g => g.Name).Select(g => (Guid.Empty, g.Name, g.Persisted ? "" : "temporary")));
    }

    /// <summary>Rebuilds a choice list, keeping what was ticked.</summary>
    private static void Sync(ObservableCollection<ExportChoiceViewModel> list, IEnumerable<(Guid Id, string Name, string Group)> items)
    {
        var selected = list.Where(c => c.IsSelected).Select(c => c.Key).ToHashSet();
        list.Clear();
        foreach (var (id, name, group) in items)
        {
            var choice = new ExportChoiceViewModel(id, name, group);
            choice.IsSelected = selected.Contains(choice.Key);
            list.Add(choice);
        }
    }
}

/// <summary>A tickable action/command/timer/global on the export tab.</summary>
public sealed class ExportChoiceViewModel(Guid id, string name, string group) : ObservableObject
{
    private bool _isSelected;

    public Guid Id { get; } = id;
    public string Name { get; } = name;
    public string Group { get; } = group;
    public string Key => Id == Guid.Empty ? "g:" + Name.ToLowerInvariant() : Id.ToString();
    public bool HasGroup => Group.Length > 0;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

/// <summary>A category node in the import preview tree ("Actions", "Commands", …).</summary>
public sealed class ImportGroupViewModel : ObservableObject
{
    private readonly Action? _choiceChanged;
    private bool _settingAll;

    /// <param name="choiceChanged">Called after what comes in changed (once for a whole group).</param>
    public ImportGroupViewModel(string title, IReadOnlyList<ImportItemViewModel> items, Action? choiceChanged = null)
    {
        Title = title;
        Items = items;
        _choiceChanged = choiceChanged;
        foreach (var item in items) item.PropertyChanged += (_, e) =>
        {
            if (_settingAll || e.PropertyName is not (nameof(ImportItemViewModel.Include) or nameof(ImportItemViewModel.Mode))) return;
            if (e.PropertyName == nameof(ImportItemViewModel.Include)) OnPropertyChanged(nameof(IncludeAll));
            _choiceChanged?.Invoke();
        };
    }

    public string Title { get; }
    public string Header => $"{Title} ({Items.Count})";
    public IReadOnlyList<ImportItemViewModel> Items { get; }

    /// <summary>The same choice for every item that is here already.</summary>
    internal void SetClashes(string mode)
    {
        _settingAll = true;
        foreach (var item in Items.Where(i => i.HasConflict)) item.Mode = mode;
        _settingAll = false;
    }

    /// <summary>Ticks or clears every item; null when mixed.</summary>
    public bool? IncludeAll
    {
        get => Items.All(i => i.Include) ? true : Items.Any(i => i.Include) ? null : false;
        set
        {
            var include = value ?? false;
            _settingAll = true;
            foreach (var item in Items) item.Include = include;
            _settingAll = false;
            OnPropertyChanged();
            _choiceChanged?.Invoke();
        }
    }
}

/// <summary>An item node in the import preview tree; its children are read-only detail lines.</summary>
public sealed class ImportItemViewModel(ImportItem item) : ObservableObject
{
    private static readonly (ImportMode Mode, string Text)[] Modes =
        [(ImportMode.AddAsNew, "Add as copy"), (ImportMode.Overwrite, "Overwrite"), (ImportMode.Skip, "Skip")];

    /// <summary>What can be done with this clash; a global variable cannot have a copy with the same name.</summary>
    public IReadOnlyList<string> ModeChoices { get; } =
        [.. Modes.Where(m => item.Kind != TransferKind.Global || m.Mode != ImportMode.AddAsNew).Select(m => m.Text)];

    public ImportItem Item { get; } = item;
    public string Name => Item.Name;
    public string GroupText => Item.Group.Length > 0 ? Item.Group : "";
    public bool HasConflict => Item.HasConflict;
    public bool ContainsCode => Item.ContainsCode;

    /// <summary>"Comes in switched off", for what could start by itself.</summary>
    public bool StartsOff => Item.StartsOff;
    public bool HasPlaceholders => Item.PlaceholderCount > 0;
    public bool HasWarnings => Item.Warnings.Count > 0;
    public string WarningText => string.Join("\n", Item.Warnings);
    public IReadOnlyList<ImportDetailViewModel> Details { get; } =
        item.Details.Select(d => new ImportDetailViewModel(d)).Concat(item.Warnings.Select(w => new ImportDetailViewModel("⚠ " + w))).ToList();

    public string ConflictText => Item.Conflict switch
    {
        ConflictKind.SameId => $"Already in your profile as '{Item.ConflictTargetName}'",
        ConflictKind.SameName => $"Name already used by an existing {Item.Kind.ToString().ToLowerInvariant()}",
        _ => "New",
    };

    /// <summary>What it needs that is missing or was not checked.</summary>
    public IReadOnlyList<ImportDependency> Needs
    {
        get => _needs;
        set
        {
            _needs = value;
            OnPropertyChanged(nameof(HasNeeds));
            OnPropertyChanged(nameof(NeedsText));
            OnPropertyChanged(nameof(NeedsTip));
        }
    }

    private IReadOnlyList<ImportDependency> _needs = [];
    public bool HasNeeds => Needs.Count > 0;
    public string NeedsText => $"needs {Needs.Count}";
    public string NeedsTip => "Missing or not checked:\n" + string.Join("\n", Needs.Take(10)) + (Needs.Count > 10 ? $"\nand {Needs.Count - 10} more" : "");

    public bool Include
    {
        get => Item.Include;
        set
        {
            if (Item.Include == value) return;
            Item.Include = value;
            OnPropertyChanged();
        }
    }

    public string Mode
    {
        get => Modes.First(m => m.Mode == Item.Mode).Text;
        set
        {
            if (Modes.FirstOrDefault(m => m.Text == value) is not { Text: not null } mode || Item.Mode == mode.Mode) return;
            Item.Mode = mode.Mode;
            OnPropertyChanged();
        }
    }
}

/// <summary>A read-only line under an item in the preview tree.</summary>
public sealed class ImportDetailViewModel(string text)
{
    public string Text { get; } = text;
    public bool IsWarning => Text.StartsWith('⚠');
}

/// <summary>An imported item that came in switched off, with its tick under "Enable imported items".</summary>
public sealed class EnableItemViewModel(ImportedOffItem item) : ObservableObject
{
    // Code, programs and the like need the user's own tick; so does what its author had switched off, or misses something.
    private bool _isSelected = item.WasOn && !item.NeedsReview && item.Unresolved.Count == 0;
    private bool _isOn;
    private IReadOnlyList<ImportDependency> _needs = item.Unresolved;

    public ImportedOffItem Item { get; } = item;
    public string Text { get; } = $"{item.Name} ({item.Kind.ToString().ToLowerInvariant()})";
    public bool NeedsReview => Item.NeedsReview;

    /// <summary>For a command or timer: the actions it starts that came in switched off, too.</summary>
    public IReadOnlyList<EnableItemViewModel> Starts { get; internal set; } = [];

    /// <summary>It was switched on from the list.</summary>
    internal bool IsOn
    {
        get => _isOn;
        set => _isOn = value;
    }

    /// <summary>Nothing speaks against switching it on once what it needs is there.</summary>
    internal bool CanTickItself => Item is { WasOn: true, NeedsReview: false };

    /// <summary>Everything it starts is off and not ticked.</summary>
    internal bool StartsNothing => Starts.Count > 0 && Starts.All(s => !s.IsOn && !s.IsSelected);
    public bool CanTick => !StartsNothing;

    internal void RaiseNote()
    {
        OnPropertyChanged(nameof(CanTick));
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(HasNote));
    }

    public string Note => StartsNothing ? $"Tick {string.Join(" or ", Starts.Take(3).Select(s => s.Item.Name))} first. Without it, this does nothing."
        : Item.NeedsReview ? Item.ReviewReason + " Tick it only after you have read it on the Actions page."
        : Item.WasOn ? "" : "Was switched off in the import.";
    public bool HasNote => Note.Length > 0;

    /// <summary>What it needs that is missing or was not checked; switching it on asks first.</summary>
    public IReadOnlyList<ImportDependency> Needs
    {
        get => _needs;
        set
        {
            _needs = value;
            OnPropertyChanged(nameof(HasNeeds));
            OnPropertyChanged(nameof(NeedsText));
        }
    }

    public bool HasNeeds => Needs.Count > 0;
    public string NeedsText => "Still needs: " + string.Join(", ", Needs.Take(5)) + (Needs.Count > 5 ? $" and {Needs.Count - 5} more" : "");
    public string DetailText { get; } = item.Details.Count > 0 ? string.Join("\n", item.Details) : item.Name;

    public bool IsSelected
    {
        get => _isSelected;
        set
        {
            if (value && StartsNothing) OnPropertyChanged();   // the box goes back to empty
            else SetProperty(ref _isSelected, value);
        }
    }
}

/// <summary>One thing the import needs, and what to use instead. Picking something only changes the import, not your setup.</summary>
public sealed class DependencyViewModel(ImportDependency dependency, Action<DependencyKey, string?> map) : ObservableObject
{
    public const string Leave = "Leave as it is";

    private ImportDependency _dependency = dependency;
    private IReadOnlyList<string> _choices = ChoicesFor(dependency);

    public DependencyKey Key => _dependency.Key;
    public bool IsUnresolved => _dependency.IsUnresolved;
    public bool IsMissing => _dependency is { IsUnresolved: true, State: DependencyState.Missing };
    public string Title => $"{_dependency.KindText}: {Key.Value}"
        + (Key.Connection.Length > 0 && Key.Connection != DependencyKey.ChatScope ? $" (on {Key.Connection})" : "")
        + (Key.Canvas.Length > 0 ? $" (canvas {Key.Canvas})" : "");
    public string StateText => Key.Kind == DependencyKind.Script ? "read it yourself" : _dependency.StateText;
    public string Note => _dependency.Note;
    public bool HasNote => Note.Length > 0;
    public string UsedBy => "Used by " + string.Join(", ", _dependency.UsedBy.Take(3).Select(u => u.Name))
        + (_dependency.UsedBy.Count > 3 ? $" and {_dependency.UsedBy.Count - 3} more" : "");

    /// <summary>A file or folder is picked from the disk.</summary>
    public bool CanBrowse => _dependency.CanMap && Key.Kind is DependencyKind.File or DependencyKind.Folder or DependencyKind.ObsFile;
    public bool IsFolder => Key.Kind == DependencyKind.Folder;

    /// <summary>There is something to pick from; while OBS is not connected there is not.</summary>
    public bool CanPick => _dependency.CanMap && !CanBrowse && _choices.Count > 1;
    public string PickLabel => $"Use instead of {_dependency.KindText} {Key.Value}";
    public IReadOnlyList<string> Choices => _choices;
    public bool IsMapped => _dependency.MappedTo is not null;
    public string MappedText => "Uses: " + _dependency.MappedTo;

    /// <summary>The chosen one, or <see cref="Leave"/>. A list that is being taken down sets null, which changes nothing.</summary>
    public string? Choice
    {
        get => _dependency.MappedTo ?? Leave;
        set
        {
            if (value is null || value == Choice || !_choices.Contains(value)) return;
            Map(value == Leave ? null : value);
        }
    }

    public IRelayCommand UndoCommand => _undo ??= new RelayCommand(() => Map(null));
    private RelayCommand? _undo;

    /// <summary>Uses <paramref name="value"/> instead (a picked file); null leaves it as it is. False when the name cannot be used.</summary>
    public bool Map(string? value)
    {
        try
        {
            map(Key, value);
            return true;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    internal void Show(ImportDependency dependency)
    {
        _dependency = dependency;
        var choices = ChoicesFor(dependency);
        if (!choices.SequenceEqual(_choices))
        {
            _choices = choices;
            OnPropertyChanged(nameof(Choices));
        }
        foreach (var name in new[] { nameof(IsUnresolved), nameof(IsMissing), nameof(StateText), nameof(Note), nameof(HasNote), nameof(UsedBy), nameof(CanPick),
                     nameof(CanBrowse), nameof(Choice), nameof(IsMapped), nameof(MappedText) })
            OnPropertyChanged(name);
    }

    private static List<string> ChoicesFor(ImportDependency d) =>
        [Leave, .. (d.MappedTo is { } mapped && !d.Choices.Contains(mapped) ? d.Choices.Prepend(mapped) : d.Choices).Where(c => c != Leave)];
}
