using Cuebot.Update;

namespace Cuebot.App.Updates;

/// <summary>Makes an unpacked version survive a power cut.</summary>
internal static class DurableFiles
{
    /// <summary>For tests: every path that reached the disk.</summary>
    internal static Action<string>? Synced { get; set; }

    /// <summary>Flushes every file and folder of a tree (or one file) and the folder that holds it.</summary>
    public static void SyncTree(string path)
    {
        if (File.Exists(path)) SyncFile(path);
        else
        {
            foreach (var file in Directory.EnumerateFiles(path, "*", SearchOption.AllDirectories)) SyncFile(file);
            foreach (var folder in Directory.EnumerateDirectories(path, "*", SearchOption.AllDirectories)) SyncFolder(folder);
            SyncFolder(path);
        }
        if (Path.GetDirectoryName(path) is { } parent) SyncFolder(parent);
    }

    private static void SyncFile(string path)
    {
        if (new FileInfo(path).LinkTarget is not null) return;
        // Windows flushes only through a handle that may write; there the unpacker and the copy leave files writable.
        using var handle = File.OpenHandle(path, FileMode.Open, OperatingSystem.IsWindows() ? FileAccess.ReadWrite : FileAccess.Read, FileShare.ReadWrite);
        RandomAccess.FlushToDisk(handle);
        Synced?.Invoke(path);
    }

    private static void SyncFolder(string path)
    {
        UnixFiles.SyncFolder(path);
        Synced?.Invoke(path);
    }
}
