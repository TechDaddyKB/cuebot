using System.Formats.Tar;
using System.IO.Compression;

namespace Cuebot.App.Updates;

/// <summary>
/// Unpacks a release package into a new folder, refusing anything a Cuebot package never holds: paths that leave the
/// folder, links, devices, the same file twice, too many files or too many bytes.
/// </summary>
public static class PackageUnpacker
{
    public const int MaxFiles = 20_000;
    public const long MaxBytes = 4L << 30;

    /// <summary>Unpacks a Windows zip (the program's files at the top).</summary>
    public static void UnpackZip(string zip, string destination, long maxBytes = MaxBytes, int maxFiles = MaxFiles)
    {
        var root = NewFolder(destination);
        using var archive = ZipFile.OpenRead(zip);
        var budget = new Budget(maxBytes, maxFiles);
        foreach (var entry in archive.Entries)
        {
            // The high half of the attributes is the Unix mode, when the archive has one.
            if (((entry.ExternalAttributes >> 16) & 0xF000) is not (0 or 0x8000 or 0x4000))
                throw new InvalidDataException($"The package contains something that is not a file or folder ({entry.FullName}).");
            if (Target(root, entry.FullName, strip: 0) is not { } path) continue;
            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(path);
                continue;
            }
            using var source = entry.Open();
            Write(source, path, budget, mode: null);
        }
        if (budget.Files == 0) throw new InvalidDataException("The package is empty.");
    }

    /// <summary>
    /// Unpacks a Linux tarball, leaving out its top folder. With <paramref name="inner"/> only that folder's content is
    /// unpacked ("lib" when the program was installed without the rest).
    /// </summary>
    public static void UnpackTarGz(string tarball, string destination, string? inner, long maxBytes = MaxBytes, int maxFiles = MaxFiles)
    {
        var root = NewFolder(destination);
        using var file = File.OpenRead(tarball);
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new TarReader(gzip);
        var budget = new Budget(maxBytes, maxFiles);
        string? top = null;
        while (reader.GetNextEntry() is { } entry)
        {
            if (entry.EntryType == TarEntryType.GlobalExtendedAttributes) continue;
            var directory = entry.EntryType == TarEntryType.Directory;
            if (!directory && entry.EntryType is not (TarEntryType.RegularFile or TarEntryType.V7RegularFile or TarEntryType.ContiguousFile))
                throw new InvalidDataException($"The package contains something that is not a file or folder ({entry.Name}).");
            if (Target(root, entry.Name, strip: 0) is null) continue;   // checks the whole path, whatever part is kept
            var parts = Parts(entry.Name);
            top ??= parts[0];
            if (parts[0] != top) throw new InvalidDataException("The package has more than one top folder.");
            if (inner is not null && (parts.Length < 2 || parts[1] != inner)) continue;
            if (Target(root, entry.Name, inner is null ? 1 : 2) is not { } path) continue;
            if (directory)
            {
                Directory.CreateDirectory(path);
                continue;
            }
            Write(entry.DataStream ?? Stream.Null, path, budget, entry.Mode);
        }
        if (budget.Files == 0) throw new InvalidDataException("The package is empty.");
    }

    private static string NewFolder(string destination)
    {
        if (Directory.Exists(destination)) Directory.Delete(destination, recursive: true);
        Directory.CreateDirectory(destination);
        return Path.GetFullPath(destination);
    }

    private static string[] Parts(string name) => name.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries).Where(p => p != ".").ToArray();

    /// <summary>Where an entry goes in <paramref name="root"/>, without its first <paramref name="strip"/> parts; null for the folder itself.</summary>
    internal static string? Target(string root, string name, int strip)
    {
        var normalized = name.Replace('\\', '/');
        if (normalized.StartsWith('/') || normalized.Contains(':') || normalized.Contains('\0'))
            throw new InvalidDataException($"The package contains a path that is not allowed ({name}).");
        var parts = Parts(name);
        if (parts.Contains("..")) throw new InvalidDataException($"The package contains a path that leaves its folder ({name}).");
        if (parts.Length <= strip) return null;
        var path = Path.GetFullPath(Path.Combine([root, .. parts[strip..]]));
        if (!path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new InvalidDataException($"The package contains a path that leaves its folder ({name}).");
        return path;
    }

    private static void Write(Stream source, string path, Budget budget, UnixFileMode? mode)
    {
        if (++budget.Files > budget.MaxFiles) throw new InvalidDataException($"The package has more than {budget.MaxFiles} files.");
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var target = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16))
        {
            var buffer = new byte[1 << 16];
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                budget.Bytes += read;
                if (budget.Bytes > budget.MaxBytes) throw new InvalidDataException("The package unpacks to more than Cuebot allows.");
                target.Write(buffer, 0, read);
            }
        }
        if (mode is { } m && !OperatingSystem.IsWindows())
            File.SetUnixFileMode(path, (m & (UnixFileMode)0b111_101_101) | UnixFileMode.UserRead | UnixFileMode.UserWrite);   // never set-user-id or writable by others
    }

    private sealed class Budget(long maxBytes, int maxFiles)
    {
        public long MaxBytes { get; } = maxBytes;
        public int MaxFiles { get; } = maxFiles;
        public long Bytes { get; set; }
        public int Files { get; set; }
    }
}
