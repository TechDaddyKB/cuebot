using System.Diagnostics;
using Avalonia;
using Cuebot.App.Platform;
using Cuebot.App.Shell;
using Cuebot.App.Updates;
using Cuebot.Core;
using Cuebot.Core.Logging;
using Cuebot.Core.Profiles;
using Cuebot.Core.Storage;

namespace Cuebot.App;

internal static class Program
{
    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Set on the Cuebot a profile switch starts, to the id of the profile it switched from: it skips the start-up
    /// backup and "Profile started" names the previous profile.
    /// </summary>
    internal const string SwitchMarker = "CUEBOT_PROFILE_SWITCH";

    /// <summary>The display backend in use, logged at startup.</summary>
    public static string BackendName { get; private set; } = "default";

    [STAThread]
    public static int Main(string[] args)
    {
        // Antigravity's tool-call hook (the Assistant page): answers on stdout, no UI, no settings.
        if (Cuebot.Assistant.Cli.AntigravityIsolation.IsGateRequested(args))
            return Cuebot.Assistant.Cli.AntigravityIsolation.RunGate(Console.In, Console.Out);
        var options = StartupOptions.Parse(args);
        if (options.ShowHelp || options.Errors.Count > 0)
        {
            ConsoleAttach.Attach();
            foreach (var error in options.Errors) Console.Error.WriteLine(error);
            Console.WriteLine(StartupOptions.HelpText);
            return options.Errors.Count > 0 ? 2 : 0;
        }
        if (options.Headless) ConsoleAttach.Attach();
        MacSearchPath.Apply();

        // --data wins over CUEBOT_DATA; exporting it keeps child processes and relaunches on the same folder.
        if (options.DataFolder is not null) Environment.SetEnvironmentVariable("CUEBOT_DATA", options.DataFolder);
        AppPaths paths;
        try
        {
            paths = new AppPaths(options.ResolveDataFolder(Environment.GetEnvironmentVariable));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Console.Error.WriteLine($"Cannot use the data folder: {ex.Message}");
            return 1;
        }

        // Stored sign-ins and keys are encrypted; the key lives in the desktop keyring on Linux, in the Keychain on
        // macOS and under DPAPI on Windows.
        var dataRoot = Path.GetFullPath(paths.Root);
        var bridging = Cuebot.Server.Mcp.McpStdioBridge.IsRequested(args);
        void SecretWarning(string m)
        {
            if (bridging) Console.Error.WriteLine(m); // stdout carries MCP messages
            else StartupWarnings.Add("Secrets", m);
        }
        SecretStore.Warn = SecretWarning;
        // The data folder's own store (the Google Drive sign-in) and every profile's store use the keyring.
        var profilesRoot = Path.Combine(dataRoot, ProfileCatalog.FolderName) + Path.DirectorySeparatorChar;
        SecretStore.ProtectorFor = folder =>
            folder != dataRoot && !folder.StartsWith(profilesRoot, StringComparison.Ordinal) ? FileKeyProtector.Instance
            : OperatingSystem.IsLinux() ? new SecretServiceKeyProtector(SecretWarning)
            : OperatingSystem.IsMacOS() ? new MacKeychainKeyProtector(new MacKeychain(), MacKeychain.IsDeveloperSigned(), SecretWarning)
            : FileKeyProtector.Instance;

        // AI clients spawn "Cuebot --mcp-stdio"; it only bridges stdio to the running instance's MCP endpoint, reading
        // the API token from the server settings (shared by every profile; in the profile until the next start lifts it).
        if (bridging)
        {
            // Its input cannot be interrupted, and it holds nothing that needs closing.
            BridgeMakesWay.Watch(dataRoot, AppContext.BaseDirectory, () =>
            {
                Console.Error.WriteLine("cuebot --mcp-stdio: Cuebot is being updated. Start the AI app's connection to Cuebot again in a minute.");
                Environment.Exit(0);
            });
            return Cuebot.Server.Mcp.McpStdioBridge.Run(File.Exists(Path.Combine(dataRoot, ProfileCatalog.ServerSettingsFile))
                ? dataRoot : ProfileCatalog.ActiveFolderOf(dataRoot));
        }

        // One instance per data folder: a second launch brings the first one forward and exits.
        var instance = SingleInstance.TryAcquire(paths.Root);
        if (options.Shutdown)
        {
            ConsoleAttach.Attach();
            if (instance is not null)
            {
                instance.Dispose();
                Console.WriteLine($"Cuebot is not running with {paths.Root}.");
                return 0;
            }
            var stopped = SingleInstance.ShutdownExistingAsync(paths.Root, TimeSpan.FromSeconds(45)).GetAwaiter().GetResult();
            Console.WriteLine(stopped ? "Asked the running Cuebot to quit." : $"Cuebot is running with {paths.Root} but did not respond.");
            return stopped ? 0 : 1;
        }
        if (instance is null && options.Profile is { } wanted)
        {
            var switched = SingleInstance.SwitchExistingAsync(paths.Root, wanted, TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            Console.WriteLine(switched
                ? $"Cuebot is already running; asked it to switch to the profile '{wanted}'."
                : $"Cuebot is already running with {paths.Root} but did not respond.");
            return switched ? 0 : 1;
        }
        if (instance is null)
        {
            var answered = SingleInstance.ActivateExistingAsync(paths.Root, TimeSpan.FromSeconds(5)).GetAwaiter().GetResult();
            Console.WriteLine(answered
                ? $"Cuebot is already running with {paths.Root}; brought it to the front."
                : $"Cuebot is already running with {paths.Root} but did not respond.");
            return answered ? 0 : 1;
        }

        // A folder is never replaced under a running Cuebot, also one with another data folder.
        if (InstallTarget.ProgramOf(InstallEnvironment.Current(dataRoot)) is { } program)
        {
            if (!ProgramShare.TryTake(program, TimeSpan.FromSeconds(30), out var share))
            {
                const string updating = "Cuebot is being updated from another window. It opens again by itself, or try again in a minute.";
                Console.Error.WriteLine(updating);
                instance.Dispose();
                if (!options.Headless) ShowProblem(args, updating);
                return 1;
            }
            ProgramShare.Current = share;
        }

        // Before anything else can go wrong: a new version that did not start properly twice is put back by the helper.
        var restarted = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(SwitchMarker))
            || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(LinuxBackend.FallbackMarker));
        if (UpdateStartup.Begin(dataRoot, SemVersion.Current, AppContext.BaseDirectory, options, restarted,
                UpdateHelper.Probe, UpdateHelper.Start, DateTimeOffset.UtcNow))
        {
            instance.Dispose();
            return 0;
        }

        ShellContext ctx;
        try
        {
            ctx = Prepare(options, paths, instance);
        }
        catch (RestoreRecoveryException ex)
        {
            // Opening a half-swapped data folder would save over it, so say why instead of starting.
            Console.Error.WriteLine(ex.Message);
            if (!options.Headless) ShowProblem(args, ex.Message);
            instance.Dispose();
            return 1;
        }
        // Crash capture: unhandled exceptions are saved to crashes/crash-*.json (never sent); notes a previous crash.
        Cuebot.App.Diagnostics.CrashCapture.Install(ctx);
        try
        {
            if (options.Headless)
            {
                BackendName = "none (headless)";
                var headless = HeadlessRunner.Run(ctx);
                UpdateHealth.Active?.CleanExit();
                return headless;
            }
            var code = RunDesktop(args, ctx);
            if (code == 0) UpdateHealth.Active?.CleanExit();
            return code;
        }
        finally
        {
            instance.Dispose();
            if (ctx.RestartRequested) Restart(ctx.SwitchingProfile ? StartupOptions.WithoutProfile(args) : args, ctx.SwitchingProfile ? ctx.OpenProfile?.Id : null);
        }
    }

    /// <summary>Not after an update: the backup from before it was made a moment ago, and the new version is being watched.</summary>
    internal static bool WantsStartupBackup(bool onStart, bool relaunched, StartupOptions options) =>
        onStart && !relaunched && options.AfterUpdate is null;

    private static void ShowProblem(string[] args, string problem)
    {
        App.StartupProblem = problem;
        BuildAvaloniaApp(OperatingSystem.IsLinux() ? LinuxBackend.Choose(args, Environment.GetEnvironmentVariable) : DisplayBackend.Default)
            .StartWithClassicDesktopLifetime(args);
    }

    /// <summary>
    /// Applies a scheduled restore, the window reset and the start-up backup, then opens the streamer profiles (moving
    /// a data folder from before profiles into the first one) and picks the profile to open, before any store is open.
    /// </summary>
    private static ShellContext Prepare(StartupOptions options, AppPaths paths, SingleInstance instance)
    {
        var notes = new List<(LogLevel, string)>();
        AppSettingsStore settings = null!;
        var backups = new BackupService(paths, () => settings.Settings.Backups.Keep);
        // Before anything is read: a restore that was cut off is finished or undone.
        switch (Recover(backups))
        {
            case RestoreRecovery.PutBack: notes.Add((LogLevel.Warning, "Restoring a backup was interrupted; the earlier data was put back")); break;
            case RestoreRecovery.Discarded: notes.Add((LogLevel.Warning, "Restoring a backup was interrupted before it changed anything")); break;
            case RestoreRecovery.Finished: notes.Add((LogLevel.Info, "Finished restoring a backup after an interruption")); break;
        }
        settings = new AppSettingsStore(paths);
        if (settings.LoadError is { } loadError) notes.Add((LogLevel.Warning, loadError));
        var switchedFrom = Environment.GetEnvironmentVariable(SwitchMarker);
        var switching = !string.IsNullOrEmpty(switchedFrom);
        Environment.SetEnvironmentVariable(SwitchMarker, null);   // not for this Cuebot's own children and restarts
        var relaunched = switching || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(LinuxBackend.FallbackMarker));

        try
        {
            var safety = RestorePending(backups, settings);
            if (safety is not null) settings = new AppSettingsStore(paths);   // app.json came from the backup too
            if (safety is not null) notes.Add((LogLevel.Info, $"Restored a backup; the previous data was saved as {safety.Name}"));
            UpdateStartup.RestoreFinished(safety is not null, null);
        }
        catch (Exception ex) when (StagedRestore.IsFailure(ex))
        {
            settings = new AppSettingsStore(paths);   // the old app.json is back
            notes.Add((LogLevel.Error, $"Restoring the backup failed, so your data is unchanged: {ex.Message}"));
            UpdateStartup.RestoreFinished(false, ex.Message);
        }

        if (options.ResetWindow && settings.Settings.Window is not null)
        {
            settings.Settings.Window = null;
            settings.TrySave();
            notes.Add((LogLevel.Info, "Window position reset (--reset-window)"));
        }

        if (WantsStartupBackup(settings.Settings.Backups.OnStart, relaunched, options))
            notes.AddRange(TryBackup(backups, "startup", "Backup created", "Start-up backup"));

        if (ProfileCatalog.MustPostponeMove(paths.Root))
            notes.Add((LogLevel.Warning, "Your data is not moved into its profile yet, because the stored sign-ins cannot be read right now. Cuebot uses it where it is; start Cuebot again once the Keychain or keyring gives out their key."));
        else if (ProfileCatalog.NeedsMove(paths.Root))
            notes.AddRange(TryBackup(backups, "before-profiles", "Backup created before moving the data into the first profile", "Backup before moving the data into the first profile"));
        var profiles = ProfileCatalog.Open(paths.Root);
        if (profiles.MovedExistingData) notes.Add((LogLevel.Info, $"Moved the data into the first profile, {profiles.Active.Name} ({profiles.ActiveFolder})"));
        if (options.Profile is { } wanted)
        {
            if (profiles.Find(wanted) is { } chosen) profiles.SetActive(chosen.Id);
            else notes.Add((LogLevel.Warning, $"There is no profile '{wanted}' (--profile); opened {profiles.Active.Name}"));
        }
        var profilePaths = new AppPaths(profiles.ActiveFolder, paths.Root) { IsProfileSwitch = switching };

        var ctx = new ShellContext { Options = options, Paths = profilePaths, Settings = settings, Instance = instance, Profiles = profiles, OpenProfile = profiles.Active,
            PreviousProfile = switching ? profiles.Find(switchedFrom!) : null, Notes = notes };
        return ctx;
    }

    /// <summary>
    /// Applies a scheduled restore, but keeps the current Google Drive sign-in, so a restore from Drive never signs out of
    /// it. Only app.json's text is changed for that: the secret store is outside the restore, and changing it would not be
    /// undone when the restore fails.
    /// </summary>
    internal static BackupInfo? RestorePending(BackupService backups, AppSettingsStore settings)
    {
        var drive = AppSettingsStore.ReadDriveJson(settings.Path);
        return backups.ApplyPendingRestore(afterSwap: () => AppSettingsStore.PutDriveJson(settings.Path, drive));
    }

    /// <summary>Makes a backup when there is anything to back up. A failure is only noted: it must never keep Cuebot from starting.</summary>
    internal static IReadOnlyList<(LogLevel, string)> TryBackup(BackupService backups, string reason, string made, string what)
    {
        try
        {
            return backups.HasData ? [(LogLevel.Info, $"{made}: {backups.Create(reason).Name}")] : [];
        }
        catch (Exception ex) when (StagedRestore.IsFailure(ex))
        {
            return [(LogLevel.Error, $"{what} failed: {ex.Message}")];
        }
    }

    /// <summary>A virus scanner or sync tool can hold a file for a moment, so this tries for a few seconds.</summary>
    private static RestoreRecovery Recover(BackupService backups)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return backups.RecoverInterruptedRestore();
            }
            catch (RestoreRecoveryException) when (attempt < 6)
            {
                Thread.Sleep(500);
            }
        }
    }

    private static int RunDesktop(string[] args, ShellContext ctx)
    {
        var backend = OperatingSystem.IsLinux()
            ? LinuxBackend.Choose(args, Environment.GetEnvironmentVariable)
            : DisplayBackend.Default;
        ShellContext.Current = ctx;
        if (LinuxDesktopEntry.Refresh(PackagingDetector.Detect(PackagingEnvironment.Current), Environment.GetEnvironmentVariable, AppContext.BaseDirectory) is { } iconProblem)
            StartupWarnings.Add("Desktop", iconProblem);
        if (ctx.Settings.Settings.General.ShowTrayIcon) ctx.TrayProbe = TrayProbe.IsTrayAvailableAsync(TimeSpan.FromSeconds(2));
        var canFallBack = backend == DisplayBackend.Wayland && LinuxBackend.CanFallBack(args, Environment.GetEnvironmentVariable);
        var fellBack = 0;
        int? FallBack(string reason)
        {
            if (Interlocked.Exchange(ref fellBack, 1) != 0) return null;   // the other path is already relaunching
            // The Wayland backend is still young; if it cannot start, relaunch once on X11 (XWayland).
            Console.Error.WriteLine($"{reason}; relaunching with X11.");
            ctx.Host?.ShutDown(ShutdownTimeout);
            ctx.Instance?.Dispose();   // the relaunched process must be able to claim the data folder
            return RelaunchOnX11(args);
        }

        // Some compositors make Avalonia's Wayland backend hang rather than fail; no window in time counts as a failure.
        // The UI thread is stuck then, so the watchdog relaunches from its own thread and ends this process afterwards.
        if (canFallBack)
        {
            var timeout = StartupWatchdog.TimeoutFrom(Environment.GetEnvironmentVariable);
            _ = new StartupWatchdog(ctx.UiReady, timeout,
                () => { if (FallBack($"Wayland backend did not open a window within {timeout.TotalSeconds:0.#} s") is { } code) Environment.Exit(code); });
        }

        int exitCode;
        try
        {
            exitCode = BuildAvaloniaApp(backend).StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex) when (canFallBack && Volatile.Read(ref fellBack) == 0)
        {
            return FallBack($"Wayland backend failed to start ({ex.Message})") ?? 0;
        }

        // Dispose once, off the UI thread (Exit already started it; this waits for it to finish).
        if (ctx.Host is { } host && !host.ShutDown(ShutdownTimeout))
            Console.Error.WriteLine("Shutdown timed out; some services may not have stopped cleanly.");
        return exitCode;
    }

    // Also used by the visual designer.
    public static AppBuilder BuildAvaloniaApp() => BuildAvaloniaApp(DisplayBackend.Default);

    private static AppBuilder BuildAvaloniaApp(DisplayBackend backend)
    {
        var builder = AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace()
            .AfterSetup(_ => Cuebot.App.Diagnostics.CrashCapture.InstallUiThreadHandler());   // UI-thread crashes too
        BackendName = OperatingSystem.IsLinux() ? backend.ToString() : "native";
        if (OperatingSystem.IsLinux())
        {
            // The desktop finds the window's icon by this name.
            var appId = LinuxDesktopEntry.AppIdFor(PackagingDetector.Detect(PackagingEnvironment.Current));
            builder = builder.With(new WaylandPlatformOptions { AppId = appId }).With(new X11PlatformOptions { WmClass = appId });
        }
        return backend == DisplayBackend.Wayland ? builder.UseWayland() : builder;
    }

    private static int RelaunchOnX11(string[] args)
    {
        var info = SelfStartInfo(args, preferAppImage: false);   // this process stays alive, and so does its mount
        info.Environment[LinuxBackend.FallbackMarker] = "1";
        using var child = Process.Start(info)!;
        child.WaitForExit();
        return child.ExitCode;
    }

    /// <summary>Starts a new Cuebot with the same arguments (minus one-shot switches) after this one has exited.</summary>
    private static void Restart(string[] args, string? switchedFrom)
    {
        var kept = StartupOptions.WithoutValues(args, [UpdateHelper.AfterUpdateSwitch, UpdateHelper.RolledBackSwitch]).Where(a => !a.Equals("--reset-window", StringComparison.OrdinalIgnoreCase)
                                   && !a.Equals("--minimized", StringComparison.OrdinalIgnoreCase)).ToArray();
        try
        {
            var info = SelfStartInfo(kept, preferAppImage: true);
            if (switchedFrom is not null) info.Environment[SwitchMarker] = switchedFrom;
            Process.Start(info)?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Console.Error.WriteLine($"Could not restart Cuebot: {ex.Message}");
        }
    }

    /// <summary>How to start this program again: the AppImage itself, the apphost, or <c>dotnet Cuebot.dll</c>.</summary>
    private static ProcessStartInfo SelfStartInfo(IEnumerable<string> args, bool preferAppImage)
    {
        var appImage = preferAppImage ? Environment.GetEnvironmentVariable("APPIMAGE") : null;
        var path = !string.IsNullOrEmpty(appImage) && File.Exists(appImage) ? appImage : Environment.ProcessPath!;
        var info = new ProcessStartInfo(path) { UseShellExecute = false };
        if (Path.GetFileNameWithoutExtension(path).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
            info.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
        foreach (var arg in args) info.ArgumentList.Add(arg);
        return info;
    }
}
