using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security;
using System.Security.Principal;

namespace Cuebot.Update;

/// <summary>A running program. <see cref="Start"/> is Unix time in milliseconds, 0 when it cannot be read.</summary>
public sealed record RunningProgram(int Pid, string File, long Start, bool IsMine);

/// <summary>
/// The programs that run from a folder. No system reliably keeps such a folder from being renamed (Windows only refuses while a
/// file in it is open, and a running program's need not be): the program would go on with the new version's files.
/// </summary>
public static partial class RunningPrograms
{
    /// <summary>Those this user can see, without this process.</summary>
    public static IReadOnlyList<RunningProgram> In(string folder)
    {
        var real = UpdatePaths.Real(folder);
        var found = new List<RunningProgram>();
        foreach (var pid in Pids())
        {
            if (pid == Environment.ProcessId) continue;
            try
            {
                if (FileOf(pid) is not { Length: > 0 } file || !Path.IsPathFullyQualified(file)) continue;
                var realFile = UpdatePaths.IsInside(file, real) ? file : UpdatePaths.Real(file);
                if (UpdatePaths.IsInside(realFile, real)) found.Add(new RunningProgram(pid, realFile, StartOf(pid), IsMine(pid)));
            }
            catch (Exception ex) when (IsExpected(ex) || ex is ArgumentException)
            {
                // Ended just now (GetProcessById throws ArgumentException; Windows still lists a program that ended
                // while a handle to it is open, with its file), or somebody else's: not one to wait for.
            }
        }
        return found;
    }

    /// <summary>Asks it to end, then ends it; only while it is still that very program.</summary>
    public static void End(RunningProgram program, TimeSpan grace)
    {
        try
        {
            using var process = Process.GetProcessById(program.Pid);
            if (StartOf(program.Pid) != program.Start || FileOf(program.Pid) is not { } file || Path.GetFileName(file) != Path.GetFileName(program.File)) return;
            if (!OperatingSystem.IsWindows())
            {
                UnixFiles.Terminate(program.Pid);
                if (process.WaitForExit(grace)) return;
                if (StartOf(program.Pid) != program.Start) return;
            }
            process.Kill();
            process.WaitForExit(grace);
        }
        catch (Exception ex) when (IsExpected(ex) || ex is ArgumentException)
        {
            // Gone, or not ours to end.
        }
    }

    private static bool IsExpected(Exception ex) =>
        ex is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException or NotSupportedException or SecurityException or FormatException;

    private static long StartOf(int pid)
    {
        if (OperatingSystem.IsMacOS()) return MacInfo(pid) is { } info ? info.Start : 0;
        using var process = Process.GetProcessById(pid);
        return OperatingSystem.IsLinux() ? LinuxStart(pid, process) : UpdateProcess.StartTimeOf(process);
    }

    /// <summary>.NET's computed time moves between reads; the boot-relative one does not, so two reads of one process agree.</summary>
    private static long LinuxStart(int pid, Process process) => Starts.GetOrAdd((pid, StatStart(pid)), _ => UpdateProcess.StartTimeOf(process));

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(int, string), long> Starts = new();

    private static string StatStart(int pid)
    {
        var stat = File.ReadAllText($"/proc/{pid.ToString(CultureInfo.InvariantCulture)}/stat");
        var fields = stat[(stat.LastIndexOf(')') + 2)..].Split(' ');
        return fields.Length > 19 ? fields[19] : "";
    }

    private static string? FileOf(int pid)
    {
        if (OperatingSystem.IsWindows()) return WindowsFile(pid);
        if (OperatingSystem.IsMacOS()) return MacFile(pid);
        return new FileInfo($"/proc/{pid.ToString(CultureInfo.InvariantCulture)}/exe").LinkTarget;
    }

    private static bool IsMine(int pid)
    {
        if (OperatingSystem.IsWindows()) return WindowsIsMine(pid);
        if (OperatingSystem.IsMacOS()) return MacInfo(pid) is { } info && info.User == GetEUid();
        var uid = File.ReadLines($"/proc/{pid.ToString(CultureInfo.InvariantCulture)}/status").First(l => l.StartsWith("Uid:", StringComparison.Ordinal)).Split('\t', StringSplitOptions.RemoveEmptyEntries);
        return uint.Parse(uid[2], CultureInfo.InvariantCulture) == GetEUid();   // Uid: real, effective, ...
    }

    private static int[] Pids()
    {
        if (OperatingSystem.IsMacOS()) return MacPids();
        var processes = Process.GetProcesses();
        var pids = processes.Select(p => p.Id).ToArray();
        foreach (var process in processes) process.Dispose();
        return pids;
    }

    [LibraryImport("libc", EntryPoint = "geteuid")]
    private static partial uint GetEUid();

    // ---- macOS: libproc itself, which needs no rights to the process, unlike what .NET does for its modules ----

    private static int[] MacPids()
    {
        var room = 4096;
        while (true)
        {
            var pids = new int[room];
            var count = ProcListAllPids(pids, room * sizeof(int));
            if (count < room) return count <= 0 ? [] : pids[..count];
            room *= 2;   // the list was full: there may be more
        }
    }

    private static string? MacFile(int pid)
    {
        var buffer = new byte[4096];   // PROC_PIDPATHINFO_MAXSIZE
        var length = ProcPidPath(pid, buffer, (uint)buffer.Length);
        return length > 0 ? System.Text.Encoding.UTF8.GetString(buffer, 0, length) : null;   // 0: it ended, or EPERM
    }

    private static (uint User, long Start)? MacInfo(int pid)
    {
        const int bsdInfo = 3, size = 136;   // PROC_PIDTBSDINFO, struct proc_bsdinfo
        var info = new byte[size];
        if (ProcPidInfo(pid, bsdInfo, 0, info, size) != size) return null;
        return (BitConverter.ToUInt32(info, 20), (long)(BitConverter.ToUInt64(info, 120) * 1000 + BitConverter.ToUInt64(info, 128) / 1000));
    }

    [LibraryImport("libproc", EntryPoint = "proc_listallpids")]
    private static partial int ProcListAllPids([Out] int[] buffer, int size);

    [LibraryImport("libproc", EntryPoint = "proc_pidpath")]
    private static partial int ProcPidPath(int pid, [Out] byte[] buffer, uint size);

    [LibraryImport("libproc", EntryPoint = "proc_pidinfo")]
    private static partial int ProcPidInfo(int pid, int flavor, ulong arg, [Out] byte[] buffer, int size);

    // ---- Windows ----

    private const uint QueryLimitedInformation = 0x1000;

    /// <summary>Needs fewer rights than Process.MainModule, and is the path as it is on the disk.</summary>
    [SupportedOSPlatform("windows")]
    private static string? WindowsFile(int pid)
    {
        var handle = OpenProcess(QueryLimitedInformation, false, pid);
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

    [SupportedOSPlatform("windows")]
    private static bool WindowsIsMine(int pid)
    {
        const uint tokenQuery = 8;
        var handle = OpenProcess(QueryLimitedInformation, false, pid);
        if (handle == 0) return false;
        try
        {
            if (!OpenProcessToken(handle, tokenQuery, out var token)) return false;
            try
            {
                using var theirs = new WindowsIdentity(token);
                using var mine = WindowsIdentity.GetCurrent();
                return theirs.User is { } user && user == mine.User;
            }
            finally
            {
                CloseHandle(token);
            }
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

    [LibraryImport("advapi32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool OpenProcessToken(nint process, uint access, out nint token);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);
}
