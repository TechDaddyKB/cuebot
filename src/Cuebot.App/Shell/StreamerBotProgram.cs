using System.ComponentModel;
using System.Diagnostics;

namespace Cuebot.App.Shell;

/// <summary>Whether Streamer.bot runs on this computer now, and the folder it runs from (Windows only: under Wine that is not certain).</summary>
public sealed record StreamerBotProgram(bool IsRunning, string? Folder)
{
    /// <summary>Asks the system. Not on the UI thread.</summary>
    public static StreamerBotProgram Find()
    {
        var running = false;
        string? folder = null;
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    // Linux cuts the name of a program under Wine after 15 characters.
                    if (process.ProcessName is not { } name || !new[] { "Streamer.bot", "Streamer.bot.ex", "Streamer.bot.exe" }.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                    running = true;
                    if (OperatingSystem.IsWindows() && Path.GetDirectoryName(process.MainModule?.FileName) is { } home && Directory.Exists(Path.Combine(home, "data"))) folder = home;
                }
                catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException) { }   // it ended, or runs as administrator
            }
        }
        return new(running, folder);
    }
}
