using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using Cuebot.Core;
using Cuebot.Core.Points;
using Cuebot.Core.Storage;
using Cuebot.Speech;

namespace Cuebot.App.Shell;

/// <summary>A restore that did not work; the data from before it is untouched. Kept until dismissed or another is scheduled.</summary>
public sealed record RestoreFailure(string Zip, string Message, DateTime When);

public sealed record BackupInfo(string Path, DateTime Created, string Reason, long Size)
{
    public string Name => System.IO.Path.GetFileName(Path);

    /// <summary>Made before an update: kept until the updater no longer needs it, whatever "keep the newest" says.</summary>
    public bool IsPinned => IsBeforeUpdate || Reason == BackupService.UndoneUpdateReason;

    internal bool IsBeforeUpdate => Reason == BackupService.BeforeUpdateReason || Reason.StartsWith(BackupService.BeforeUpdateReason + "-", StringComparison.Ordinal);
}

/// <summary>
/// Zips the data folder into <c>backups/</c> as <c>cuebot-yyyyMMdd-HHmmss-reason[-vVersion].zip</c>, keeping the
/// newest N. Logs, the managed Python runtime, the backups themselves and transient files are left out. Every streamer
/// profile is in the same zip (the data folder holds them under <c>profiles/</c>).
/// A restore never touches live files: it is scheduled (<see cref="ScheduleRestore"/>) and applied at the next
/// start, before any store is open (<see cref="ApplyPendingRestore"/>), after a safety backup of the current data. The
/// data is then all old or all new, whatever happens on the way (<see cref="StagedRestore"/>).
/// </summary>
public sealed class BackupService
{
    public const string FolderName = "backups";
    public const string PendingRestoreFile = "restore.pending";

    /// <summary>What a failed restore leaves instead of <see cref="PendingRestoreFile"/>, so it is told and not tried for ever.</summary>
    public const string FailedRestoreFile = "restore.failed";

    /// <summary>How often the pending restore was started; beside the marker, which older versions read as a plain path.</summary>
    private const string AttemptFile = "restore.attempt";

    /// <summary>A restore cut off this often (Cuebot or the computer stopped in the middle) is given up.</summary>
    internal const int MaxAttempts = 2;

    /// <summary>Subfolder of <see cref="Folder"/> for backups downloaded from Google Drive (never listed or pruned).</summary>
    public const string DownloadsFolderName = "downloads";

    /// <summary>The reason of the backup made before an update: pinned, so <see cref="Prune"/> never deletes it.</summary>
    public const string BeforeUpdateReason = "before-update";

    /// <summary>The reason of the backup of what a newer version had written, made when its update was undone: pinned as well.</summary>
    public const string UndoneUpdateReason = "undone-update";

    /// <summary>The reason of the backup before everything from another bot came in. The newest <see cref="KeepBeforeMove"/> stay, whatever "keep the newest" says.</summary>
    public const string BeforeMoveReason = "before-move";
    private const int KeepBeforeMove = 2;

    /// <summary>In a zip's comment: the files that were there but could not be read, so a restore leaves them alone.</summary>
    private const string SkippedComment = "cuebot-skipped:";

    /// <summary>The updater's folder in the data folder (<see cref="Cuebot.Update.UpdatePaths.UpdatesFolder"/>).</summary>
    public const string UpdatesFolder = "updates";
    private const string Prefix = "cuebot-";
    private const string StampFormat = "yyyyMMdd-HHmmss";

    /// <summary>
    /// Top-level folders never included in (or replaced by) a backup: logs, the backups themselves and everything
    /// Cuebot downloads again when needed (Python, the voice engine, VoxCPM2, Piper's program, speech-recognition models,
    /// caches) and the updater's own files. Piper voices alone made one backup 420 MB (2026-11-14). The voice library is in backups except the
    /// voices Cuebot can download again (<see cref="IsRedownloadableVoice"/>): imported voices may exist nowhere else.
    /// </summary>
    public static readonly IReadOnlySet<string> ExcludedFolders =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "logs", "python", "piper", "voice-engine", VoxCpm2Runtime.FolderName, "models", "cache", UpdatesFolder, FolderName, StagedRestore.WorkFolderName };

    /// <summary>The voice library's folder in the data folder.</summary>
    public const string VoicesFolder = "voices";

    /// <summary>
    /// A voice folder a backup leaves out, and a restore leaves alone: one Cuebot downloaded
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
            PendingRestoreFile, FailedRestoreFile, AttemptFile, SingleInstance.LockFileName, SingleInstance.SocketFileName, SecretStore.FileName, FileKeyProtector.FileName,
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
    public BackupInfo Create(string reason) => Create(reason, prune: true, complete: false);

    /// <summary>
    /// Like <see cref="Create(string)"/>, but fails (leaving no backup) when a single file cannot be read whole: for a backup
    /// that may be put back over data nobody has looked at.
    /// </summary>
    /// <exception cref="IOException">A file could not be read, or changed while it was.</exception>
    public BackupInfo CreateComplete(string reason) => Create(reason, prune: true, complete: true);

    /// <summary>Like <see cref="Create(string)"/>, but fails when this file of the open profile is not in it: for data about to be deleted.</summary>
    /// <exception cref="IOException">The file could not be read. The backup of everything else stays.</exception>
    public BackupInfo CreateWith(string reason, string file, AppPaths profile)
    {
        var info = CreateComplete(reason);
        var entry = Path.GetRelativePath(Root, profile.File(file)).Replace('\\', '/');
        using var zip = ZipFile.OpenRead(info.Path);
        return zip.GetEntry(entry) is null ? throw new IOException($"{file} could not be put in the backup {info.Name}") : info;
    }

    private BackupInfo Create(string reason, bool prune, bool complete = false)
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
            try
            {
                using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
                {
                    var skipped = new List<string>();
                    foreach (var file in DataFiles())
                        if (!ClearOnRestore(file) && !AddFile(zip, file, complete)) skipped.Add(Relative(file));
                    if (skipped.Count > 0)
                    {
                        var comment = SkippedComment + JsonSerializer.Serialize(skipped);
                        if (System.Text.Encoding.UTF8.GetByteCount(comment) > ushort.MaxValue) throw new IOException($"{skipped.Count} files could not be read");
                        zip.Comment = comment;
                    }
                }
                File.Move(temp, path);
            }
            catch
            {
                try { File.Delete(temp); }   // half a backup is worse than none
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
                throw;
            }
            info = Describe(path);
            if (prune) Prune();
        }
        Changed?.Invoke();
        Created?.Invoke(info);
        return info;
    }

    /// <summary>
    /// A file that vanished or is locked is skipped rather than failing the whole backup; one that stops being readable
    /// half-way, or a full disk, fails it, so a backup never holds part of a file.
    /// </summary>
    /// <returns>False when the file is there but was skipped.</returns>
    private bool AddFile(ZipArchive zip, string file, bool complete)
    {
        var buffer = new byte[81920];
        FileStream? source = null;
        int read;
        try
        {
            // Open with sharing so files that are being written (logs of other tools, stores) never block a backup.
            source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            read = source.Read(buffer);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return true;   // gone since the list was made: nothing to keep
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            source?.Dispose();
            // SQLite rebuilds its shared-memory file, and Windows does not let it be read while the database is open.
            if (complete && !file.EndsWith("-shm", StringComparison.OrdinalIgnoreCase)) throw new IOException($"{Relative(file)} could not be read: {ex.Message}", ex);
            return false;
        }
        using (source)
        {
            if (Path.GetFileName(file).Equals("import-viewers.json", StringComparison.OrdinalIgnoreCase))
            {
                // The waiting list and starting balances belong to this backup. The history of
                // individual claims is part of Undo and can contain old, private notes.
                source.Position = 0;
                try
                {
                    using var state = JsonDocument.Parse(source);
                    if (state.RootElement.ValueKind != JsonValueKind.Object) throw new JsonException();
                    var saved = zip.CreateEntry(Relative(file), CompressionLevel.Optimal);
                    saved.LastWriteTime = ZipTime(file);
                    using var output = saved.Open();
                    using var writer = new Utf8JsonWriter(output);
                    writer.WriteStartObject();
                    foreach (var property in state.RootElement.EnumerateObject())
                        if (!property.Name.Equals("given", StringComparison.OrdinalIgnoreCase) && !property.Name.Equals("undo", StringComparison.OrdinalIgnoreCase))
                            property.WriteTo(writer);
                    writer.WriteEndObject();
                    return true;
                }
                catch (JsonException)
                {
                    if (complete) throw new IOException($"{Relative(file)} could not be read.");
                    return false;
                }
            }
            var length = source.Length;
            long total = read;
            var entry = zip.CreateEntry(Path.GetRelativePath(Root, file).Replace('\\', '/'), CompressionLevel.Optimal);
            entry.LastWriteTime = ZipTime(file);
            using var target = entry.Open();
            if (Path.GetFileName(file) == Cuebot.Core.Variables.UserVariables.FileName &&
                Cuebot.Core.Variables.UserVariables.CopyWithoutBets(source, target)) return true;
            for (; read > 0; read = source.Read(buffer))
            {
                target.Write(buffer, 0, read);
                total += read;
            }
            if (complete && total < length) throw new IOException($"{Relative(file)} changed while it was read");
        }
        return true;
    }

    /// <summary>The oldest and newest times a zip can hold.</summary>
    private static readonly DateTime ZipEpoch = new(1980, 1, 1), ZipEnd = new(2107, 12, 31, 23, 59, 58);

    /// <summary>When the file was last changed, as close as a zip can say. A file deleted meanwhile "is" from 1601.</summary>
    private static DateTimeOffset ZipTime(string file)
    {
        DateTime time;
        try { time = File.GetLastWriteTime(file); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { time = ZipEpoch; }   // only for show
        time = time < ZipEpoch ? ZipEpoch : time > ZipEnd ? ZipEnd : time;
        return new DateTimeOffset(DateTime.SpecifyKind(time, DateTimeKind.Unspecified), TimeSpan.Zero);   // a zip holds local time, without a zone
    }

    /// <summary>The data folder holds something worth backing up (a fresh folder does not).</summary>
    public bool HasData => DataFiles().Any();

    /// <summary>Deletes the oldest backups beyond the configured count; pinned ones are neither counted nor deleted.</summary>
    public void Prune()
    {
        var keep = Math.Max(1, Keep());
        var pending = PendingRestore;
        var all = List();
        // A few starts must not push out the only way back to how it was before a move.
        var moves = all.Where(b => b.Reason == BeforeMoveReason).Take(KeepBeforeMove).ToHashSet();
        foreach (var old in all.Where(b => !b.IsPinned).Skip(keep).Where(b => !moves.Contains(b) && !MustKeep(b, pending)))
        {
            try { File.Delete(old.Path); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>Backups pruning leaves alone, however old (the one about to be restored).</summary>
    private static bool MustKeep(BackupInfo backup, string? pendingRestore) =>
        pendingRestore is not null && string.Equals(Path.GetFullPath(backup.Path), pendingRestore, StringComparison.OrdinalIgnoreCase);

    /// <summary>Keeps the newest <paramref name="keep"/> pinned backups (the updater calls this once an update has proved itself).</summary>
    public void PrunePinned(int keep)
    {
        var pending = PendingRestore;
        var pinned = List().Where(b => b.IsPinned).ToArray();
        // Each kind on its own: backups of undone updates do not push out the ones to go back with.
        foreach (var old in pinned.Where(b => b.IsBeforeUpdate).Skip(Math.Max(1, keep)).Concat(pinned.Where(b => !b.IsBeforeUpdate).Skip(Math.Max(1, keep))).Where(b => !MustKeep(b, pending)))
        {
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
        File.Delete(Path.Combine(Root, FailedRestoreFile));
        File.Delete(Path.Combine(Root, AttemptFile));
        File.WriteAllText(Path.Combine(Root, PendingRestoreFile), Path.GetFullPath(zip));
        Changed?.Invoke();
    }

    public void CancelRestore()
    {
        File.Delete(Path.Combine(Root, PendingRestoreFile));
        File.Delete(Path.Combine(Root, AttemptFile));
        Changed?.Invoke();
    }

    /// <summary>The last restore that failed, until it is dismissed or another restore is scheduled.</summary>
    public RestoreFailure? FailedRestore
    {
        get
        {
            var path = Path.Combine(Root, FailedRestoreFile);
            string text;
            try
            {
                if (!File.Exists(path)) return null;
                text = File.ReadAllText(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return null;
            }
            try
            {
                if (JsonSerializer.Deserialize<RestoreFailure>(text, Json.Options) is { Zip: not null, Message: not null } failure) return failure;
            }
            catch (JsonException) { }
            // Only the marker could be renamed (a full disk): it holds the backup's path.
            return new RestoreFailure(text.Trim(), "The backup could not be restored.", File.GetLastWriteTime(path));
        }
    }

    public void DismissFailedRestore()
    {
        File.Delete(Path.Combine(Root, FailedRestoreFile));
        Changed?.Invoke();
    }

    /// <summary>
    /// Finishes or undoes a restore that was cut off, so the data folder is all old or all new. Call before any data is
    /// read, also by a start with nothing pending. Throws <see cref="RestoreRecoveryException"/> when that is not
    /// possible; the data folder must not be opened then.
    /// </summary>
    public RestoreRecovery RecoverInterruptedRestore()
    {
        lock (_gate) return Staged().Recover(ClearPending);
    }

    /// <summary>
    /// Applies a scheduled restore. Call before any store is opened. Returns the safety backup made of the
    /// replaced data, or null when nothing was pending. <paramref name="afterSwap"/> runs on the restored data before it
    /// is final. When it fails, the data is as it was, the restore is no longer pending but told as
    /// <see cref="FailedRestore"/>, and the reason is thrown.
    /// </summary>
    public BackupInfo? ApplyPendingRestore(Action? afterSwap = null)
    {
        RecoverInterruptedRestore();
        var zip = PendingRestore;
        if (zip is null) return null;
        BackupInfo safety;
        try
        {
            CountAttempt();
            if (!File.Exists(zip)) throw new FileNotFoundException("The backup scheduled for restore no longer exists", zip);
            lock (_gate)
            {
                var staged = Staged();
                var extracted = staged.Extract(zip, IsRestored);
                // Pruned only after the restore: the safety backup must not push the backup being restored out of the list.
                safety = Create(Describe(zip).IsBeforeUpdate ? UndoneUpdateReason : "pre-restore", prune: false);
                staged.Swap(extracted, Replaced(zip, extracted), afterSwap, ClearPending);
            }
        }
        catch (Exception ex) when (StagedRestore.IsFailure(ex))
        {
            Staged().Discard();   // also makes room again on a full disk
            RecordFailure(zip, ex);
            throw;
        }
        Changed?.Invoke();
        Prune();
        if (string.Equals(Path.GetDirectoryName(Path.GetFullPath(zip)), Path.GetFullPath(DownloadsFolder), StringComparison.OrdinalIgnoreCase))
        {
            try { File.Delete(zip); }   // a downloaded copy has served its purpose; Drive keeps the original
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
        return safety;
    }

    /// <summary>
    /// Replaces the data folder's contents (except excluded folders) with the backup's, all or nothing. No safety copy.
    /// The sign-ins of every profile (secret files at any depth) stay where they are.
    /// </summary>
    public void RestoreNow(string zip)
    {
        lock (_gate)
        {
            var staged = Staged();
            staged.Recover(ClearPending);
            try
            {
                var extracted = staged.Extract(zip, IsRestored);
                staged.Swap(extracted, Replaced(zip, extracted), null, () => { });
            }
            catch (Exception ex) when (StagedRestore.IsFailure(ex))
            {
                staged.Discard();
                throw;
            }
        }
        Changed?.Invoke();
    }

    /// <summary>
    /// The files a restore takes away: those the backup has, and those that came after it. A file that was there when the
    /// backup was made but is not in it was skipped (or left out by that version), so the backup says nothing about it.
    /// </summary>
    private IEnumerable<string> Replaced(string zip, IReadOnlyList<string> extracted)
    {
        var restored = extracted.ToHashSet(StringComparer.OrdinalIgnoreCase);
        HashSet<string> skipped = new(StringComparer.OrdinalIgnoreCase);
        var made = Describe(zip).Created;
        using (var archive = ZipFile.OpenRead(zip))
        {
            if (archive.Comment.StartsWith(SkippedComment, StringComparison.Ordinal))
            {
                try { skipped.UnionWith(JsonSerializer.Deserialize<string[]>(archive.Comment[SkippedComment.Length..]) ?? []); }
                catch (JsonException) { }
            }
        }
        return DataFiles(restoring: true).Where(file =>
        {
            var relative = Relative(file);
            return ClearOnRestore(file) || IsImportJournal(Path.GetFileName(file)) || restored.Contains(relative) || (!skipped.Contains(relative) && File.GetLastWriteTime(file) > made);
        }).Select(Relative).ToArray();
    }

    /// <summary>Called with a name before every step of a restore (tests stop or fail it there).</summary>
    internal Action<string>? RestoreStep { get; init; }

    /// <summary>Free bytes for a restore (tests); null asks the disk.</summary>
    internal Func<long?>? FreeSpace { get; init; }

    private StagedRestore Staged() => new(Root) { Step = RestoreStep, FreeSpace = FreeSpace };

    private string Relative(string file) => Path.GetRelativePath(Root, file).Replace('\\', '/');

    /// <summary>Belongs to this computer: never backed up, and a restore leaves it alone.</summary>
    private static bool IsLocalFile(string name) => IsSecretFile(name)
        || string.Equals(name, Cuebot.Core.Actions.GlobalVariables.CounterApprovalsFileName, StringComparison.OrdinalIgnoreCase);

    /// <summary>Never restore pending prizes or permission for scheduled resets. Do not add it to <see cref="IsLocalFile"/>.</summary>
    private static bool ClearOnRestore(string path) =>
        Path.GetFileName(path).StartsWith("wheel-spins.json", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(Path.GetFileName(path), PointsService.ResetPermissionFile, StringComparison.OrdinalIgnoreCase);

    /// <summary>What of a backup is put back: never an excluded folder or file, or a local file or secret at any depth.</summary>
    private static bool IsRestored(string relative) =>
        !ExcludedFolders.Contains(relative.Split('/', 2)[0]) && !ExcludedFiles.Contains(relative)
        && !IsLocalFile(Path.GetFileName(relative)) && !ClearOnRestore(relative) && !IsImportJournal(Path.GetFileName(relative));

    private void ClearPending()
    {
        File.Delete(Path.Combine(Root, PendingRestoreFile));
        File.Delete(Path.Combine(Root, AttemptFile));
    }

    /// <summary>A restore that keeps being cut off (a crash, a power switch) is given up instead of tried at every start.</summary>
    private void CountAttempt()
    {
        var path = Path.Combine(Root, AttemptFile);
        var attempts = File.Exists(path) && int.TryParse(File.ReadAllText(path), out var n) ? n : 0;
        if (attempts >= MaxAttempts) throw new IOException($"Cuebot was stopped in the middle of it {attempts} times.");
        File.WriteAllText(path, (attempts + 1).ToString(CultureInfo.InvariantCulture));
    }

    private void RecordFailure(string zip, Exception ex)
    {
        var failed = Path.Combine(Root, FailedRestoreFile);
        try
        {
            // The rename first: it needs no disk space, and the restore is not tried again after it.
            File.Move(Path.Combine(Root, PendingRestoreFile), failed, overwrite: true);
            File.Delete(Path.Combine(Root, AttemptFile));
            var temp = failed + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(new RestoreFailure(zip, ex.Message, _clock()), Json.Options));
            File.Move(temp, failed, overwrite: true);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }   // the caller still tells it
    }

    /// <summary>A restore also removes local journals. They describe the old data, never the restored snapshot.</summary>
    private IEnumerable<string> DataFiles(bool restoring = false)
    {
        foreach (var file in Directory.EnumerateFiles(Root))
        {
            var name = Path.GetFileName(file);
            if (ExcludedFiles.Contains(name) || name.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)
                || IsLocalFile(name) || !restoring && IsImportJournal(name)) continue;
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
                if (!file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase) && !IsLocalFile(Path.GetFileName(file)) && (restoring || !IsImportJournal(Path.GetFileName(file)))) yield return file;
            }
        }
    }

    // Undo data can hold earlier versions of private actions, even after they were edited or removed.
    private static bool IsImportJournal(string name) =>
        name.StartsWith("import-undo.json", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("import-running.json", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("import-finishing.json", StringComparison.OrdinalIgnoreCase)
        // The same for the numbers of viewers, and the marker that belongs to them.
        || name.StartsWith("import-viewers-", StringComparison.OrdinalIgnoreCase)
        || name.StartsWith("import-viewers.json.damaged", StringComparison.OrdinalIgnoreCase);

    /// <summary>A profile's secret store or key (or a kept unreadable store): never in a backup, never replaced by one.</summary>
    private static bool IsSecretFile(string name) =>
        name.Equals(SecretStore.FileName, StringComparison.OrdinalIgnoreCase)
        || name.Equals(FileKeyProtector.FileName, StringComparison.OrdinalIgnoreCase)
        || name.StartsWith(SecretStore.FileName + ".", StringComparison.OrdinalIgnoreCase);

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
