using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Speech;

namespace Cuebot.App.ViewModels.Speech;

/// <summary>What speech is doing, in one word for the whole page.</summary>
public enum SpeechState
{
    /// <summary>The main switch is off.</summary>
    Off,

    /// <summary>Paused by hand; the text being read finishes.</summary>
    Paused,

    /// <summary>VoiceGate waits while the microphone hears you.</summary>
    Held,

    /// <summary>A text is being read.</summary>
    Speaking,

    /// <summary>Nothing to read.</summary>
    Idle,
}

public sealed record QueueItemViewModel(long Id, string Text, string Meta, string User)
{
    public string Platform { get; init; } = "";
    public string UserId { get; init; } = "";
    public string Source { get; init; } = "";

    public bool HasUser => User.Length > 0;

    /// <summary>Muting is about a viewer's chat, so only chat texts offer it (events are still announced).</summary>
    public bool CanMute => HasUser && Source == "chat";

    // What a screen reader says for the row's buttons, so each row's are told apart.
    public string SkipName => HasUser ? $"Skip the waiting text from {User}: {Text}" : $"Skip the waiting text: {Text}";
    public string StopUserName => $"Skip every waiting text from {User}";
    public string MuteUserName => $"Mute {User}";

    public static QueueItemViewModel From(QueuedSpeech q) =>
        new(q.Id, q.Text, Join(q.Alias.Length > 0 ? q.Alias : "default voice", q.User, q.Source, q.Priority != 0 ? $"priority {q.Priority}" : ""), q.User)
        {
            Platform = q.Platform, UserId = q.UserId, Source = q.Source,
        };

    internal static string Join(params string[] parts) => string.Join(" · ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));
}

public sealed record HistoryItemViewModel(string Time, string Text, string Meta, bool Skipped)
{
    public static HistoryItemViewModel From(SpeechHistoryEntry e) =>
        new(e.Time.ToLocalTime().ToString("HH:mm:ss"), e.Text,
            QueueItemViewModel.Join(e.Alias, e.EngineId.Length > 0 ? $"{e.EngineId}/{e.VoiceId}" : "", e.User, e.Source, e.Skipped ? "skipped" : ""),
            e.Skipped);
}

/// <summary>Overview tab: switches, the queue, history, a test box, master volume and the global output device.</summary>
public sealed partial class SpeechOverviewViewModel : ObservableObject
{
    private readonly SpeechPageContext _ctx;

    public SpeechOverviewViewModel(SpeechPageContext ctx)
    {
        _ctx = ctx;
        OutputDevices = ctx.OutputDeviceChoices("System default");
        AliasChoices = ctx.AliasChoices("Default voice");
        ctx.ChoicesChanged += () =>
        {
            AliasChoices = ctx.AliasChoices("Default voice");
            OnPropertyChanged(nameof(AliasChoices));
            OnPropertyChanged(nameof(TestAlias));
        };
        Refresh();
    }

    private SpeechService Speech => _ctx.Speech;

    /// <summary>The Chat &amp; commands tab's settings: "Read chat aloud" can be switched here too.</summary>
    public SpeechChatViewModel Chat { get; internal set; } = null!;

    internal Action ShowReadChat { get; set; } = () => { };

    [RelayCommand]
    private void ShowReadChatCard() => ShowReadChat();

    public bool Enabled
    {
        get => Speech.Enabled;
        set
        {
            Speech.Enabled = value;
            OnPropertyChanged();
            OnStateChanged();
        }
    }

    public bool EventsEnabled
    {
        get => Speech.EventsEnabled;
        set { Speech.EventsEnabled = value; OnPropertyChanged(); }
    }

    public bool Paused
    {
        get => Speech.Paused;
        set
        {
            Speech.Paused = value;
            OnPropertyChanged();
            OnStateChanged();
        }
    }

    /// <summary>What speech is doing. The page's one state: the label, Play and Pause all follow it.</summary>
    public SpeechState State =>
        !Speech.Enabled ? SpeechState.Off
        : Speech.Paused ? SpeechState.Paused
        : Speech.VoiceGateHolding ? SpeechState.Held
        : Speech.CurrentText is not null ? SpeechState.Speaking
        : SpeechState.Idle;

    /// <summary><see cref="State"/> in words, next to Play and Pause.</summary>
    public string StateText => State switch
    {
        SpeechState.Off => "Speech is off",
        SpeechState.Paused => "Paused",
        SpeechState.Held => HeldText,
        SpeechState.Speaking => "Speaking",
        _ => "Idle",
    };

    /// <summary>How the whole page says that VoiceGate is holding speech.</summary>
    internal const string HeldText = "Held while you talk";

    /// <summary>The label is green while texts are read as they come, and amber while something holds them.</summary>
    public bool IsHeldUp => State is SpeechState.Off or SpeechState.Paused or SpeechState.Held;

    private void OnStateChanged()
    {
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(StateText));
        OnPropertyChanged(nameof(IsHeldUp));
        OnPropertyChanged(nameof(CanPlay));
        PlayCommand.NotifyCanExecuteChanged();
        PauseCommand.NotifyCanExecuteChanged();
    }

    public bool CanPlay => State == SpeechState.Paused;

    /// <summary>Lets the queue read waiting texts again.</summary>
    [RelayCommand(CanExecute = nameof(CanPlay))]
    private void Play() => Paused = false;

    private bool CanPause() => State is SpeechState.Held or SpeechState.Speaking or SpeechState.Idle;

    /// <summary>Holds the queue; the text being read finishes.</summary>
    [RelayCommand(CanExecute = nameof(CanPause))]
    private void Pause() => Paused = true;

    public string CurrentText => Speech.CurrentText ?? "Nothing is playing.";

    public bool IsSpeaking => Speech.CurrentText is not null;

    public IReadOnlyList<QueueItemViewModel> Queue { get; private set; } = [];

    public string QueueHeader => Queue.Count == 0 ? "Queue — empty" : $"Queue — {Queue.Count} waiting";

    public IReadOnlyList<HistoryItemViewModel> History { get; private set; } = [];

    public bool HasQueue => Queue.Count > 0;

    public bool HasHistory => History.Count > 0;

    public double MasterVolume
    {
        get => _ctx.Settings.MasterVolume;
        set
        {
            var v = SpeechText.Clamp(value, 0, 100);
            if (v == _ctx.Settings.MasterVolume) return;
            _ctx.Settings.MasterVolume = v;
            _ctx.Save();
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<Choice> OutputDevices { get; private set; }

    public Choice? OutputDevice
    {
        get => SpeechPageContext.Find(OutputDevices, _ctx.Settings.OutputDeviceId);
        set
        {
            if (value is null || value.Value == _ctx.Settings.OutputDeviceId) return;
            _ctx.Settings.OutputDeviceId = value.Value;
            _ctx.Save();
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<Choice> AliasChoices { get; private set; }

    private string _testAlias = "";

    public Choice? TestAlias
    {
        get => SpeechPageContext.Find(AliasChoices, _testAlias) ?? AliasChoices[0];
        set
        {
            if (value is null) return;
            _testAlias = value.Value;
            OnPropertyChanged();
        }
    }

    [ObservableProperty] private string _testText = "Hello from Cuebot!";
    [ObservableProperty] private string _error = "";

    /// <summary>Re-reads the live state; called on the UI thread after <see cref="SpeechService.StateChanged"/>.</summary>
    public void Refresh()
    {
        Queue = Speech.Queue.Select(QueueItemViewModel.From).ToArray();
        History = Speech.History.Select(HistoryItemViewModel.From).ToArray();
        OnPropertyChanged(nameof(Queue));
        OnPropertyChanged(nameof(QueueHeader));
        OnPropertyChanged(nameof(HasQueue));
        OnPropertyChanged(nameof(History));
        OnPropertyChanged(nameof(HasHistory));
        OnPropertyChanged(nameof(CurrentText));
        OnPropertyChanged(nameof(IsSpeaking));
        OnPropertyChanged(nameof(Paused));
        OnStateChanged();
        OnPropertyChanged(nameof(Enabled));
        OnPropertyChanged(nameof(EventsEnabled));
    }

    [RelayCommand]
    private void RefreshDevices()
    {
        OutputDevices = _ctx.OutputDeviceChoices("System default");
        OnPropertyChanged(nameof(OutputDevices));
        OnPropertyChanged(nameof(OutputDevice));
    }

    [RelayCommand]
    private Task Speak()
    {
        Error = "";
        if (!Speech.Enabled)
        {
            Error = "Speech is off. Turn it on to speak.";
            return Task.CompletedTask;
        }
        // Queued like any text (it may wait behind others or a paused queue), so the button doesn't wait for it; a failure
        // when it plays (an output device that refuses...) shows here, not only in the log.
        var spoken = Speech.SpeakAsync(TestText, new SpeakOptions { Alias = _testAlias.Length > 0 ? _testAlias : null, Source = "test" }, wait: true);
        _ = spoken.ContinueWith(t => Error = t.Exception?.InnerException?.Message ?? "Could not speak.", CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.FromCurrentSynchronizationContext());
        return Task.CompletedTask;
    }

    [RelayCommand]
    private void Skip() => Speech.SkipCurrent();

    /// <summary>Steps the queue forward one text (one waiting text plays even while paused).</summary>
    [RelayCommand]
    private void SpeakNext() => Speech.SpeakNext();

    [RelayCommand]
    private void ClearQueue() => Speech.ClearQueue();

    /// <summary>Drops just this waiting text.</summary>
    [RelayCommand]
    private void SkipQueued(QueueItemViewModel? item)
    {
        if (item is not null) Speech.RemoveQueued(item.Id);
    }

    /// <summary>Drops everything waiting from this item's user (and stops them if speaking).</summary>
    [RelayCommand]
    private void StopUser(QueueItemViewModel? item)
    {
        if (item is { HasUser: true }) Speech.StopUser(null, null, item.User);
    }

    /// <summary>Never reads this viewer's chat again (Ignored on the Users tab) and drops what they have waiting.</summary>
    [RelayCommand]
    private void MuteUser(QueueItemViewModel? item)
    {
        if (item is { CanMute: true }) Speech.MuteUser(item.Platform, item.UserId, item.User);
    }
}
