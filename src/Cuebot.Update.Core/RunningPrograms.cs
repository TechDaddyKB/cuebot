using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Cuebot.Update;

/// <summary>
/// The programs that run from a folder. No system keeps such a folder from being renamed (Windows only refuses while a file
/// in it is open, and a running program's file is not): the program would go on with the new version's files.
/// </summary>
public static partial class RunningPrograms
{
    /// <summary>Those this user can see, without this process.</summary>
    public static IReadOnlyList<(int Pid, string File)> In(string folder)
    {
        var real = UpdatePaths.Real(folder);
        var found = new List<(int, string)>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                int pid;
                string? file;
                try
                {
                    pid = process.Id;
                    if (pid == Environment.ProcessId) continue;
                    file = OperatingSystem.IsWindows() ? WindowsFile(pid)
                        : OperatingSystem.IsLinux() ? new FileInfo($"/proc/{pid.ToString(CultureInfo.InvariantCulture)}/exe").LinkTarget
                        : process.MainModule?.FileName;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException or NotSupportedException)
                {
                    continue;   // ended just now, or somebody else's
                }
                if (string.IsNullOrEmpty(file) || !Path.IsPathFullyQualified(file)) continue;
                if (UpdatePaths.IsInside(file, real) || UpdatePaths.IsInside(UpdatePaths.Real(file), real)) found.Add((pid, file));
            }
        }
        return found;
    }

    /// <summary>Needs fewer rights than Process.MainModule, and is the path as it is on the disk.</summary>
    [SupportedOSPlatform("windows")]
    private static string? WindowsFile(int pid)
    {
        const uint queryLimitedInformation = 0x1000;
        var handle = OpenProcess(queryLimitedInformation, false, pid);
        if (handle == 0) return null;
        try
        {
            var buffer = new char[32768];
            var length = (uint)buffer.Length;
            return QueryFullProcessImageName(handle, 0, buffer, ref length) ? new string(buffer, 0, (int)length) : null;
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    [LibraryImport("kernel32.dll")]
    private static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, int pid);

    [LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", StringMarshalling = StringMarshalling.Utf16)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool QueryFullProcessImageName(nint process, uint flags, [Out] char[] name, ref uint size);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
