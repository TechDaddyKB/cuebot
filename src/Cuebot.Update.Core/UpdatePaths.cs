namespace Cuebot.Update;

/// <summary>Where the pieces of an update are, and the check that the helper may rename them.</summary>
public static class UpdatePaths
{
    public const string StateFileName = "update-state.json";
    public const string LogFileName = "cuebot-update.log";

    /// <summary>The list of a release's files, next to the program (tools/write-file-list.sh, ProgramFiles in the app).</summary>
    public const string FileListName = "cuebot-files.txt";

    /// <summary>The helper's file name in every package that can update itself.</summary>
    public static string HelperFileName => OperatingSystem.IsWindows() ? "cuebot-update.exe" : "cuebot-update";

    public static string UpdatesFolder(string dataFolder) => Path.Combine(Path.GetFullPath(dataFolder), "updates");
    public static string StateFile(string dataFolder) => Path.Combine(UpdatesFolder(dataFolder), StateFileName);
    public static string LogFile(string dataFolder) => Path.Combine(UpdatesFolder(dataFolder), LogFileName);

    /// <summary><c>Cuebot.new</c>, or <c>Cuebot.new.app</c>.</summary>
    public static string StagedFor(string target, UpdateKind kind) => Sibling(target, kind, ".new");
    /// <summary><c>Cuebot.previous</c>, or <c>Cuebot.previous.app</c>.</summary>
    public static string PreviousFor(string target, UpdateKind kind) => Sibling(target, kind, ".previous");
    /// <summary><c>Cuebot.failed-v1.2.0</c>, or <c>Cuebot.failed-v1.2.0.app</c>.</summary>
    public static string FailedFor(string target, UpdateKind kind, string version) => Sibling(target, kind, $".failed-v{version}");

    /// <summary>Where the helper keeps the version before the previous one until the update is healthy.</summary>
    public static string ParkedFor(UpdateState state) => state.Parked ?? DefaultParkedFor(state);

    public static string DefaultParkedFor(UpdateState state) => Sibling(state.Previous, state.Kind, ".old");

    /// <summary>The name with a number, for when the plain one cannot be freed.</summary>
    public static string Numbered(string path, UpdateKind kind, int n) =>
        kind == UpdateKind.MacApp && path.EndsWith(".app", StringComparison.OrdinalIgnoreCase) ? $"{path[..^4]}-{n}.app" : $"{path}-{n}";

    private const int MaxNumber = 99;

    private static bool IsNameOrNumbered(string path, string name, UpdateKind kind) =>
        path == name || Enumerable.Range(2, MaxNumber - 1).Any(n => path == Numbered(name, kind, n));

    private static string Sibling(string path, UpdateKind kind, string suffix)
    {
        path = Path.TrimEndingDirectorySeparator(path);
        return kind == UpdateKind.MacApp && path.EndsWith(".app", StringComparison.OrdinalIgnoreCase)
            ? path[..^4] + suffix + path[^4..]
            : path + suffix;
    }

    /// <summary>
    /// Why the helper must not act on this state, or null. Every path is absolute and normalised, the staged, previous,
    /// failed and parked paths are exactly the names derived from it, so a changed file can name no other sibling, of the target, none of them is a link, the program is inside the
    /// target, and the state file is not inside anything that moves.
    /// </summary>
    public static string? Check(UpdateState state, string stateFile)
    {
        if (Path.GetFileName(stateFile) != StateFileName) return $"The state file must be called {StateFileName}.";
        if (!Enum.IsDefined(state.Kind) || !Enum.IsDefined(state.State)) return "The state file has an unknown kind or state.";
        if (!IsVersion(state.From) || !IsVersion(state.To)) return "The state file has no valid versions.";
        if (state.Launch is null || state.Launch.Args is null || state.Launch.Args.Contains(null!)) return "The state file names no program to start.";

        if (CheckPath("target", state.Target) is { } bad) return bad;
        var parent = Path.GetDirectoryName(state.Target);
        if (string.IsNullOrEmpty(parent)) return "The target has no parent folder.";
        if (!Directory.Exists(parent)) return $"The folder {parent} does not exist.";

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { Path.GetFileName(state.Target) };
        foreach (var (what, path) in new[] { ("staged", state.Staged), ("previous", state.Previous), ("failed", state.Failed) })
        {
            if (CheckPath(what, path) is { } problem) return problem;
            if (!string.Equals(Path.GetDirectoryName(path), parent, PathComparison)) return $"The {what} path is not next to the target: {path}";
            if (!names.Add(Path.GetFileName(path))) return $"The {what} path is used twice: {path}";
        }
        if (state.Staged != StagedFor(state.Target, state.Kind)) return $"The staged path is not the update's own: {state.Staged}";
        if (state.Previous != PreviousFor(state.Target, state.Kind)) return $"The previous path is not the update's own: {state.Previous}";
        if (!IsNameOrNumbered(state.Failed, FailedFor(state.Target, state.Kind, state.To), state.Kind)) return $"The failed path is not the update's own: {state.Failed}";
        var parked = ParkedFor(state);
        if (!IsNameOrNumbered(parked, DefaultParkedFor(state), state.Kind)) return $"The parked path is not the update's own: {parked}";
        if (!names.Add(Path.GetFileName(parked))) return $"The path {parked} is used twice.";
        if (IsLink(parked)) return $"The path {parked} is a link.";

        if (state.Kind == UpdateKind.MacApp)
            foreach (var path in new[] { state.Target, state.Staged, state.Previous })
                if (!path.EndsWith(".app", StringComparison.Ordinal)) return $"{path} is not an application bundle.";

        if (CheckPath("program", state.Launch.File) is { } launch) return launch;
        if (state.Kind == UpdateKind.AppImage
                ? !string.Equals(state.Launch.File, state.Target, PathComparison)
                : !IsInside(state.Launch.File, state.Target))
            return $"The program to start is not in the target: {state.Launch.File}";

        var file = Path.GetFullPath(stateFile);
        foreach (var moving in new[] { state.Target, state.Staged, state.Previous, state.Failed, parked })
            if (IsInside(Real(file), Real(moving))) return "The data folder is inside the program folder, so the program folder cannot be replaced.";
        return null;
    }

    /// <summary>Whether a path is a symbolic link or junction, also one that leads nowhere.</summary>
    public static bool IsLink(string path)
    {
        try
        {
            return new FileInfo(path).LinkTarget is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return true;   // Not readable: not something to rename.
        }
    }

    public static bool Exists(string path) => File.Exists(path) || Directory.Exists(path) || IsLink(path);

    public static bool IsInside(string path, string folder) =>
        path.StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, PathComparison);

    private static StringComparison PathComparison =>
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    private static string? CheckPath(string what, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return $"The {what} path is missing.";
        if (path.Contains('\0') || !Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path || Path.EndsInDirectorySeparator(path) ||
            path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
            return $"The {what} path is not a plain absolute path: {path}";
        return IsLink(path) ? $"The {what} path is a link: {path}" : null;
    }

    /// <summary>Versions end up in file names and arguments.</summary>
    private static bool IsVersion(string? version) =>
        version is { Length: > 0 and <= 64 } && char.IsAsciiLetterOrDigit(version[0]) &&
        version.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '+' or '_');

    /// <summary>The path with links in its folders followed, so a data folder cannot hide in the program folder behind one.</summary>
    public static string Real(string path)
    {
        var full = Path.GetFullPath(path);
        var parent = Path.GetDirectoryName(full);
        if (string.IsNullOrEmpty(parent)) return full;
        var joined = Path.Combine(Real(parent), Path.GetFileName(full));
        try
        {
            FileSystemInfo info = Directory.Exists(joined) ? new DirectoryInfo(joined) : new FileInfo(joined);
            return info.ResolveLinkTarget(returnFinalTarget: true) is { } final ? Real(final.FullName) : joined;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return joined;
        }
    }
}
