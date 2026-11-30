using System.Net.NetworkInformation;
using Cuebot.App.Shell;
using Cuebot.Core.Logging;
using Cuebot.Update.Core;

namespace Cuebot.App.Updates;

/// <summary>
/// Decides when a new version has proved itself: its profile is open, the REST API server runs, the window has been shown,
/// and it then ran for a minute. Until then a crash counts towards the automatic rollback.
/// </summary>
public sealed class UpdateHealth(string dataRoot, SemVersion current, string baseDirectory, Func<DateTimeOffset> clock)
{
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(60);

    /// <summary>Pinned backups kept once an update is healthy.</summary>
    public const int KeepPinnedBackups = 3;

    private int _done;
    private volatile bool _ready;

    /// <summary>The watch of this process; null when no update is being proved.</summary>
    public static UpdateHealth? Active { get; private set; }

    /// <summary>Starts watching when this start is a new version's that has not been marked healthy yet.</summary>
    public static void Watch(ShellContext ctx, AppHost host, Task windowShown)
    {
        var root = ctx.Paths.Shared;
        if (UpdateState.Load(UpdateState.PathIn(root)) is not { State: UpdateStates.Swapped or UpdateStates.Starting or UpdateStates.Swapping } state
            || state.To != SemVersion.Current.ToString() || !UpdateStartup.RunsFrom(state, AppContext.BaseDirectory)) return;
        var health = Active = new UpdateHealth(root, SemVersion.Current, AppContext.BaseDirectory, () => DateTimeOffset.UtcNow);
        var servers = host.Get<Cuebot.Server.ServerManager>();
        _ = Task.Run(async () =>
        {
            try
            {
                await windowShown.ConfigureAwait(false);
                while (!ApiReady(servers)) await Task.Delay(1000).ConfigureAwait(false);
                health._ready = true;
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

    /// <summary>Writes <c>healthy</c> and clears up after the update. False when there was nothing to mark.</summary>
    public bool MarkHealthy(BackupService? backups)
    {
        if (Interlocked.Exchange(ref _done, 1) != 0) return false;
        var path = UpdateState.PathIn(dataRoot);
        if (UpdateState.Load(path) is not { State: UpdateStates.Swapped or UpdateStates.Starting or UpdateStates.Swapping } state
            || state.To != current.ToString()) return false;
        state.State = UpdateStates.Healthy;
        state.Starts = 0;
        state.Error = null;
        UpdateStartup.TrySave(state, path, clock());
        backups?.PrunePinned(KeepPinnedBackups);
        Delete(Path.Combine(dataRoot, UpdateState.FolderName, "staging"));
        foreach (var leftover in (string[])[state.Failed, state.Staged])
            if (!string.IsNullOrEmpty(leftover) && !string.IsNullOrEmpty(state.Target) && !InstallTarget.SamePath(leftover, state.Target) && !InstallTarget.IsInside(baseDirectory, leftover)) Delete(leftover);
        return true;
    }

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
        if (Interlocked.Exchange(ref _done, 1) != 0) return;
        var path = UpdateState.PathIn(dataRoot);
        if (UpdateState.Load(path) is not { State: UpdateStates.Swapped or UpdateStates.Starting or UpdateStates.Swapping, Starts: > 0 } state) return;
        state.Starts--;
        UpdateStartup.TrySave(state, path, clock());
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
