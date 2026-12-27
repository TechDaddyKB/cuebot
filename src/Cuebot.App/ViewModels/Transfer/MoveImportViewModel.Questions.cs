using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.App.ViewModels.Transfer;

/// <summary>One answer of a list.</summary>
public sealed record MoveChoice<T>(T Value, string Title)
{
    public override string ToString() => Title;
}

/// <summary>A speech service number that meant two things.</summary>
public sealed class MoveSpeechQuestion : ObservableObject
{
    private readonly Action<string> _answer;
    private MoveChoice<string> _selected;

    public MoveSpeechQuestion(UnclearSpeechService service, string answered, Action<string> answer)
    {
        _answer = answer;
        Text = service.Steps == 1 ? $"1 speech step uses speech service {service.Number}, which was two different services. Which one did you use?"
            : $"{service.Steps.ToString("N0", CultureInfo.CurrentCulture)} speech steps use speech service {service.Number}, which was two different services. Which one did you use?";
        Choices = [new("", "I do not know: leave these steps out"), .. service.Meanings.Select(m => new MoveChoice<string>(m.Value, m.Title))];
        _selected = Choices.FirstOrDefault(c => c.Value == answered) ?? Choices[0];
    }

    public string Text { get; }
    public IReadOnlyList<MoveChoice<string>> Choices { get; }

    public MoveChoice<string> Selected
    {
        get => _selected;
        set
        {
            if (value is not null && SetProperty(ref _selected, value)) _answer(value.Value);
        }
    }
}

/// <remarks>The questions. Each is there only when this backup needs it, and leaving it alone is always safe.</remarks>
public sealed partial class MoveImportViewModel
{
    private ImportQuestions _asked = new();
    private bool _useOlder;

    public bool HasQuestions => HasEdits || AsksOlder || AsksVoices || SpeechQuestions.Count > 0 || AsksNotes || AsksDates || AsksCounterFiles;

    public IReadOnlyList<MoveEditRow> Edits { get; private set; } = [];
    public bool HasEdits => Edits.Count > 0;
    public bool ReplaceAll
    {
        get => HasEdits && Edits.All(e => e.Replace);
        set
        {
            if (value == ReplaceAll) return;
            foreach (var row in Edits) row.SetChoice(value);
            ReplacementsChanged();
        }
    }

    private void ReplacementsChanged()
    {
        OnPropertyChanged(nameof(ReplaceAll));
        _ = PlanAsync();
    }

    // ---- an older backup ----

    public bool AsksOlder => _asked.Age != ImportSourceAge.Newer;
    public string OlderText => _asked.Age == ImportSourceAge.Unknown
        ? "This backup does not say when it was made. It may be older than the one you imported last."
        : "This backup is older than the one you imported last. What would go back to an older version is left out.";
    public string OlderLabel => _asked.Age == ImportSourceAge.Unknown ? "Use it anyway" : "Go back to the older versions";

    public bool UseOlder
    {
        get => _useOlder;
        set
        {
            if (SetProperty(ref _useOlder, value)) _ = PlanAsync();
        }
    }

    // ---- voices ----

    public bool AsksVoices => _asked.VoicesWithoutKey.Count > 0;
    public string VoicesText => $"Your voices of {string.Join(" and ", _asked.VoicesWithoutKey)} need your key, which Cuebot never takes over. They stay silent until you enter it.";
    public string VoicesLabel => $"Until then, let {_asked.LocalVoice} on this computer speak instead";

    public bool UseLocalVoices
    {
        get => _answers.LocalVoices;
        set => Answer(_answers.LocalVoices != value, () => _answers.LocalVoices = value, nameof(UseLocalVoices));
    }

    public IReadOnlyList<MoveSpeechQuestion> SpeechQuestions { get; private set; } = [];

    // ---- notes ----

    public bool AsksNotes => _asked.ViewerNotes > 0 && _viewers.Switched is null;
    public string NotesLabel => _asked.ViewerNotes == 1 ? "Bring over your note about 1 viewer. Only you can see it."
        : $"Bring over your notes about {N(_asked.ViewerNotes)} viewers. Only you can see them.";

    public bool BringNotes
    {
        get => !_answers.LeaveViewerNotes;
        set => Answer(_answers.LeaveViewerNotes == value, () => _answers.LeaveViewerNotes = !value, nameof(BringNotes));
    }

    // ---- dates of quotes ----

    public bool AsksDates => _asked.UnclearQuoteDates > 0;
    public string DatesText => $"{(_asked.UnclearQuoteDates == 1 ? "1 quote has a date" : $"{N(_asked.UnclearQuoteDates)} quotes have dates")} that can be read in two ways. What does “{_asked.QuoteDateSample}” mean?";
    public IReadOnlyList<MoveChoice<SourceDateOrder>> DateChoices { get; private set; } = [];

    public MoveChoice<SourceDateOrder>? QuoteDates
    {
        get => DateChoices.FirstOrDefault(c => c.Value == _answers.QuoteDates);
        set
        {
            // The list writes null back while its choices change.
            if (value is not null) Answer(_answers.QuoteDates != value.Value, () => _answers.QuoteDates = value.Value, nameof(QuoteDates));
        }
    }

    // ---- counter files ----

    public bool AsksCounterFiles => _asked.CounterFiles > 0;
    public string CounterFilesText => (_asked.CounterFiles == 1 ? "1 counter writes its number to a text file." : $"{N(_asked.CounterFiles)} counters write their number to a text file.")
        + " Choose the folder for the new files. Nothing is written there until you say yes to each file on the Variables page.";
    public string CounterFolder => _answers.CounterFolder ?? (_asked.CounterFolder.Length > 0 ? _asked.CounterFolder : "No folder yet: the files are left out.");
    public bool HasOwnCounterFolder => _answers.CounterFolder is not null;
    public IRelayCommand UseSuggestedFolderCommand => new RelayCommand(() => ChooseCounterFolder(null));

    /// <summary>Null for the folder Cuebot suggests.</summary>
    public void ChooseCounterFolder(string? folder)
    {
        Answer(_answers.CounterFolder != folder, () => _answers.CounterFolder = folder, nameof(CounterFolder));
        OnPropertyChanged(nameof(HasOwnCounterFolder));
    }

    private void Answer(bool isNew, Action take, string name)
    {
        if (!isNew) return;
        take();
        OnPropertyChanged(name);
        _ = PlanAsync();
    }

    private void ShowQuestions(ImportQuestions questions)
    {
        // The lists stay the same while the questions do, so a choice does not lose the keyboard.
        if (!SpeechQuestions.Select(q => q.Choices.Count).SequenceEqual(questions.UnclearSpeech.Select(s => s.Meanings.Count + 1))
            || !_asked.UnclearSpeech.Select(s => (s.Number, s.Steps)).SequenceEqual(questions.UnclearSpeech.Select(s => (s.Number, s.Steps)))
            || SpeechQuestions.Zip(questions.UnclearSpeech).Any(q => q.First.Selected.Value != (_answers.SpeechServices.GetValueOrDefault(q.Second.Number) ?? "")))
        {
            SpeechQuestions = [.. questions.UnclearSpeech.Select(s => new MoveSpeechQuestion(s, _answers.SpeechServices.GetValueOrDefault(s.Number) ?? "", answer =>
            {
                if (answer.Length == 0) _answers.SpeechServices.Remove(s.Number);
                else _answers.SpeechServices[s.Number] = answer;
                _ = PlanAsync();
            }))];
        }
        if (questions.QuoteDateSample != _asked.QuoteDateSample || DateChoices.Count == 0)
            DateChoices =
            [
                new(SourceDateOrder.Unclear, "I do not know: leave the dates out"),
                .. new[] { SourceDateOrder.DayFirst, SourceDateOrder.MonthFirst }.Select(order => new MoveChoice<SourceDateOrder>(order,
                    SourceQuoteDates.Read(questions.QuoteDateSample, order).Date is { } date ? date.ToString("d MMMM yyyy", CultureInfo.CurrentCulture)
                        : order == SourceDateOrder.DayFirst ? "The day comes first" : "The month comes first")),
            ];
        _asked = questions;
        foreach (var name in new[]
        {
            nameof(HasQuestions), nameof(AsksOlder), nameof(OlderText), nameof(OlderLabel), nameof(UseOlder), nameof(AsksVoices), nameof(VoicesText), nameof(VoicesLabel), nameof(UseLocalVoices),
            nameof(SpeechQuestions), nameof(AsksNotes), nameof(NotesLabel), nameof(BringNotes), nameof(AsksDates), nameof(DatesText), nameof(DateChoices), nameof(QuoteDates),
            nameof(AsksCounterFiles), nameof(CounterFilesText), nameof(CounterFolder), nameof(HasOwnCounterFolder),
        }) OnPropertyChanged(name);
    }
}

/// <summary>Never remembered between backups. Each replacement needs a fresh choice.</summary>
public sealed class MoveEditRow(ProfileImportEdit edit, bool replace, Action changed) : ObservableObject
{
    private bool _replace = replace;
    internal ProfileImportEdit Edit => edit;
    public string Label => (edit.Deleted ? "Restore " : "Replace ") + edit.Label;
    public bool Replace
    {
        get => _replace;
        set
        {
            if (SetChoice(value)) changed();
        }
    }

    internal bool SetChoice(bool value) => SetProperty(ref _replace, value, nameof(Replace));
}
