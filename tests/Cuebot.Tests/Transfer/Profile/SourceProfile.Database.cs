using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;

namespace Cuebot.Tests.Transfer.Profile;

internal sealed partial class SourceProfile
{
    private void Database()
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DatabasePath, Pooling = false }.ToString());
        db.Open();
        var tx = db.BeginTransaction();
        void Execute(string sql, params object[] values)
        {
            using var cmd = db.CreateCommand();
            cmd.Transaction = tx;
            cmd.CommandText = sql;
            for (int i = 0; i < values.Length; i++) cmd.Parameters.AddWithValue("$" + i, values[i]);
            cmd.ExecuteNonQuery();
        }

        Execute("""
            CREATE TABLE Commands(ID TEXT NOT NULL PRIMARY KEY, TypeID INTEGER NOT NULL, Data TEXT NOT NULL);
            CREATE TABLE Users(ID TEXT NOT NULL PRIMARY KEY, TwitchID TEXT, TwitchUsername TEXT,
                YouTubeID TEXT, YouTubeUsername TEXT, FacebookID TEXT, FacebookUsername TEXT,
                TrovoID TEXT, TrovoUsername TEXT, Data TEXT NOT NULL, KickID TEXT, KickUsername TEXT,
                JoystickID TEXT, JoystickUsername TEXT, AltStreamID TEXT, AltStreamUsername TEXT,
                RazoID TEXT, RazoUsername TEXT, VeloraID TEXT, VeloraUsername TEXT, VPZoneID TEXT, VPZoneUsername TEXT);
            CREATE TABLE ImportedUsers(ID TEXT NOT NULL PRIMARY KEY, Platform INTEGER NOT NULL,
                PlatformID TEXT, PlatformUsername TEXT, Data TEXT NOT NULL, UNIQUE(Platform, PlatformID, PlatformUsername));
            CREATE TABLE Statistics(ID TEXT NOT NULL PRIMARY KEY, DateTime DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
                TypeID INT NOT NULL, PlatformID INT NOT NULL, Data TEXT);
            """);
        if (!options.MissingQuotes)
        {
            Execute("""
                CREATE TABLE Quotes(ID INTEGER NOT NULL PRIMARY KEY UNIQUE, Quote TEXT NOT NULL, GameName TEXT, DateTime TEXT);
                INSERT INTO Quotes VALUES (1,'First bloom 🌱','Garden','12/31/2024 1:00:00 PM +00:00'),
                    (4,'No date',NULL,NULL),(9,'Later','Garden','31.12.2024 14:00:00 +01:00');
                """);
        }
        Counts["Quotes"] = options.MissingQuotes ? 0 : 3;
        Counts["Statistics"] = 0;
        Counts["FutureData"] = options.Unknowns ? 1 : 0;
        Counts["DamagedCommands"] = options.DamagedRow ? 1 : 0;
        if (options.Unknowns) Execute("CREATE TABLE FutureData(Value TEXT); INSERT INTO FutureData VALUES ($0)", Secret("FutureData.Value"));
        if (options.HistoryCount > 0)
        {
            Execute("""
                CREATE TABLE SettingsBackupHistory(ID INTEGER PRIMARY KEY, BackupDateTime DATETIME NOT NULL
                    DEFAULT CURRENT_TIMESTAMP, SettingsJSON TEXT NOT NULL)
                """);
            for (int i = 1; i <= options.HistoryCount; i++)
                Execute("INSERT INTO SettingsBackupHistory VALUES ($0,datetime('2023-01-01','+' || $0 || ' days'),$1)",
                    i, Settings(FormattableString.Invariant($"History{i}.")).ToJsonString());
        }
        Counts["SettingsBackupHistory"] = options.HistoryCount;
        Counts["Commands"] = Counts["Actions"] = Counts["Requirements"] = 0;
        foreach (var command in Commands())
        {
            Typed(command, "");
            options.EditCommand?.Invoke(command);
            Execute("INSERT INTO Commands VALUES ($0,$1,$2)", command["ID"]!.ToString(),
                command["Type"]!.GetValue<int>(), command.ToJsonString());
            Counts["Commands"]++;
            var name = command["$type"]!.ToString().Split(',')[0].Split('.')[^1];
            Counts[name] = Counts.GetValueOrDefault(name) + 1;
            Counts["Actions"] += command["Actions"]!.AsArray().Count;
            Counts["Requirements"] += command["Requirements"]?["Requirements"]?.AsArray().Count ?? 0;
        }
        if (options.DamagedRow)
        {
            Execute("INSERT INTO Commands VALUES ($0,1,$1)", Id(17), "{\"Name\":\"" + Secret("Damaged.Name"));
            Counts["Commands"]++;
        }

        Viewers(db, tx);
        var pending = Private("private_pending");
        PendingSums[Id(2)] = 17;
        PendingSums[Id(3)] = 5;
        var waiting = JsonSerializer.SerializeToNode(new
        {
            ID = Id(18), Platform = 2, PlatformID = (string?)null, PlatformUsername = pending, OnlineViewingMinutes = 42,
            CurrencyAmounts = PendingSums,
        })!;
        Execute("INSERT INTO ImportedUsers VALUES ($0,2,NULL,$1,$2)", Id(18), pending, Typed(waiting, "", "UserImportModel").ToJsonString());
        Counts["ImportedUsers"] = 1;
        tx.Commit();
        tx.Dispose();
        LeaveCompanions(db);
    }

    private static string ViewerName(int n) => FormattableString.Invariant($"private_viewer{n:D6}");

    private void Viewers(SqliteConnection db, SqliteTransaction tx)
    {
        Counts["Users"] = options.ViewerCount;
        var seeds = Id(2);
        var leaves = Id(3);
        CurrencySums[seeds] = CurrencySums[leaves] = 0;
        var inventory = Id(4);
        var spade = Id(5);
        var pass = Id(6);
        using var cmd = db.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = """
            INSERT INTO Users(ID,Data,TwitchID,TwitchUsername,YouTubeID,YouTubeUsername,KickID,KickUsername)
            VALUES ($id,$data,$tid,$tn,$yid,$yn,$kid,$kn)
            """;
        foreach (var key in new[] { "$id", "$data", "$tid", "$tn", "$yid", "$yn", "$kid", "$kn" })
            cmd.Parameters.Add(key, SqliteType.Text);
        cmd.Prepare();
        for (int i = 1; i <= options.ViewerCount; i++)
        {
            var id = Id(1000 + i);
            var name = Private(ViewerName(i));
            var note = Private(FormattableString.Invariant($"PRIVATE-NOTE-{i:D6}"));
            var (platform, code, slot) = (i % 3) switch
            {
                2 => ("YouTube", 3, 4),
                0 => ("Kick", 7, 6),
                _ => ("Twitch", 2, 2),
            };
            var external = (9000000 + (i == 4 ? 1 : i)).ToString(CultureInfo.InvariantCulture);
            if (code == 3) external = "UC" + external.PadLeft(22, '0');
            var account = new Dictionary<string, object>
            {
                ["$type"] = Full(platform + "UserPlatformV2Model"), ["Platform"] = code,
                ["ID"] = external, ["Username"] = name, ["DisplayName"] = name,
            };
            if (i == 1)
            {
                foreach (var field in new[] { "AvatarLink", "SubscriberBadgeLink", "RoleBadgeLink", "SpecialtyBadgeLink" })
                    account[field] = "https://example.invalid/" + Secret("Users.Twitch." + field);
                var badge = new Dictionary<string, string>();
                foreach (var field in new[] { "click_url", "image_url_1x", "image_url_2x", "image_url_4x" })
                    badge[field] = "https://example.invalid/" + Secret("Users.Twitch.NewRoleBadge." + field);
                account["NewRoleBadge"] = badge;
                foreach (var kind in new[] { "NewSubscriberBadge", "NewSpecialtyBadge" })
                    account[kind] = new Dictionary<string, string>
                    {
                        ["image_url_1x"] = "https://example.invalid/" + Secret($"Users.Twitch.{kind}.image_url_1x"),
                    };
            }
            if (i == 2) account["YouTubeURL"] = "https://example.invalid/" + Secret("Users.YouTube.YouTubeURL");
            account["Roles"] = i % 10 == 0 ? new[] { 100, 500 } : new[] { 100 };
            var accounts = new Dictionary<string, object> { [platform] = account };
            // One viewer has linked a second account: one balance, two platform ids.
            var linked = i == 5 ? (9100000 + i).ToString(CultureInfo.InvariantCulture) : null;
            if (linked is not null)
                accounts["Twitch"] = new Dictionary<string, object>
                {
                    ["$type"] = Full("TwitchUserPlatformV2Model"), ["Platform"] = 2,
                    ["ID"] = linked, ["Username"] = name, ["DisplayName"] = name, ["Roles"] = new[] { 100 },
                };
            var data = new
            {
                ID = id, OnlineViewingMinutes = i, Notes = note, IsSpecialtyExcluded = i == 2,
                CustomTitle = i == 1 ? "Gardener" : null,
                CustomCommandIDs = i == 1 ? new[] { Id(12) } : Array.Empty<string>(),
                CurrencyAmounts = new Dictionary<string, int> { [seeds] = i, [leaves] = i % 7 },
                InventoryAmounts = new Dictionary<string, Dictionary<string, int>> { [inventory] = new() { [spade] = 1 } },
                StreamPassAmounts = new Dictionary<string, int> { [pass] = i % 25 },
                PlatformData = accounts,
                // The third viewer was never seen: the program writes the smallest date, not null.
                LastActivity = i == 3 ? "0001-01-01T00:00:00+00:00" : "2024-06-01T18:30:00.1234567+02:00",
                EntranceCommandID = "00000000-0000-0000-0000-000000000000",
                PatreonUserID = i == 1 ? Secret("Users.PatreonUserID") : null,
                ModerationStrikes = i % 4, TotalChatMessageSent = i * 3L, TotalAmountDonated = i == 1 ? 2.5 : 0,
            };
            cmd.Parameters[0].Value = id;
            cmd.Parameters[1].Value = Typed(JsonSerializer.SerializeToNode(data)!, "", "UserV2Model").ToJsonString();
            for (int p = 2; p < 8; p++) cmd.Parameters[p].Value = DBNull.Value;
            cmd.Parameters[slot].Value = external;
            cmd.Parameters[slot + 1].Value = name;
            if (linked is not null) (cmd.Parameters[2].Value, cmd.Parameters[3].Value) = (linked, name);
            cmd.ExecuteNonQuery();
            CurrencySums[seeds] += i;
            CurrencySums[leaves] += i % 7;
        }
    }
}
