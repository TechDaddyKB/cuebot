using System.Net;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Servers;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Remote;

namespace Cuebot.UiTests;

/// <summary>The documentation pictures show made-up values in the place of the computer's own (<see cref="NeutralHost"/>).</summary>
public sealed class NeutralScreenshotTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-docs-neutral-").FullName;
    private readonly AppHost _host;

    public NeutralScreenshotTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }

    [AvaloniaFact]
    public void No_page_of_the_seeded_pictures_shows_this_computers_name_addresses_or_folders()
    {
        DocsDemoData.Seed(_host);
        Assert.Equal(NeutralHost.Name, _host.Get<RemoteHub>().SelfName);
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        var problems = new List<string>();
        var texts = 0;
        foreach (var page in vm.Pages)
        {
            vm.SelectedPage = page;
            if (page is ServersViewModel servers)
            {
                servers.AllowLan = true;
                NeutralHost.ShowPairing(servers);
                Assert.All(servers.PairingHosts, a => Assert.StartsWith("192.0.2.", IPAddress.Parse(a).ToString()));
            }
            CardPump.Pump();
            var tabs = window.GetVisualDescendants().OfType<TabControl>().FirstOrDefault()?.Items.OfType<TabItem>()
                .Where(t => t.Header is string && t.IsVisible).ToList() ?? [];
            if (tabs.Count == 0) Check(page.Title);
            foreach (var tab in tabs)
            {
                tab.IsSelected = true;
                Check($"{page.Title}/{tab.Header}");
            }
        }
        Assert.True(problems.Count == 0, string.Join("\n", problems));
        Assert.True(texts > 1000, $"only {texts} texts looked at");
        window.Close();

        void Check(string where)
        {
            window.OpenCards();
            NeutralHost.Apply(window);
            CardPump.Pump();
            foreach (var (text, _) in NeutralHost.Texts(window))
            {
                texts++;
                if (NeutralHost.Clean(text) != text) problems.Add($"{where}: {text}");
            }
        }
    }

    [Fact]
    public void Values_of_this_computer_are_replaced()
    {
        Assert.Equal($"On {NeutralHost.Name}.", NeutralHost.Clean($"On {Environment.MachineName}."));
        Assert.Equal("/home/streamer/.config/Cuebot", NeutralHost.Clean(_dataDir));
        Assert.StartsWith("/home/streamer", NeutralHost.Clean(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)));
        foreach (var address in Cuebot.Server.Api.PairingLink.LanAddresses()) Assert.Equal(NeutralHost.Address, NeutralHost.Clean(address));
        Assert.DoesNotContain(Uri.EscapeDataString(Environment.MachineName), NeutralHost.PairingLink);
    }
}
