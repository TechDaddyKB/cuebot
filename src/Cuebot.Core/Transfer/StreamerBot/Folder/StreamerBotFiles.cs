namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>
/// Copies the user's own files (web pages, sounds, pictures) out of the Streamer.bot folder. Never Streamer.bot's data, logins,
/// databases or programs, never through a link, and never more than the limits.
/// </summary>
public static class StreamerBotFiles
{
    /// <summary>Where copies of Streamer.bot's web folders are, in the folder every profile shares.</summary>
    public const string WebFolder = "web-files";

    public const int MostFiles = 5000;
    public const long MostBytes = 1L << 30;

    // Folders directly in the Streamer.bot folder that are its own.
    private static readonly HashSet<string> Own = new(StringComparer.OrdinalIgnoreCase)
        { "data", "backup", "backups", "logs", "dlls", "runtimes", "webview", "webview2", "Streamer.bot.exe.WebView2", "crashes", "updates", "update", "temp", "lang", "x64", "x86" };

    private static readonly HashSet<string> PrivateTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ".db", ".db-wal", ".db-shm", ".db-journal", ".sqlite", ".sqlite3", ".ldb", ".dat", ".log", ".bak", ".exe", ".dll", ".pdb", ".msi", ".bat", ".cmd", ".com", ".scr", ".ps1", ".vbs", ".lnk",
        ".sh", ".pfx", ".p12", ".pem", ".key", ".crt", ".kdbx", ".env",
    };

    private static readonly HashSet<string> PrivateNames = new(StringComparer.OrdinalIgnoreCase)
        { "auth", "credentials", "credential", "login", "logins", "password", "passwords", "secret", "secrets", "token", "tokens" };

    private static readonly HashSet<string> MediaTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp3", ".wav", ".ogg", ".oga", ".opus", ".flac", ".m4a", ".aac", ".wma", ".aif", ".aiff", ".mp4", ".webm", ".mov", ".mkv", ".avi", ".m4v",
        ".png", ".jpg", ".jpeg", ".gif", ".webp", ".bmp", ".apng", ".avif", ".svg", ".ico",
    };

    private static readonly StringComparison Paths = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    public sealed record Scan(IReadOnlyList<string> Files, int LeftOut, bool TooMuch, long Bytes);

    /// <summary>
    /// The full path of what Streamer.bot was told; a relative one counts from its own folder. One that is not there, but was in the
    /// Streamer.bot folder before that was moved or copied to this computer, is found in it. Null when it cannot be one on this computer.
    /// </summary>
    public static string? Resolve(string? root, string path)
    {
        path = path.Trim().Trim('"');
        if (path.Length == 0 || path.Contains('\0')) return null;
        return At(root, path) is { } there && Path.Exists(there) ? there : Moved(root, path) ?? At(root, path);
    }

    /// <summary>The same file below <paramref name="root"/>, when a folder in the old path is called like Streamer.bot's.</summary>
    private static string? Moved(string? root, string path)
    {
        if (root is null) return null;
        var parts = path.Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Contains("..")) return null;
        var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(root));
        for (var i = parts.Length - 1; i > 0; i--)
            if ((parts[i - 1].Equals(name, StringComparison.OrdinalIgnoreCase) || SbJson.Normalize(parts[i - 1]).StartsWith("streamerbot", StringComparison.Ordinal))
                && Path.Combine([root, .. parts[i..]]) is var here && Path.Exists(here)) return Path.GetFullPath(here);
        return null;
    }

    private static string? At(string? root, string path)
    {
        if (!OperatingSystem.IsWindows())
        {
            if (path.StartsWith(@"\\", StringComparison.Ordinal) || path.Length > 1 && path[1] == ':') return null;
            path = path.Replace('\\', '/');
        }
        if (Path.IsPathFullyQualified(path)) return Path.GetFullPath(path);
        return root is null ? null : Path.GetFullPath(Path.Combine(root, path));
    }

    /// <summary>The path below the Streamer.bot folder ("sounds/a.mp3", "" for the folder itself), or null when it is somewhere else.</summary>
    public static string? Below(string? root, string path)
    {
        if (root is null) return null;
        var relative = Path.GetRelativePath(root, path);
        if (relative == ".") return "";
        return Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ? null : relative.Replace('\\', '/');
    }

    /// <summary>Whether the path holds the Streamer.bot folder itself, or is one of its own folders.</summary>
    public static bool IsOwn(string? root, string path)
    {
        if (root is null) return false;
        if (Below(root, path) is { } below) return below.Length == 0 || Own.Contains(below.Split('/')[0]);
        return Below(path, root) is not null;
    }

    public static bool IsMedia(string path) => MediaTypes.Contains(Path.GetExtension(path));

    /// <summary>A file or folder between the Streamer.bot folder and <paramref name="path"/> (itself too) is a link.</summary>
    public static bool HasLink(string root, string path)
    {
        for (string? at = path; at is not null && !Path.TrimEndingDirectorySeparator(at).Equals(Path.TrimEndingDirectorySeparator(root), Paths); at = Path.GetDirectoryName(at))
            if (IsLink(at)) return true;
        return false;
    }

    /// <summary>The files in a folder that may be copied, as paths below it, in a fixed order.</summary>
    public static Scan List(string folder, bool mediaOnly = false, CancellationToken cancel = default)
    {
        List<string> files = [];
        var leftOut = 0;
        long bytes = 0;
        var folders = new Stack<string>([folder]);
        while (folders.TryPop(out var at))
        {
            foreach (var entry in new DirectoryInfo(at).EnumerateFileSystemInfos())
            {
                cancel.ThrowIfCancellationRequested();
                if (IsPrivate(entry) || mediaOnly && entry is FileInfo && !IsMedia(entry.Name)) leftOut++;
                else if (entry is DirectoryInfo) folders.Push(entry.FullName);
                else
                {
                    files.Add(Path.GetRelativePath(folder, entry.FullName));
                    bytes += ((FileInfo)entry).Length;
                }
                // Folders count too: a tree of a million empty ones must also end.
                if (files.Count > MostFiles || leftOut + folders.Count > 20 * MostFiles || bytes > MostBytes) return new Scan([], leftOut, TooMuch: true, bytes);
            }
        }
        files.Sort(StringComparer.Ordinal);
        return new Scan(files, leftOut, false, bytes);
    }

    /// <summary>Copies files below <paramref name="from"/> to the same place below <paramref name="to"/>. An existing file is never overwritten.</summary>
    public static void Copy(string from, string to, IEnumerable<string> files, CancellationToken cancel)
    {
        foreach (var file in files)
        {
            cancel.ThrowIfCancellationRequested();
            var target = Path.Combine(to, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(from, file), target, overwrite: false);
        }
    }

    /// <summary>Both hold the same files; compared by size and time, because a web folder can be big.</summary>
    public static bool Same(string a, string b, IEnumerable<string> files) => files.All(f => SameFile(Path.Combine(a, f), Path.Combine(b, f)));

    public static bool SameFile(string a, string b)
    {
        var (first, second) = (new FileInfo(a), new FileInfo(b));
        return first.Exists && second.Exists && first.Length == second.Length && (first.LastWriteTimeUtc - second.LastWriteTimeUtc).Duration() < TimeSpan.FromSeconds(3);
    }

    /// <summary>A name in <paramref name="folder"/> that is still free: "overlays", "overlays-2".</summary>
    public static string FreeName(string folder, string wanted)
    {
        var clean = new string([.. wanted.Trim('/').Select(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' ? c : '-')]).Trim('-');
        clean = clean.Length == 0 ? "files" : clean[..Math.Min(clean.Length, 60)];
        var name = clean;
        for (var i = 2; Path.Exists(Path.Combine(folder, name)); i++) name = $"{clean}-{i}";
        return Path.Combine(folder, name);
    }

    /// <summary>A file of a zip, by its path below the Streamer.bot folder: one in a folder of the user, and nothing that <see cref="List"/> leaves out.</summary>
    internal static bool MayUnpack(IReadOnlyList<string> parts) => parts.Count > 0 && !(parts.Count > 1 && Own.Contains(parts[0])) && !parts.Any(p => p.StartsWith('.')) && !IsPrivateName(parts[^1]);

    public static bool IsPrivateFile(string path) => IsPrivate(new FileInfo(path));

    private static bool IsPrivate(FileSystemInfo entry) =>
        entry.Name.StartsWith('.') || IsLink(entry.FullName) || entry is FileInfo && IsPrivateName(entry.Name);

    private static bool IsPrivateName(string file) =>
        PrivateTypes.Contains(Path.GetExtension(file)) || PrivateNames.Contains(Path.GetFileNameWithoutExtension(file)) && !IsMedia(file) && !IsPage(file);

    // "login.html" and "auth.js" are parts of a page.
    private static bool IsPage(string name) => Path.GetExtension(name).ToLowerInvariant() is ".html" or ".htm" or ".css" or ".js";

    private static bool IsLink(string path) => (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0;
}
