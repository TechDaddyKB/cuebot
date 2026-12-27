using System.IO.Compression;
using System.Text.Json.Nodes;

namespace Cuebot.Tests.Transfer.Profile;

internal sealed record ProfileOptions(
    int ViewerCount = 8, int Version = 8, int HistoryCount = 0,
    bool Companions = false, bool HotJournal = false, bool MissingQuotes = false, bool Unknowns = false,
    bool DamagedRow = false, bool Truncated = false, bool Traversal = false,
    bool Duplicate = false, bool HighCompression = false,
    Action<JsonObject>? EditSettings = null, Action<JsonObject>? EditCommand = null);

/// <summary>Writes a synthetic source profile into a fresh test directory. Counts describe raw rows,
/// including pending viewers separately. Customize payloads before serialization, without changing IDs.
/// <c>Companions</c> leaves the newest committed rows only in a write-ahead log, <c>HotJournal</c> leaves unfinished
/// changes in the main file with the journal that undoes them; a reader must take the companions along.</summary>
internal sealed partial class ProfileMaker
{
    private static string Id(int n) => FormattableString.Invariant($"10000000-0000-4000-8000-{n:D12}");
    private static string Full(string name) => $"Orchard.Models.{name}, Orchard";
    private readonly ProfileOptions options;

    public string SettingsPath { get; }
    public string DatabasePath { get; }
    public string BackupPath { get; }
    public Dictionary<string, string> Secrets { get; } = new(StringComparer.Ordinal);
    public List<string> PrivateMarkers { get; } = [];
    public Dictionary<string, int> Counts { get; } = new(StringComparer.Ordinal);
    public Dictionary<string, long> CurrencySums { get; } = [];
    public Dictionary<string, long> PendingSums { get; } = [];

    public static ProfileMaker Write(string directory, ProfileOptions? options = null) => new(directory, options ?? new());

    private ProfileMaker(string directory, ProfileOptions options)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(options.ViewerCount);
        ArgumentOutOfRangeException.ThrowIfNegative(options.HistoryCount);
        if (options.Companions && options.HotJournal)
            throw new ArgumentException("A database has either a write-ahead log or a rollback journal.", nameof(options));
        this.options = options;
        Directory.CreateDirectory(directory);
        var stem = Path.Combine(directory, Id(1));
        SettingsPath = stem + ".miu3";
        DatabasePath = stem + ".db3";
        BackupPath = stem + ".miubackup";
        using (File.Open(DatabasePath, FileMode.CreateNew)) { }
        var settings = Settings();
        options.EditSettings?.Invoke(settings);
        foreach (var field in new[] { "CommandGroups", "Currency", "Inventory", "StreamPass", "Counters", "OverlayEndpointsV3", "OverlayWidgetsV3" })
            Counts[field] = settings[field] switch { JsonObject map => Entries(map), JsonArray list => list.Count, _ => 0 };
        Counts["Ranks"] = settings["Currency"]!.AsObject().Sum(c => c.Value is JsonObject o ? o["Ranks"]?.AsArray().Count ?? 0 : 0);
        Counts["InventoryItems"] = settings["Inventory"]!.AsObject().Sum(c => c.Value is JsonObject o && o["Items"] is JsonObject items ? Entries(items) : 0);
        File.WriteAllText(SettingsPath, settings.ToJsonString());
        Database();
        Pack();
    }

    private string Secret(string location)
    {
        var marker = "SECRET-" + location.Replace('.', '-') + "-END";
        Secrets.Add(location, marker);
        return marker;
    }

    // A key in otherwise ordinary words must have some sign a scanner can recognize.
    // Keep bare, unpredictable markers in login fields to test that those are actually omitted.
    private string TextKey(string location)
    {
        var marker = "live" + FormattableString.Invariant($"_{Secrets.Count:D6}_OrchardSample");
        Secrets.Add(location, marker);
        return marker;
    }

    private string Private(string marker)
    {
        PrivateMarkers.Add(marker);
        return marker;
    }

    private void Pack()
    {
        using var file = File.Create(BackupPath);
        using (var archive = new ZipArchive(file, ZipArchiveMode.Create, leaveOpen: true))
        {
            Stream Entry(string name, CompressionLevel level = CompressionLevel.Fastest)
            {
                var entry = archive.CreateEntry(name, level);
                entry.LastWriteTime = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
                return entry.Open();
            }

            void Copy(string path)
            {
                using var input = File.OpenRead(path);
                using var output = Entry(Path.GetFileName(path));
                input.CopyTo(output);
            }

            Copy(SettingsPath);
            Copy(DatabasePath);
            foreach (var suffix in CompanionSuffixes) Copy(DatabasePath + suffix);
            if (options.Duplicate) Copy(SettingsPath);
            if (options.Traversal) Entry("../escape.txt").Dispose();
            if (options.HighCompression)
            {
                // A bounded real deflate stream, never a multi-GB allocation.
                using var output = Entry("padding", CompressionLevel.Optimal);
                var block = new byte[65536];
                for (int i = 0; i < 256; i++) output.Write(block);
            }
        }
        if (options.Truncated) file.SetLength(file.Length / 2);
    }
}
