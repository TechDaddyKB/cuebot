using System.Runtime.Versioning;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace Cuebot.Update;

internal interface ILoginResume
{
    /// <summary>Has the next login of this user run <c>resume</c> once.</summary>
    void Register(string statePath, Action<string> log);
    void Remove(string statePath);
}

internal sealed class NoLoginResume : ILoginResume
{
    public static NoLoginResume Instance { get; } = new();
    public void Register(string statePath, Action<string> log) { }
    public void Remove(string statePath) { }
}

/// <summary>
/// A per-user, one-shot entry that finishes a swap cut off by a power cut: RunOnce on Windows, an autostart file on Linux, a
/// LaunchAgent on macOS. It is written just before the renames and removed as soon as they are done; a helper started by it
/// removes it before anything else and never writes it again, so it cannot repeat itself. It only ever names a copy of this
/// helper in a folder that belongs to the user alone, next to the state file, and is not written at all when that folder or
/// the paths are not plain: nobody else can decide what a login runs.
/// </summary>
/// <param name="home">The user's home folder; null is the real one (tests).</param>
/// <param name="configHome">Linux's configuration folder (tests); null is XDG_CONFIG_HOME or ~/.config.</param>
internal sealed class LoginResume(string? home = null, string? configHome = null) : ILoginResume
{
    /// <summary>One per data folder, so that two Cuebots do not take each other's away.</summary>
    /// <remarks>
    /// FNV-1a: it only has to differ. .NET's own hashes load the system's OpenSSL on Linux, and where they find none the helper
    /// would end right after Cuebot has closed.
    /// </remarks>
    internal static string NameFor(string statePath)
    {
        var hash = 14695981039346656037UL;
        foreach (var b in Encoding.UTF8.GetBytes(statePath)) hash = unchecked((hash ^ b) * 1099511628211UL);
        return $"cuebot-update-resume-{hash:x16}";
    }

    private const string RunOnce = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";

    private string Home => home ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

    internal string EntryFile(string statePath) => OperatingSystem.IsMacOS()
        ? Path.Combine(Home, "Library", "LaunchAgents", NameFor(statePath) + ".plist")
        : Path.Combine(configHome ?? (home is null && Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") is { Length: > 0 } c && Path.IsPathFullyQualified(c) ? c : Path.Combine(Home, ".config")),
            "autostart", NameFor(statePath) + ".desktop");

    public void Register(string statePath, Action<string> log)
    {
        try
        {
            if (Environment.ProcessPath is not { } self || !File.Exists(self)) return;
            // A shared program in /tmp may be gone after a restart: a copy next to the state file.
            var folder = Path.Combine(Path.GetDirectoryName(statePath)!, "resume");
            if (!IsPlain(statePath) || !IsPlain(folder) || UpdatePaths.IsLink(folder))
            {
                log("Not finished by itself after a power cut: the path is not a plain one.");
                return;
            }
            PrepareFolder(folder);
            var copy = Path.Combine(folder, UpdatePaths.HelperFileName);
            if (UpdatePaths.IsLink(copy)) return;
            File.Copy(self, copy, overwrite: true);
            if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(copy, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            if (OperatingSystem.IsWindows()) RegisterWindows(copy, statePath);
            else WriteEntry(EntryFile(statePath), OperatingSystem.IsMacOS() ? LaunchAgent(copy, statePath) : Autostart(copy, statePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException)
        {
            log("Not finished by itself after a power cut: " + ex.Message);   // Opening Cuebot finishes it as well.
        }
    }

    public void Remove(string statePath)
    {
        try
        {
            if (OperatingSystem.IsWindows()) RemoveWindows(statePath);
            else if (File.Exists(EntryFile(statePath))) File.Delete(EntryFile(statePath));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SecurityException) { }
    }

    /// <summary>Characters with a meaning in an entry file, a shell or the registry: such a path is never written there.</summary>
    internal static bool IsPlain(string path) =>
        Path.IsPathFullyQualified(path) && !path.Any(c => char.IsControl(c) || c is '"' or '\'' or '`' or '$' or '%' or '<' or '>' or '|' or ';' or '&' or '*' or '?' || (c == '\\' && !OperatingSystem.IsWindows()));

    private static void PrepareFolder(string folder)
    {
        if (OperatingSystem.IsWindows())
        {
            Directory.CreateDirectory(folder);
            return;
        }
        const UnixFileMode mine = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        Directory.CreateDirectory(folder, mine);
        File.SetUnixFileMode(folder, mine);   // fails when the folder is somebody else's
        const UnixFileMode others = UnixFileMode.GroupWrite | UnixFileMode.OtherWrite;
        // Whoever can rename a folder above it could put another program there (a sticky folder does not allow that).
        for (var parent = Path.GetDirectoryName(folder); parent is not null; parent = Path.GetDirectoryName(parent))
        {
            var mode = File.GetUnixFileMode(parent);
            if ((mode & others) != 0 && (mode & UnixFileMode.StickyBit) == 0) throw new UnauthorizedAccessException($"Others can change {parent}.");
        }
    }

    private static void WriteEntry(string path, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        if (UpdatePaths.IsLink(path)) throw new IOException($"{path} is a link.");
        using (var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            file.Write(Encoding.UTF8.GetBytes(text));
            file.Flush(flushToDisk: true);
        }
        UnixFiles.SyncFolder(Path.GetDirectoryName(path)!);
    }

    internal static string Autostart(string helper, string statePath) =>
        $"[Desktop Entry]\nType=Application\nName=Finish the Cuebot update\nExec=\"{helper}\" resume \"{statePath}\"\nNoDisplay=true\nTerminal=false\n";

    internal static string LaunchAgent(string helper, string statePath) =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\"><dict>" +
        $"<key>Label</key><string>{NameFor(statePath)}</string><key>RunAtLoad</key><true/><key>ProgramArguments</key><array>" +
        $"<string>{SecurityElement.Escape(helper)}</string><string>resume</string><string>{SecurityElement.Escape(statePath)}</string></array></dict></plist>\n";

    [SupportedOSPlatform("windows")]
    private static void RegisterWindows(string helper, string statePath)
    {
        using var key = Registry.CurrentUser.CreateSubKey(RunOnce);
        key.SetValue(NameFor(statePath), $"\"{helper}\" resume \"{statePath}\"");
        key.Flush();
    }

    [SupportedOSPlatform("windows")]
    private static void RemoveWindows(string statePath)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunOnce, writable: true);
        key?.DeleteValue(NameFor(statePath), throwOnMissingValue: false);
    }
}
