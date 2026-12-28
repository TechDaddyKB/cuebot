using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.App.ViewModels.Transfer;

/// <summary>
/// "Before you import": what would come in, the questions, and the import itself. What is shown is always what is imported:
/// when an answer, Cuebot or the backup changed since, it looks again and shows that first.
/// </summary>
public sealed partial class MoveImportViewModel : ObservableObject, IAsyncDisposable
{
    private readonly ProfileImportService _service;
    private readonly ImportedViewers _viewers;
    private readonly JsonFile<MoveAnswers>? _saved;
    private readonly CancellationTokenSource _closing = new();
    private CancellationTokenSource? _planning;
    private Task _lastPlan = Task.CompletedTask;
    private MoveSourceStamp? _stamp;
    private MoveAnswers _answers = new();
    private ProfileImportPlan? _plan;
    private MoveConfirm? _confirm;
    private string _notice = "", _error = "", _advice = "";
    private bool _isPlanning, _planFailed;

    public MoveImportViewModel(ProfileImportService service, ImportedViewers viewers, JsonFile<MoveAnswers>? saved = null)
    {
        (_service, _viewers, _saved) = (service, viewers, saved);
        ImportCommand = new AsyncRelayCommand(() => ImportAsync(), () => CanImport);
        CheckYouTubeCommand = new AsyncRelayCommand(CheckYouTubeAsync, () => !IsPlanning && !Work.IsOn);
        BackCommand = new RelayCommand(() => BackRequested?.Invoke(), () => !Work.IsOn);
        Work.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MoveWork.IsOn)) RaiseState(); };
    }

    /// <summary>The import is done. The page shows its result.</summary>
    public event Action<ProfileImportResult>? Imported;

    /// <summary>The backup changed since it was read, so it has to be read again.</summary>
    public event Func<string, Task>? SourceChanged;
    public event Action? BackRequested;

    /// <summary>There is another plan, with a report of its own.</summary>
    public event Action<ProfileImportPlan>? Planned;

    public MoveWork Work { get; } = new();
    public ProfileImportPlan? Plan => _plan;

    public MoveConfirm? Confirm
    {
        get => _confirm;
        private set
        {
            if (SetProperty(ref _confirm, value)) RaiseState();
        }
    }

    public bool HasConfirm => Confirm is not null;

    /// <summary>The list and the questions can be seen: nothing runs and nothing is asked.</summary>
    public bool IsOpen => Confirm is null && !Work.IsOn;

    public bool IsPlanning
    {
        get => _isPlanning;
        private set
        {
            if (SetProperty(ref _isPlanning, value)) RaiseState();
        }
    }

    public bool CanImport => _plan is { HasChanges: true } && !_planFailed && !IsPlanning && !Work.IsOn && Confirm is null;

    /// <summary>Why the page looked again, or stopped.</summary>
    public string Notice
    {
        get => _notice;
        private set => SetProperty(ref _notice, value);
    }

    public string Error
    {
        get => _error;
        private set => SetProperty(ref _error, value);
    }

    /// <summary>What to do about the error.</summary>
    public string Advice
    {
        get => _advice;
        private set => SetProperty(ref _advice, value);
    }

    public string Headline { get; private set; } = "";

    /// <summary>Said before an import that is not the first one: what it replaces.</summary>
    public string AgainText { get; private set; } = "";

    public IReadOnlyList<MoveStatusRow> Rows { get; private set; } = [];
    public IReadOnlyList<string> ViewerLines { get; private set; } = [];
    public bool HasViewers => ViewerLines.Count > 0;
    public bool CanCheckYouTube => _plan?.Viewers is { YouTubeToCheck: > 0 } && _viewers.Switched is null;
    public string YouTubeText { get; private set; } = "";
    public string YouTubeResult { get; private set; } = "";

    public IAsyncRelayCommand ImportCommand { get; }
    public IAsyncRelayCommand CheckYouTubeCommand { get; }
    public IRelayCommand BackCommand { get; }

    /// <summary>For the worker that reads the backup: the first plan. Afterwards the backup may be closed.</summary>
    internal ProfileImportPlan FirstPlan(SourceProfile source, MoveAnswers answers, IProgress<long> viewers, CancellationToken cancel) =>
        _service.Planner.Plan(source, options: answers.Options(useOlder: false), cancel: cancel, viewers: viewers);

    /// <summary>The answers of the last import.</summary>
    internal MoveAnswers LastAnswers => _saved?.Value.Copy() ?? new();

    /// <summary>A backup was read.</summary>
    internal void Open(ProfileImportPlan plan, MoveAnswers answers, MoveSourceStamp stamp, string notice = "")
    {
        _planning?.Cancel();
        _planning = null;
        IsPlanning = false;
        Edits = [];
        (_stamp, _answers, _useOlder) = (stamp, answers, false);
        (Notice, Error, Advice, YouTubeResult, Confirm) = (notice, "", "", "", null);
        Show(plan);
    }

    internal void Close()
    {
        _planning?.Cancel();
        _planning = null;
        IsPlanning = false;
        (_plan, _stamp, Confirm) = (null, null, null);
        RaiseState();
    }

    /// <summary>The same backup for Cuebot as it is now, with the answers as they are now. The latest call wins.</summary>
    internal async Task PlanAsync()
    {
        if (_plan is not { } plan || _closing.IsCancellationRequested) return;
        _planning?.Cancel();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        _planning = cancel;
        _planFailed = true;
        IsPlanning = true;
        Error = Advice = "";
        try
        {
            var (previous, options) = (_lastPlan, _answers.Options(_useOlder) with
            {
                TakeBackupVersion = Edits.Where(e => e.Replace).Select(e => e.Edit.Source).ToHashSet(),
            });
            // One after the other: the parts of a plan are shared.
            var next = Task.Run(async () =>
            {
                await previous.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
                return await _service.Planner.PlanAgainAsync(plan, options, cancel.Token).ConfigureAwait(false);
            });
            _lastPlan = next;
            var made = await next;
            if (_planning == cancel) Show(made);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (_planning != cancel) return;
            Error = "Cuebot could not work out what this import would do.";
            Advice = "Choose the backup again. If it happens again, please report it on the Support page. Nothing in your Cuebot has been changed.";
        }
        finally
        {
            if (_planning == cancel)
            {
                _planning = null;
                IsPlanning = false;
            }
        }
    }

    /// <summary>Imports what is shown. A second press while it runs does nothing.</summary>
    public async Task ImportAsync(bool withoutBackup = false)
    {
        if (!CanImport || _plan is not { } plan) return;
        (Notice, Error, Advice) = ("", "", "");
        ProfileImportResult? result = null;
        var (stamp, sourceChanged) = (_stamp, false);
        try
        {
            await Work.RunAsync("Importing", "You can use the rest of Cuebot. Commands, timers and points wait until this is done.", true, async (progress, cancel) =>
            {
                sourceChanged = stamp?.Changed(cancel) == true;
                if (!sourceChanged) result = await _service.ApplyAsync(plan, withoutBackup, cancel, progress, () => sourceChanged = stamp?.Changed(cancel) == true).ConfigureAwait(false);
            });
        }
        catch (OperationCanceledException)
        {
            Notice = "Stopped. Nothing in your Cuebot has been changed.";
        }
        catch (ImportStaleException) when (sourceChanged) { }   // read the changed file below
        catch (ImportStaleException)
        {
            await PlanAsync();
            Notice = "Something in your Cuebot changed meanwhile, so nothing was imported yet. Cuebot looked again. Check the list and press Import again.";
        }
        catch (ImportProfileChangedException)
        {
            Error = "Cuebot is changing to another profile, so nothing was imported.";
            Advice = "Choose the backup again when the profile you want is open.";
        }
        catch (ImportBackupException)
        {
            Confirm = new("Import without a safety backup?",
                [
                    "Cuebot could not make a backup of itself first, so nothing was imported yet.",
                    "Best is to free some disk space, or check the backups folder under Settings > Settings > Backups, and try again.",
                    "You can still undo the import on this page. A safety backup also helps when something else goes wrong.",
                ], "Import without a backup", () => Confirm = null, () => ImportAsync(withoutBackup: true));
        }
        catch (ImportFailedException ex)
        {
            Error = ex.Message;
            Advice = AdviceFor(ex);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Error = "The import stopped because of a mistake in Cuebot.";
            Advice = "Close Cuebot and open it again: it then puts everything back as it was. Please report this on the Support page.";
        }
        if (sourceChanged && stamp is not null && SourceChanged is { } read) await read(stamp.Path);
        if (result is null) return;
        Remember();
        Imported?.Invoke(result);
    }

    /// <summary>What to do when an import or undo did not work.</summary>
    internal static string AdviceFor(ImportFailedException ex) =>
        ex.InnerException is InvalidOperationException ? ""   // the message says it all
        : ex.RolledBack ? "Check that the disk has free space and that Cuebot is open only once, then try again."
        : "Close Cuebot and open it again: it then tries to put everything right.";

    private async Task CheckYouTubeAsync()
    {
        if (_plan is not { } plan) return;
        ViewerCheckResult? result = null;
        try
        {
            await Work.RunAsync("Asking YouTube about your viewers", "Cuebot sends only their channel IDs. Nothing is imported yet.", true,
                async (_, cancel) => result = await _viewers.CheckYouTubeAsync(plan.Profile, cancel).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            Notice = "Stopped. Nothing in your Cuebot has been changed.";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Notice = "Cuebot could not ask YouTube. The viewers wait, and Cuebot tries again by itself after the import.";
        }
        if (result is null) return;
        YouTubeResult = Say(result);
        await PlanAsync();
    }

    /// <summary>What YouTube answered, in words.</summary>
    internal static string Say(ViewerCheckResult r) => string.Join(" ", new[]
    {
        r.Confirmed + r.Gone + r.Left == 0 ? "There is nobody to check now. Cuebot asks about the same viewer again after an hour at the earliest." : $"YouTube knows {N(r.Confirmed)} of them.",
        r.Gone > 0 ? $"{N(r.Gone)} were not found. They wait." : "",
        r.Left > 0 ? $"{N(r.Left)} are still to be checked. They wait, and Cuebot goes on by itself." : "",
        r.Problem ?? "",
    }.Where(t => t.Length > 0));

    private void Show(ProfileImportPlan plan)
    {
        _planFailed = false;
        _plan = plan;
        if (!Edits.Select(e => e.Edit).SequenceEqual(plan.Edits))
            Edits = [.. plan.Edits.Select(e => new MoveEditRow(e, plan.Options.TakeBackupVersion.Contains(e.Source), ReplacementsChanged))];
        var again = _service.HasImported;
        var comes = plan.Items.Where(i => i.Status is ProfileImportStatus.New or ProfileImportStatus.Changed).Sum(i => i.Count);
        Headline = !plan.HasChanges ? HasEdits ? "Keep your changes or use the backup" : "There is nothing to import"
            : comes == 0 ? "Ready to update your import" : comes == 1 ? "Ready to import 1 thing" : $"Ready to import {N(comes)} things";
        AgainText = !plan.HasChanges ? again ? "Everything in this backup is in your Cuebot already, or stays as you made it." : "Nothing in this backup can come in. Open the list below to see why."
            : !again ? "Keep using your other bot as long as you like. You can import a newer backup later, and you can undo this import."
            : _viewers.Switched is { } since ? $"You imported before, and you have switched on {since.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)}. Points and watch time stay as they are in Cuebot now."
            : "You imported before. Points and watch time become what the backup says, plus what your viewers had in Cuebot before the first import."
                + (plan.Viewers is { ChangedInCuebot: > 0 } v ? $" What {(v.ChangedInCuebot == 1 ? "1 viewer" : $"{N(v.ChangedInCuebot)} viewers")} earned, spent or watched in Cuebot since then is replaced." : "");
        if (comes > 0 && plan.Items.Any(i => i.IsWritten && i.Count > 1))
            AgainText += " The total counts each viewer row and quote. The list groups them together.";
        if (plan.Viewers is null && plan.Items.Any(i => i.Source.Section == SourceSection.Viewers && i.Status == ProfileImportStatus.Clash))
            AgainText = "These viewers belong to a different source profile. Their points and watch time stay out. Use a separate Cuebot profile for them.";
        Rows = MoveStatusRow.Of(plan);
        ViewerLines = plan.Viewers is { } viewers && _viewers.Switched is null ? [.. Lines(viewers)] : [];
        YouTubeText = plan.Viewers is { YouTubeToCheck: > 0 and var check }
            ? $"{N(check)} YouTube viewers need a check first: does their channel still exist? You can ask YouTube now, or leave it to Cuebot. Until then they wait, and nothing is lost." : "";
        ShowQuestions(plan.Questions);
        RaiseState();
        foreach (var name in new[]
        {
            nameof(Edits), nameof(HasEdits), nameof(ReplaceAll), nameof(Plan), nameof(Headline), nameof(AgainText), nameof(Rows), nameof(ViewerLines), nameof(HasViewers), nameof(CanCheckYouTube), nameof(YouTubeText), nameof(YouTubeResult),
        }) OnPropertyChanged(name);
        Planned?.Invoke(plan);
    }

    private static IEnumerable<string> Lines(ViewerImportPreview v)
    {
        yield return v.Written == 1 ? "1 viewer gets their points and watch time." : $"{N(v.Written)} viewers get their points and watch time.";
        if (v.Merged > 0)
            yield return v.Merged == 1 ? "1 more entry belongs to one of them. Its points and watch time are added."
                : $"{N(v.Merged)} more entries belong to them. Their points and watch time are added.";
        // Why whole viewers stay out follows below, once for everything they have.
        var viewers = v.LeftOut.Select(l => l.Why).ToHashSet(StringComparer.Ordinal);
        foreach (var sum in v.Points.Append(v.Minutes).Append(v.Strikes).Where((s, i) => i < v.Points.Count || s.Source != 0 || s.LeftOut.Count > 0))
        {
            yield return $"{sum.Name}: {N(sum.Written)} of {N(sum.Source)} come in"
                + (sum.Waiting > 0 ? $", {N(sum.Waiting)} wait" : "") + (sum.LeftOut.Sum(l => l.Sum) is not 0 and var left ? $", {N(left)} stay out" : "") + ".";
            foreach (var why in sum.LeftOut.Where(l => !viewers.Contains(l.Why))) yield return $"{sum.Name}: {N(why.Sum)} stay out. {why.Why}";
        }
        foreach (var waits in v.Waiting) yield return $"{N(waits.Viewers)} wait: {waits.Why}";
        foreach (var left in v.LeftOut) yield return $"{N(left.Viewers)} stay out: {left.Why}";
        if (v.StrikesWritten > 0) yield return v.StrikesWritten == 1 ? "1 viewer gets their strikes in Auto-moderation." : $"{N(v.StrikesWritten)} viewers get their strikes in Auto-moderation.";
        if (v.StrikesKept > 0) yield return v.StrikesKept == 1 ? "1 viewer keeps the strikes you set in Cuebot." : $"{N(v.StrikesKept)} viewers keep the strikes you set in Cuebot.";
        if (v.StrikesWaiting > 0) yield return v.StrikesWaiting == 1 ? "1 viewer with strikes waits." : $"{N(v.StrikesWaiting)} viewers with strikes wait.";
        if (v.Links > 0) yield return $"{N(v.Links)} viewers get their accounts on several platforms linked.";
        if (v.NotNumbers > 0) yield return $"{N(v.NotNumbers)} numbers in the backup are damaged. They count as zero.";
    }

    private void Remember()
    {
        if (_saved is null) return;
        var (to, from) = (_saved.Value, _answers.Copy());
        (to.LocalVoices, to.SpeechServices, to.QuoteDates, to.LeaveViewerNotes, to.CounterFolder) = (from.LocalVoices, from.SpeechServices, from.QuoteDates, from.LeaveViewerNotes, from.CounterFolder);
        _saved.ScheduleSave();
    }

    private void RaiseState()
    {
        OnPropertyChanged(nameof(CanImport));
        OnPropertyChanged(nameof(IsOpen));
        OnPropertyChanged(nameof(HasConfirm));
        ImportCommand.NotifyCanExecuteChanged();
        CheckYouTubeCommand.NotifyCanExecuteChanged();
        BackCommand.NotifyCanExecuteChanged();
    }

    private static string N(decimal number) => number.ToString("N0", CultureInfo.CurrentCulture);

    public async ValueTask DisposeAsync()
    {
        _closing.Cancel();
        await Work.CloseAsync().ConfigureAwait(false);
        await _lastPlan.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
    }
}
