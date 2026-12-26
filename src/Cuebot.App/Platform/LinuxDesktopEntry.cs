using System.Text;
using Cuebot.App.Updates;

namespace Cuebot.App.Platform;

/// <summary>
/// Gives Cuebot's windows their icon on Linux. A Wayland desktop shows the icon of the .desktop file named after the
/// window's app id. Packages install that file; a bare AppImage installs nothing, so Cuebot writes one (and the icon) in
/// the user's data folder when it runs as an AppImage, and keeps it pointing at the AppImage.
/// </summary>
public static class LinuxDesktopEntry
{
    /// <summary>The app id of the packages: the name of packaging/linux/io.github.cuebot.Cuebot.desktop.</summary>
    public const string PackageId = "io.github.cuebot.Cuebot";

    /// <summary>
    /// The AppImage has an id of its own, so the file it leaves in the user's folder never hides the one of a Flatpak or
    /// a system package. The same id is in packaging/linux/build-appimage.sh.
    /// </summary>
    public const string AppImageId = PackageId + ".AppImage";

    /// <summary>Marks a file as Cuebot's. A file without this line is never changed.</summary>
    public const string Marker = "X-Cuebot-AppImage=true";

    /// <summary>The Wayland app id and X11 WM_CLASS for this copy of Cuebot.</summary>
    public static string AppIdFor(PackageKind package) => package == PackageKind.AppImage ? AppImageId : PackageId;

    /// <summary>Writes or refreshes the AppImage's desktop file and icon. Never throws: a missing icon must not stop Cuebot.</summary>
    /// <returns>What went wrong, or null.</returns>
    public static string? Refresh(PackageKind package, Func<string, string?> env, string baseDirectory)
    {
        if (package != PackageKind.AppImage) return null;
        try
        {
            // The variables are inherited, so they can be those of another AppImage that started this Cuebot.
            if (env("APPIMAGE") is not { Length: > 0 } appImage || !Path.IsPathFullyQualified(appImage) || !File.Exists(appImage)
                || appImage.Any(char.IsControl)
                || env("APPDIR") is not { Length: > 0 } appDir || !InstallTarget.IsInside(baseDirectory, appDir)
                || DataHome(env) is not { } dataHome)
                return null;
            Write(appImage, appDir, dataHome);
            return null;
        }
        catch (Exception ex)
        {
            return $"Could not add Cuebot's icon to your desktop: {ex.Message}";
        }
    }

    private static void Write(string appImage, string appDir, string dataHome)
    {
        var applications = Path.Combine(dataHome, "applications");
        var entry = Path.Combine(applications, AppImageId + ".desktop");
        var current = File.Exists(entry) ? File.ReadAllText(entry) : null;
        if (new FileInfo(entry).LinkTarget is not null || (current is not null && !Lines(current).Contains(Marker))) return;

        // The icon first, so it is there when the desktop notices the new file.
        var icon = Path.Combine(dataHome, "icons", "hicolor", "256x256", "apps", AppImageId + ".png");
        var bundledIcon = File.ReadAllBytes(Path.Combine(appDir, PackageId + ".png"));
        var iconExists = new FileInfo(icon) is { Exists: true } or { LinkTarget: not null };
        if (!iconExists || (current is not null && new FileInfo(icon).LinkTarget is null && !File.ReadAllBytes(icon).AsSpan().SequenceEqual(bundledIcon)))
            Replace(icon, bundledIcon);

        var wanted = Compose(File.ReadAllText(Path.Combine(appDir, PackageId + ".desktop")), appImage, IsInMenu(applications, entry, appImage));
        if (wanted != current) Replace(entry, new UTF8Encoding(false).GetBytes(wanted));
    }

    /// <summary>The bundled desktop file, started through the AppImage.</summary>
    internal static string Compose(string bundled, string appImage, bool hidden)
    {
        string[] replaced = ["Exec", "TryExec", "Icon", "StartupWMClass", "NoDisplay"];
        var kept = Lines(bundled).Where(l => l.Length > 0 && !replaced.Contains(l.Split('=')[0].Trim()));
        string[] added =
        [
            // GNOME looks for the program before it turns %% into %, and drops the file when it is not there; env always is.
            $"Exec={(appImage.Contains('%') ? "env " : "")}{QuoteExec(appImage)}",
            $"TryExec={appImage.Replace("\\", "\\\\")}",   // no menu entry once the AppImage is gone
            $"Icon={AppImageId}",
            $"StartupWMClass={AppImageId}",
            .. hidden ? (string[])["NoDisplay=true"] : [],
            "# Cuebot keeps this file up to date. Remove the next line to change the file yourself.",
            Marker,
        ];
        return string.Join('\n', kept.Concat(added)) + "\n";
    }

    /// <summary>A path as the Exec key wants it: quoted for the command line, then escaped as a desktop file string.</summary>
    internal static string QuoteExec(string path)
    {
        var quoted = new StringBuilder("\"");
        foreach (var c in path)
        {
            if (c is '"' or '`' or '$' or '\\') quoted.Append('\\');
            quoted.Append(c);
            if (c == '%') quoted.Append('%');
        }
        return quoted.Append('"').Replace("\\", "\\\\").ToString();
    }

    /// <summary>A tool such as Gear Lever or AppImageLauncher already put this AppImage in the menu: once is enough.</summary>
    private static bool IsInMenu(string applications, string entry, string appImage) =>
        Directory.Exists(applications) && Directory.EnumerateFiles(applications, "*.desktop").Any(file =>
            file != entry && File.Exists(file) && Lines(File.ReadAllText(file)).Any(l => l.StartsWith("Exec=", StringComparison.Ordinal)
                && (l.Contains(appImage, StringComparison.Ordinal) || l.Contains(QuoteExec(appImage), StringComparison.Ordinal))));

    private static string[] Lines(string text) => text.ReplaceLineEndings("\n").Split('\n');

    private static string? DataHome(Func<string, string?> env)
    {
        // The specification says to ignore a relative XDG_DATA_HOME.
        if (env("XDG_DATA_HOME") is { Length: > 0 } data && Path.IsPathFullyQualified(data)) return data;
        return env("HOME") is { Length: > 0 } home && Path.IsPathFullyQualified(home) ? Path.Combine(home, ".local", "share") : null;
    }

    private static void Replace(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = $"{path}.{Environment.ProcessId}.tmp";
        try
        {
            File.WriteAllBytes(temp, content);
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
