using System.IO.Compression;
using System.Text.Json.Nodes;
using Cuebot.Core;
using Cuebot.Core.Logging;
using Cuebot.Core.Transfer.Profile;
using Microsoft.Data.Sqlite;

namespace Cuebot.Tests.Transfer.Profile;

/// <summary>A small made-up profile, written as a folder or a backup file, and a reader over a data folder of its own.</summary>
internal sealed class SourceFixture : IDisposable
{
    public const string ProfileId = "a1a1a1a1-0000-4000-8000-000000000001";
    public const string Coins = "c0000000-0000-4000-8000-000000000001", Bag = "b0000000-0000-4000-8000-000000000001", Apple = "b0000000-0000-4000-8000-0000000000a1", Pass = "d0000000-0000-4000-8000-000000000001";
    public const string Space = "Other.Place.";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "cuebot-source-" + Guid.NewGuid().ToString("N"));
    private int _backups;

    public SourceFixture()
    {
        Directory.CreateDirectory(Folder);
        Paths = new AppPaths(Path.Combine(_root, "data"));
        Log = new AppLog();
        Json = new JsonObject
        {
            ["$type"] = Space + "SettingsV3Model, Other",
            ["Version"] = 8,
            ["ID"] = ProfileId,
            ["Name"] = "Test streamer",
            ["StreamingPlatformAuthentications"] = new JsonObject(),
            ["CooldownGroupAmounts"] = new JsonObject(),
            ["PreMadeChatCommandSettings"] = new JsonArray(),
            ["OverlayEndpointsV3"] = new JsonArray(),
            ["Currency"] = new JsonObject { [Coins] = new JsonObject { ["ID"] = Coins, ["Name"] = "Coins", ["SpecialIdentifier"] = "coins", ["ResetInterval"] = 0, ["Ranks"] = new JsonArray() } },
            ["Inventory"] = new JsonObject { [Bag] = new JsonObject { ["ID"] = Bag, ["Name"] = "Bag", ["Items"] = new JsonObject { [Apple] = new JsonObject { ["ID"] = Apple, ["Name"] = "Apple" } } } },
            ["StreamPass"] = new JsonObject { [Pass] = new JsonObject { ["ID"] = Pass, ["Name"] = "Season", ["MaxLevel"] = 10 } },
        };
    }

    public string Folder => Path.Combine(_root, "Settings");
    public string SettingsPath => Path.Combine(Folder, ProfileId + ".miu3");
    public string DatabasePath => Path.Combine(Folder, ProfileId + ".db3");
    public string WorkRoot => Path.Combine(Paths.Shared, "cache", SourceWorkFolder.FolderName);
    public AppPaths Paths { get; }
    public AppLog Log { get; }
    public JsonObject Json { get; }
    public List<(string Id, long Type, object? Data)> Commands { get; } = [];
    public List<(object Id, object? Quote, string? Game, string? Date)> Quotes { get; } = [];
    public List<(string Id, string? TwitchId, object? Data)> Viewers { get; } = [];
    public List<(string Id, object? Data)> Pending { get; } = [];

    public SourceProfileReader Reader(SourceProfileLimits? limits = null, Func<TimeSpan, CancellationToken, Task>? wait = null, Func<string, bool>? running = null) =>
        new(Paths, Log) { Limits = limits ?? SourceProfileLimits.Default, Wait = wait ?? ((_, _) => Task.CompletedTask), IsProgramRunning = running ?? (_ => false) };

    /// <summary>Writes the files and reads them.</summary>
    public Task<SourceProfile> ReadAsync(SourceProfileLimits? limits = null)
    {
        Write();
        return Reader(limits).ReadAsync(SettingsPath);
    }

    public void Write(string setup = "")
    {
        File.WriteAllText(SettingsPath, Json.ToJsonString());
        File.Delete(DatabasePath);
        using var connection = Connect();
        Run(connection, setup + """
            CREATE TABLE Users (ID TEXT UNIQUE, TwitchID TEXT, TwitchUsername TEXT, YouTubeID TEXT, YouTubeUsername TEXT, Data TEXT NOT NULL);
            CREATE TABLE Commands (ID TEXT NOT NULL PRIMARY KEY, TypeID INTEGER NOT NULL, Data TEXT);
            CREATE TABLE Quotes (ID INTEGER NOT NULL PRIMARY KEY, Quote TEXT, GameName TEXT, DateTime TEXT);
            CREATE TABLE ImportedUsers (ID TEXT PRIMARY KEY, Platform INTEGER, PlatformID TEXT, PlatformUsername TEXT, Data TEXT);
            CREATE TABLE SettingsBackupHistory (ID TEXT, Data TEXT);
            """);
        using var all = connection.BeginTransaction();
        foreach (var c in Commands) Run(connection, "INSERT INTO Commands VALUES ($0, $1, $2)", c.Id, c.Type, c.Data);
        foreach (var q in Quotes) Run(connection, "INSERT INTO Quotes VALUES ($0, $1, $2, $3)", q.Id, q.Quote, q.Game, q.Date);
        foreach (var v in Viewers) Run(connection, "INSERT INTO Users (ID, TwitchID, Data) VALUES ($0, $1, $2)", v.Id, v.TwitchId, v.Data);
        foreach (var p in Pending) Run(connection, "INSERT INTO ImportedUsers (ID, Data) VALUES ($0, $1)", p.Id, p.Data);
        all.Commit();
    }

    public SqliteConnection Connect()
    {
        var connection = new SqliteConnection($"Data Source={DatabasePath};Pooling=False");
        connection.Open();
        return connection;
    }

    public static void Run(SqliteConnection connection, string sql, params object?[] values)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        for (var i = 0; i < values.Length; i++) command.Parameters.AddWithValue("$" + i, values[i] ?? DBNull.Value);
        command.ExecuteNonQuery();
    }

    /// <summary>A backup file of what <see cref="Write"/> wrote, with further or other entries.</summary>
    public string Backup(Action<ZipArchive>? more = null, bool files = true)
    {
        var path = Path.Combine(_root, $"backup{_backups++}.miubackup");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        if (files)
        {
            zip.CreateEntryFromFile(SettingsPath, Path.GetFileName(SettingsPath));
            zip.CreateEntryFromFile(DatabasePath, Path.GetFileName(DatabasePath));
        }
        more?.Invoke(zip);
        return path;
    }

    public string AddCommand(string type, long typeId, JsonObject? fields = null, JsonArray? steps = null, string? id = null)
    {
        id ??= Guid.NewGuid().ToString();
        var json = Merge(new JsonObject
        {
            ["$type"] = $"{Space}{type}, Other", ["ID"] = id, ["Name"] = type, ["Type"] = typeId, ["IsEnabled"] = true,
            ["Requirements"] = new JsonObject { ["Requirements"] = new JsonArray() }, ["Actions"] = steps ?? [],
        }, fields);
        Commands.Add((id, typeId, json.ToJsonString()));
        return id;
    }

    public static JsonObject Step(string type, long number, JsonObject? fields = null) =>
        Merge(new JsonObject { ["$type"] = $"{Space}{type}, Other", ["ID"] = Guid.NewGuid().ToString(), ["Name"] = type, ["Type"] = number, ["Enabled"] = true }, fields);

    public string AddViewer(string twitchId, string name, long coins = 0, JsonObject? fields = null, string? id = null)
    {
        id ??= Guid.NewGuid().ToString();
        var json = Merge(new JsonObject
        {
            ["ID"] = id, ["OnlineViewingMinutes"] = 60, ["CurrencyAmounts"] = new JsonObject { [Coins] = coins },
            ["PlatformData"] = new JsonObject { ["Twitch"] = new JsonObject { ["$type"] = Space + "TwitchUserPlatformV2Model, Other", ["Platform"] = 2, ["ID"] = twitchId, ["Username"] = name, ["DisplayName"] = name } },
        }, fields);
        Viewers.Add((id, twitchId, json.ToJsonString()));
        return id;
    }

    /// <summary>No working copy or other file is left.</summary>
    public void AssertNothingLeft() => Assert.True(!Directory.Exists(WorkRoot) || !Directory.EnumerateFileSystemEntries(WorkRoot).Any());

    public void Dispose()
    {
        Log.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    private static JsonObject Merge(JsonObject target, JsonObject? fields)
    {
        foreach (var (name, value) in fields ?? []) target[name] = value?.DeepClone();
        return target;
    }
}
