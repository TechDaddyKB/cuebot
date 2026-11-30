using System.Globalization;
using System.IO.Compression;
using Cuebot.Core;
using Cuebot.Core.Storage;
using Cuebot.Speech;

namespace Cuebot.App.Shell;

public sealed record BackupInfo(string Path, DateTime Created, string Reason, long Size)
{
    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>Made before an update: kept until the updater no longer needs it, whatever "keep the newest" says.</summary>
    public bool IsPinned => Reason == BackupService.BeforeUpdateReason || Reason.StartsWith(BackupService.BeforeUpdateReason + "-", StringComparison.Ordinal);
}

/// <summary>
/// Zips the data folder into <c>backups/</c> as <c>cuebot-yyyyMMdd-HHmmss-reason[-vVersion].zip</c>, keeping the
/// newest N. Logs, the managed Python runtime, the backups themselves and transient files are left out. Every streamer
/// profile is in the same zip (the data folder holds them under <c>profiles/</c>).
/// A restore never touches live files: it is scheduled (<see cref="ScheduleRestore"/>) and applied at the next
/// start, before any store is open (<see cref="ApplyPendingRestore"/>), after a safety backup of the current data.
/// </summary>
public sealed class BackupService
{
    public const string FolderName = "backups";
    public const string PendingRestoreFile = "restore.pending";

    /// <summary>Subfolder of <see cref="Folder"/> for backups downloaded from Google Drive (never listed or pruned).</summary>
    public const string DownloadsFolderName = "downloads";

    /// <summary>The reason of the backup made before an update: pinned, so <see cref="Prune"/> never deletes it.</summary>
    public const string BeforeUpdateReason = "before-update";

    /// <summary>The updater's folder in the data folder (<see cref="Cuebot.Update.UpdatePaths.UpdatesFolder"/>).</summary>
    public const string UpdatesFolder = "updates";
    private const string Prefix = "cuebot-";
    private const string StampFormat = "yyyyMMdd-HHmmss";

    /// <summary>
    /// Top-level folders never included in (or replaced by) a backup: logs, the backups themselves and everything
    /// Cuebot downloads again when needed (Python, the voice engine, Piper's program, speech-recognition models,
    /// caches) and the updater's own files. Piper voices alone made one backup 420 MB (2026-11-14). The voice library is in backups except the
    /// voices Cuebot can download again (<see cref="IsRedownloadableVoice"/>): imported voices may exist nowhere else.
    /// </summary>
    public static readonly IReadOnlySet<string> ExcludedFolders =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "logs", "python", "piper", "voice-engine", "models", "cache", UpdatesFolder, FolderName };

    /// <summary>The voice library's folder in the data folder.</summary>
    public const string VoicesFolder = "voices";

    /// <summary>
    /// A voice folder a backup leaves out, and a restore leaves alone: one downloaded from Piper's catalog
    /// (<see cref="VoiceLibrary.DownloadedMarker"/>), or one of Cuebot's own unfinished imports (".import-...").
    /// </summary>
    internal static bool IsRedownloadableVoice(string voiceFolder) =>
        Path.GetFileName(voiceFolder).StartsWith('.') || File.Exists(Path.Combine(voiceFolder, VoiceLibrary.DownloadedMarker));

    /// <summary>
    /// Top-level files never included in (or replaced by) a backup. The secret store stays on this computer: a backup
    /// (and its copy on Google Drive) holds no sign-ins or keys, and restoring one here keeps the current ones.
    /// </summary>
    public static readonly IReadOnlySet<string> ExcludedFiles =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            PendingRestoreFile, SingleInstance.LockFileName, SingleInstance.SocketFileName, SecretStore.FileName, FileKeyProtector.FileName,
        };

    private readonly object _gate = new();
    private readonly Func<DateTime> _clock;

    public BackupService(AppPaths paths, Func<int> keep, Func<DateTime>? clock = null)
    {
        Root = paths.Shared;
        Folder = Path.Combine(Root, FolderName);
        Keep = keep;
        _clock = clock ?? (() => DateTime.Now);
    }

    public string Root { get; }

    public string Folder { get; }

    public Func<int> Keep { get; }

    /// <summary>Where backups downloaded for a restore go; outside the list, so pruning and uploads ignore them.</summary>
    public string DownloadsFolder => Path.Combine(Folder, DownloadsFolderName);

    public static string Version => Cuebot.Core.AppVersion.Current;

    public event Action? Changed;

    /// <summary>Raised (on the creating thread) after a backup zip was written, e.g. to upload it.</summary>
    public event Action<BackupInfo>? Created;

    /// <summary>The pending restore's zip, if one is scheduled.</summary>
    public string? PendingRestore
    {
        get
        {
            var marker = Path.Combine(Root, PendingRestoreFile);
            return File.Exists(marker) ? File.ReadAllText(marker).Trim() : null;
        }
    }

    public IReadOnlyList<BackupInfo> List()
    {
        if (!Directory.Exists(Folder)) return [];
        return Directory.EnumerateFiles(Folder, Prefix + "*.zip")
            .Select(Describe)
            .OrderByDescending(b => b.Created)
            .ThenByDescending(b => File.GetLastWriteTimeUtc(b.Path))
            .ToArray();
    }

    /// <summary>Zips the data folder now and prunes old backups. <paramref name="reason"/> becomes part of the name.</summary>
    public BackupInfo Create(string reason) => Create(reason, prune: true);

    private BackupInfo Create(string reason, bool prune)
    {
        BackupInfo info;
        lock (_gate)
        {
            Directory.CreateDirectory(Folder);
            var safeReason = new string(reason.Select(c => char.IsAsciiLetterOrDigit(c) || c == '-' ? char.ToLowerInvariant(c) : '_').ToArray());
            var baseName = $"{Prefix}{_clock().ToString(StampFormat, CultureInfo.InvariantCulture)}-{safeReason}-v{Version}";
            var path = Path.Combine(Folder, baseName + ".zip");
            for (var n = 2; File.Exists(path); n++) path = Path.Combine(Folder, $"{baseName}-{n}.zip");

            var temp = path + ".tmp";
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                foreach (var file in DataFiles())
                {
                    var entryName = Path.GetRelativePath(Root, file).Replace('\\', '/');
                    try
                    {
                        // Open with sharing so files that are being written (logs of other tools, stores) never block a backup.
                        using var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                        var entry = zip.CreateEntry(entryName, CompressionLevel.Optimal);
                        entry.LastWriteTime = File.GetLastWriteTime(file);
                        using var target = entry.Open();
                        source.CopyTo(target);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        // A file that vanished or is locked is skipped rather than failing the whole backup.
                    }
                }
            }
            File.Move(temp, path);
            info = Describe(path);
            if (prune) Prune();
        }
        Changed?.Invoke();
        Created?.Invoke(info);
        return info;
    }

    /// <summary>The data folder holds something worth backing up (a fresh folder does not).</summary>
    public bool HasData => DataFiles().Any();

    /// <summary>Deletes the oldest backups beyond the configured count; pinned ones are neither counted nor deleted.</summary>
    public void Prune()
    {
        var keep = Math.Max(1, Keep());
        var pending = PendingRestore;
        foreach (var old in List().Where(b => !b.IsPinned).Skip(keep))
        {
            if (pending is not null && string.Equals(Path.GetFullPath(old.Path), pending, StringComparison.OrdinalIgnoreCase)) continue;
            try { File.Delete(old.Path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Keeps the newest <paramref name="keep"/> pinned backups (the updater calls this once an update has proved itself).</summary>
    public void PrunePinned(int keep)
    {
        var pending = PendingRestore;
        foreach (var old in List().Where(b => b.IsPinned).Skip(Math.Max(1, keep)))
        {
            if (pending is not null && string.Equals(Path.GetFullPath(old.Path), pending, StringComparison.OrdinalIgnoreCase)) continue;
            try { File.Delete(old.Path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        Changed?.Invoke();
    }

    /// <summary>The size of what the next backup zips, at most.</summary>
    public long EstimateSize()
    {
        long total = 0;
        foreach (var file in DataFiles())
        {
            try { total += new FileInfo(file).Length; }
            catch (IOException) { }
        }
        return total;
    }

    /// <summary>Marks <paramref name="zip"/> to be restored at the next start.</summary>
    public void ScheduleRestore(string zip)
    {
        if (!File.Exists(zip)) throw new FileNotFoundException("Backup not found", zip);
        using (ZipFile.OpenRead(zip)) { }   // fail now, not at the next start, when the file is not a zip
        File.WriteAllText(Path.Combine(Root, PendingRestoreFile), Path.GetFullPath(zip));
        Changed?.Invoke();
    }

    public void CancelRestore()
    {
        File.Delete(Path.Combine(Root, PendingRestoreFile));
        Changed?.Invoke();
    }

    /// <summary>
    /// Applies a scheduled restore. Call before any store is opened. Returns the safety backup made of the
    /// replaced data, or null when nothing was pending.
    /// </summary>
    public BackupInfo? ApplyPendingRestore()
    {
        var zip = PendingRestore;
        if (zip is null) return null;
        File.Delete(Path.Combine(Root, PendingRestoreFile));
        if (!File.Exists(zip)) throw new FileNotFoundException("The backup scheduled for restore no longer exists", zip);
        // Pruned only after the restore: the safety backup must not push the backup being restored out of the list.
        var safety = Create("pre-restore", prune: false);
        RestoreNow(zip);
        Prune();
        if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(zip)), Path.GetFullPath(DownloadsFolder), StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(zip); }   // a downloaded copy has served its purpose; Drive keeps the original
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return safety;
    }

    /// <summary>Replaces the data folder's contents (except excluded folders) with the backup's. No safety copy.</summary>
    public void RestoreNow(string zip)
    {
        lock (_gate)
        {
            using var archive = ZipFile.OpenRead(zip);
            var rootFull = Path.GetFullPath(Root) + Path.DirectorySeparatorChar;
            // Validate every entry before deleting anything.
            var entries = archive.Entries.Where(e => !string.IsNullOrEmpty(e.Name)).ToArray();
            foreach (var entry in entries)
            {
                var target = Path.GetFullPath(Path.Combine(Root, entry.FullName));
                if (!target.StartsWith(rootFull, StringComparison.Ordinal))
                    throw new InvalidDataException($"Backup entry {entry.FullName} points outside the data folder");
            }

            // Files only: the sign-ins of every profile (secret files at any depth) stay where they are.
            foreach (var file in DataFiles().ToArray()) File.Delete(file);
            foreach (var dir in Directory.EnumerateDirectories(Root).Where(d => !ExcludedFolders.Contains(Path.GetFileName(d))))
                DeleteEmptyFolders(dir);

            foreach (var entry in entries)
            {
                var top = entry.FullName.Split('/', 2)[0];
                if (ExcludedFolders.Contains(top) && entry.FullName.Contains('/')) continue;
                if (ExcludedFiles.Contains(entry.FullName) || IsSecretFile(entry.Name)) continue;
                var target = Path.GetFullPath(Path.Combine(Root, entry.FullName));
                if (!target.StartsWith(rootFull, StringComparison.Ordinal))
                    throw new InvalidDataException($"Backup entry {entry.FullName} points outside the data folder");
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                entry.ExtractToFile(target, overwrite: true);
            }
        }
        Changed?.Invoke();
    }

    /// <summary>Every file that belongs in a backup.</summary>
    private IEnumerable<string> DataFiles()
    {
        foreach (var file in Directory.EnumerateFiles(Root))
        {
            var name = Path.GetFileName(file);
            if (ExcludedFiles.Contains(name) || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith(SecretStore.FileName + ".", StringComparison.OrdinalIgnoreCase)) continue;
            yield return file;
        }
        foreach (var dir in Directory.EnumerateDirectories(Root))
        {
            if (ExcludedFolders.Contains(Path.GetFileName(dir))) continue;
            var voices = string.Equals(Path.GetFileName(dir), VoicesFolder, StringComparison.OrdinalIgnoreCase);
            foreach (var file in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
            {
                if (voices && Path.GetRelativePath(dir, file).Split(Path.DirectorySeparatorChar) is { Length: > 1 } parts
                    && IsRedownloadableVoice(Path.Combine(dir, parts[0]))) continue;
                if (!file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) && !IsSecretFile(Path.GetFileName(file))) yield return file;
            }
        }
    }

    /// <summary>A profile's secret store or key (or a kept unreadable store): never in a backup, never replaced by one.</summary>
    private static bool IsSecretFile(string name) =>
        name.Equals(SecretStore.FileName, StringComparison.OrdinalIgnoreCase)
        || name.Equals(FileKeyProtector.FileName, StringComparison.OrdinalIgnoreCase)
        || name.StartsWith(SecretStore.FileName + ".", StringComparison.OrdinalIgnoreCase);

    /// <summary>Removes the folders under <paramref name="dir"/> (and it) that hold no files any more.</summary>
    private static void DeleteEmptyFolders(string dir)
    {
        foreach (var child in Directory.EnumerateDirectories(dir)) DeleteEmptyFolders(child);
        if (!Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
    }

    private static BackupInfo Describe(string path)
    {
        var created = File.GetLastWriteTime(path);
        var reason = "";
        if (TryParseName(Path.GetFileName(path), out var stamp, out var parsedReason))
        {
            created = stamp;
            reason = parsedReason;
        }
        return new BackupInfo(path, created, reason, new FileInfo(path).Length);
    }

    /// <summary>Reads the time and reason out of a backup file name (<c>cuebot-yyyyMMdd-HHmmss-reason-vX.Y.Z.zip</c>).</summary>
    public static bool TryParseName(string fileName, out DateTime created, out string reason)
    {
        created = default;
        reason = "";
        if (!fileName.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase) || !fileName.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            return false;
        var name = fileName[..^4];
        if (name.Length <= Prefix.Length + StampFormat.Length
            || !DateTime.TryParseExact(name.AsSpan(Prefix.Length, StampFormat.Length), StampFormat, CultureInfo.InvariantCulture,
                DateTimeStyles.None, out created))
            return false;
        var rest = name[(Prefix.Length + StampFormat.Length)..].TrimStart('-');
        var v = rest.IndexOf("-v", StringComparison.Ordinal);
        reason = v >= 0 ? rest[..v] : rest;
        return true;
    }
}
