using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Shell;
using Cuebot.App.ViewModels;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Storage;

namespace Cuebot.UiTests;

/// <summary>The tray menu lists apps and services only when asked to, and never one that was not set up.</summary>
public sealed class TrayMenuTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-tray-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private sealed class Service(string name, bool setUp, ConnectionState state) : IConnectionStatus
    {
        public string Name => name;
        public ConnectionState State { get; set; } = state;
        public string StatusMessage => "";
        public bool IsSetUp { get; set; } = setUp;
        public event Action? StatusChanged { add { } remove { } }
    }

    private static readonly string[] Bare = ["Hide Cuebot", "-", "Quit Cuebot"];

    private (NativeMenu Menu, TrayConnections Tray, AppSettingsStore Store) Make(params Service[] services)
    {
        var store = new AppSettingsStore(new AppPaths(_dir));
        var quit = new NativeMenuItem("Quit Cuebot");
        var menu = new NativeMenu();
        menu.Items.Add(new NativeMenuItem("Hide Cuebot"));
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(quit);
        var tray = new TrayConnections(menu, quit, services, store);
        tray.Update();
        return (menu, tray, store);
    }

    private static string[] Lines(NativeMenu menu) => menu.Items.Select(i => i is NativeMenuItemSeparator ? "-" : ((NativeMenuItem)i).Header!).ToArray();

    [AvaloniaTheory]
    [InlineData(false, false, new string[0])]
    [InlineData(true, false, new[] { "Twitch: Connected" })]
    [InlineData(false, true, new[] { "OBS: Error", "Kick: Disconnected" })]
    [InlineData(true, true, new[] { "Twitch: Connected", "OBS: Error", "Kick: Disconnected" })]
    public void Only_what_was_asked_for_is_listed(bool connected, bool disconnected, string[] expected)
    {
        var (menu, tray, store) = Make(new Service("Twitch", true, ConnectionState.Connected), new Service("OBS", true, ConnectionState.Error),
            new Service("Kick", true, ConnectionState.Disconnected), new Service("DonorDrive", false, ConnectionState.Disconnected));
        Assert.Equal(Bare, Lines(menu));   // nothing until the user asks
        Assert.Equal("", tray.Summary);

        store.Settings.General.TrayShowsConnected = connected;
        store.Settings.General.TrayShowsDisconnected = disconnected;
        tray.Update();
        Assert.Equal(expected.Length == 0 ? Bare : ["Hide Cuebot", "-", .. expected, "-", "Quit Cuebot"], Lines(menu));
        Assert.Equal(string.Join(", ", expected), tray.Summary);

        store.Settings.General.TrayShowsConnected = store.Settings.General.TrayShowsDisconnected = false;
        tray.Update();
        Assert.Equal(Bare, Lines(menu));
    }

    [AvaloniaFact]
    public void The_list_follows_the_connections()
    {
        var obs = new Service("OBS", false, ConnectionState.Disconnected);
        var kick = new Service("Kick", true, ConnectionState.Connected);
        var (menu, tray, store) = Make(obs, kick);
        store.Settings.General.TrayShowsDisconnected = true;
        tray.Update();
        Assert.Equal(Bare, Lines(menu));

        obs.IsSetUp = true;
        tray.Update();
        Assert.Contains("OBS: Disconnected", Lines(menu));
        obs.State = ConnectionState.Connected;
        kick.State = ConnectionState.Disconnected;
        kick.IsSetUp = false;   // it does not say it is set up, but it was connected a moment ago
        tray.Update();
        Assert.Equal(["Hide Cuebot", "-", "Kick: Disconnected", "-", "Quit Cuebot"], Lines(menu));
    }

    [AvaloniaFact]
    public async Task The_settings_are_off_at_first_and_are_kept()
    {
        await using var host = AppHost.Create(new AppPaths(_dir));
        var vm = new MainWindowViewModel(host);
        var window = new MainWindow { DataContext = vm, Width = 1360, Height = 860 };
        window.Show();
        vm.SelectedPage = vm.Pages.Single(p => p.Title == "Settings");
        CardPump.Pump();
        CardPump.Card(window, "settings.window").IsExpanded = true;
        CardPump.Pump();
        foreach (var name in new[] { "TrayConnected", "TrayDisconnected" })
        {
            var box = window.GetVisualDescendants().OfType<CheckBox>().Single(c => c.Name == name);
            Assert.False(box.IsChecked);
            Assert.True(box.IsEffectivelyVisible && box.IsEffectivelyEnabled);
            var at = box.TranslatePoint(new Avalonia.Point(10, box.Bounds.Height / 2), window)!.Value;
            window.MouseDown(at, Avalonia.Input.MouseButton.Left);
            window.MouseUp(at, Avalonia.Input.MouseButton.Left);
            CardPump.Pump();
            Assert.True(box.IsChecked);
        }
        TestApp.SaveFrame(window, Path.Combine(Path.GetTempPath(), "cuebot-ui-frames", "tray-settings.png"));
        window.Close();
        var general = new AppSettingsStore(new AppPaths(_dir)).Settings.General;
        Assert.True(general is { TrayShowsConnected: true, TrayShowsDisconnected: true });
    }
}
