using Avalonia.Threading;
using Cuebot.App.ViewModels.Actions;
using Cuebot.App.ViewModels.History;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Overlays;
using Cuebot.Server;

namespace Cuebot.App.ViewModels;

/// <summary>The Dashboard's links to the other pages, and what makes it look again.</summary>
public sealed partial class MainWindowViewModel
{
    private void WireDashboard(AppHost host, Home.StreamChecks checks, ActionsViewModel actions, HistoryViewModel history)
    {
        var commands = Pages.OfType<CommandsViewModel>().Single();
        var overlays = Pages.OfType<OverlaysViewModel>().Single();
        var setup = Dashboard.Setup!;

        void OpenCard(string id) => ShowCard(id);
        void OpenPage(string title) => SelectedPage = Pages.FirstOrDefault(p => p.Title == title) ?? SelectedPage;

        checks.OpenCard = OpenCard;
        checks.OpenPage = OpenPage;
        checks.CopyLink = setup.CopyLinkAsync;
        setup.OpenCard = OpenCard;
        setup.OpenPage = OpenPage;
        setup.MakeOverlay = overlays.MakeFirst;
        setup.StartOverlayServer = checks.StartOverlayServerAsync;
        if (Pages.OfType<VoiceControl.VoiceControlViewModel>().FirstOrDefault() is { } voice) voice.Wake.OpenPage = OpenPage;
        if (Pages.OfType<Assistant.AssistantViewModel>().FirstOrDefault() is { } assistant) assistant.OpenCard = OpenCard;
        Pages.OfType<SpeechViewModel>().Single().OpenReadChat = () => OpenCard("speech.read-chat");
        commands.OpenCard = OpenCard;
        commands.OpenPage = OpenPage;
        commands.OpenAction = OpenAction;
        setup.First.OpenCommand = OpenCommand;
        foreach (var starter in Pages.OfType<Extras.ViewerQueueViewModel>().SelectMany(p => p.Commands)) starter.OpenCommand = OpenCommand;
        setup.First.OpenAction = OpenAction;
        Dashboard.Feed.WhyRequested += e =>
        {
            history.ShowEvent(e);
            SelectedPage = history;
        };

        void OpenCommand(Guid id)
        {
            commands.Show(id);
            SelectedPage = commands;
        }

        void OpenAction(Guid id)
        {
            if (actions.SelectAction(id)) SelectedPage = actions;
        }

        // Changes come in bursts (typing in an editor, an import), so one look is enough.
        var posted = false;
        void LookAgain()
        {
            if (posted) return;
            posted = true;
            Dispatcher.UIThread.Post(() =>
            {
                posted = false;
                Dashboard.RefreshState();
            }, DispatcherPriority.Background);
        }
        void Later() => Dispatcher.UIThread.Post(LookAgain);

        host.Get<ProfileService>().Changed += Later;
        host.Get<CommandStore>().Changed += Later;
        host.Get<OverlayStore>().Changed += _ => Later();
        host.Get<ServerManager>().StatusChanged += Later;
    }

    /// <summary>
    /// The name a platform's signed-in account goes by ("" when it has none). The services are looked up once: a late look
    /// may come while Cuebot closes.
    /// </summary>
    private static Func<string, string> Accounts(AppHost host)
    {
        var twitch = host.Get<Cuebot.Twitch.TwitchService>();
        var youtube = host.Get<Cuebot.YouTube.YouTubeService>();
        var kick = host.Get<Cuebot.Kick.KickService>();
        var rumble = host.Get<Cuebot.Rumble.RumbleService>();
        return platform => platform switch
        {
            "Twitch" => twitch.Settings.Login,
            "YouTube" => youtube.Settings.Broadcaster.ChannelTitle,
            "Kick" => kick.BroadcasterName ?? "",
            "Rumble" => rumble.ChannelName ?? rumble.SignedInUser ?? "",
            _ => "",
        };
    }
}
