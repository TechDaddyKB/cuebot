namespace Cuebot.App.ViewModels.Transfer;

/// <summary>Tells whether the backup, or the files in the other bot's folder, changed since they were read.</summary>
internal sealed record MoveSourceStamp(string Path, string Files)
{
    public static MoveSourceStamp Of(string path) => new(path, Read(path));

    /// <summary>Another file is there now. One that is gone, like a USB stick, is not: Cuebot has read all it needs.</summary>
    public bool Changed => Read(Path) is { Length: > 0 } now && now != Files;

    private static string Read(string path)
    {
        try
        {
            IEnumerable<string> files = [path];
            if (Directory.Exists(path)) files = Data(path).Concat(Directory.EnumerateDirectories(path).SelectMany(Data));
            else if (path.EndsWith(".miu3", StringComparison.OrdinalIgnoreCase) && System.IO.Path.GetDirectoryName(path) is { } folder)
                files = Data(folder).Where(f => string.Equals(Stem(f), Stem(path), StringComparison.OrdinalIgnoreCase));
            return string.Join('\n', files.Where(File.Exists).Order(StringComparer.Ordinal).Select(f => new FileInfo(f))
                .Select(f => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{f.FullName} {f.Length} {f.LastWriteTimeUtc.Ticks}")));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return "";
        }
    }

    private static string Stem(string file) => System.IO.Path.GetFileName(file).Split('.')[0];

    // Beside the database there can be "-wal" with its latest rows.
    private static IEnumerable<string> Data(string folder) => Directory.EnumerateFiles(folder)
        .Where(f => System.IO.Path.GetExtension(f).ToLowerInvariant() is ".miu3" or ".db3" or ".db3-wal");
}
