using System.Runtime.InteropServices;

namespace Cuebot.Update;

/// <summary>The few libc calls .NET has no API for. Nothing here does anything on Windows.</summary>
public static partial class UnixFiles
{
    /// <summary>Makes renames inside a folder reach the disk. Best effort.</summary>
    public static void SyncFolder(string folder)
    {
        if (OperatingSystem.IsWindows()) return;
        var fd = Open(folder, 0);
        if (fd < 0) return;
        _ = FSync(fd);
        _ = Close(fd);
    }

    /// <summary>rename(2) itself: unlike <see cref="File.Move(string, string)"/> it never falls back to copying.</summary>
    public static void RenameNoCopy(string from, string to)
    {
        if (Rename(from, to) == 0) return;
        var error = Marshal.GetLastPInvokeError();
        throw new IOException($"Could not rename {from} to {to}: {Marshal.GetPInvokeErrorMessage(error)}");
    }

    /// <summary>Asks a process to end (SIGTERM).</summary>
    public static void Terminate(int pid) => _ = Kill(pid, 15);

    [LibraryImport("libc", EntryPoint = "open", StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Open(string path, int flags);

    [LibraryImport("libc", EntryPoint = "fsync")]
    private static partial int FSync(int fd);

    [LibraryImport("libc", EntryPoint = "close")]
    private static partial int Close(int fd);

    [LibraryImport("libc", EntryPoint = "rename", SetLastError = true, StringMarshalling = StringMarshalling.Utf8)]
    private static partial int Rename(string from, string to);

    [LibraryImport("libc", EntryPoint = "kill")]
    private static partial int Kill(int pid, int signal);
}
