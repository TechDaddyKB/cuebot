using Cuebot.App.Shell;
using Cuebot.Core.Logging;
using Cuebot.Update;

namespace Cuebot.App.Updates;

/// <summary>
/// Decides when a new version has proved itself: its profile is open, the REST API server runs, the window has been shown,
/// and it then ran for a minute. Until then a crash counts towards the automatic rollback. So does a window in which
/// something keeps failing (errors Cuebot survives): while it does, the version is not healthy, and closing Cuebot then
/// is a failed start. It is never ended for it: the window works well enough to be up.
/// </summary>
/// <param name="windowFails">Something in the window keeps failing right now.</param>
public sealed class UpdateHealth(string dataRoot, SemVersion current, string baseDirectory, Func<bool>? windowFails = null)
{
    public static readonly TimeSpan SettleTime = TimeSpan.FromSeconds(60);

    private static readonly TimeSpan FailingCheck = TimeSpan.FromSeconds(5);

    /// <summary>Pinned backups kept once an update is healthy.</summary>
    public const int KeepPinnedBackups = 3;

    private readonly UpdateStateStore _store = UpdateStateStore.ForData(dataRoot);
    private int _done;
    private volatile bool _ready;

    private bool WindowFails => windowFails?.Invoke() == true;

    /// <summary>The update has proved itself, so it can be gone back from (on any thread).</summary>
    public static event Action? BecameHealthy;

    /// <summary>The watch of this process; null when no update is being proved.</summary>
    public static UpdateHealth? Active { get; private set; }

    /// <summary>Starts watching when this start is a new version's that has not been marked healthy yet.</summary>
    public static void Watch(ShellContext ctx, AppHost host, Task windowShown)
    {
        var root = ctx.Paths.Shared;
        var watch = new UpdateHealth(root, SemVersion.Current, AppContext.BaseDirectory, () => Diagnostics.CrashCapture.UiErrors?.IsFailing == true);
        if (!watch.IsProving(out _)) return;
        var health = Active = watch;
        var servers = host.Get<Cuebot.Server.ServerManager>();
        _ = Task.Run(async () =>
        {
            try
            {
                await windowShown.ConfigureAwait(false);
                health.MarkUiUp();
                while (!ApiReady(servers.Api.IsRunning, servers.Settings.Api.Enabled || servers.Settings.Mcp.Enabled, servers.ErrorOf(Cuebot.Server.ServerKind.Api)))
                    await Task.Delay(1000).ConfigureAwait(false);
                health.MarkReady();
                await Task.Delay(SettleTime).ConfigureAwait(false);
                if (health.WindowFails) host.Get<AppLog>().Warn("Updates", $"Something in Cuebot v{SemVersion.Current}'s window keeps failing, so the update is not complete yet");
                bool healthy;
                while (!(healthy = health.MarkHealthy(host.Backups)) && health.WindowFails) await Task.Delay(FailingCheck).ConfigureAwait(false);
                if (healthy) BecameHealthy?.Invoke();
                if (healthy) host.Get<AppLog>().Info("Updates", $"Cuebot v{SemVersion.Current} runs well; the update is complete");
            }
            catch (ObjectDisposedException) { }   // quitting
        });
    }

    /// <summary>
    /// The REST API answers, is switched off, or has said why it could not start (its port is taken, the address is wrong):
    /// Cuebot runs, and going back would not help. Only "has not tried yet" is waited for.
    /// </summary>
    internal static bool ApiReady(bool running, bool wanted, string? error) => running || !wanted || error is not null;

    /// <summary>This is the new version of an update that is not healthy yet.</summary>
    private bool IsProving([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out UpdateState? state) =>
        _store.TryRead(out state) && state.State is UpdatePhase.Starting or UpdatePhase.Swapped && state.To == current.ToString()
        && UpdateStartup.RunsFrom(state, baseDirectory);

    /// <summary>Writes <c>healthy</c> and clears up after the update. False when there was nothing to mark, or the window keeps failing.</summary>
    public bool MarkHealthy(BackupService? backups)
    {
        if (WindowFails) return false;
        if (Interlocked.Exchange(ref _done, 1) != 0 || !IsProving(out var state)) return false;
        state.State = UpdatePhase.Healthy;
        state.Starts = 0;
        state.Error = null;
        UpdateStartup.TryWrite(_store, state);
        new UpdaterMemoryStore(dataRoot).Update(m => m.HelperTries = 0);
        backups?.PrunePinned(KeepPinnedBackups);
        Delete(Path.Combine(UpdatePaths.UpdatesFolder(dataRoot), "staging"));
        var memory = new UpdaterMemoryStore(dataRoot);
        foreach (var version in memory.Value.LeftBehind)
            foreach (var failed in FailedFolders(state, version)) Delete(failed);
        memory.Update(m =>
        {
            m.LeftBehind.Clear();
            m.UsedVersion = null;
        });
        return true;
    }

    /// <summary>Where the helper put a version it undid: exactly its own names, whatever else is next to the program.</summary>
    private static IEnumerable<string> FailedFolders(UpdateState state, string version)
    {
        if (!SemVersion.TryParse(version, out var parsed) || parsed.ToString() != version) return [];
        var name = UpdatePaths.FailedFor(state.Target, state.Kind, version);
        return Enumerable.Range(1, 9).Select(n => n == 1 ? name : UpdatePaths.Numbered(name, state.Kind, n)).Where(p => !UpdatePaths.IsLink(p));
    }

    /// <summary>The window is up: the helper leaves this process alone, and there may be work in its data from now on.</summary>
    internal void MarkUiUp()
    {
        if (!IsProving(out var state)) return;
        state.UiUp = true;
        UpdateStartup.TryWrite(_store, state);
        new UpdaterMemoryStore(dataRoot).Update(m => m.UsedVersion = current.ToString());
    }

    /// <summary>The profile is open, the API server runs and the window has been shown.</summary>
    internal void MarkReady() => _ready = true;

    /// <summary>
    /// The streamer closed Cuebot before the minute was over. With everything started that is no failed start, and the
    /// helper must not take it for one; before that, the start does not count. A window that kept failing is a failed start,
    /// also when it was closed by hand; the helper only learns that it was, and does not open it again.
    /// </summary>
    public void CleanExit()
    {
        var failing = WindowFails;
        if (_ready && !failing)
        {
            MarkHealthy(null);
            return;
        }
        if (Interlocked.Exchange(ref _done, 1) != 0 || !IsProving(out var state)) return;
        state.Closed = true;
        if (state.Starts > 0 && !failing) state.Starts--;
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
