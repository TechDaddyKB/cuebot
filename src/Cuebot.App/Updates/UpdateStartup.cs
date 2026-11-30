using Cuebot.App.Shell;
using Cuebot.Update.Core;

namespace Cuebot.App.Updates;

/// <summary>What a start found out about the last update; shown once by the Updates page.</summary>
/// <param name="UpdatedFrom">This is the first start of a new version.</param>
/// <param name="RolledBackFrom">The version that was undone.</param>
/// <param name="ByRequest">The streamer asked to go back.</param>
/// <param name="DataRestored">The data from before the update was put back.</param>
/// <param name="Error">The last update could not be installed.</param>
public sealed record UpdateStartNotice(string? UpdatedFrom = null, string? RolledBackFrom = null, bool ByRequest = false, bool DataRestored = false, string? Error = null);

/// <summary>
/// The first thing a start does about updates: counts starts of a new version that has not proved itself, and has the helper
/// put the previous one back when two of them did not work out.
/// </summary>
public static class UpdateStartup
{
    public const int MaxUnhealthyStarts = 2;

    /// <summary>For the Updates page; null in tests and when nothing happened.</summary>
    public static UpdateStartNotice? Notice { get; set; }

    /// <summary>A helper that has not swapped by now is not running any more.</summary>
    internal static readonly TimeSpan HelperPatience = TimeSpan.FromMinutes(3);

    /// <param name="restarted">A restart of the same run (a profile switch, the X11 fallback): not a start of its own.</param>
    /// <returns>True when Cuebot must exit now, because the helper was started.</returns>
    public static bool Begin(string dataRoot, SemVersion current, string baseDirectory, StartupOptions options, bool restarted,
        Func<string, IReadOnlyList<string>, bool> startHelper, DateTimeOffset now)
    {
        Notice = null;
        try
        {
            return BeginCore(dataRoot, current, baseDirectory, options, restarted, startHelper, now);
        }
        catch (Exception ex)
        {
            // A journal nobody understands must never be what keeps Cuebot from starting.
            Console.Error.WriteLine($"The update journal could not be used: {ex.Message}");
            return false;
        }
    }

    private static bool BeginCore(string dataRoot, SemVersion current, string baseDirectory, StartupOptions options, bool restarted,
        Func<string, IReadOnlyList<string>, bool> startHelper, DateTimeOffset now)
    {
        var path = UpdateState.PathIn(dataRoot);
        if (UpdateState.Load(path) is not { } state) return false;
        var version = current.ToString();
        var helper = Path.Combine(baseDirectory, InstallTarget.HelperName);
        switch (state.State)
        {
            case UpdateStates.Swapped or UpdateStates.Starting or UpdateStates.Swapping when state.To == version && RunsFrom(state, baseDirectory):
                if (options.AfterUpdate is { } from) Notice = new UpdateStartNotice(UpdatedFrom: from);
                if (restarted) return false;
                if (state.Starts >= MaxUnhealthyStarts && Exists(state.Previous)
                    && TryHelper(state, path, "rollback", helper, dataRoot, startHelper, now)) return true;
                state.Starts++;
                TrySave(state, path, now);
                return false;

            // The target is gone because the helper died between its two renames, and this is the previous version, started
            // by hand from where it was put: the helper finishes or undoes the swap.
            case UpdateStates.Swapping when !Exists(state.Target) && File.Exists(helper):
                return TryHelper(state, path, "resume", helper, dataRoot, startHelper, now);

            case UpdateStates.Staged or UpdateStates.Swapping when state.From == version && now - state.UpdatedAt > HelperPatience:
                state.State = UpdateStates.Failed;
                state.Error ??= "The update was interrupted before anything was replaced.";
                TrySave(state, path, now);
                Notice = new UpdateStartNotice(Error: state.Error);
                return false;

            case UpdateStates.Failed when state.From == version && !string.IsNullOrEmpty(state.Error) && options.RolledBackFrom is null:
                Notice = new UpdateStartNotice(Error: state.Error);
                state.Error = null;   // said once
                TrySave(state, path, now);
                return false;

            case UpdateStates.RolledBack when state.From == version:
                var memory = new UpdaterMemoryStore(dataRoot);
                var byRequest = memory.Value.WentBackFrom == state.To;
                var first = options.RolledBackFrom is not null || state.Backup is not null;
                if (!first) return false;
                var restore = ScheduleRestore(dataRoot, state.Backup);
                Notice = new UpdateStartNotice(RolledBackFrom: state.To, ByRequest: byRequest, DataRestored: restore);
                memory.Update(m =>
                {
                    m.SkippedVersion = state.To;   // a newer version asks again
                    m.WentBackFrom = null;
                    m.AfterStreamVersion = null;
                });
                state.Backup = null;   // restored once, never again at a later start
                TrySave(state, path, now);
                return false;
        }
        return false;
    }

    /// <summary>
    /// Lets this start's <see cref="BackupService.ApplyPendingRestore"/> put the backup back (the helper may have asked for
    /// it already).
    /// </summary>
    private static bool ScheduleRestore(string dataRoot, string? backup)
    {
        try
        {
            var marker = Path.Combine(dataRoot, BackupService.PendingRestoreFile);
            if (File.Exists(marker)) return true;
            if (string.IsNullOrEmpty(backup) || !File.Exists(backup)) return false;
            File.WriteAllText(marker, Path.GetFullPath(backup));
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool TryHelper(UpdateState state, string path, string verb, string helper, string dataRoot,
        Func<string, IReadOnlyList<string>, bool> start, DateTimeOffset now)
    {
        try
        {
            UpdateHelper.WaitForThisProcess(state);
            state.Save(path, now);
            UpdateHelper.Launch(helper, verb, path, dataRoot, start);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdateInstallException)
        {
            Console.Error.WriteLine($"The update helper could not be started: {ex.Message}");
            return false;
        }
    }

    /// <summary>The copy that was swapped in, rather than another Cuebot on the same data folder. An AppImage runs from its mount.</summary>
    internal static bool RunsFrom(UpdateState state, string baseDirectory) =>
        state.Kind == UpdateKinds.AppImage || !string.IsNullOrEmpty(state.Target) && (InstallTarget.SamePath(baseDirectory, state.Target) || InstallTarget.IsInside(baseDirectory, state.Target));

    private static bool Exists(string path) => path.Length > 0 && (File.Exists(path) || Directory.Exists(path));

    internal static void TrySave(UpdateState state, string path, DateTimeOffset now)
    {
        try { state.Save(path, now); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
