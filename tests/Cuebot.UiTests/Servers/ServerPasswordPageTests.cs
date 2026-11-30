using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Cuebot.App.ViewModels.Servers;
using Cuebot.App.Views.Servers;
using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Server;
using Cuebot.UiTests.Speech;

namespace Cuebot.UiTests.Servers;

/// <summary>The WebSocket password on the Servers page: made for a newly enabled server, offered for one that was already on.</summary>
public sealed class ServerPasswordPageTests : IDisposable
{
    private readonly AppLog _log = new();
    private readonly ServerManager _servers;

    public ServerPasswordPageTests()
    {
        var bus = new EventBus(_log);
        var profile = new ProfileService(null, _log);
        var globals = new GlobalVariables(null, _log);
        var registry = new Registry([], []);
        _servers = new ServerManager(null, new ServerServices
        {
            Engine = new ActionEngine(bus, profile, registry, globals, _log), Profile = profile, Globals = globals, Bus = bus, Log = _log, Registry = registry,
        });
    }

    public void Dispose() => _log.Dispose();

    private (ServersViewModel Vm, Window Window) Open()
    {
        var vm = new ServersViewModel(_servers);
        var window = new Window { Content = new ServersView { DataContext = vm }, Width = 1000, Height = 3600 };
        window.Show();
        window.OpenCards();
        UiPump.Pump();
        return (vm, window);
    }

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [AvaloniaFact]
    public void Switching_the_server_on_makes_a_password_and_hides_it()
    {
        var (vm, window) = Open();
        Named<ToggleSwitch>(window, "WebSocketEnabledBox").IsChecked = true;
        UiPump.Pump();

        var settings = _servers.Settings.WebSocket;
        Assert.True(settings.AuthenticationEnabled);
        Assert.Equal(24, settings.Password.Length);
        Assert.True(vm.WebSocketAuth);
        Assert.Contains("password", vm.Message);
        Assert.DoesNotContain(settings.Password, vm.Message);
        Assert.False(Named<StackPanel>(window, "WebSocketOpenWarning").IsVisible);
        Assert.Equal(settings.Password, vm.CopyText("wsPassword"));
        Assert.All(vm.DockUrls, d => Assert.DoesNotContain(settings.Password, d.Url));
        Assert.All(vm.DockUrls, d => Assert.EndsWith("?password=" + settings.Password, d.CopyUrl));
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), t => (t.Text ?? "").Contains(settings.Password, StringComparison.Ordinal));
        window.Close();
    }

    [AvaloniaFact]
    public void A_server_that_was_already_on_is_only_warned_about_until_the_button_is_pressed()
    {
        _servers.Settings.WebSocket.Enabled = true;
        var (vm, window) = Open();

        Assert.True(Named<StackPanel>(window, "WebSocketOpenWarning").IsVisible);
        Assert.False(_servers.Settings.WebSocket.AuthenticationEnabled);
        Assert.Equal("", _servers.Settings.WebSocket.Password);

        vm.RequirePasswordCommand.Execute(null);
        UiPump.Pump();
        Assert.False(Named<StackPanel>(window, "WebSocketOpenWarning").IsVisible);
        Assert.True(_servers.Settings.WebSocket.AuthenticationEnabled);
        Assert.Equal(24, _servers.Settings.WebSocket.Password.Length);
        Assert.True(vm.HasPendingChanges);
        window.Close();
    }

    [AvaloniaFact]
    public void Local_files_are_off_until_ticked_and_ask_for_a_password_without_requiring_it_from_other_tools()
    {
        var (vm, window) = Open();
        var box = Named<CheckBox>(window, "AllowLocalFilesBox");
        Assert.False(box.IsChecked);
        box.IsChecked = true;
        UiPump.Pump();
        Assert.True(_servers.Settings.AllowLocalFiles);
        Assert.True(vm.LocalFilesNeedPassword);
        Assert.True(vm.ShowWebSocketPassword);

        vm.MakePasswordCommand.Execute(null);
        Assert.False(vm.LocalFilesNeedPassword);
        Assert.False(_servers.Settings.WebSocket.AuthenticationEnabled);
        Assert.Equal(24, _servers.Settings.WebSocket.Password.Length);
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_password_that_was_gone_is_told_on_the_page_without_showing_it()
    {
        _servers.Settings.WebSocket.Port = 0;
        _servers.Settings.WebSocket.Enabled = true;
        _servers.Settings.WebSocket.AuthenticationEnabled = true;   // and no password
        var (vm, window) = Open();
        Assert.False(Named<TextBlock>(window, "WebSocketPasswordReplacedWarning").IsVisible);
        Assert.False(vm.WebSocketIsOpen);

        await _servers.RestartAsync(ServerKind.WebSocket);
        UiPump.Pump();
        Assert.True(Named<TextBlock>(window, "WebSocketPasswordReplacedWarning").IsVisible);
        Assert.False(Named<TextBlock>(window, "WebSocketPasswordLockedWarning").IsVisible);
        Assert.Equal("Its password was gone; copy the new one", vm.WebSocketProblem);   // cards start folded
        Assert.Equal(_servers.Settings.WebSocket.Password, vm.CopyText("wsPassword"));
        Assert.Equal(24, vm.WebSocketPassword.Length);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), t => (t.Text ?? "").Contains(vm.WebSocketPassword, StringComparison.Ordinal));
        window.Close();
        await _servers.DisposeAsync();
    }
}
