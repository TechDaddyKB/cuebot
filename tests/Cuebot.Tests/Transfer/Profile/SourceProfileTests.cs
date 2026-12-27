using System.Globalization;
using System.IO.Compression;
using System.Text.Json.Nodes;
using Microsoft.Data.Sqlite;

namespace Cuebot.Tests.Transfer.Profile;

public sealed class SourceProfileTests
{
    private static SqliteConnection Open(SourceProfile profile)
    {
        var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = profile.DatabasePath, Pooling = false, Mode = SqliteOpenMode.ReadOnly,
        }.ToString());
        db.Open();
        return db;
    }

    private static string[] Read(SqliteConnection db, string sql)
    {
        using var cmd = db.CreateCommand();
        cmd.CommandText = sql;
        using var rows = cmd.ExecuteReader();
        var values = new List<string>();
        while (rows.Read()) values.Add(rows.GetString(0));
        return values.ToArray();
    }

    [Fact]
    public void CountsAndBalancesMatchStoredData()
    {
        using var dir = new TempDir();
        var profile = SourceProfile.Write(dir.Path);
        using var db = Open(profile);
        Assert.Equal("ok", Assert.Single(Read(db, "PRAGMA integrity_check")));
        var settings = JsonNode.Parse(File.ReadAllText(profile.SettingsPath))!;
        Assert.Equal(8, settings["Version"]!.GetValue<int>());
        Assert.Equal(Path.GetFileNameWithoutExtension(profile.DatabasePath), settings["ID"]!.ToString());
        Assert.Equal(2, profile.Counts["Ranks"]);
        Assert.Equal(4, profile.Counts["OverlayWidgetsV3"]);
        Assert.Equal(2, profile.Counts["Currency"]);
        Assert.Equal(1, profile.Counts["InventoryItems"]);
        Assert.Equal(new[] { "1", "4", "9" }, Read(db, "SELECT ID FROM Quotes ORDER BY ID"));
        Assert.Single(Read(db, "SELECT ID FROM Quotes WHERE DateTime IS NULL"));
        Assert.Single(Read(db, "SELECT TwitchID FROM Users GROUP BY TwitchID HAVING COUNT(TwitchID)>1"));
        Assert.Empty(Read(db, "SELECT ID FROM Commands WHERE ID<>json_extract(Data,'$.ID') OR TypeID<>json_extract(Data,'$.Type')"));
        foreach (var table in new[] { "Users", "ImportedUsers", "Commands", "Quotes", "Statistics" })
            Assert.Equal(profile.Counts[table], Read(db, $"SELECT ID FROM {table}").Length);
        foreach (var (table, sums) in new[] { ("Users", profile.CurrencySums), ("ImportedUsers", profile.PendingSums) })
        {
            Assert.Equal(2, sums.Count);
            foreach (var (id, expected) in sums)
            {
                using var cmd = db.CreateCommand();
                cmd.CommandText = $"SELECT sum(value) FROM {table} t, json_each(t.Data,'$.CurrencyAmounts') WHERE key=$id";
                cmd.Parameters.AddWithValue("$id", id);
                Assert.Equal(expected, cmd.ExecuteScalar());
            }
        }
        var commands = Read(db, "SELECT Data FROM Commands").Select(s => JsonNode.Parse(s)!).ToList();
        var steps = commands.SelectMany(c => c["Actions"]!.AsArray()).ToList();
        Assert.Equal(profile.Counts["Actions"], steps.Count);
        Assert.Equal(Enumerable.Range(1, 57).Except([15, 16]), steps.Select(s => s!["Type"]!.GetValue<int>()).Distinct().Order());
        var requirements = commands.Single(c => c["Type"]!.GetValue<int>() == 1)["Requirements"]!["Requirements"]!.AsArray();
        Assert.Equal(8, requirements.Select(r => r!["$type"]!.ToString()).Distinct().Count());
        Assert.Equal(profile.Counts["Requirements"], requirements.Count);
    }

    [Fact]
    public void BackupIsReproducibleAndContainsEveryMarker()
    {
        using var first = new TempDir();
        using var second = new TempDir();
        var options = new ProfileOptions(HistoryCount: 2, Unknowns: true, DamagedRow: true);
        var profile = SourceProfile.Write(first.Path, options);
        var other = SourceProfile.Write(second.Path, options);
        Assert.Equal(File.ReadAllBytes(profile.BackupPath), File.ReadAllBytes(other.BackupPath));
        using var zip = ZipFile.OpenRead(profile.BackupPath);
        Assert.Equal(2, zip.Entries.Count);
        foreach (var path in new[] { profile.SettingsPath, profile.DatabasePath })
        {
            using var stream = zip.GetEntry(Path.GetFileName(path))!.Open();
            using var copy = new MemoryStream();
            stream.CopyTo(copy);
            Assert.Equal(File.ReadAllBytes(path), copy.ToArray());
        }
        using var db = Open(profile);
        // Read raw TEXT cells because SQLite can split a marker across overflow pages.
        var cells = Read(db, """
            SELECT Data FROM Commands UNION ALL SELECT Data FROM Users UNION ALL SELECT Data FROM ImportedUsers
            UNION ALL SELECT SettingsJSON FROM SettingsBackupHistory UNION ALL SELECT Value FROM FutureData
            """);
        var raw = File.ReadAllText(profile.SettingsPath) + string.Join('\n', cells);
        Assert.Equal(profile.Secrets.Count, profile.Secrets.Values.Distinct().Count());
        Assert.True(profile.Secrets.Count > 600);
        Assert.Equal(17, profile.PrivateMarkers.Count);
        foreach (var marker in profile.Secrets.Values.Concat(profile.PrivateMarkers))
            Assert.Contains(marker, raw, StringComparison.Ordinal);
        Assert.Equal(2, Read(db, "SELECT ID FROM SettingsBackupHistory").Length);
        Assert.Single(Read(db, "SELECT ID FROM Commands WHERE NOT json_valid(Data)"));
    }

    [Theory]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(9)]
    public void CanVaryVersionAndSchema(int version)
    {
        using var dir = new TempDir();
        var profile = SourceProfile.Write(dir.Path, new(Version: version, MissingQuotes: true, Unknowns: true));
        using var db = Open(profile);
        Assert.Empty(Read(db, "SELECT name FROM sqlite_master WHERE name='Quotes'"));
        Assert.Single(Read(db, "SELECT ID FROM Commands WHERE Data LIKE '%FutureActionModel%'"));
        var settings = JsonNode.Parse(File.ReadAllText(profile.SettingsPath))!;
        Assert.NotNull(settings["FutureSetting"]);
        Assert.Equal(version, settings["Version"]!.GetValue<int>());
    }

    [Fact]
    public void CanWriteMalformedArchivesWithoutExtractingEntries()
    {
        using var dir = new TempDir();
        var profile = SourceProfile.Write(dir.Path, new(Companions: true, Duplicate: true, Traversal: true, HighCompression: true));
        using var archive = ZipFile.OpenRead(profile.BackupPath);
        Assert.Equal(2, archive.Entries.Count(e => e.Name == Path.GetFileName(profile.SettingsPath)));
        foreach (var suffix in new[] { "-wal", "-shm" })
            Assert.NotNull(archive.GetEntry(Path.GetFileName(profile.DatabasePath) + suffix));
        Assert.NotNull(archive.GetEntry("../escape.txt"));
        var padding = archive.GetEntry("padding")!;
        Assert.True(padding.Length > 500 * padding.CompressedLength);
        using var cut = new TempDir();
        var truncated = SourceProfile.Write(cut.Path, new(Truncated: true));
        Assert.Throws<InvalidDataException>(() => ZipFile.OpenRead(truncated.BackupPath));
    }

    /// <summary>Unpacks the database with the wanted side files under fixed names.</summary>
    private static string Unpack(SourceProfile profile, string directory, params string[] suffixes)
    {
        var path = Path.Combine(directory, "copy.db3");
        using var zip = ZipFile.OpenRead(profile.BackupPath);
        foreach (var suffix in suffixes.Prepend(""))
            zip.GetEntry(Path.GetFileName(profile.DatabasePath) + suffix)!.ExtractToFile(path + suffix);
        return path;
    }

    private static string Ask(string path, string sql)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        db.Open();
        return string.Join(",", Read(db, sql));
    }

    [Fact]
    public void WriteAheadLogHoldsCommittedRowsTheMainFileLacks()
    {
        using var dir = new TempDir();
        using var alone = new TempDir();
        using var whole = new TempDir();
        var profile = SourceProfile.Write(dir.Path, new(Companions: true));
        const string quotes = "SELECT ID FROM Quotes ORDER BY ID";
        Assert.Equal("1,4,9", Ask(Unpack(profile, alone.Path), quotes));
        var copy = Unpack(profile, whole.Path, "-wal", "-shm");
        Assert.Equal("1,4,9,12", Ask(copy, quotes));
        Assert.Equal("ok", Ask(copy, "PRAGMA integrity_check"));
        Assert.Equal(4, profile.Counts["Quotes"]);
        Assert.Equal("1", Ask(copy, "SELECT count(*) FROM Statistics"));
    }

    [Fact]
    public void HotJournalUndoesTheUnfinishedChanges()
    {
        using var dir = new TempDir();
        using var alone = new TempDir();
        using var whole = new TempDir();
        var profile = SourceProfile.Write(dir.Path, new(HotJournal: true));
        const string unfinished = "SELECT count(*) FROM Commands WHERE Data='uncommitted'";
        Assert.NotEqual("0", Ask(Unpack(profile, alone.Path), unfinished));
        var copy = Unpack(profile, whole.Path, "-journal");
        Assert.Equal("0", Ask(copy, unfinished));
        Assert.Equal("ok", Ask(copy, "PRAGMA integrity_check"));
        Assert.Equal(profile.Counts["Commands"].ToString(CultureInfo.InvariantCulture), Ask(copy, "SELECT count(*) FROM Commands"));
        Assert.Equal("", Ask(copy, "SELECT name FROM sqlite_master WHERE name='Scratch'"));
        Assert.Throws<ArgumentException>(() => SourceProfile.Write(alone.Path, new(Companions: true, HotJournal: true)));
    }

    [Fact]
    public void EveryMapCarriesATypeLabelAndSecretPlacesAreAllThere()
    {
        using var dir = new TempDir();
        var profile = SourceProfile.Write(dir.Path);
        using var db = Open(profile);
        var settings = JsonNode.Parse(File.ReadAllText(profile.SettingsPath))!;
        var viewer = JsonNode.Parse(Read(db, "SELECT Data FROM Users ORDER BY ID LIMIT 1")[0])!;
        foreach (var map in new[] { settings["Currency"], settings["Counters"], settings["CommandGroups"],
                     settings["StreamingPlatformAuthentications"], viewer["CurrencyAmounts"], viewer["PlatformData"] })
            Assert.StartsWith("System.Collections.Generic.Dictionary`2", map!["$type"]!.ToString(), StringComparison.Ordinal);
        Assert.StartsWith("Orchard.Models.UserV2Model,", viewer["$type"]!.ToString(), StringComparison.Ordinal);
        Assert.Single(Read(db, "SELECT ID FROM Users WHERE TwitchID IS NOT NULL AND YouTubeID IS NOT NULL"));
        // Each login, password, key and private address field of the settings file, by name.
        var tokens = ("Streamlabs StreamElements Discord Tiltify TipeeeStream TreatStream Patreon IFTTT Streamloots RainMaker "
            + "PixelChat VTubeStudio InfiniteAlbum TITS LumiaStream Pulsoid Pally TTSMonster TTSMonsterAPI").Split(' ')
            .Select(s => s + "OAuthToken.access_token");
        var fields = ("OBSStudioServerPassword DiscordCustomClientID DiscordCustomClientSecret DiscordCustomBotToken "
            + "StreamfogRemoteKey SAMMIAPIPassword AmazonPollyCustomAccessKey AmazonPollyCustomSecretKey "
            + "MicrosoftAzureSpeechCustomSubscriptionKey ElevenLabsAPIKey UberduckAPIKey UberduckAPISecret VelumStudioToken "
            + "VelumStudioCertificateFingerprint VelumAvatarsToken VelumAvatarsCertificateFingerprint GoogleCloudTTSCustomKey "
            + "ResponsiveVoiceCustomAPIKey TelemetryUserID OBSStudioServerIP OvrStreamServerIP VTubeStudioIPAddress "
            + "VeadotubeManualAddress WarudoWebSocketAddress MeldStudioWebSocketAddress VelumStudioWebSocketAddress "
            + "VelumAvatarsWebSocketAddress DonorDriveCharityURL Serial.PortName Aitum.StreamKey Aitum.StreamServer "
            + "WebRequest.Url WebRequest.Authorization Commands.Webhook.ID Image.FilePath Video.FilePath Overlay.Item.FilePath").Split(' ');
        Assert.Equal("", string.Join(", ", tokens.Concat(fields).Where(f => !profile.Secrets.ContainsKey(f))));
    }

    [ViewerBenchmark]
    public void BulkProfileHasOneHundredThousandViewers()
    {
        using var dir = new TempDir();
        var profile = SourceProfile.Write(dir.Path, new(ViewerCount: 100_000));
        using var db = Open(profile);
        Assert.Equal("100000", Assert.Single(Read(db, "SELECT count(*) FROM Users")));
        Assert.Contains(5_000_050_000L, profile.CurrencySums.Values);
    }
}
