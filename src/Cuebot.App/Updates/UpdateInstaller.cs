using System.Diagnostics;
using Cuebot.App.Diagnostics;
using Cuebot.App.Shell;
using Cuebot.Update.Core;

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

    /// <summary>Makes the pinned backup and returns its path.</summary>
    public required Func<string> CreateBackup { get; init; }

    /// <summary>Bytes a backup may need.</summary>
    public Func<long> BackupEstimate { get; init; } = () => 0;

    /// <summary>The arguments this Cuebot was started with.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>Starts the helper; returns false when the system refused to run it from there.</summary>
    public Func<string, IReadOnlyList<string>, bool> StartHelper { get; init; } = UpdateHelper.Start;

    public Func<string, long?> FreeBytes { get; init; } = UpdateHelper.FreeBytes;
    public Func<DateTimeOffset> Clock { get; init; } = () => DateTimeOffset.UtcNow;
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

    public string StatePath => UpdateState.PathIn(options.DataRoot);

    private string StagingRoot => Path.Combine(options.DataRoot, UpdateState.FolderName, "staging");

    public string StagingFolder(SemVersion version) => Path.Combine(StagingRoot, $"v{version}");

    /// <summary>Downloads and checks the update and, where Cuebot may replace itself, unpacks it next to the program.</summary>
    /// <exception cref="UpdateTrustException">Something was not what Cuebot signed.</exception>
    /// <exception cref="UpdateInstallException">No space, or the package could not be unpacked.</exception>
    public async Task<PreparedUpdate> PrepareAsync(UpdateOffer offer, Action<long, long>? progress, CancellationToken ct)
    {
        if (offer.Asset is not { } asset) throw new UpdateInstallException("This kind of install is updated by its package manager.");
        var (target, reason) = InstallTarget.Resolve(options.Install);
        var staging = StagingFolder(offer.Version);
        RequireSpace(StagingRoot, asset.Size + options.BackupEstimate(), target is null ? null : Path.GetDirectoryName(target.Target),
            target is null ? 0 : target.Kind == UpdateKinds.AppImage ? asset.Size : asset.Size * UnpackFactor);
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
        try
        {
            await UnpackAsync(file, target, ct).ConfigureAwait(false);
            await options.Publisher.CheckAsync(target.Staged, target, ct).ConfigureAwait(false);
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
        if (target.Kind == UpdateKinds.Folder)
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
        var previous = target.Previous;
        if (Exists(previous))
        {
            // Only the version before the last healthy update. A new name when something still holds it open.
            Delete(previous);
            if (Exists(previous)) previous = $"{previous}-{options.CurrentVersion}-{Guid.NewGuid():N}";
        }
        var state = new UpdateState
        {
            State = UpdateStates.Staged,
            Kind = target.Kind,
            From = options.CurrentVersion.ToString(),
            To = prepared.Offer.Version.ToString(),
            Target = target.Target,
            Staged = target.Staged,
            Previous = previous,
            Failed = target.FailedFor(prepared.Offer.Version.ToString()),
            Launch = new UpdateLaunch { File = target.LaunchFile, Args = UpdateHelper.LaunchArguments(options.Arguments) },
            Backup = backup,
        };
        Delete(state.Failed);
        Launch(state, "apply", target.Helper);
        return true;
    }

    /// <summary>Why going back is not possible now; null when it is.</summary>
    public UpdateState? GoBackState()
    {
        if (UpdateState.Load(StatePath) is not { State: UpdateStates.Healthy } state) return null;
        if (state.To != options.CurrentVersion.ToString() || !Exists(state.Previous)) return null;
        return state;
    }

    /// <summary>Whether the backup from before the update is still there.</summary>
    public static bool HasBackup(UpdateState state) => !string.IsNullOrEmpty(state.Backup) && File.Exists(state.Backup);

    /// <summary>Starts the helper that puts the previous version back. The caller quits right after.</summary>
    public void BeginGoBack(bool restoreData)
    {
        var state = GoBackState() ?? throw new UpdateInstallException("The previous version is not there any more.");
        if (restoreData && !HasBackup(state)) throw new UpdateInstallException("The backup from before the update is not there any more.");
        if (!restoreData) state.Backup = null;
        Launch(state, "rollback", Path.Combine(options.Install.BaseDirectory, InstallTarget.HelperName));
    }

    private void Launch(UpdateState state, string verb, string helper)
    {
        var before = File.Exists(StatePath) ? File.ReadAllBytes(StatePath) : null;
        UpdateHelper.WaitForThisProcess(state);
        state.Save(StatePath, options.Clock());
        try
        {
            UpdateHelper.Launch(helper, verb, StatePath, options.DataRoot, options.StartHelper);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdateInstallException)
        {
            if (before is null) File.Delete(StatePath);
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
    public static string[] LaunchArguments(IReadOnlyList<string> args) =>
        StartupOptions.WithoutValues(args, [AfterUpdateSwitch, RolledBackSwitch])
            .Where(a => !a.Equals("--reset-window", StringComparison.OrdinalIgnoreCase) && !a.Equals("--minimized", StringComparison.OrdinalIgnoreCase)).ToArray();

    public static void WaitForThisProcess(UpdateState state)
    {
        using var self = Process.GetCurrentProcess();
        state.WaitPid = self.Id;
        state.WaitPidStart = new DateTimeOffset(self.StartTime.ToUniversalTime(), TimeSpan.Zero);
    }

    /// <summary>
    /// Copies the helper out of the program folder, so it never locks what it replaces, and starts the copy. A temp folder
    /// that forbids running programs is replaced by one in the data folder.
    /// </summary>
    public static void Launch(string helper, string verb, string statePath, string dataRoot, Func<string, IReadOnlyList<string>, bool> start)
    {
        if (!File.Exists(helper)) throw new UpdateInstallException("This Cuebot has no update helper.");
        foreach (var folder in (Func<string>[])[() => Directory.CreateTempSubdirectory("cuebot-update-").FullName,
                     () => Directory.CreateDirectory(Path.Combine(dataRoot, UpdateState.FolderName, "helper")).FullName])
        {
            var copy = Path.Combine(folder(), Path.GetFileName(helper));
            File.Copy(helper, copy, overwrite: true);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(copy, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            if (start(copy, [verb, statePath])) return;
        }
        throw new UpdateInstallException("The update helper could not be started.");
    }

    public static bool Start(string file, IReadOnlyList<string> args)
    {
        // Its own folder as the working directory: the program folder must not be anyone's current folder during the swap.
        var info = new ProcessStartInfo(file) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(file)! };
        foreach (var a in args) info.ArgumentList.Add(a);
        // An AppImage's own variables point into a mount that is about to go away.
        if (Environment.GetEnvironmentVariable("APPIMAGE") is not null)
        {
            var mount = Environment.GetEnvironmentVariable("APPDIR");
            foreach (var name in (string[])["APPDIR", "APPIMAGE", "ARGV0", "OWD"]) info.Environment.Remove(name);
            if (!string.IsNullOrEmpty(mount) && Environment.GetEnvironmentVariable("LD_LIBRARY_PATH") is { } libraries)
                info.Environment["LD_LIBRARY_PATH"] = string.Join(':', libraries.Split(':').Where(l => !l.StartsWith(mount, StringComparison.Ordinal)));
        }
        try
        {
            using var process = Process.Start(info);
            return process is not null;
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }

    public static long? FreeBytes(string folder)
    {
        try { return new DriveInfo(Path.GetFullPath(folder)).AvailableFreeSpace; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }
}
