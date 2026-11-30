using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform;
using Avalonia.Threading;
using Cuebot.App.Platform;
using Cuebot.App.ViewModels;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Desktop.Notifications;
using Cuebot.Core.Logging;
using Cuebot.Core.Profiles;

namespace Cuebot.App.Shell;

/// <summary>
/// The desktop shell: main window (placement, close-to-tray, start minimized), tray icon, theme, activation by a
/// second launch and quitting. The window is only ever hidden when a tray host exists to bring it back; otherwise
/// it is minimized, so it can never be lost.
/// </summary>
public sealed class DesktopShell : IShellHost, IDisposable
{
    private readonly Application _app;
    private readonly IClassicDesktopStyleApplicationLifetime _desktop;
    private readonly ShellContext _ctx;
    private readonly AppHost _host;
    private readonly AppSettingsStore _store;
    private readonly AppLog _log;
    private readonly IConnectionStatus[] _connections;
    private MainWindow? _window;
    private TrayIcon? _tray;
    private NativeMenuItem? _toggleItem;
    private NativeMenuItem? _profilesItem;
    private readonly List<(IConnectionStatus Status, NativeMenuItem Item)> _statusItems = [];
    private readonly List<PosixSignalRegistration> _signals = [];
    private bool _trayAvailable;
    private bool _quitting;
    private bool _wasMaximized;
    private Size _normalSize = new(WindowPlacementLogic.DefaultWidth, WindowPlacementLogic.DefaultHeight);
    private PixelPoint? _normalPosition;

    public DesktopShell(Application app, IClassicDesktopStyleApplicationLifetime desktop, ShellContext ctx, AppHost host)
    {
        _app = app;
        _desktop = desktop;
        _ctx = ctx;
        _host = host;
        _store = host.Settings;
        _log = host.Get<AppLog>();
        _connections = host.GetAll<IConnectionStatus>().ToArray();
        _trayAvailable = ctx.TrayProbe.IsCompletedSuccessfully ? ctx.TrayProbe.Result : OperatingSystem.IsWindows();
    }

    public MainWindow Window => _window ?? throw new InvalidOperationException("Not started");

    public bool IsTrayAvailable => _trayAvailable;

    public event Action? TrayAvailabilityChanged;

    public bool CanRestart => true;

    /// <summary>Positions positions are meaningless on Wayland (the compositor places windows).</summary>
    private static bool CanPosition => Program.BackendName != nameof(Platform.DisplayBackend.Wayland);

    private GeneralSettings General => _store.Settings.General;

    public void Start()
    {
        _desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        Theme.Apply(_app, General.Theme);

        var model = new MainWindowViewModel(_host, this);
        model.Settings.Profiles.ProfilesChanged += UpdateTrayProfiles;
        _window = new MainWindow { DataContext = model };
#if CUEBOT_UPDATE_PROOF
        Updates.UpdateProof.Attach(model.Support.Updates, _host);
#endif
        model.ShowWindowRequested += ShowWindow;
        if (Diagnostics.CrashCapture.UiErrors is { } errors) errors.Notify = error => { if (!_quitting) model.ShowSurvivedError(error); };
        ApplyPlacement(_window);
        TrackPlacement(_window);
        _window.Closing += OnClosing;

        if (General.ShowTrayIcon) CreateTray();

        var minimized = _ctx.Options.Minimized || General.StartMinimized;
        if (minimized && General.ShowTrayIcon && WaitForTrayProbe())
        {
            _log.Info("Cuebot", "Started minimized to the tray");
            Dispatcher.UIThread.Post(_ctx.MarkUiReady, DispatcherPriority.Background);   // the UI thread is running
        }
        else
        {
            if (minimized) _window.WindowState = WindowState.Minimized;
            _window.Opened += (_, _) => _ctx.MarkUiReady();
            // The lifetime shows its MainWindow when it starts, so it is only assigned once the window should be seen.
            _desktop.MainWindow = _window;
            _window.Show();
        }

        if (_ctx.Instance is { } instance)
        {
            instance.ActivationRequested += () => Dispatcher.UIThread.Post(ShowWindow);
            instance.ShutdownRequested += () => Dispatcher.UIThread.Post(Quit);
            instance.ProfileRequested += name => Dispatcher.UIThread.Post(() =>
            {
                // A launch with --profile is a clear choice, so it switches even while live.
                var result = _host.Get<ProfileSwitcher>().Switch(name, evenWhileLive: true);
                if (result != ProfileSwitchResult.Switching) _log.Warn("Cuebot", $"Another launch asked for the profile '{name}': {result}");
                ShowWindow();
            });
            if (instance.ListenError is { } error)
                _log.Warn("Cuebot", $"Later launches cannot bring this window forward ({error})");
        }

        HandleSignals();
        if (Program.BackendName == nameof(Platform.DisplayBackend.X11))
            X11ConnectionLoss.Handle(() =>
            {
                Console.Error.WriteLine("Lost the connection to the X server; exiting.");
                _host.ShutDown(SignalQuitTimeout);
            });

        // The probe may still be running; act on its answer when it arrives.
        _ = _ctx.TrayProbe.ContinueWith(t => Dispatcher.UIThread.Post(() => SetTrayAvailable(t.IsCompletedSuccessfully && t.Result)),
            TaskScheduler.Default);
    }

    /// <summary>Time a signal-requested quit gets before the process exits without the UI thread.</summary>
    internal static readonly TimeSpan SignalQuitTimeout = TimeSpan.FromSeconds(10);

    /// <summary>Time the window lifetime gets to end on its own once the stores are flushed.</summary>
    private static readonly TimeSpan SignalExitGrace = TimeSpan.FromSeconds(3);

    /// <summary>
    /// SIGTERM, SIGINT and SIGHUP (a closed terminal, a logout, a service manager stopping us) quit like the tray's
    /// Quit, so stores are flushed. If the window lifetime cannot end (the Wayland compositor is gone and Avalonia is
    /// waiting to reconnect, or the UI thread is stuck), the process exits once the stores are flushed.
    /// </summary>
    private void HandleSignals()
    {
        foreach (var signal in new[] { PosixSignal.SIGINT, PosixSignal.SIGTERM, PosixSignal.SIGHUP })
        {
            try
            {
                _signals.Add(PosixSignalRegistration.Create(signal, c =>
                {
                    c.Cancel = true;
                    _log.Info("Cuebot", $"Received {c.Signal}; quitting");
                    Dispatcher.UIThread.Post(Quit);
                    _ = Task.Run(() =>
                    {
                        // Same flush Quit starts; this waits for it whether or not the UI thread got there.
                        var flushed = _host.ShutDown(SignalQuitTimeout);
                        Thread.Sleep(SignalExitGrace);   // normally Main has returned by now
                        Console.Error.WriteLine("The window did not close in time; exiting.");
                        Environment.Exit(flushed ? 0 : 1);
                    });
                }));
            }
            catch (PlatformNotSupportedException) { }
        }
    }

    private bool WaitForTrayProbe()
    {
        try
        {
            if (_ctx.TrayProbe.Wait(TimeSpan.FromSeconds(2))) _trayAvailable = _ctx.TrayProbe.Result;
        }
        catch (AggregateException)
        {
            _trayAvailable = false;
        }
        return _trayAvailable;
    }

    private void SetTrayAvailable(bool available)
    {
        if (_trayAvailable == available) return;
        _trayAvailable = available;
        _log.Info("Cuebot", available ? "System tray found" : "No system tray found; the window minimizes instead of hiding");
        // Never stay hidden without a way back.
        if (!available && _window is { IsVisible: false } && !_quitting)
        {
            _desktop.MainWindow ??= _window;
            _window.WindowState = WindowState.Minimized;
            _window.Show();
        }
        TrayAvailabilityChanged?.Invoke();
    }

    // ---- Window ----

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_quitting || e.CloseReason is WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown) return;
        e.Cancel = true;
        if (General.CloseToTray && General.ShowTrayIcon) HideToTray();
        else Quit();
    }

    /// <summary>Hides to the tray when there is one; otherwise minimizes.</summary>
    public void HideToTray()
    {
        if (_window is null) return;
        SavePlacement();
        if (_trayAvailable && _tray is not null) _window.Hide();
        else _window.WindowState = WindowState.Minimized;
        UpdateTrayMenu();
    }

    public void ShowWindow()
    {
        if (_window is null || _quitting) return;
        _desktop.MainWindow ??= _window;
        _window.Show();
        if (_window.WindowState == WindowState.Minimized)
            _window.WindowState = _wasMaximized ? WindowState.Maximized : WindowState.Normal;
        _window.Activate();
        UpdateTrayMenu();
    }

    private void ToggleWindow()
    {
        if (_window is { IsVisible: true } && _window.WindowState != WindowState.Minimized) HideToTray();
        else ShowWindow();
    }

    public void Quit()
    {
        if (_quitting) return;
        _quitting = true;
        SavePlacement();
        _store.TrySave();
        // Start flushing stores now, off the UI thread; Program waits for it after the lifetime ends.
        _ = _host.DisposeAsync();
        _desktop.Shutdown();
    }

    public void Restart()
    {
        _ctx.RestartRequested = true;
        Quit();
    }

    public Cuebot.Core.Profiles.ProfileCatalog? Profiles => _ctx.Profiles;

    /// <summary>How long choosing a profile again switches even while live.</summary>
    internal static readonly TimeSpan LiveConfirmWindow = TimeSpan.FromSeconds(10);

    private (string Id, DateTime At)? _liveConfirm;

    /// <summary>
    /// A switch asked for in the window or tray. While a stream is live the first request only warns; asking for the
    /// same profile again within <see cref="LiveConfirmWindow"/> switches anyway.
    /// </summary>
    public void SwitchProfile(string idOrName)
    {
        var switcher = _host.Get<ProfileSwitcher>();
        if (switcher.Find(idOrName) is not { } target) return;
        var confirmed = _liveConfirm is { } c && c.Id == target.Id && DateTime.UtcNow - c.At < LiveConfirmWindow;
        var result = switcher.Switch(target.Id, evenWhileLive: confirmed);
        _liveConfirm = null;
        if (result == ProfileSwitchResult.Live)
        {
            _liveConfirm = (target.Id, DateTime.UtcNow);
            _ = _host.Get<INotifier>().ShowAsync(new DesktopNotification("You are live",
                $"You are live on {string.Join(", ", switcher.LivePlatforms)}. Choose {target.Name} again within " +
                $"{LiveConfirmWindow.TotalSeconds:0} seconds to switch anyway."), NotificationTarget.InApp);
        }
        else if (result == ProfileSwitchResult.Busy)
        {
            _log.Info("Cuebot", "A profile switch is already under way");
        }
    }

    /// <summary>Restarts on another profile now (the switcher calls this once "Profile stopping" actions are done).</summary>
    public void SwitchNow(string id)
    {
        if (!_ctx.PrepareSwitch(id)) return;
        _log.Info("Cuebot", $"Switching to the profile {_ctx.Profiles!.Active.Name}");
        Quit();
    }

    private void ApplyPlacement(Window window)
    {
        var screens = window.Screens.All.Select(s => new ScreenArea(s.WorkingArea, s.Scaling)).ToArray();
        var saved = _store.Settings.Window;
        if (!CanPosition && saved is not null) saved = saved with { X = null, Y = null };
        var placement = WindowPlacementLogic.Resolve(saved, screens);
        window.Width = placement.Width;
        window.Height = placement.Height;
        _normalSize = new Size(placement.Width, placement.Height);
        if (placement.Position is { } p)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Position = p;
            _normalPosition = p;
        }
        if (placement.Maximized)
        {
            window.WindowState = WindowState.Maximized;
            _wasMaximized = true;
        }
    }

    private void TrackPlacement(Window window)
    {
        window.PositionChanged += (_, e) =>
        {
            if (window.WindowState == WindowState.Normal && CanPosition) _normalPosition = e.Point;
        };
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Avalonia.Controls.Window.WindowStateProperty)
            {
                if (window.WindowState is WindowState.Maximized or WindowState.FullScreen) _wasMaximized = true;
                else if (window.WindowState == WindowState.Normal) _wasMaximized = false;
            }
            else if (e.Property == Avalonia.Controls.Window.ClientSizeProperty && window.WindowState == WindowState.Normal)
            {
                _normalSize = window.ClientSize;
            }
        };
    }

    private void SavePlacement()
    {
        if (_window is null) return;
        _store.Settings.Window = WindowPlacementLogic.Capture(_normalSize.Width, _normalSize.Height,
            CanPosition ? _normalPosition : null, _wasMaximized);
        _store.TrySave();
    }

    // ---- Tray ----

    private void CreateTray()
    {
        if (_tray is not null) return;
        var menu = new NativeMenu();
        _toggleItem = new NativeMenuItem("Hide Cuebot");
        _toggleItem.Click += (_, _) => ToggleWindow();
        menu.Items.Add(_toggleItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        if (_ctx.Profiles is not null)
        {
            _profilesItem = new NativeMenuItem("Profiles") { Menu = new NativeMenu() };
            menu.Items.Add(_profilesItem);
            menu.Items.Add(new NativeMenuItemSeparator());
            UpdateTrayProfiles();
        }
        foreach (var status in _connections)
        {
            var item = new NativeMenuItem { IsEnabled = false };
            _statusItems.Add((status, item));
            menu.Items.Add(item);
            status.StatusChanged += OnStatusChanged;
        }
        if (_connections.Length > 0) menu.Items.Add(new NativeMenuItemSeparator());
        var quit = new NativeMenuItem("Quit Cuebot");
        quit.Click += (_, _) => Quit();
        menu.Items.Add(quit);

        try
        {
            using var icon = AssetLoader.Open(new Uri("avares://Cuebot/Assets/cuebot.ico"));
            // A tooltip from the start: macOS's native tray cannot take a null one (UpdateTrayMenu fills in the status).
            _tray = new TrayIcon { Icon = new WindowIcon(icon), Menu = menu, ToolTipText = "Cuebot", IsVisible = true };
            _tray.Clicked += (_, _) => ToggleWindow();
            TrayIcon.SetIcons(_app, [_tray]);
        }
        catch (Exception ex)
        {
            // No tray support at all on this platform/session: carry on without it.
            _log.Warn("Cuebot", $"Tray icon unavailable: {ex.Message}");
            _tray = null;
            SetTrayAvailable(false);
        }
        UpdateTrayMenu();
    }

    /// <summary>The tray's Profiles menu: every profile, the open one ticked; choosing another switches to it.</summary>
    private void UpdateTrayProfiles()
    {
        if (_profilesItem?.Menu is not { } items || _ctx.Profiles is not { } profiles) return;
        items.Items.Clear();
        foreach (var profile in profiles.Profiles)
        {
            var open = profile.Id == _ctx.OpenProfile?.Id;
            var item = new NativeMenuItem(profile.Name) { ToggleType = MenuItemToggleType.Radio, IsChecked = open, IsEnabled = !open };
            var id = profile.Id;
            item.Click += (_, _) => SwitchProfile(id);
            items.Items.Add(item);
        }
    }

    private void DestroyTray()
    {
        if (_tray is null) return;
        foreach (var (status, _) in _statusItems) status.StatusChanged -= OnStatusChanged;
        _statusItems.Clear();
        TrayIcon.SetIcons(_app, []);
        _tray.Dispose();
        _tray = null;
        // Hidden with no tray left: bring the window back.
        if (_window is { IsVisible: false } && !_quitting) ShowWindow();
    }

    private void OnStatusChanged() => Dispatcher.UIThread.Post(UpdateTrayMenu);

    private void UpdateTrayMenu()
    {
        if (_tray is null) return;
        var hidden = _window is null || !_window.IsVisible || _window.WindowState == WindowState.Minimized;
        if (_toggleItem is not null) _toggleItem.Header = hidden ? "Show Cuebot" : "Hide Cuebot";
        foreach (var (status, item) in _statusItems) item.Header = $"{status.Name}: {status.State}";
        var summary = string.Join(", ", _connections.Select(c => $"{c.Name} {c.State.ToString().ToLowerInvariant()}"));
        _tray.ToolTipText = summary.Length == 0 ? "Cuebot" : $"Cuebot - {summary}";
    }

    // ---- IShellHost ----

    public void ApplySettings()
    {
        Theme.Apply(_app, General.Theme);
        if (General.ShowTrayIcon) CreateTray();
        else DestroyTray();
    }

    public void OpenFolder(string path) => FolderLauncher.Open(path);

    public void Dispose()
    {
        foreach (var signal in _signals) signal.Dispose();
        _signals.Clear();
        foreach (var (status, _) in _statusItems) status.StatusChanged -= OnStatusChanged;
        _tray?.Dispose();
        _tray = null;
    }
}
