using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.YouTube;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.YouTube;

namespace Cuebot.UiTests;

/// <summary>The YouTube page's Accounts card: the links YouTube asks for, and what a sign-out left at Google.</summary>
public sealed class YouTubePageTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-youtube-").FullName;
    private readonly AppHost _host;

    public YouTubePageTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }

    [AvaloniaFact]
    public async Task Shows_the_terms_and_says_when_a_sign_out_left_cuebot_listed_at_google()
    {
        var youtube = _host.Get<YouTubeService>();
        youtube.Settings.Broadcaster.RefreshToken = "streamer";
        youtube.Settings.Bot.RefreshToken = "bot";
        var vm = new MainWindowViewModel(_host);
        var page = vm.Pages.OfType<YouTubeViewModel>().Single();
        vm.SelectedPage = page;
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 1000 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        try
        {
            foreach (var card in window.GetVisualDescendants().OfType<Cuebot.App.Controls.CollapsibleCard>().Where(c => c.CardId == "youtube.accounts"))
                card.IsExpanded = true;
            Dispatcher.UIThread.RunJobs();
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => b.Name == "YouTubeTerms" && b.IsEffectivelyVisible);
            Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => b.Name == "GooglePrivacy" && b.IsEffectivelyVisible);
            TextBlock? Note() => window.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "SignOutNote" && t.IsEffectivelyVisible);
            Assert.Null(Note());

            await page.SignOutBotCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();

            Assert.Contains("still listed in your Google account", Note()?.Text);
            Assert.True(youtube.IsBroadcasterSignedIn);
        }
        finally
        {
            window.Close();
        }
    }
}
