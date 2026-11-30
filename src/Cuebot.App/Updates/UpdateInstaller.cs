using System.Diagnostics;
using Cuebot.App.Diagnostics;
using Cuebot.App.Shell;
using Cuebot.Update;

namespace Cuebot.App.Updates;

/// <summary>What preparing an update led to: ready to install, or a checked download to install by hand.</summary>
/// <param name="ManualReason">Why Cuebot does not install it by itself; null when it is staged.</param>
public sealed record PreparedUpdate(UpdateOffer Offer, string Download, InstallTarget? Target, string? ManualReason)
{
    public bool IsStaged => Target is not null && ManualReason is null;
}

/// <summary>A step of the update that did not work; the message is for the streamer. Nothing was replaced.</summary>
public sealed class UpdateInstallException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>What the installer needs from the rest of the app and the system; all replaceable in tests.</summary>
public sealed class UpdateInstallerOptions
{
    public required string DataRoot { get; init; }
    public required InstallEnvironment Install { get; init; }
    public required SemVersion CurrentVersion { get; init; }
    public required IPublisherCheck Publisher { get; init; }
    public required IProcessRunner Processes { get; init; }

    /// <summary>Makes the pinned backup in the backups folder and returns its path.</summary>
    public required Func<string> CreateBackup { get; init; }

    /// <summary>Bytes a backup may need.</summary>
    public Func<long> BackupEstimate { get; init; } = () => 0;

    /// <summary>The data folder CUEBOT_DATA names, if it does.</summary>
    public string? DataFromEnvironment { get; init; }

    /// <summary>The arguments this Cuebot was started with.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>Starts the helper; returns false when the system refused to run it from there.</summary>
    public Func<string, IReadOnlyList<string>, bool> StartHelper { get; init; } = UpdateHelper.Start;

    /// <summary>
    /// The program's lock for this one, or null when another Cuebot runs from the same folder. The running app swaps its own
    /// share for it (<see cref="ProgramShare"/>).
    /// </summary>
    public Func<string, IDisposable?> Exclusive { get; init; } = target => ProgramLock.Exclusive(target);

    /// <summary>Whether a copy of the helper runs at all on this computer.</summary>
    public Func<string, bool> ProbeHelper { get; init; } = UpdateHelper.Probe;

    public Func<string, long?> FreeBytes { get; init; } = UpdateHelper.FreeBytes;
}

/// <summary>
/// Downloads, checks and unpacks an update next to the program, and hands over to the helper. The running program is never
/// touched here: the helper swaps the folders after Cuebot has quit.
/// </summary>
public sealed class UpdateInstaller(UpdateDownloader downloader, UpdateInstallerOptions options)
{
    /// <summary>The unpacked program is at most this many times its package.</summary>
    private const int UnpackFactor = 5;

    private const long SpareBytes = 100L << 20;

    private readonly UpdateStateStore _store = UpdateStateStore.ForData(options.DataRoot);

    public string StatePath => _store.Path;

    private string StagingRoot => Path.Combine(UpdatePaths.UpdatesFolder(options.DataRoot), "staging");

    public string StagingFolder(SemVersion version) => Path.Combine(StagingRoot, $"v{version}");

    /// <summary>Downloads and checks the update and, where Cuebot may replace itself, unpacks it next to the program.</summary>
    /// <exception cref="UpdateTrustException">Something was not what Cuebot signed.</exception>
    /// <exception cref="UpdateInstallException">No space, or the package could not be unpacked.</exception>
    public async Task<PreparedUpdate> PrepareAsync(UpdateOffer offer, Action<long, long>? progress, CancellationToken ct)
    {
        if (offer.Asset is not { } asset) throw new UpdateInstallException("This kind of install is updated by its package manager.");
        var (target, reason) = InstallTarget.Resolve(options.Install);
        // Before the download: what the helper would refuse afterwards is updated by hand.
        if (target is not null && (await options.Publisher.ReasonNotAsync(target, ct).ConfigureAwait(false)
                ?? UpdatePaths.Check(StateFor(target, offer.Version, null), StatePath)) is { } not)
            (target, reason) = (null, not);
        var staging = StagingFolder(offer.Version);
        RequireSpace(StagingRoot, asset.Size + options.BackupEstimate(), target is null ? null : Path.GetDirectoryName(target.Target),
            target is null ? 0 : target.Kind == UpdateKind.AppImage ? asset.Size : asset.Size * UnpackFactor);
        string file;
        try
        {
            file = await downloader.DownloadAsync(offer.Version, asset, staging, progress, ct).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new UpdateInstallException($"The download could not be saved: {ex.Message}", ex);
        }
        if (target is null) return new PreparedUpdate(offer, file, null, reason);
        // From here on the folder next to the program is touched: not while a helper or another Cuebot uses either.
        if (UpdateHelper.IsBusy(options.DataRoot)) throw new UpdateInstallException("An update is still being finished. Try again in a few minutes.");
        using var exclusive = Lock(target);
        try
        {
            await UnpackAsync(file, target, ct).ConfigureAwait(false);
            await options.Publisher.CheckAsync(target.Staged, target, ct).ConfigureAwait(false);
            // What is unpacked must be on the disk before a state file says so: a power cut may come at any time.
            await Task.Run(() => DurableFiles.SyncTree(target.Staged), ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Delete(target.Staged);
            if (ex is UpdateTrustException or OperationCanceledException or UpdateInstallException) throw;
            if (ex is InvalidDataException) throw new UpdateTrustException($"{ex.Message} Nothing was installed.");
            throw new UpdateInstallException($"The update could not be unpacked: {ex.Message}", ex);
        }
        return new PreparedUpdate(offer, file, target, null);
    }

    private IDisposable Lock(InstallTarget target)
    {
        try
        {
            return options.Exclusive(target.Target) ?? throw new UpdateInstallException(OtherCuebot);
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            throw new UpdateInstallException($"Cuebot may not change its folder: {ex.Message}", ex);
        }
    }

    internal const string OtherCuebot = "Another Cuebot runs from the same program folder. Close it and try again.";

    private async Task UnpackAsync(string file, InstallTarget target, CancellationToken ct)
    {
        switch (options.Install.Package)
        {
            case PackageKind.WindowsZip:
                await Task.Run(() => PackageUnpacker.UnpackZip(file, target.Staged), ct).ConfigureAwait(false);
                break;
            case PackageKind.LinuxTarball:
                await Task.Run(() => PackageUnpacker.UnpackTarGz(file, target.Staged, target.Inner), ct).ConfigureAwait(false);
                break;
            case PackageKind.AppImage:
                await Task.Run(() => File.Copy(file, target.Staged, overwrite: true), ct).ConfigureAwait(false);
                if (!OperatingSystem.IsWindows())
                    File.SetUnixFileMode(target.Staged, (UnixFileMode)0b111_101_101);
                break;
            case PackageKind.MacApp:
                await CopyFromDiskImageAsync(file, target.Staged, ct).ConfigureAwait(false);
                break;
        }
        // The new program must hold what starts it and what can undo the swap.
        if (target.Kind == UpdateKind.Folder)
        {
            var program = Path.Combine(target.Staged, Path.GetRelativePath(target.Target, target.LaunchFile));
            var helper = Path.Combine(Path.GetDirectoryName(program)!, InstallTarget.HelperName);
            if (!File.Exists(program) || !File.Exists(helper)) throw new InvalidDataException("The package does not hold a complete Cuebot.");
        }
    }

    private async Task CopyFromDiskImageAsync(string image, string staged, CancellationToken ct)
    {
        var timeout = TimeSpan.FromMinutes(5);
        var mount = Directory.CreateTempSubdirectory("cuebot-update-dmg-").FullName;
        Delete(staged);
        var attach = await options.Processes.RunAsync("/usr/bin/hdiutil",
            ["attach", "-readonly", "-nobrowse", "-noautoopen", "-mountpoint", mount, image], timeout, ct).ConfigureAwait(false);
        if (attach.ExitCode != 0) throw new UpdateInstallException("macOS could not open the disk image.");
        try
        {
            var app = Path.Combine(mount, "Cuebot.app");
            if (!Directory.Exists(app) || new DirectoryInfo(app).LinkTarget is not null) throw new InvalidDataException("The disk image does not hold Cuebot.");
            var copy = await options.Processes.RunAsync("/usr/bin/ditto", [app, staged], timeout, ct).ConfigureAwait(false);
            if (copy.ExitCode != 0) throw new UpdateInstallException("The new app could not be copied next to the old one.");
        }
        finally
        {
            await options.Processes.RunAsync("/usr/bin/hdiutil", ["detach", "-force", mount], timeout, CancellationToken.None).ConfigureAwait(false);
            try { Directory.Delete(mount); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// Makes the pinned backup, writes the journal and starts the helper, which waits for this process to exit. The caller
    /// quits right after. When this throws, nothing changed.
    /// </summary>
    /// <param name="stillAllowed">Asked after the backup (which can take a while): false stops, for example because a stream started.</param>
    /// <returns>False when <paramref name="stillAllowed"/> stopped it.</returns>
    public bool Begin(PreparedUpdate prepared, Func<bool>? stillAllowed = null)
    {
        if (prepared is not { IsStaged: true, Target: { } target }) throw new UpdateInstallException("The update is not ready.");
        if (!Exists(target.Staged)) throw new UpdateInstallException("The unpacked update is gone. Try again.");
        string backup;
        try { backup = options.CreateBackup(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new UpdateInstallException($"The backup before the update failed, so nothing was installed: {ex.Message}", ex);
        }
        if (stillAllowed?.Invoke() == false) return false;
        using (Lock(target))
        {
            // Again now: the streamer may have put something there since the update was unpacked.
            var unknown = target.UnknownFiles(out var problem);
            if (problem is not null) throw new UpdateInstallException(problem);
            try
            {
                ProgramFiles.Carry(target.Target, target.Staged, unknown);
                if (unknown.Count > 0) DurableFiles.SyncTree(target.Staged);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                throw new UpdateInstallException($"Files that are not part of Cuebot could not be carried over: {ex.Message}", ex);
            }
        }
        // The helper moves an older previous version out of the way and deletes it once this update is healthy.
        Launch(StateFor(target, prepared.Offer.Version, Path.GetFileName(backup)), "apply", target.Helper);
        return true;
    }

    private UpdateState StateFor(InstallTarget target, SemVersion version, string? backup) => new()
    {
        State = UpdatePhase.Staged,
        Kind = target.Kind,
        From = options.CurrentVersion.ToString(),
        To = version.ToString(),
        Target = target.Target,
        Staged = target.Staged,
        Previous = target.Previous,
        Failed = target.FailedFor(version.ToString()),
        Launch = new UpdateLaunch { File = target.LaunchFile, Args = UpdateHelper.LaunchArguments(options.Arguments, options.DataFromEnvironment) },
        Backup = backup,
    };

    /// <summary>Why going back is not possible now; null when it is.</summary>
    public UpdateState? GoBackState()
    {
        if (!_store.TryRead(out var state) || state.State != UpdatePhase.Healthy) return null;
        if (state.To != options.CurrentVersion.ToString() || !Exists(state.Previous)) return null;
        return state;
    }

    /// <summary>Whether the backup from before the update is still there.</summary>
    public bool HasBackup(UpdateState state) => UpdateHelper.BackupOf(state, options.DataRoot) is not null;

    /// <summary>Starts the helper that puts the previous version back. The caller quits right after.</summary>
    public void BeginGoBack(bool restoreData)
    {
        var state = GoBackState() ?? throw new UpdateInstallException("The previous version is not there any more.");
        if (restoreData && !HasBackup(state)) throw new UpdateInstallException("The backup from before the update is not there any more.");
        if (!restoreData) state.Backup = null;
        Lock(new InstallTarget(state.Kind, state.Target, state.Launch.File, "")).Dispose();   // only asks
        Launch(state, "rollback", Path.Combine(options.Install.BaseDirectory, InstallTarget.HelperName));
    }

    private void Launch(UpdateState state, string verb, string helper)
    {
        var before = File.Exists(StatePath) ? File.ReadAllBytes(StatePath) : null;
        if (UpdatePaths.Check(state, StatePath) is { } refused) throw new UpdateInstallException(refused);
        UpdateHelper.WaitForThisProcess(state);
        try
        {
            _store.Write(state);
            UpdateHelper.Launch(helper, verb, StatePath, options.DataRoot, options.ProbeHelper, options.StartHelper);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdateInstallException)
        {
            if (before is null) Delete(StatePath);
            else File.WriteAllBytes(StatePath, before);
            throw ex as UpdateInstallException ?? new UpdateInstallException($"The update could not be started: {ex.Message}", ex);
        }
    }

    /// <summary>Deletes downloads other than <paramref name="keep"/>'s.</summary>
    public void CleanStaging(SemVersion? keep)
    {
        if (!Directory.Exists(StagingRoot)) return;
        foreach (var dir in Directory.EnumerateDirectories(StagingRoot))
            if (keep is null || Path.GetFileName(dir) != $"v{keep}") Delete(dir);
    }

    private void RequireSpace(string dataFolder, long dataBytes, string? programFolder, long programBytes)
    {
        Directory.CreateDirectory(dataFolder);
        var dataFree = options.FreeBytes(dataFolder);
        var programFree = programFolder is null ? null : options.FreeBytes(programFolder);
        // Both may be the same disk; asking for the sum on each is simple and never too little.
        var needed = dataBytes + programBytes + SpareBytes;
        foreach (var (free, folder) in (ReadOnlySpan<(long?, string?)>)[(dataFree, dataFolder), (programFree, programFolder)])
            if (free is { } f && f < needed)
                throw new UpdateInstallException($"There is not enough free space on the disk with {folder}: the update needs about {needed / (1 << 20):N0} MB.");
    }

    private static bool Exists(string path) => File.Exists(path) || Directory.Exists(path);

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

/// <summary>Running the <c>cuebot-update</c> helper.</summary>
public static class UpdateHelper
{
    public const string AfterUpdateSwitch = "after-update";
    public const string RolledBackSwitch = "rolled-back-from";

    /// <summary>The arguments to start Cuebot with after a swap: those it was started with, minus the one-shot ones.</summary>
    /// <param name="dataFolder">
    /// The data folder when the environment names it (CUEBOT_DATA): a helper started by the next login does not have that.
    /// </param>
    public static string[] LaunchArguments(IReadOnlyList<string> args, string? dataFolder = null)
    {
        var kept = StartupOptions.WithoutValues(args, [AfterUpdateSwitch, RolledBackSwitch])
            .Where(a => !a.Equals("--reset-window", StringComparison.OrdinalIgnoreCase) && !a.Equals("--minimized", StringComparison.OrdinalIgnoreCase)).ToArray();
        return string.IsNullOrWhiteSpace(dataFolder) || StartupOptions.Parse(kept).DataFolder is not null ? kept : [.. kept, "--data", Path.GetFullPath(dataFolder)];
    }

    public static void WaitForThisProcess(UpdateState state)
    {
        using var self = Process.GetCurrentProcess();
        state.WaitPid = self.Id;
        state.WaitPidStart = UpdateProcess.StartTimeOf(self);
    }

    /// <summary>The state's pinned backup in the backups folder, or null when there is none (any more).</summary>
    public static string? BackupOf(UpdateState state, string dataRoot)
    {
        if (string.IsNullOrEmpty(state.Backup) || Path.GetFileName(state.Backup) != state.Backup) return null;
        var path = Path.Combine(dataRoot, BackupService.FolderName, state.Backup);
        return File.Exists(path) ? path : null;
    }

    /// <summary>A helper is working on this data folder's update: it holds its log open.</summary>
    public static bool IsBusy(string dataRoot)
    {
        var log = UpdatePaths.LogFile(dataRoot);
        if (!File.Exists(log)) return false;
        try
        {
            using var file = new FileStream(log, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (Exception ex) when (ex is FileNotFoundException or UnauthorizedAccessException) { return false; }
        catch (IOException) { return true; }
    }

    /// <summary>
    /// Copies the helper out of the program folder, so it never locks what it replaces, checks that the copy runs, and
    /// starts it. A temp folder that forbids running programs is replaced by one in the data folder.
    /// </summary>
    public static void Launch(string helper, string verb, string statePath, string dataRoot, Func<string, bool> probe, Func<string, IReadOnlyList<string>, bool> start)
    {
        if (!File.Exists(helper)) throw new UpdateInstallException("This Cuebot has no update helper.");
        var memory = new UpdaterMemoryStore(dataRoot);
        RemoveOldCopy(memory);
        foreach (var folder in (Func<string>[])[() => Directory.CreateTempSubdirectory(TempPrefix).FullName,
                     () => Directory.CreateDirectory(Path.Combine(UpdatePaths.UpdatesFolder(dataRoot), "helper")).FullName])
        {
            var copy = Path.Combine(folder(), Path.GetFileName(helper));
            CopyContent(helper, copy);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(copy, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            memory.Update(m => m.HelperFolder = Path.GetDirectoryName(copy));
            if (probe(copy) && start(copy, [verb, statePath])) return;
        }
        throw new UpdateInstallException("The update helper could not be started.");
    }

    /// <summary>
    /// Only what is in the file. On a Mac an app from the web keeps its quarantine mark, and a copy that keeps it too would be
    /// a downloaded program on its own, which macOS stops or asks about.
    /// </summary>
    internal static void CopyContent(string from, string to)
    {
        File.Delete(to);   // never written over: macOS ends a program whose signed file changes
        using var source = new FileStream(from, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var copy = new FileStream(to, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        source.CopyTo(copy);
    }

    private const string TempPrefix = "cuebot-update-run-";

    /// <summary>The copy the last update ran from: exactly that folder, when it holds nothing but the helper.</summary>
    private static void RemoveOldCopy(UpdaterMemoryStore memory)
    {
        if (memory.Value.HelperFolder is not { Length: > 0 } dir || Path.GetFileName(dir)?.StartsWith(TempPrefix, StringComparison.Ordinal) != true
            || new DirectoryInfo(dir).LinkTarget is not null) return;
        try
        {
            if (!Directory.Exists(dir)) return;
            File.Delete(Path.Combine(dir, UpdatePaths.HelperFileName));
            Directory.Delete(dir);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // in use, or not ours
    }

    /// <summary><c>cuebot-update --version</c> works.</summary>
    public static bool Probe(string file)
    {
        try
        {
            var info = StartInfo(file, ["--version"]);
            info.RedirectStandardOutput = info.RedirectStandardError = true;   // Cuebot's own output stays its own
            using var process = Process.Start(info);
            if (process is null) return false;
            if (process.WaitForExit(TimeSpan.FromSeconds(20))) return process.ExitCode == 0;
            process.Kill();
            return false;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            return false;
        }
    }

    public static bool Start(string file, IReadOnlyList<string> args)
    {
        try
        {
            using var process = Process.Start(StartInfo(file, args));
            return process is not null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    private static ProcessStartInfo StartInfo(string file, IReadOnlyList<string> args)
    {
        // Its own folder as the working directory: the program folder must not be anyone's current folder during the swap.
        var info = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(file)! };
        foreach (var a in args) info.ArgumentList.Add(a);
        // The X11 fallback and a profile switch are about this run, not about the version that comes next.
        foreach (var name in (string[])[Platform.LinuxBackend.FallbackMarker, Program.SwitchMarker]) info.Environment.Remove(name);
        // An AppImage's own variables point into a mount that is about to go away.
        if (Environment.GetEnvironmentVariable("APPIMAGE") is not null)
        {
            var mount = Environment.GetEnvironmentVariable("APPDIR");
            foreach (var name in (string[])["APPDIR", "APPIMAGE", "ARGV0", "OWD"]) info.Environment.Remove(name);
            if (!string.IsNullOrEmpty(mount) && Environment.GetEnvironmentVariable("LD_LIBRARY_PATH") is { } libraries)
            {
                var kept = string.Join(':', libraries.Split(':').Where(l => l.Length > 0 && !l.StartsWith(mount, StringComparison.Ordinal)));
                if (kept.Length == 0) info.Environment.Remove("LD_LIBRARY_PATH");   // an empty entry means the current folder
                else info.Environment["LD_LIBRARY_PATH"] = kept;
            }
        }
        return info;
    }

    public static long? FreeBytes(string folder)
    {
        try { return new DriveInfo(Path.GetFullPath(folder)).AvailableFreeSpace; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}
