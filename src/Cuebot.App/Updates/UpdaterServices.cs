using Cuebot.App.Diagnostics;
using Cuebot.App.Shell;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Desktop.Notifications;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Profiles;

namespace Cuebot.App.Updates;

/// <summary>What installing updates needs from the running app; every member can be replaced in tests.</summary>
public sealed class UpdaterServices
{
    /// <summary>The event the REST event stream and the WebSocket server send before Cuebot quits for an update.</summary>
    public const string UpdatingEvent = "system.updating";

    public const int ExpectedSeconds = 30;

    public required IReadOnlyList<byte[]> Keys { get; init; }
    public required UpdateInstallerOptions Install { get; init; }

    public Func<LiveReading> Live { get; init; } = () => LiveReading.Unknown;

    /// <summary>No profile switch is under way and no action runs.</summary>
    public Func<bool> Idle { get; init; } = () => true;

    /// <summary>Writes unsaved changes, so the backup has them.</summary>
    public Action Flush { get; init; } = () => { };

    /// <summary>Tells the phones and other apps (from version, to version).</summary>
    public Action<string, string> Announce { get; init; } = (_, _) => { };

    /// <summary>Time for that to go out before Cuebot quits.</summary>
    public TimeSpan AnnounceTime { get; init; } = TimeSpan.FromSeconds(1);

    /// <summary>Has the next start put a backup back, and starts Cuebot again.</summary>
    public Action<string> RestoreAndRestart { get; init; } = _ => { };

    public Action Quit { get; init; } = () => { };
    public Action<string, string> Notify { get; init; } = (_, _) => { };
    public Action<string> Log { get; init; } = _ => { };
    public UpdateStartNotice? Notice { get; init; }
    /// <summary>Has something called when the running version has proved itself.</summary>
    public Action<Action> WhenHealthy { get; init; } = _ => { };

    public Action OpenSoftwareCenter { get; init; } = () => { };

    /// <summary>Whether a program is on the PATH (yay, paru).</summary>
    public Func<string, bool> OnPath { get; init; } = _ => false;

    /// <summary>The running app's, or null in a build without an update key: it then only checks and offers the download link.</summary>
    public static UpdaterServices? From(AppHost host, IShellHost shell)
    {
        if (UpdateKeys.BuiltIn.Count == 0 || !shell.CanRestart) return null;
        var paths = host.Get<AppPaths>();
        var processes = new ProcessRunner();
        var log = host.Get<AppLog>();
        return new UpdaterServices
        {
            Keys = UpdateKeys.BuiltIn,
            Install = new UpdateInstallerOptions
            {
                DataRoot = paths.Shared,
                Install = InstallEnvironment.Current(paths.Shared),
                CurrentVersion = SemVersion.Current,
                Publisher = PublisherCheck.ForThisSystem(processes),
                Processes = processes,
                CreateBackup = () => host.Backups.CreateComplete(BackupService.BeforeUpdateReason).Path,
                Exclusive = target => ProgramShare.Current is { } share ? share.TryExclusive() : Cuebot.Update.ProgramLock.Exclusive(target),
                DataFromEnvironment = Environment.GetEnvironmentVariable("CUEBOT_DATA"),
                BackupEstimate = host.Backups.EstimateSize,
                Arguments = Environment.GetCommandLineArgs().Skip(1).ToArray(),
            },
            Live = () => LiveReading.Of(host),
            Idle = () => !host.Get<ProfileSwitcher>().IsSwitching && host.Get<ActionEngine>().Queues.Queues.All(q => q.Running == 0),
            Flush = () =>
            {
                host.Get<ProfileService>().Flush();
                host.Settings.TrySave();
            },
            Announce = (from, to) => host.Get<EventBus>().Publish(UpdatingEventFor(from, to)),
            Quit = shell.Quit,
            RestoreAndRestart = zip =>
            {
                host.Backups.ScheduleRestore(zip);
                shell.Restart();
            },
            Notify = (title, message) => _ = NotifyAsync(host, title, message),
            Log = message => log.Info("Updates", message),
            Notice = UpdateStartup.Notice,
            WhenHealthy = then => UpdateHealth.BecameHealthy += then,
            OpenSoftwareCenter = PackageManagers.OpenSoftwareCenter,
            OnPath = PackageManagers.OnPath,
        };
    }

    public static BotEvent UpdatingEventFor(string from, string to) => new(UpdatingEvent, new Dictionary<string, object?>
    {
        ["from"] = from, ["to"] = to, ["expectedSeconds"] = ExpectedSeconds,
    });

    private static async Task NotifyAsync(AppHost host, string title, string message)
    {
        try { await host.Get<INotifier>().ShowAsync(new DesktopNotification(title, message), NotificationTarget.InApp); }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException) { }   // the banner says it too
    }
}
