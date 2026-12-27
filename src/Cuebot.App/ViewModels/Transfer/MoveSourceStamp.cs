using System.Security.Cryptography;
using Cuebot.Core.Transfer.Profile;

namespace Cuebot.App.ViewModels.Transfer;

/// <summary>File contents and dates, held only while the preview is open.</summary>
internal sealed record MoveSourceStamp(string Path, string Files)
{
    public static MoveSourceStamp Of(string path, CancellationToken cancel) => new(path, Read(path, cancel));

    // A removed USB stick is fine. An unreadable file still present is not.
    public bool Changed(CancellationToken cancel) => Read(Path, cancel) is { Length: > 0 } now && (now == "unreadable" || now != Files);

    private static string Read(string path, CancellationToken cancel)
    {
        try
        {
            var remaining = SourceProfileLimits.DefaultTotalBytes;
            var buffer = new byte[128 * 1024];
            var stamps = new List<string>();
            foreach (var file in Data(path).Order(StringComparer.Ordinal))
            {
                var info = new FileInfo(file);
                if (!info.Exists) continue;
                if (info.Length > remaining) return "unreadable";
                using var input = File.OpenRead(file);
                using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                while (input.Read(buffer) is > 0 and var size)
                {
                    cancel.ThrowIfCancellationRequested();
                    if ((remaining -= size) < 0) return "unreadable";
                    hash.AppendData(buffer, 0, size);
                }
                stamps.Add(FormattableString.Invariant($"{info.FullName} {info.LastWriteTimeUtc.Ticks} {Convert.ToHexString(hash.GetHashAndReset())}"));
            }
            return string.Join('\n', stamps);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "unreadable";
        }
    }

    private static IEnumerable<string> Data(string path)
    {
        if (Directory.Exists(path))
        {
            var settings = Settings(path).ToArray();
            if (settings.Length == 0) settings = [.. Settings(System.IO.Path.Combine(path, "Settings"))];
            if (settings.Length != 1) return settings;
            path = settings[0];
        }
        if (!File.Exists(path)) return [];
        using var input = File.OpenRead(path);
        if (input.ReadByte() == 'P' && input.ReadByte() == 'K') return [path];   // also a renamed archive
        var stem = System.IO.Path.GetFileNameWithoutExtension(path);
        var folder = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(path))!;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            System.IO.Path.GetFileName(path), stem + ".miu3", stem + ".db3", stem + ".db3-wal",
            stem + ".db3-journal", stem + ".db3-shm", stem + ".db3.rollback",
        };
        return Directory.EnumerateFiles(folder).Where(f => names.Contains(System.IO.Path.GetFileName(f)));

        static IEnumerable<string> Settings(string folder) => Directory.Exists(folder)
            ? Directory.EnumerateFiles(folder).Where(f => f.EndsWith(".miu3", StringComparison.OrdinalIgnoreCase)) : [];
    }
}
