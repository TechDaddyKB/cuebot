using System.Net.NetworkInformation;
using Cuebot.App.Shell;
using Cuebot.Core.Logging;
using Cuebot.Update;

namespace Cuebot.App.Updates;

/// <summary>
/// Decides when a new version has proved itself: its profile is open, the REST API server runs, the window has been shown,
/// and it then ran for a minute. Until then a crash counts towards the automatic rollback.
/// </summary>
public sealed class UpdateHealth(string dataRoot, SemVersion current, string baseDirectory)
{
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(60);

    /// <summary>Pinned backups kept once an update is healthy.</summary>
    public const int KeepPinnedBackups = 3;

    private readonly UpdateStateStore _store = UpdateStateStore.ForData(dataRoot);
    private int _done;
    private volatile bool _ready;

    /// <summary>The watch of this process; null when no update is being proved.</summary>
    public static UpdateHealth? Active { get; private set; }

    /// <summary>Starts watching when this start is a new version's that has not been marked healthy yet.</summary>
    public static void Watch(ShellContext ctx, AppHost host, Task windowShown)
    {
        var root = ctx.Paths.Shared;
        var watch = new UpdateHealth(root, SemVersion.Current, AppContext.BaseDirectory);
        if (!watch.IsProving(out _)) return;
        var health = Active = watch;
        var servers = host.Get<Cuebot.Server.ServerManager>();
        _ = Task.Run(async () =>
        {
            try
            {
                await windowShown.ConfigureAwait(false);
                while (!ApiReady(servers)) await Task.Delay(1000).ConfigureAwait(false);
                health.MarkReady();
                await Task.Delay(SettleTime).ConfigureAwait(false);
                if (health.MarkHealthy(host.Backups)) host.Get<AppLog>().Info("Updates", $"Cuebot v{SemVersion.Current} runs well; the update is complete");
            }
            catch (ObjectDisposedException) { }   // quitting
        });
    }

    /// <summary>
    /// The REST API answers, is switched off, or cannot start because another program has its port: that is not the
    /// update's fault.
    /// </summary>
    private static bool ApiReady(Cuebot.Server.ServerManager servers)
    {
        var api = servers.Settings.Api;
        if (servers.Api.IsRunning || !(api.Enabled || servers.Settings.Mcp.Enabled)) return true;
        try
        {
            return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(l => l.Port == api.Port);
        }
        catch (Exception ex) when (ex is NetworkInformationException or PlatformNotSupportedException)
        {
            return false;
        }
    }

    /// <summary>This is the new version of an update that is not healthy yet.</summary>
    private bool IsProving([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out UpdateState? state) =>
        _store.TryRead(out state) && state.State is UpdatePhase.Starting or UpdatePhase.Swapped && state.To == current.ToString()
        && UpdateStartup.RunsFrom(state, baseDirectory);

    /// <summary>Writes <c>healthy</c> and clears up after the update. False when there was nothing to mark.</summary>
    public bool MarkHealthy(BackupService? backups)
    {
        if (Interlocked.Exchange(ref _done, 1) != 0 || !IsProving(out var state)) return false;
        state.State = UpdatePhase.Healthy;
        state.Starts = 0;
        state.Error = null;
        UpdateStartup.TryWrite(_store, state);
        new UpdaterMemoryStore(dataRoot).Update(m => m.HelperTries = 0);
        backups?.PrunePinned(KeepPinnedBackups);
        Delete(Path.Combine(UpdatePaths.UpdatesFolder(dataRoot), "staging"));
        foreach (var failed in FailedVersions(state)) Delete(failed);
        return true;
    }

    /// <summary>Versions that were undone, left next to the program until another update works.</summary>
    private static IEnumerable<string> FailedVersions(UpdateState state)
    {
        var name = Path.GetFileName(state.Target);
        if (state.Kind == UpdateKind.MacApp && name.EndsWith(".app", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(state.Target)!)
            .Where(p => Path.GetFileName(p).StartsWith(name + ".failed-v", StringComparison.Ordinal) && !UpdatePaths.IsLink(p)).ToArray();
    }

    /// <summary>The profile is open, the API server runs and the window has been shown.</summary>
    internal void MarkReady() => _ready = true;

    /// <summary>
    /// The streamer closed Cuebot before the minute was over. With everything started that is no failed start, and the
    /// helper must not take it for one; before that, the start does not count.
    /// </summary>
    public void CleanExit()
    {
        if (_ready)
        {
            MarkHealthy(null);
            return;
        }
        if (Interlocked.Exchange(ref _done, 1) != 0 || !IsProving(out var state) || state.Starts == 0) return;
        state.Starts--;
        UpdateStartup.TryWrite(_store, state);
    }

    private static void Delete(string path)
    {
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            else if (File.Exists(path)) File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
