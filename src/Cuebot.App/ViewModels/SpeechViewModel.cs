using CommunityToolkit.Mvvm.ComponentModel;
using Cuebot.App.ViewModels.Speech;
using Cuebot.Speech;

namespace Cuebot.App.ViewModels;

/// <summary>
/// Text-to-speech page (Speaker.bot parity): one sub-page per area (listed under Speech in the section list). Every edit writes straight into the live
/// <see cref="SpeechSettings"/> and schedules a save; service events are marshaled to the UI thread.
/// </summary>
public sealed partial class SpeechViewModel : PageViewModel
{
    internal const int EnginesTab = 1;
    internal const int UsersTab = 3;

    private readonly SpeechPageContext _ctx;

    /// <param name="audioInput">Microphone access for the VoiceGate device list and level meter; optional.</param>
    public const string PageTitle = "Text to Speech";

    public SpeechViewModel(SpeechService speech, IAudioInput? audioInput = null) : base(PageTitle)
    {
        _ctx = new SpeechPageContext(speech, audioInput);
        Overview = new SpeechOverviewViewModel(_ctx);
        Engines = new SpeechEnginesViewModel(_ctx);
        Aliases = new SpeechAliasesViewModel(_ctx);
        Users = new SpeechUsersViewModel(_ctx);
        Chat = new SpeechChatViewModel(_ctx);
        Overview.Chat = Chat;
        Overview.ShowReadChat = () => OpenReadChat();
        Filters = new SpeechFiltersViewModel(_ctx);
        Events = new SpeechEventsViewModel(_ctx);
        Gate = new SpeechGateViewModel(_ctx);
        speech.StateChanged += () => OnUi(Refresh);
    }

    public SpeechOverviewViewModel Overview { get; }
    public SpeechEnginesViewModel Engines { get; }

    public override IEnumerable<CardEntry> OwnCards =>
        Engines.LocalEngines.Concat(Engines.CloudEngines).Select(e => new CardEntry(e.CardId, Title, "Engines", e.Name) { IsExtra = !e.IsCommon });
    public SpeechAliasesViewModel Aliases { get; }
    public SpeechUsersViewModel Users { get; }
    public SpeechChatViewModel Chat { get; }
    public SpeechFiltersViewModel Filters { get; }
    public SpeechEventsViewModel Events { get; }
    public SpeechGateViewModel Gate { get; }

    /// <summary>Opens the "Read chat aloud" card; set by the window.</summary>
    public Action OpenReadChat { get; set; } = () => { };

    [ObservableProperty] private int _selectedTab;

    public override IReadOnlyList<string> SubPages { get; } =
        ["Overview", "Engines", "Voice aliases", "Users", "Chat & commands", "Filters", "Events", "VoiceGate & queue"];

    public override int SubPageIndex
    {
        get => SelectedTab;
        set
        {
            if (value >= 0) SelectedTab = value;
        }
    }

    partial void OnSelectedTabChanged(int value)
    {
        OnPropertyChanged(nameof(SubPageIndex));
        OnPropertyChanged(nameof(SubPageTitle));
        if (value == UsersTab) Users.Refresh(); // the directory changes as chatters speak
        if (value == EnginesTab) Engines.RefreshStatus();
    }

    private void Refresh()
    {
        Overview.Refresh();
        Events.Refresh();
        Gate.Refresh();
    }

    public override string ToString() => Title;
}
