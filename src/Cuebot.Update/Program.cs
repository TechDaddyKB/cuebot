using System.Reflection;

namespace Cuebot.Update;

/// <summary>Exit codes of <c>cuebot-update</c>.</summary>
internal static class ExitCode
{
    /// <summary>The new version is healthy, the rollback worked, or there was nothing to do.</summary>
    public const int Done = 0;
    public const int Usage = 1;
    /// <summary>The state file or its paths are not acceptable; nothing was touched.</summary>
    public const int Refused = 2;
    /// <summary>Nothing was renamed, or it was undone; the state file says why.</summary>
    public const int NotApplied = 3;
    /// <summary>The new version did not start; the old version is back.</summary>
    public const int RolledBack = 4;
    /// <summary>Stopped half way; <c>resume</c> can continue.</summary>
    public const int Incomplete = 5;
    /// <summary>Another helper is working on the same state.</summary>
    public const int Busy = 6;
}

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args is ["--version"])
        {
            Console.WriteLine(typeof(Program).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? "unknown");
            return ExitCode.Done;
        }
        if (args is not [var command and ("apply" or "rollback" or "resume"), var statePath])
        {
            Console.Error.WriteLine("Usage: cuebot-update apply|rollback|resume <update-state.json>, or cuebot-update --version");
            return ExitCode.Usage;
        }
        // The inherited working folder may be the program folder, which Windows would then not rename.
        statePath = Path.GetFullPath(statePath);
        Directory.SetCurrentDirectory(Path.GetTempPath());
        return Updater.Run(command, statePath, new UpdaterOptions { Login = new LoginResume(), Tell = UserMessage.Show });
    }
}
