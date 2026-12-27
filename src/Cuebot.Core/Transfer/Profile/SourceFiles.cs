using System.Diagnostics;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>A profile found in a folder. The path is private: show the file name at most.</summary>
public sealed record SourceProfileChoice(string Path, DateTimeOffset Changed, long Bytes)
{
    public string? Name { get; init; }
    public string FileName => System.IO.Path.GetFileName(Path);

    public override string ToString() => nameof(SourceProfileChoice);
}

/// <summary>Finds the files of a source and makes the working copy. The originals are only ever read, never opened as a database.</summary>
internal static class SourceFiles
{
    /// <summary>The names in the working copy.</summary>
    public const string Settings = "settings.json", Database = "data.db";

    private const string RollbackExtension = SourceArchive.DatabaseExtension + ".rollback";
    private const int Tries = 3;

    /// <summary>Copied at once, and so also the steps in which progress is told.</summary>
    public const int CopyBytes = 1 << 20;

    /// <summary>The profiles in a folder, or in the "Settings" folder inside it.</summary>
    public static IReadOnlyList<SourceProfileChoice> Find(string folder, bool reportDenied = false)
    {
        try
        {
            foreach (var place in new[] { folder, Path.Combine(folder, "Settings") })
            {
                if (!Directory.Exists(place)) continue;
                var found = Directory.EnumerateFiles(place)
                    .Where(f => f.EndsWith(SourceArchive.SettingsExtension, StringComparison.OrdinalIgnoreCase))
                    .Select(f => new FileInfo(f)).Select(f => new SourceProfileChoice(f.FullName, f.LastWriteTimeUtc, f.Length))
                    .OrderByDescending(c => c.Changed).ToList();
                if (found.Count > 0) return found;
            }
        }
        catch (UnauthorizedAccessException) when (reportDenied) { throw FolderDenied(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        return [];
    }

    /// <summary>The files belonging to one settings file.</summary>
    public static (string Settings, string Database) Pair(string settings)
    {
        var folder = Path.GetDirectoryName(Path.GetFullPath(settings))!;
        var stem = Path.GetFileNameWithoutExtension(settings);
        var expected = Path.Combine(folder, stem + SourceArchive.DatabaseExtension);
        string? database = File.Exists(expected) ? expected : null;
        if (File.Exists(Path.Combine(folder, stem + RollbackExtension))) throw UnfinishedRepair();
        foreach (var file in Directory.EnumerateFiles(folder))
        {
            var name = Path.GetFileName(file);
            if (name.Equals(stem + RollbackExtension, StringComparison.OrdinalIgnoreCase))
                throw UnfinishedRepair();
            if (name.Equals(stem + SourceArchive.DatabaseExtension, StringComparison.OrdinalIgnoreCase)) database ??= file;
        }
        return (settings, database ?? throw SourceArchive.Incomplete());
    }

    /// <summary>Copies the files, again when one changed meanwhile, so that all come from one moment.</summary>
    public static async Task CopyAsync(string settings, string database, SourceWorkFolder folder, SourceProfileLimits limits, Func<TimeSpan, CancellationToken, Task> wait, Action<long> copied, CancellationToken cancel)
    {
        (string From, string To, long Most)[] files =
        [
            (settings, Settings, limits.SettingsBytes), (database, Database, limits.DatabaseBytes),
            .. SourceArchive.Companions.Select(c => (database + c, Database + c, limits.DatabaseBytes)),
        ];
        var buffer = new byte[CopyBytes];
        for (var attempt = 1; ; attempt++)
        {
            var before = files.Select(f => Print(f.From)).ToList();
            var total = 0L;
            foreach (var ((from, to, most), (_, expected, _)) in files.Zip(before))
            {
                File.Delete(folder.File(to));
                if (!File.Exists(from)) continue;
                await using var source = Open(from);
                await using var target = CreateNew(folder.File(to));
                var size = 0L;
                // Not past the size it had: a file that grows as fast as it is copied would never end.
                for (int read; size <= expected && (read = await ReadAsync(source, buffer, cancel).ConfigureAwait(false)) > 0;)
                {
                    size += read;
                    total += read;
                    if (size > most || total > limits.TotalBytes) throw SourceProfileException.TooLarge("This profile");
                    await WriteAsync(target, buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                    copied(total);
                }
            }
            if (files.Select(f => Print(f.From)).SequenceEqual(before)) return;
            if (attempt == Tries) throw InUse();
            await wait(TimeSpan.FromSeconds(attempt), cancel).ConfigureAwait(false);
        }
    }

    public static FileStream Open(string path)
    {
        try
        {
            return new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.Asynchronous | FileOptions.SequentialScan);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new SourceProfileException(SourceProfileFailure.NotFound, "The file is not there, or Cuebot may not open it.");
        }
        catch (IOException)
        {
            throw InUse();   // another program has it open for writing
        }
    }

    public static FileStream CreateNew(string path)
    {
        try
        {
            return SourceWorkFolder.OpenPrivate(path, new FileStreamOptions
            {
                Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None, BufferSize = 1, Options = FileOptions.Asynchronous,
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw SourceWorkFolder.NotWritten();
        }
    }

    public static async ValueTask WriteAsync(FileStream to, ReadOnlyMemory<byte> data, CancellationToken cancel)
    {
        try
        {
            await to.WriteAsync(data, cancel).ConfigureAwait(false);
        }
        catch (IOException)
        {
            throw SourceWorkFolder.NotWritten();
        }
    }

    /// <summary>A program that runs from the folder above the settings folder, which is where the other bot is installed.</summary>
    public static bool IsProgramRunning(string settings)
    {
        var home = Path.GetDirectoryName(Path.GetDirectoryName(Path.GetFullPath(settings)));
        if (string.IsNullOrEmpty(home)) return false;
        var running = false;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    running |= !running && process.Id != Environment.ProcessId && process.MainModule?.FileName is { } exe && string.Equals(Path.GetDirectoryName(exe), home, StringComparison.OrdinalIgnoreCase);
                }
                catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException) { }   // not ours to look at
            }
        }
        return running;
    }

    private static SourceProfileException InUse() => new(SourceProfileFailure.InUse,
        "The other bot has this profile open or is saving it. Close the other bot completely, then try again.");

    public static SourceProfileException FolderDenied() => new(SourceProfileFailure.NotFound, "Cuebot may not open this folder.");

    private static SourceProfileException UnfinishedRepair() => new(SourceProfileFailure.UnfinishedRepair,
        "The other bot has not finished restoring this profile. Start it once, close it, and try again.");

    private static async ValueTask<int> ReadAsync(FileStream from, byte[] buffer, CancellationToken cancel)
    {
        try
        {
            return await from.ReadAsync(buffer, cancel).ConfigureAwait(false);
        }
        catch (IOException)
        {
            throw InUse();   // a part of it is locked
        }
    }

    private static (bool, long, DateTime) Print(string path)
    {
        var file = new FileInfo(path);
        return file.Exists ? (true, file.Length, file.LastWriteTimeUtc) : default;
    }
}
