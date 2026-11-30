using System.ComponentModel;
using System.Diagnostics;

namespace Cuebot.Update;

internal interface IBundleVerifier
{
    /// <summary>Why the new bundle must not replace the current one, or null.</summary>
    string? Check(string current, string staged);
}

/// <summary>Asks macOS's own codesign: the new bundle is intact and from the team that signed the current one.</summary>
internal sealed class CodeSignVerifier : IBundleVerifier
{
    private const string CodeSign = "/usr/bin/codesign";

    public string? Check(string current, string staged)
    {
        if (current.Contains("/AppTranslocation/", StringComparison.Ordinal))
            return "macOS runs Cuebot from a temporary read-only place. Move Cuebot to the Applications folder first.";
        if (Run("--verify", "--deep", "--strict", staged) is not (0, _))
            return "The new Cuebot.app's code signature is not valid.";
        var running = TeamOf(current);
        var next = TeamOf(staged);
        // An ad-hoc signature has no team and proves nothing about who made it.
        if (running is null) return "This Cuebot.app is not signed by a developer team, so it cannot update itself.";
        return running == next ? null : "The new Cuebot.app is signed by a different developer team.";
    }

    private static string? TeamOf(string bundle) =>
        Run("--display", "--verbose=2", bundle) is (0, var output) ? ParseTeam(output) : null;

    internal static string? ParseTeam(string output)
    {
        const string key = "TeamIdentifier=";
        var line = output.Split('\n').Select(l => l.Trim()).FirstOrDefault(l => l.StartsWith(key, StringComparison.Ordinal));
        var team = line?[key.Length..];
        return team is { Length: > 0 } && team.All(char.IsAsciiLetterOrDigit) ? team : null;   // "not set" has a space
    }

    private static (int Code, string Output) Run(params string[] args)
    {
        try
        {
            var info = new ProcessStartInfo(CodeSign) { RedirectStandardError = true, RedirectStandardOutput = true, UseShellExecute = false };
            foreach (var arg in args) info.ArgumentList.Add(arg);
            using var process = Process.Start(info)!;
            var output = process.StandardOutput.ReadToEndAsync();
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            return (process.ExitCode, error + "\n" + output.Result);
        }
        catch (Win32Exception ex)
        {
            return (-1, ex.Message);
        }
    }
}
