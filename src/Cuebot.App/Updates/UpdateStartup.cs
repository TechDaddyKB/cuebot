using Cuebot.App.Shell;
using Cuebot.Update;

namespace Cuebot.App.Updates;

/// <summary>What a start found out about the last update; shown once by the Updates page.</summary>
/// <param name="UpdatedFrom">This is the first start of a new version.</param>
/// <param name="RolledBackFrom">The version that was undone.</param>
/// <param name="ByRequest">The streamer asked to go back.</param>
/// <param name="DataRestored">The data from before the update was put back.</param>
/// <param name="Error">The last update could not be installed.</param>
/// <param name="GoBackError">The previous version could not be put back.</param>
public sealed record UpdateStartNotice(string? UpdatedFrom = null, string? RolledBackFrom = null, bool ByRequest = false, bool DataRestored = false, string? Error = null,
    string? GoBackError = null);

/// <summary>
/// The first thing a start does about updates (see <see cref="UpdateState"/> for who writes what): counts the starts of a new
/// version that has not proved itself, has the helper put the previous one back when two did not work out or finish a swap
/// that was interrupted, and restores the data after a rollback.
/// </summary>
public static class UpdateStartup
{
    /// <summary>Starts in a row that may hand over to the helper; after that Cuebot opens anyway.</summary>
    public const int MaxHelperTries = 3;

    /// <summary>For the Updates page; null in tests and when nothing happened.</summary>
    public static UpdateStartNotice? Notice { get; set; }

    /// <summary>A helper that has not taken its lock by now is not going to.</summary>
    internal static readonly TimeSpan HelperPatience = TimeSpan.FromSeconds(30);

    /// <param name="restarted">A restart of the same run (a profile switch, the X11 fallback): not a start of its own.</param>
    /// <returns>True when Cuebot must exit now: a helper does its work and starts it again.</returns>
    public static bool Begin(string dataRoot, SemVersion current, string baseDirectory, StartupOptions options, bool restarted,
        Func<string, bool> probe, Func<string, IReadOnlyList<string>, bool> startHelper, DateTimeOffset now)
    {
        Notice = null;
        try
        {
            return BeginCore(dataRoot, current.ToString(), baseDirectory, options, restarted, probe, startHelper, now);
        }
        catch (Exception ex)
        {
            // A journal nobody understands must never be what keeps Cuebot from starting.
            Console.Error.WriteLine($"The update journal could not be used: {ex.Message}");
            return false;
        }
    }

    private static bool BeginCore(string dataRoot, string version, string baseDirectory, StartupOptions options, bool restarted,
        Func<string, bool> probe, Func<string, IReadOnlyList<string>, bool> startHelper, DateTimeOffset now)
    {
        var store = UpdateStateStore.ForData(dataRoot);
        if (!store.TryRead(out var state)) return false;
        var memory = new UpdaterMemoryStore(dataRoot);
        var isNew = state.To == version && RunsFrom(state, baseDirectory);
        var byHelper = options.AfterUpdate is not null || options.RolledBackFrom is not null;

        // Opened by hand while the helper is at work: it opens the right version itself in a moment.
        if (!byHelper && !restarted && state.State is UpdatePhase.Staged or UpdatePhase.Swapping or UpdatePhase.Swapped && UpdateHelper.IsBusy(dataRoot))
        {
            Console.Error.WriteLine("Cuebot is being updated and opens by itself.");
            return true;
        }

        bool Helper(string verb)
        {
            if (memory.Value.HelperTries >= MaxHelperTries || UpdatePaths.Check(state, store.Path) is not null) return false;
            memory.Update(m => m.HelperTries++);
            UpdateHelper.WaitForThisProcess(state);
            try
            {
                store.Write(state);
                UpdateHelper.Launch(Path.Combine(baseDirectory, InstallTarget.HelperName), verb, store.Path, dataRoot, probe, startHelper);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdateInstallException)
            {
                Console.Error.WriteLine($"The update helper could not be started: {ex.Message}");
                return false;
            }
        }

        switch (state.State)
        {
            case UpdatePhase.Starting when isNew:
                if (options.AfterUpdate is { } from) Notice = new UpdateStartNotice(UpdatedFrom: from);
                if (restarted) return false;
                if (state.Starts >= UpdateState.MaxStarts && Helper("rollback")) return true;
                state.Starts++;
                TryWrite(store, state);
                return false;

            // The helper was killed half way (a power cut), and this is whichever version can still be opened.
            case UpdatePhase.Swapping or UpdatePhase.Swapped when !restarted
                    && new[] { state.Target, state.Previous, state.Failed }.Any(f => IsIn(state, baseDirectory, f)):
            case UpdatePhase.Starting when !restarted && state.From == version && IsIn(state, baseDirectory, state.Previous):
                return Helper("resume");

            case UpdatePhase.Staged when state.From == version && now - state.UpdatedAt > HelperPatience:
                state.State = UpdatePhase.Failed;
                state.Error = null;
                TryWrite(store, state);
                Notice = new UpdateStartNotice(Error: "The update was interrupted before anything was replaced.");
                return false;

            // The helper's word for "the old version is intact", or for "cannot go back": the version that runs tells which.
            case UpdatePhase.Failed when !string.IsNullOrEmpty(state.Error) && (state.From == version || isNew):
                Notice = isNew ? new UpdateStartNotice(GoBackError: state.Error) : new UpdateStartNotice(Error: state.Error);
                memory.Update(m => m.WentBackFrom = null);
                state.Error = null;   // said once
                TryWrite(store, state);
                break;

            case UpdatePhase.Healthy when isNew && !string.IsNullOrEmpty(state.Error):
                Notice = new UpdateStartNotice(GoBackError: state.Error);
                memory.Update(m => m.WentBackFrom = null);
                state.Error = null;
                TryWrite(store, state);
                break;

            case UpdatePhase.RolledBack when state.From == version
                    && (options.RolledBackFrom is not null || state.Request is not null || memory.Value.SkippedVersion != state.To):
                var byRequest = memory.Value.WentBackFrom == state.To;
                var restored = state.Request == UpdateState.RestoreBackup && ScheduleRestore(dataRoot, UpdateHelper.BackupOf(state, dataRoot));
                Notice = new UpdateStartNotice(RolledBackFrom: state.To, ByRequest: byRequest, DataRestored: restored);
                memory.Update(m =>
                {
                    m.SkippedVersion = state.To;   // a newer version asks again
                    m.WentBackFrom = null;
                    m.AfterStreamVersion = null;
                });
                state.Request = null;   // acted on: never again at a later start
                TryWrite(store, state);
                break;
        }
        if (memory.Value.HelperTries > 0 && state.State is not (UpdatePhase.Swapping or UpdatePhase.Swapped or UpdatePhase.Starting))
            memory.Update(m => m.HelperTries = 0);
        return false;
    }

    /// <summary>Lets this start's <see cref="BackupService.ApplyPendingRestore"/> put the backup back.</summary>
    private static bool ScheduleRestore(string dataRoot, string? backup)
    {
        if (backup is null) return false;
        try
        {
            File.WriteAllText(Path.Combine(dataRoot, BackupService.PendingRestoreFile), Path.GetFullPath(backup));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>The copy that was swapped in, rather than another Cuebot on the same data folder. An AppImage runs from its mount.</summary>
    internal static bool RunsFrom(UpdateState state, string baseDirectory) => IsIn(state, baseDirectory, state.Target);

    private static bool IsIn(UpdateState state, string baseDirectory, string folder)
    {
        if (string.IsNullOrEmpty(folder)) return false;
        if (state.Kind == UpdateKind.AppImage)
            return Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } file && InstallTarget.SamePath(file, folder);
        return InstallTarget.SamePath(baseDirectory, folder) || InstallTarget.IsInside(baseDirectory, folder);
    }

    internal static void TryWrite(UpdateStateStore store, UpdateState state)
    {
        try { store.Write(state); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
