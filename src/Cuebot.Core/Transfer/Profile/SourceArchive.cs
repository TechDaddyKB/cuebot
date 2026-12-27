using System.Buffers.Binary;
using System.IO.Compression;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>
/// Unpacks the few known files of a backup into the working folder. Names in the archive never become paths, and sizes are
/// counted while unpacking.
/// </summary>
internal static class SourceArchive
{
    public const string SettingsExtension = ".miu3", DatabaseExtension = ".db3", ArchiveExtension = ".miubackup", PackageManifest = "manifest.json";
    public static readonly string[] Companions = ["-journal", "-wal", "-shm"];

    private const int EndRecord = 22;
    private const string What = "This backup file";

    /// <summary>Returns the profile's file name without its extension.</summary>
    public static async Task<string> UnpackAsync(FileStream file, SourceWorkFolder folder, SourceProfileLimits limits, Action<long> copied, CancellationToken cancel)
    {
        await CheckDirectoryAsync(file, limits, cancel).ConfigureAwait(false);
        try
        {
            file.Position = 0;
            using var zip = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
            var entries = Check(zip);
            var settings = Single(entries, SettingsExtension);
            var database = Single(entries, DatabaseExtension);
            if (settings is null && database is null)
            {
                throw new SourceProfileException(SourceProfileFailure.NotAProfile, entries.ContainsKey(PackageManifest)
                    ? "This is an export package, which this version of Cuebot cannot read yet. Use the other bot's own backup file."
                    : "This archive is not a backup of another bot that Cuebot can read.");
            }
            if (settings is null || database is null) throw Incomplete();
            var stem = Path.GetFileNameWithoutExtension(settings.Name);
            if (!stem.Equals(Path.GetFileNameWithoutExtension(database.Name), StringComparison.OrdinalIgnoreCase)) throw Incomplete();

            var total = 0L;
            await UnpackAsync(settings, SourceFiles.Settings, limits.SettingsBytes).ConfigureAwait(false);
            await UnpackAsync(database, SourceFiles.Database, limits.DatabaseBytes).ConfigureAwait(false);
            foreach (var companion in Companions)
                if (entries.TryGetValue(database.Name + companion, out var entry)) await UnpackAsync(entry, SourceFiles.Database + companion, limits.DatabaseBytes).ConfigureAwait(false);
            return stem;

            async Task UnpackAsync(ZipArchiveEntry entry, string name, long most)
            {
                await using var from = entry.Open();
                await using var to = SourceFiles.CreateNew(folder.File(name));
                var buffer = new byte[SourceFiles.CopyBytes];
                var size = 0L;
                var crc = uint.MaxValue;
                for (int read; (read = await from.ReadAsync(buffer, cancel).ConfigureAwait(false)) > 0;)
                {
                    size += read;
                    total += read;
                    if (size > most || total > limits.TotalBytes || (size > limits.RatioFromBytes && size / limits.Ratio > entry.CompressedLength)) throw SourceProfileException.TooLarge(What);
                    crc = Crc(crc, buffer.AsSpan(0, read));
                    await SourceFiles.WriteAsync(to, buffer.AsMemory(0, read), cancel).ConfigureAwait(false);
                    copied(total);
                }
                if (size != entry.Length || ~crc != entry.Crc32) throw SourceProfileException.Damaged(What);
            }
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or NotSupportedException or ArgumentException or OverflowException)
        {
            throw SourceProfileException.Damaged(What);
        }
    }

    public static SourceProfileException Incomplete() => new(SourceProfileFailure.Incomplete,
        "The settings file and the database of the profile must be together, with the same name. One of them is missing.");

    /// <summary>Reads the archive's own list size first, so a huge list is refused before it is loaded.</summary>
    private static async Task CheckDirectoryAsync(FileStream file, SourceProfileLimits limits, CancellationToken cancel)
    {
        var tail = new byte[(int)Math.Min(file.Length, EndRecord + ushort.MaxValue)];
        try
        {
            file.Position = file.Length - tail.Length;
            await file.ReadExactlyAsync(tail, cancel).ConfigureAwait(false);
        }
        catch (IOException)
        {
            throw SourceProfileException.Damaged(What);
        }
        var at = tail.AsSpan().LastIndexOf("PK\u0005\u0006"u8);
        if (at < 0 || at + EndRecord > tail.Length) throw SourceProfileException.Damaged(What);
        var end = tail.AsSpan(at);
        if (BinaryPrimitives.ReadUInt16LittleEndian(end[20..]) != end.Length - EndRecord) throw SourceProfileException.Damaged(What);
        // The largest values also stand for "see the 64-bit record", which a profile within the limits never needs.
        if (BinaryPrimitives.ReadUInt16LittleEndian(end[10..]) > limits.ArchiveEntries || BinaryPrimitives.ReadUInt16LittleEndian(end[8..]) > limits.ArchiveEntries
            || BinaryPrimitives.ReadUInt32LittleEndian(end[12..]) > limits.ArchiveDirectoryBytes)
            throw new SourceProfileException(SourceProfileFailure.TooLarge, "This archive has more files in it than a bot's backup has, so it was not read.");
    }

    private static Dictionary<string, ZipArchiveEntry> Check(ZipArchive zip)
    {
        var entries = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            const int kindMask = 0xF000, link = 0xA000;
            if (!IsPlainName(entry.FullName) || ((entry.ExternalAttributes >> 16) & kindMask) == link || !entries.TryAdd(entry.FullName, entry))
                throw new SourceProfileException(SourceProfileFailure.Unsafe, "This archive has folders, links or repeated names in it, which a bot's backup never has. It was not read.");
            if (entry.IsEncrypted) throw new SourceProfileException(SourceProfileFailure.Unsafe, "This archive is locked with a password, which a bot's backup never is. It was not read.");
        }
        return entries;
    }

    private static bool IsPlainName(string name) =>
        name.Length is > 0 and <= 255 && name.IndexOfAny(['/', '\\', ':']) < 0 && !name.Any(char.IsControl) && name[^1] is not ('.' or ' ') && name[0] != ' ';

    private static ZipArchiveEntry? Single(Dictionary<string, ZipArchiveEntry> entries, string extension)
    {
        var found = entries.Values.Where(e => e.Name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)).ToList();
        if (found.Count > 1) throw new SourceProfileException(SourceProfileFailure.SeveralProfiles, "This archive has more than one profile in it. Make a backup of one profile in the other bot.");
        return found.Count == 0 ? null : found[0];
    }

    private static readonly uint[] CrcTable = [.. Enumerable.Range(0, 256).Select(i =>
    {
        var c = (uint)i;
        for (var bit = 0; bit < 8; bit++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
        return c;
    })];

    private static uint Crc(uint crc, ReadOnlySpan<byte> data)
    {
        foreach (var b in data) crc = CrcTable[(byte)(crc ^ b)] ^ (crc >> 8);
        return crc;
    }
}
