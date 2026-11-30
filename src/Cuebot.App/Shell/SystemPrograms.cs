namespace Cuebot.App.Shell;

/// <summary>
/// Full paths of the system's own programs. Process.Start looks for a bare name next to Cuebot and in the working
/// directory first, so a file of that name there would be run instead.
/// </summary>
internal static class SystemPrograms
{
    /// <summary>Opens files, folders and links in the default app; null when there is none.</summary>
    public static string? Opener()
    {
        if (OperatingSystem.IsWindows()) return Existing(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"));
        if (OperatingSystem.IsMacOS()) return Existing("/usr/bin/open");
        // Not everywhere in /usr/bin (NixOS). In Flatpak it goes through the portal.
        return FindOnPath("xdg-open", Environment.GetEnvironmentVariable("PATH"));
    }

    /// <summary>Looks only in the absolute folders of <paramref name="path"/>: an empty or relative entry is the working directory.</summary>
    internal static string? FindOnPath(string program, string? path) => (path ?? "").Split(':')
        .Concat(["/usr/bin", "/bin"])
        .Where(folder => folder.StartsWith('/'))
        .Select(folder => Path.Combine(folder, program))
        .FirstOrDefault(IsExecutable);

    private static string? Existing(string file) => Path.IsPathFullyQualified(file) && File.Exists(file) ? file : null;

    private static bool IsExecutable(string file) => File.Exists(file) && (OperatingSystem.IsWindows()
        || (File.GetUnixFileMode(file) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0);
}
