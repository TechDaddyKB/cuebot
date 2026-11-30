using System.ComponentModel;
using System.Diagnostics;

namespace Cuebot.Update;

/// <summary>Recognising a process again by its number and start time.</summary>
public static class UpdateProcess
{
    /// <summary>The computed start time moves a little between reads (clock adjustments on Linux).</summary>
    private const long ToleranceMilliseconds = 2000;

    /// <summary>For <see cref="UpdateState.WaitPidStart"/>: Unix time in milliseconds, or 0 when it cannot be read.</summary>
    public static long StartTimeOf(Process process)
    {
        try
        {
            return new DateTimeOffset(process.StartTime.ToUniversalTime()).ToUnixTimeMilliseconds();
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
        {
            return 0;
        }
    }

    /// <summary>Whether that very process still runs. When its start time cannot be read, its number decides.</summary>
    public static bool IsRunning(int pid, long start)
    {
        if (pid <= 0) return false;
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.HasExited || IsZombie(pid)) return false;
            var actual = StartTimeOf(process);
            return start == 0 || actual == 0 || Math.Abs(actual - start) <= ToleranceMilliseconds;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            return false;
        }
        catch (Win32Exception)
        {
            return true;   // It exists, but is not ours to look at.
        }
    }

    /// <summary>An ended process nobody collected (a container without an init) still has its number.</summary>
    private static bool IsZombie(int pid)
    {
        if (!OperatingSystem.IsLinux()) return false;
        try
        {
            var stat = File.ReadAllText($"/proc/{pid}/stat");
            var end = stat.LastIndexOf(')');
            return end >= 0 && end + 2 < stat.Length && stat[end + 2] is ('Z' or 'X');
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
