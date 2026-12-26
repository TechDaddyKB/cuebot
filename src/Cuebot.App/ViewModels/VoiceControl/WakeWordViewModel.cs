using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Speech;
using Cuebot.VoiceControl.Wake;

namespace Cuebot.App.ViewModels.VoiceControl;

/// <summary>Voice Control → Wake word: "Hey Cuebot, …", who answers, what works without set-up, and a box to try it.</summary>
public sealed partial class WakeWordViewModel : ObservableObject
{
    public const string DefaultVoice = "Default voice";

    private readonly VoiceControlViewModel _page;
    private readonly WakeWordService _wake;
    private readonly SpeechService? _speech;

    public WakeWordViewModel(VoiceControlViewModel page, WakeWordService wake, SpeechService? speech)
    {
        _page = page;
        _wake = wake;
        _speech = speech;
        Functions = wake.Functions.All.Select(f => new VoiceFunctionRowViewModel(wake, f, FunctionsChanged)).ToArray();
        wake.Changed += () => PageViewModel.OnUi(RefreshActivity);
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName is nameof(VoiceControlViewModel.IsListening) or nameof(VoiceControlViewModel.ModelReady) or nameof(VoiceControlViewModel.IsWhisper))
                RefreshSetup();
        };
        SyncHistory();
        _ = CheckAssistantAsync();
    }

    /// <summary>The page around it: the speech model and whether listening starts by itself are its settings.</summary>
    public VoiceControlViewModel Page => _page;

    private WakeWordSettings S => _wake.Settings;

    private void Save([System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        _wake.SettingsChanged();
        OnPropertyChanged(name);
        RefreshSetup();
    }

    // ---- The wake word ----------------------------------------------------------------------------------------------

    public bool Enabled
    {
        get => S.Enabled;
        set
        {
            if (S.Enabled == value) return;
            S.Enabled = value;
            Save();
            // Turning it on means wanting to be heard now; what is missing shows on the page.
            if (value && !_page.IsListening && !NeedsModel) _page.StartCommand.Execute(null);
        }
    }

    public string Phrases
    {
        get => S.Phrases;
        set { S.Phrases = value ?? ""; Save(); }
    }

    public bool RequiredForCommands
    {
        get => S.RequiredForCommands;
        set { S.RequiredForCommands = value; Save(); }
    }

    public bool IgnoreWhileSpeaking
    {
        get => S.IgnoreWhileSpeaking;
        set { S.IgnoreWhileSpeaking = value; Save(); }
    }

    public decimal? ListenSeconds
    {
        get => S.ListenSeconds;
        set { S.ListenSeconds = (int)Math.Clamp(value ?? 8, 3, 60); Save(); }
    }

    public string Acknowledge
    {
        get => S.Acknowledge;
        set { S.Acknowledge = value ?? ""; Save(); }
    }

    private string FirstPhrase => S.Phrases.Split(',')[0].Trim();

    public bool NeedsModel => _page.IsWhisper && !_page.ModelReady;

    /// <summary>What is still missing, or what to say.</summary>
    public string SetupHint => !Enabled ? "Turn it on, then talk to Cuebot without touching anything."
        : NeedsModel ? "One thing is missing: the file that lets Cuebot understand speech. Download it once, then click Start Listening."
        : !_page.IsListening ? "Click Start Listening at the top of the page."
        : $"Ready. Say \"{FirstPhrase}, what time is it?\"";

    public string CardStatus => !Enabled ? "Off" : _page.IsListening ? $"On: \"{FirstPhrase}\"" : "On, but not listening";

    private void RefreshSetup()
    {
        OnPropertyChanged(nameof(NeedsModel));
        OnPropertyChanged(nameof(SetupHint));
        OnPropertyChanged(nameof(CardStatus));
    }

    // ---- Answers ----------------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AnswersStatus))]
    private bool _assistantReady;

    [ObservableProperty] private string _assistantStatus = "Checking…";

    /// <summary>Opens another page by its title (set by the main window).</summary>
    public Action<string> OpenPage { get; set; } = _ => { };

    [RelayCommand]
    private void OpenAssistant() => OpenPage("Assistant");

    [RelayCommand]
    private async Task CheckAssistantAsync()
    {
        try
        {
            var status = await _wake.AssistantStatusAsync();
            AssistantReady = status.Ready;
            AssistantStatus = status.Ready ? $"{status.Message} answers." : $"{status.Message} Until an AI is set up, Cuebot only does the things in the list below, your voice commands and your actions.";
        }
        catch (Exception ex)
        {
            AssistantReady = false;
            AssistantStatus = ex.Message;
        }
    }

    public bool AskAssistant
    {
        get => S.AskAssistant;
        set { S.AskAssistant = value; Save(); OnPropertyChanged(nameof(AnswersStatus)); }
    }

    public bool AssistantMayAct
    {
        get => S.AssistantMayAct;
        set { S.AssistantMayAct = value; Save(); }
    }

    public bool Speak
    {
        get => S.Speak;
        set { S.Speak = value; Save(); OnPropertyChanged(nameof(AnswersStatus)); }
    }

    public bool SpeakWhenDone
    {
        get => S.SpeakWhenDone;
        set { S.SpeakWhenDone = value; Save(); }
    }

    public string AnswersStatus => (AskAssistant ? AssistantReady ? "The assistant answers" : "No AI set up yet" : "Without the assistant") + (Speak ? ", out loud" : ", not out loud");

    public ObservableCollection<string> Voices { get; } = [];

    public string Voice
    {
        get => S.VoiceAlias.Length == 0 ? DefaultVoice : S.VoiceAlias;
        set
        {
            if (value is null) return;   // the list is being filled again
            S.VoiceAlias = value == DefaultVoice ? "" : value;
            Save();
        }
    }

    /// <summary>What changed on other pages since: the voices made there, and whether an AI is set up.</summary>
    public void Refresh()
    {
        var current = Voice;
        string[] voices = [DefaultVoice, .. _speech?.Settings.Aliases.Select(a => a.Name) ?? []];
        if (!voices.Contains(current)) voices = [.. voices, current];
        if (!voices.SequenceEqual(Voices))
        {
            Voices.Clear();
            foreach (var voice in voices) Voices.Add(voice);
            OnPropertyChanged(nameof(Voice));
        }
        _ = CheckAssistantAsync();
    }

    // ---- Built-in functions -----------------------------------------------------------------------------------------

    public IReadOnlyList<VoiceFunctionRowViewModel> Functions { get; }

    public string FunctionsStatus => $"{Functions.Count(f => f.Enabled)} of {Functions.Count} on";

    private void FunctionsChanged() => OnPropertyChanged(nameof(FunctionsStatus));

    // ---- Try it -----------------------------------------------------------------------------------------------------

    [ObservableProperty] private string _tryText = "";

    [RelayCommand]
    private async Task TryAsync()
    {
        var request = TryText.Trim();
        if (request.Length == 0) return;
        TryText = "";
        await _wake.HandleAsync(request);
    }

    public string Activity => _wake.Activity;
    public bool IsWorking => Activity.Length > 0;
    public bool IsConfirming => _wake.IsConfirming;

    [RelayCommand] private void Yes() => _wake.Confirm(true);
    [RelayCommand] private void No() => _wake.Confirm(false);
    [RelayCommand] private void Cancel() => _wake.CancelQuestion();

    public ObservableCollection<VoiceExchangeRow> History { get; } = [];
    public bool HasHistory => History.Count > 0;

    private void RefreshActivity()
    {
        OnPropertyChanged(nameof(Activity));
        OnPropertyChanged(nameof(IsWorking));
        OnPropertyChanged(nameof(IsConfirming));
        SyncHistory();
    }

    private void SyncHistory()
    {
        var rows = _wake.History.Select(h => new VoiceExchangeRow(h)).ToArray();
        if (rows.SequenceEqual(History)) return;
        History.Clear();
        foreach (var row in rows) History.Add(row);
        OnPropertyChanged(nameof(HasHistory));
    }
}

/// <summary>One built-in function: on or off, and what to say for it.</summary>
public sealed class VoiceFunctionRowViewModel(WakeWordService wake, VoiceFunction function, Action changed) : ObservableObject
{
    public string Title => function.Title;
    public string Help => function.Help;

    public bool Enabled
    {
        get => wake.IsEnabled(function);
        set
        {
            wake.SetFunction(function, value, Phrases);
            OnPropertyChanged();
            changed();
        }
    }

    public string Phrases
    {
        get => string.Join(", ", wake.PhrasesOf(function));
        set => wake.SetFunction(function, Enabled, value ?? "");
    }

    /// <summary>Emptied, the box shows the function's own phrases again.</summary>
    public void PhrasesDone() => OnPropertyChanged(nameof(Phrases));
}

public sealed record VoiceExchangeRow(VoiceExchange Exchange)
{
    public string Time => Exchange.Time.ToString("HH:mm:ss", CultureInfo.CurrentCulture);
    public string Request => Exchange.Request.Length > 0 ? $"\"{Exchange.Request}\"" : "(only the wake word)";
    public string Reply => Exchange.Reply.Length > 0 ? Exchange.Reply : Exchange.By.Length > 0 ? "Done." : "";
    public string By => Exchange.By;
}
