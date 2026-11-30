using Cuebot.App.ViewModels.Elgato;
using Cuebot.App.ViewModels.GoXlr;
using Cuebot.App.ViewModels.WaveLink;

namespace Cuebot.App.ViewModels.Integrations;

/// <summary>
/// The Apps &amp; devices page: the app and service integrations, Elgato (lights and webcams), Wave Link and GoXLR,
/// and the Discord bot, as sub-pages in the section list. (Stream Deck has its own page under Decks &amp; Input.)
/// </summary>
public sealed class IntegrationsPageViewModel(IntegrationsViewModel integrations, ElgatoViewModel elgato, WaveLinkViewModel waveLink,
    GoXlrViewModel goXlr, DiscordBotViewModel discordBot) : PageViewModel("Apps & devices")
{
    public IntegrationsViewModel Integrations { get; } = integrations;

    public ElgatoViewModel Elgato { get; } = elgato;

    public WaveLinkViewModel WaveLink { get; } = waveLink;

    public GoXlrViewModel GoXlr { get; } = goXlr;

    public DiscordBotViewModel DiscordBot { get; } = discordBot;

    public override bool HidesCard(string id) => id.StartsWith("wavelink.", StringComparison.Ordinal) && !WaveLink.IsAvailable;

    private int _selectedTab;

    public int SelectedTab
    {
        get => _selectedTab;
        set
        {
            if (!SetProperty(ref _selectedTab, value)) return;
            OnPropertyChanged(nameof(SubPageIndex));
            OnPropertyChanged(nameof(SubPageTitle));
        }
    }

    public override IReadOnlyList<string> SubPages { get; } = ["Apps & services", "Lights & cameras", "Wave Link", "GoXLR", "Discord bot"];

    public override int SubPageIndex
    {
        get => SelectedTab;
        set
        {
            if (value >= 0) SelectedTab = value;
        }
    }
}
