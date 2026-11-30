namespace Cuebot.App.Updates;

/// <summary>
/// <c>cuebot-files.txt</c> next to the program: every file of the installed package, relative to the program ('/'-separated;
/// the tarball's share folder as <c>../share/</c>). Packaging writes it (tools/write-file-list.sh, tools/publish.ps1). What
/// is in the program folder but not on it is not Cuebot's.
/// </summary>
public static class ProgramFiles
{
    public const string ListName = Cuebot.Update.UpdatePaths.FileListName;

    /// <summary>Unknown files that are carried over are few and small; more than this is somebody's own folder.</summary>
    internal const int MaxCarried = 500;
    internal const long MaxCarriedBytes = 500L << 20;

    /// <summary>Leftovers of older versions (people unzip over the old folder) and libraries people added for scripts.</summary>
    private static readonly HashSet<string> CarriedExtensions = new(StringComparer.OrdinalIgnoreCase) { ".dll", ".so", ".dylib", ".pdb", ".a", ".dbg" };

    /// <summary>Made by the system, not by anyone.</summary>
    private static readonly HashSet<string> Ignored = new(StringComparer.OrdinalIgnoreCase) { ".DS_Store", "desktop.ini", "Thumbs.db", ".directory" };

    public static IReadOnlySet<string>? Read(string programFolder)
    {
        try
        {
            var path = Path.Combine(programFolder, ListName);
            if (!File.Exists(path)) return null;
            return File.ReadLines(path).Select(l => l.Trim()).Where(l => l.Length > 0)
                .ToHashSet(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// The files in <paramref name="root"/> (the folder that is swapped) that the installed release does not have. A file
    /// Cuebot will not carry over is named in <paramref name="problem"/>; then the folder is not swapped at all.
    /// </summary>
    /// <param name="prefix">Where the program is in the folder ("lib", or empty).</param>
    public static IReadOnlyList<string> Unknown(string root, string prefix, IReadOnlySet<string> list, out string? problem)
    {
        problem = null;
        var unknown = new List<string>();
        long bytes = 0;
        foreach (var info in new DirectoryInfo(root).EnumerateFileSystemInfos("*", new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0, IgnoreInaccessible = false }))
        {
            var relative = Path.GetRelativePath(root, info.FullName).Replace('\\', '/');
            if (info.LinkTarget is not null)
            {
                problem = $"The program folder holds a link, \"{relative}\", which is not part of Cuebot.";
                return [];
            }
            if (info is DirectoryInfo folder)
            {
                if (folder.EnumerateFileSystemInfos().Any()) continue;
                problem = $"The program folder also holds \"{relative}\", which is not part of Cuebot. Cuebot only replaces a folder of its own.";
                return [];
            }
            if (info is not FileInfo file || Ignored.Contains(info.Name)) continue;
            var listed = prefix.Length == 0 ? relative
                : relative.StartsWith(prefix + "/", StringComparison.Ordinal) ? relative[(prefix.Length + 1)..] : "../" + relative;
            if (list.Contains(listed)) continue;
            if (!CarriedExtensions.Contains(Path.GetExtension(info.Name)))
            {
                problem = $"The program folder also holds \"{relative}\", which is not part of Cuebot. Cuebot only replaces a folder of its own.";
                return [];
            }
            unknown.Add(relative);
            bytes += file.Length;
            if (unknown.Count > MaxCarried || bytes > MaxCarriedBytes)
            {
                problem = "The program folder also holds many files that are not part of Cuebot. Cuebot only replaces a folder of its own.";
                return [];
            }
        }
        return unknown;
    }

    private static bool Same(string a, string b)
    {
        using var first = File.OpenRead(a);
        using var second = File.OpenRead(b);
        return first.Length == second.Length
            && System.Security.Cryptography.SHA256.HashData(first).AsSpan().SequenceEqual(System.Security.Cryptography.SHA256.HashData(second));
    }

    /// <summary>Copies the unknown files into the new version. Never over one of its own files.</summary>
    /// <exception cref="UpdateInstallException">The new version has a file of the same name.</exception>
    public static void Carry(string root, string staged, IReadOnlyList<string> unknown)
    {
        foreach (var relative in unknown)
        {
            var to = Path.Combine(staged, relative.Replace('/', Path.DirectorySeparatorChar));
            if (File.Exists(to) && Same(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)), to)) continue;   // carried already
            if (File.Exists(to)) throw new UpdateInstallException($"The new version has its own \"{relative}\", and yours would be lost. Move yours elsewhere first.");
            Directory.CreateDirectory(Path.GetDirectoryName(to)!);
            File.Copy(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)), to);
        }
    }
}
