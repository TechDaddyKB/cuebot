using System.Text.RegularExpressions;
using Cuebot.Update.Core;

namespace Cuebot.App.Updates;

/// <summary>Where this Cuebot is installed, as the updater sees it; injectable for tests.</summary>
public sealed record InstallEnvironment(PackageKind Package, string BaseDirectory, string? ProcessPath, string? AppImage, string DataRoot)
{
    public static InstallEnvironment Current(string dataRoot) => new(
        PackagingDetector.Detect(PackagingEnvironment.Current), AppContext.BaseDirectory, Environment.ProcessPath,
        Environment.GetEnvironmentVariable("APPIMAGE"), dataRoot);
}

/// <summary>What gets replaced, and the names next to it that a swap uses.</summary>
/// <param name="Inner">The tarball folder that is the program, when only that was installed ("lib").</param>
public sealed partial record InstallTarget(string Kind, string Target, string LaunchFile, string Helper, string? Inner = null)
{
    public static string HelperName => OperatingSystem.IsWindows() ? "cuebot-update.exe" : "cuebot-update";

    private string Sibling(string suffix)
    {
        // Cuebot.app becomes Cuebot.previous.app: Finder and codesign only treat a folder ending in .app as an app.
        var parent = Path.GetDirectoryName(Target)!;
        var name = Path.GetFileName(Target);
        return Kind == UpdateKinds.MacApp && name.EndsWith(".app", StringComparison.OrdinalIgnoreCase)
            ? Path.Combine(parent, name[..^4] + suffix + ".app")
            : Path.Combine(parent, name + suffix);
    }

    public string Staged => Sibling(".new");
    public string Previous => Sibling(".previous");
    public string FailedFor(string version) => Sibling($".failed-v{version}");

    /// <summary>
    /// Finds what to replace. Returns a reason instead when Cuebot must not replace it by itself; the streamer then gets the
    /// checked download and the steps. Nothing is replaced unless the whole folder is clearly Cuebot's own.
    /// </summary>
    public static (InstallTarget? Target, string? Reason) Resolve(InstallEnvironment env)
    {
        var baseDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(env.BaseDirectory));
        var helper = Path.Combine(baseDir, HelperName);
        InstallTarget target;
        switch (env.Package)
        {
            case PackageKind.AppImage:
            {
                if (string.IsNullOrEmpty(env.AppImage) || !File.Exists(env.AppImage)) return (null, "Cuebot cannot find its AppImage file.");
                var file = Path.GetFullPath(env.AppImage);
                if (File.ResolveLinkTarget(file, returnFinalTarget: true) is { } real) file = real.FullName;
                target = new InstallTarget(UpdateKinds.AppImage, file, file, helper);
                break;
            }
            case PackageKind.MacApp:
            {
                var at = baseDir.Replace('\\', '/').LastIndexOf(".app/Contents/", StringComparison.Ordinal);
                if (at < 0) return (null, "Cuebot is not running from its app.");
                var app = baseDir[..(at + 4)];
                if (app.StartsWith("/Volumes/", StringComparison.Ordinal)) return (null, "Cuebot is running from its disk image. Drag it into Applications first.");
                if (app.Contains("/AppTranslocation/", StringComparison.Ordinal))
                    return (null, "macOS runs Cuebot from a temporary place. Move it into Applications with the Finder first.");
                target = new InstallTarget(UpdateKinds.MacApp, app, env.ProcessPath ?? Path.Combine(baseDir, "Cuebot"), helper);
                break;
            }
            case PackageKind.WindowsZip or PackageKind.LinuxTarball:
            {
                if (env.ProcessPath is not { } process || !IsInside(process, baseDir)) return (null, "This Cuebot does not run from its own program folder.");
                if (!File.Exists(Path.Combine(baseDir, RuntimeFile))) return (null, "This Cuebot was built from source.");
                if (ForeignItem(baseDir) is { } foreign)
                    return (null, $"The program folder also holds \"{foreign}\", which is not part of Cuebot. Cuebot only replaces a folder of its own.");
                var root = baseDir;
                string? inner = null;
                if (env.Package == PackageKind.LinuxTarball)
                {
                    if (Path.GetFileName(baseDir) == "lib" && Path.GetDirectoryName(baseDir) is { } parent && IsTarballRoot(parent)) root = parent;
                    else inner = "lib";
                }
                target = new InstallTarget(UpdateKinds.Folder, root, process, helper, inner);
                break;
            }
            default:
                return (null, "This kind of install is not updated by Cuebot.");
        }

        if (!File.Exists(helper)) return (null, "This Cuebot has no update helper.");
        if (Path.GetDirectoryName(target.Target) is not { Length: > 0 } folder) return (null, "Cuebot is at the top of the disk.");
        if (target.Kind != UpdateKinds.AppImage)
        {
            if (new DirectoryInfo(target.Target).LinkTarget is not null) return (null, "The program folder is a link to another folder.");
            if (IsSpecialFolder(target.Target)) return (null, "Cuebot is unpacked straight into one of your own folders. Move it into a folder of its own first.");
            if (IsInside(env.DataRoot, target.Target) || SamePath(env.DataRoot, target.Target)) return (null, "Cuebot's data is kept in the program folder.");
        }
        if (!CanWrite(folder)) return (null, $"Cuebot may not change {folder}.");
        return (target, null);
    }

    private static string RuntimeFile => OperatingSystem.IsWindows() ? "coreclr.dll" : OperatingSystem.IsMacOS() ? "libcoreclr.dylib" : "libcoreclr.so";

    private static readonly HashSet<string> ProgramFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "Cuebot", "Cuebot.exe", "cuebot-update", "cuebot-update.exe", "createdump", "createdump.exe", "LICENSE", "THIRD-PARTY-NOTICES.md", ".DS_Store",
        "desktop.ini",
    };

    private static readonly HashSet<string> ProgramExtensions = new(StringComparer.OrdinalIgnoreCase) { ".dll", ".so", ".dylib", ".pdb", ".a", ".dbg" };

    private static readonly HashSet<string> ProgramFolders = new(StringComparer.OrdinalIgnoreCase) { "runtimes", "ffmpeg", "refs" };

    private static readonly HashSet<string> ShareNames = new(StringComparer.Ordinal) { "icons", "LICENSE", "THIRD-PARTY-NOTICES.md" };

    [GeneratedRegex("^[a-z]{2,3}(-[A-Za-z]{2,4})*$")]
    private static partial Regex CultureName();

    /// <summary>Something in the program folder that no Cuebot package has (someone unpacked Cuebot into Downloads), or null.</summary>
    internal static string? ForeignItem(string programFolder)
    {
        foreach (var file in Directory.EnumerateFiles(programFolder))
        {
            var name = Path.GetFileName(file);
            if (ProgramFiles.Contains(name) || ProgramExtensions.Contains(Path.GetExtension(name))) continue;
            if (name.EndsWith(".deps.json", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".runtimeconfig.json", StringComparison.OrdinalIgnoreCase)) continue;
            return name;
        }
        foreach (var dir in Directory.EnumerateDirectories(programFolder))
        {
            var name = Path.GetFileName(dir);
            if (ProgramFolders.Contains(name)) continue;
            if (CultureName().IsMatch(name) && Directory.EnumerateFileSystemEntries(dir).All(f => f.EndsWith(".resources.dll", StringComparison.OrdinalIgnoreCase))) continue;
            return name;
        }
        return null;
    }

    /// <summary>The unpacked tarball's top folder: exactly lib and share, and share is Cuebot's.</summary>
    private static bool IsTarballRoot(string folder)
    {
        if (!Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal).SequenceEqual(["lib", "share"])) return false;
        return Directory.EnumerateFileSystemEntries(Path.Combine(folder, "share")).Select(Path.GetFileName).All(n =>
            ShareNames.Contains(n!) || n!.StartsWith("io.github.cuebot.", StringComparison.Ordinal) || n.StartsWith("70-cuebot", StringComparison.Ordinal));
    }

    private static bool IsSpecialFolder(string path)
    {
        Environment.SpecialFolder[] special =
        [
            Environment.SpecialFolder.UserProfile, Environment.SpecialFolder.Desktop, Environment.SpecialFolder.DesktopDirectory,
            Environment.SpecialFolder.MyDocuments, Environment.SpecialFolder.ProgramFiles, Environment.SpecialFolder.ProgramFilesX86,
            Environment.SpecialFolder.ApplicationData, Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolder.Windows,
        ];
        var folders = special.Select(Environment.GetFolderPath).Where(f => f.Length > 0)
            .Append(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"));
        return folders.Any(f => SamePath(f, path));
    }

    private static readonly StringComparison PathComparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    internal static bool SamePath(string a, string b) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(a)), Path.TrimEndingDirectorySeparator(Path.GetFullPath(b)), PathComparison);

    internal static bool IsInside(string path, string folder) =>
        Path.GetFullPath(path).StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + Path.DirectorySeparatorChar, PathComparison);

    private static bool CanWrite(string folder)
    {
        var probe = Path.Combine(folder, $".cuebot-update-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(probe);
            Directory.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
