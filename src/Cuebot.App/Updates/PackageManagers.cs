using System.Diagnostics;
using Cuebot.App.Diagnostics;
using Cuebot.App.Shell;

namespace Cuebot.App.Updates;

/// <summary>Installs that are updated by someone else: the Flatpak software center and the Arch package manager.</summary>
public static class PackageManagers
{
    public const string FlatpakId = "io.github.cuebot.Cuebot";

    /// <summary>Where the Flatpak is installed from so that it updates.</summary>
    public const string FlatpakRefUrl = "https://techdaddykb.github.io/cuebot/flatpak/" + FlatpakId + ".flatpakref";

    /// <summary>Where Arch has it. Named in full: a bare name would also be looked for in the working directory.</summary>
    internal const string Pacman = "/usr/bin/pacman";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>The software center's page for Cuebot (inside the sandbox, through the desktop portal).</summary>
    public static void OpenSoftwareCenter()
    {
        try
        {
            if (SystemPrograms.Opener() is not { } opener) return;
            var info = new ProcessStartInfo(opener) { UseShellExecute = false };
            info.ArgumentList.Add("appstream://" + FlatpakId);
            Process.Start(info)?.Dispose();
        }
        catch (System.ComponentModel.Win32Exception) { }   // the text says what to do
    }

    public const string FlatpakInstructions =
        "Update with your software center, or with \"flatpak update\". If it shows no update for Cuebot, yours was installed from a downloaded file: " +
        "uninstall it there (keep its data), then install it once from the link below. Your data stays where it is.";

    /// <summary>
    /// The command that updates the installed package, or null when it cannot be worked out. The AUR is only named when the
    /// package really is there (<paramref name="inAur"/>, from the signed index) and this one did not come from a repository.
    /// </summary>
    public static async Task<string?> UpdateCommandAsync(IProcessRunner processes, string baseDirectory, bool inAur, Func<string, bool> onPath)
    {
        var program = Path.Combine(baseDirectory, "Cuebot");
        var owner = await AskAsync(processes, "-Qqo", program).ConfigureAwait(false);
        if (owner is not { Length: > 0 } package || !package.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '+' or '@')) return null;
        // -Qm lists packages that no configured repository has: built from the AUR, or by hand.
        if (await AskAsync(processes, "-Qqm", package).ConfigureAwait(false) != package) return "sudo pacman -Syu";
        if (!inAur || package is not ("cuebot" or "cuebot-bin")) return null;
        return new[] { "yay", "paru" }.FirstOrDefault(onPath) is { } helper ? $"{helper} -Syu {package}" : null;
    }

    private static async Task<string?> AskAsync(IProcessRunner processes, params string[] args)
    {
        try
        {
            var result = await processes.RunAsync(Pacman, args, Timeout).ConfigureAwait(false);
            return result.ExitCode == 0 ? result.Output.Trim() : "";
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or IOException)
        {
            return null;   // no pacman here
        }
    }

    public static bool OnPath(string program) => (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
        .Any(folder => folder.Length > 0 && File.Exists(Path.Combine(folder, program)));
}
