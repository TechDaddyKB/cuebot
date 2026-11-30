using System.IO.Compression;
using System.Text.Json;
using Cuebot.Core.Storage;

namespace Cuebot.App.Shell;

/// <summary>What <see cref="StagedRestore.Recover"/> found after a restore that did not finish.</summary>
public enum RestoreRecovery
{
    None,

    /// <summary>The restore stopped before it touched any data; its half-extracted copy was removed.</summary>
    Discarded,

    /// <summary>The restore stopped while swapping; the earlier data is back, complete.</summary>
    PutBack,

    /// <summary>The restore had swapped everything; only tidying up was left, and that is done.</summary>
    Finished,
}

/// <summary>
/// Puts a backup in place without ever leaving a mix of old and new data. In <c>restore.work</c> inside the data folder
/// (so on the same volume): <c>new</c> holds the extracted and checked backup, <c>old</c> the files it replaces, and
/// <c>journal.json</c> says how far the swap is:
/// <list type="bullet">
/// <item>no journal: nothing was touched; the folder is thrown away.</item>
/// <item><c>swapping</c>: files were being renamed; <see cref="Recover"/> puts every old file back.</item>
/// <item><c>committed</c>: the new data is complete; only tidying up is left.</item>
/// </list>
/// Every step is a rename or a replaced file and can be repeated, so recovery may itself be interrupted.
/// </summary>
internal sealed class StagedRestore(string root)
{
    public const string WorkFolderName = "restore.work";
    private const string JournalName = "journal.json";

    /// <summary>Left free on the disk after the backup is extracted.</summary>
    private const long SpareBytes = 16L * 1024 * 1024;

    private static readonly StringComparison PathComparison =
        OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    private string Work => Path.Combine(root, WorkFolderName);
    private string NewFolder => Path.Combine(Work, "new");
    private string OldFolder => Path.Combine(Work, "old");
    private string JournalPath => Path.Combine(Work, JournalName);

    /// <summary>Called with a name before every step (tests stop or fail a restore there).</summary>
    public Action<string>? Step { get; init; }

    /// <summary>Free bytes on the data folder's volume, or null when unknown.</summary>
    public Func<long?>? FreeSpace { get; init; }

    /// <summary>True while a swap is unfinished: the data folder may hold a mix until <see cref="Recover"/> has run.</summary>
    public bool IsUnfinished => File.Exists(JournalPath);

    /// <summary>
    /// Checks the whole backup and extracts it next to the data: every path, its size and CRC (by reading it all), and
    /// the free space. <paramref name="include"/> decides by relative path ('/'-separated) what is restored. Touches no
    /// data; returns the relative paths extracted. Throws when anything is wrong with the backup or the disk.
    /// </summary>
    public IReadOnlyList<string> Extract(string zip, Func<string, bool> include)
    {
        if (IsUnfinished) throw new IOException("An earlier restore has not finished yet.");
        DeleteWork();
        using var archive = ZipFile.OpenRead(zip);
        var rootFull = Path.GetFullPath(root) + Path.DirectorySeparatorChar;
        var wanted = new Dictionary<string, ZipArchiveEntry>(StringComparer.FromComparison(PathComparison));
        foreach (var entry in archive.Entries.Where(e => !string.IsNullOrEmpty(e.Name)))
        {
            string target;
            try
            {
                target = Path.GetFullPath(Path.Combine(root, entry.FullName));
            }
            catch (ArgumentException ex)
            {
                throw new InvalidDataException($"Backup entry {entry.FullName} has an invalid name", ex);
            }
            if (!target.StartsWith(rootFull, StringComparison.Ordinal))
                throw new InvalidDataException($"Backup entry {entry.FullName} points outside the data folder");
            var relative = Path.GetRelativePath(root, target).Replace('\\', '/');
            if (OperatingSystem.IsWindows() && relative.Contains(':'))
                throw new InvalidDataException($"Backup entry {entry.FullName} has an invalid name");   // an NTFS stream
            if (!include(relative)) continue;
            if (entry.IsEncrypted) throw new InvalidDataException($"Backup entry {entry.FullName} is encrypted");
            if (!wanted.TryAdd(relative, entry)) throw new InvalidDataException($"The backup holds {entry.FullName} twice");
        }
        if (wanted.Count == 0) throw new InvalidDataException("The backup holds no Cuebot data");

        var needed = wanted.Values.Sum(e => e.Length) + SpareBytes;
        if ((FreeSpace ?? Free)() is { } free && free < needed)
            throw new IOException($"There is not enough free disk space: the backup needs {needed / 1048576 + 1} MB and {free / 1048576} MB are free.");

        Directory.CreateDirectory(NewFolder);
        foreach (var (relative, entry) in wanted)
        {
            Step?.Invoke("extract " + relative);
            ExtractChecked(entry, In(NewFolder, relative));
        }
        return [.. wanted.Keys];
    }

    /// <summary>
    /// Swaps the extracted files in for <paramref name="currentFiles"/> (relative paths). <paramref name="afterSwap"/>
    /// runs on the new data before it is final; when it or any rename throws, the old data is put back and the
    /// exception goes on (as <see cref="RestoreRecoveryException"/> when even that failed).
    /// </summary>
    public void Swap(IReadOnlyList<string> extracted, IEnumerable<string> currentFiles, Action? afterSwap, Action finish)
    {
        var old = currentFiles.ToHashSet(StringComparer.FromComparison(PathComparison));
        old.UnionWith(extracted.Where(f => Exists(In(root, f))));   // whatever a new file would land on
        var journal = new Journal { State = Journal.Swapping, Old = [.. old], New = [.. extracted] };
        try
        {
            Step?.Invoke("journal");
            WriteJournal(journal);
            foreach (var file in journal.Old)
            {
                Step?.Invoke("out " + file);
                Move(In(root, file), In(OldFolder, file), overwrite: false);
            }
            Step?.Invoke("folders");
            RemoveEmptyParents(journal.Old);
            foreach (var file in journal.New)
            {
                Step?.Invoke("in " + file);
                Move(In(NewFolder, file), In(root, file), overwrite: false);
            }
            Step?.Invoke("after");
            afterSwap?.Invoke();
            Step?.Invoke("commit");
            WriteJournal(new Journal { State = Journal.Committed });
        }
        catch (Exception ex) when (IsFailure(ex))
        {
            PutBackOrThrow(ex);
            throw;
        }
        // The new data is in place and stays, whatever happens from here on.
        try
        {
            Finish(finish);
        }
        catch (Exception ex) when (IsFailure(ex)) { }   // Recover tidies up at the next start
    }

    /// <summary>
    /// Brings the data folder to one consistent state after a restore that was cut off. Call before any data is read.
    /// <paramref name="finish"/> is the tidying up a completed restore still needs (clearing the pending marker). Throws
    /// <see cref="RestoreRecoveryException"/> when the old data cannot be put back; the data must not be used then.
    /// </summary>
    public RestoreRecovery Recover(Action finish)
    {
        if (!Directory.Exists(Work)) return RestoreRecovery.None;
        if (!IsUnfinished)
        {
            TryDeleteWork();
            return RestoreRecovery.Discarded;
        }
        try
        {
            if (ReadJournal().State == Journal.Committed)
            {
                Finish(finish);
                return RestoreRecovery.Finished;
            }
            PutBack();
            return RestoreRecovery.PutBack;
        }
        catch (Exception ex) when (IsFailure(ex))
        {
            throw new RestoreRecoveryException(root, ex);
        }
    }

    /// <summary>What can go wrong with files and archives (as opposed to a bug).</summary>
    public static bool IsFailure(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or ArgumentException or JsonException or OverflowException;

    /// <summary>Throws an extracted backup away that was not swapped in.</summary>
    public void Discard()
    {
        if (!IsUnfinished) TryDeleteWork();
    }

    private void Finish(Action finish)
    {
        Step?.Invoke("finish");
        finish();
        Step?.Invoke("clear journal");
        File.Delete(JournalPath);
        Step?.Invoke("clean");
        TryDeleteWork();
    }

    private void PutBackOrThrow(Exception cause)
    {
        if (!IsUnfinished) return;   // failed before the journal: nothing was touched
        try
        {
            PutBack();
        }
        catch (Exception ex) when (IsFailure(ex))
        {
            throw new RestoreRecoveryException(root, new AggregateException(cause, ex));
        }
    }

    private void PutBack()
    {
        var journal = ReadJournal();
        // New files go back to the work folder rather than being deleted, so repeating this never mistakes an old file
        // that is already back for a new one.
        foreach (var file in journal.New)
        {
            if (Exists(In(NewFolder, file)) || !Exists(In(root, file))) continue;
            Step?.Invoke("undo in " + file);
            Move(In(root, file), In(NewFolder, file), overwrite: false);
        }
        RemoveEmptyParents(journal.New);
        foreach (var file in journal.Old)
        {
            if (!Exists(In(OldFolder, file))) continue;
            Step?.Invoke("undo out " + file);
            Move(In(OldFolder, file), In(root, file), overwrite: true);
        }
        Step?.Invoke("undo journal");
        File.Delete(JournalPath);   // from here on, the work folder is only leftovers
        Step?.Invoke("undo clean");
        TryDeleteWork();
    }

    private Journal ReadJournal()
    {
        var text = File.ReadAllText(JournalPath);
        try
        {
            if (JsonSerializer.Deserialize<Journal>(text, Json.Options) is { State: Journal.Swapping or Journal.Committed } journal) return journal;
        }
        catch (JsonException) { }
        // It is written in one go, so this is disk damage. Put back every old file there is.
        return new Journal
        {
            State = Journal.Swapping,
            Old = Directory.Exists(OldFolder)
                ? [.. Directory.EnumerateFiles(OldFolder, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(OldFolder, f).Replace('\\', '/'))]
                : [],
        };
    }

    private void WriteJournal(Journal journal)
    {
        Directory.CreateDirectory(Work);
        var temp = JournalPath + ".tmp";
        using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write))
        {
            JsonSerializer.Serialize(stream, journal, Json.Options);
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, JournalPath, overwrite: true);
    }

    private static void ExtractChecked(ZipArchiveEntry entry, string target)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        var crc = uint.MaxValue;
        long total = 0;
        using (var source = entry.Open())
        using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write))
        {
            var buffer = new byte[81920];
            for (int read; (read = source.Read(buffer)) > 0;)
            {
                total += read;
                if (total > entry.Length) break;   // more than it says: never fill the disk
                foreach (var b in buffer.AsSpan(0, read)) crc = CrcTable[(byte)(crc ^ b)] ^ (crc >> 8);
                output.Write(buffer, 0, read);
            }
            output.Flush(flushToDisk: true);
        }
        if (total != entry.Length || ~crc != entry.Crc32) throw new InvalidDataException($"The backup is damaged ({entry.FullName})");
        try { File.SetLastWriteTime(target, entry.LastWriteTime.DateTime); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { }   // only cosmetic
    }

    private static readonly uint[] CrcTable = [.. Enumerable.Range(0, 256).Select(n =>
    {
        var c = (uint)n;
        for (var k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
        return c;
    })];

    private long? Free()
    {
        try
        {
            return new DriveInfo(Path.GetFullPath(root)).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null;   // a network share; a full disk still stops the extraction
        }
    }

    private static string In(string folder, string relative) => Path.Combine(folder, relative.Replace('/', Path.DirectorySeparatorChar));

    /// <summary>Also true for a link whose target is gone, which has to move like any other file.</summary>
    private static bool Exists(string path) => File.Exists(path) || new FileInfo(path).LinkTarget is not null;

    private static void Move(string source, string target, bool overwrite)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Move(source, target, overwrite);
    }

    /// <summary>Removes the folders of <paramref name="files"/> in the data folder that are empty now.</summary>
    private void RemoveEmptyParents(IEnumerable<string> files)
    {
        foreach (var folder in files.Select(f => Path.GetDirectoryName(f.Replace('/', Path.DirectorySeparatorChar)) ?? "").Where(f => f.Length > 0).Distinct())
        {
            for (var current = folder; current.Length > 0; current = Path.GetDirectoryName(current) ?? "")
            {
                var path = new DirectoryInfo(Path.Combine(root, current));
                if (!path.Exists || path.LinkTarget is not null || path.EnumerateFileSystemInfos().Any()) break;
                path.Delete();
            }
        }
    }

    private void DeleteWork()
    {
        if (Directory.Exists(Work)) Directory.Delete(Work, recursive: true);
    }

    private void TryDeleteWork()
    {
        try { DeleteWork(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // the next start or restore tries again
    }

    private sealed class Journal
    {
        public const string Swapping = "swapping", Committed = "committed";

        public string State { get; set; } = "";
        public List<string> Old { get; set; } = [];
        public List<string> New { get; set; } = [];
    }
}

/// <summary>
/// A restore was cut off and the earlier data could not be put back. It is still there, in restore.work, and the next
/// start tries again; Cuebot must not open the data folder as it is.
/// </summary>
public sealed class RestoreRecoveryException(string root, Exception inner) : Exception(
    $"A restore was interrupted, and Cuebot could not put your earlier data back yet: {inner.Message}\n\n"
    + $"Your data is safe in {Path.Combine(root, StagedRestore.WorkFolderName)}; do not delete that folder. Make some room on the disk, "
    + "close other programs that use Cuebot's data folder, and start Cuebot again.", inner);
