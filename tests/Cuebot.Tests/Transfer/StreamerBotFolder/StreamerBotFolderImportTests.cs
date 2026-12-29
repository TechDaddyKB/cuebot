using System.IO.Compression;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using LiteDB;

namespace Cuebot.Tests.Transfer.StreamerBotFolder;

public sealed class StreamerBotFolderImportTests : IDisposable
{
    private readonly SbFolder _folder = new();
    private readonly TransferTestEnv _env = new();
    private readonly List<IStreamerBotPart> _parts = [];

    private StreamerBotFolderImport Import(Func<string?>? backup = null) => new(_env.Service, () => _parts, _env.Log) { Backup = backup };

    public void Dispose()
    {
        _env.Dispose();
        _folder.Dispose();
    }

    [Theory]
    [InlineData("folder")]
    [InlineData("data")]
    [InlineData("program")]
    [InlineData("backup zip")]
    [InlineData("folder zip")]
    public void Every_way_to_point_at_it_reads_the_same(string kind)
    {
        _folder.Basics().Table("globals.db", "globals", new BsonDocument { ["_id"] = "deaths", ["value"] = 12, ["lastWrite"] = DateTime.UtcNow });
        File.WriteAllText(Path.Combine(_folder.Root, "Streamer.bot.exe"), "");
        var source = StreamerBotSource.Open(kind switch
        {
            "folder" => _folder.Root,
            "data" => _folder.Data,
            "program" => Path.Combine(_folder.Root, "Streamer.bot.exe"),
            "backup zip" => _folder.Zip(""),
            _ => _folder.Zip("My bot/data/"),
        });

        Assert.Equal(new DateTimeOffset(2026, 3, 4, 5, 6, 7, TimeSpan.Zero), source.SavedAt);
        var row = Assert.Single(source.Table(StreamerBotSource.GlobalsDb, "globals"));
        Assert.Equal(("deaths", 12L), (row.Text("_id"), row.Number("value")));
        if (kind == "folder zip") Assert.Equal("My bot", Path.GetFileName(source.Root));
        else Assert.Equal(kind == "backup zip" ? null : _folder.Root, source.Root);
        Assert.Equal(kind.EndsWith("zip", StringComparison.Ordinal), source.IsZip);
        source.Dispose();
        Assert.True(File.Exists(Path.Combine(_folder.Data, "actions.json")));   // only a private copy goes
    }

    [Fact]
    public void What_an_import_left_off_is_remembered_on_disk()
    {
        var paths = new Cuebot.Core.AppPaths(Path.Combine(_folder.Root, "cuebot"));
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        new ImportWaiting(paths, null).Add([new(TransferKind.Action, a, "A", true, "Runs code.", ["Step"]) { ImportedActions = [a, b] }, new(TransferKind.Command, b, "B", false, "", [])]);
        var again = new ImportWaiting(paths, null);
        var item = again.Items("p")[0];
        Assert.Equal((TransferKind.Action, a, "A", true, "Runs code.", "p", 2), (item.Kind, item.Id, item.Name, item.WasOn, item.ReviewReason, item.ProfileId, item.ImportedActions.Count));
        again.Remove([a, b]);
        Assert.False(File.Exists(paths.File(ImportWaiting.FileName)));
        File.WriteAllText(paths.File(ImportWaiting.FileName), "{ broken");
        Assert.Empty(new ImportWaiting(paths, null).Items(null));
    }

    [Fact]
    public void A_zip_of_the_whole_folder_brings_the_users_own_files_and_nothing_else()
    {
        _folder.Basics().File("auth.db", "x");
        foreach (var file in new[] { "web/index.html", "web/token.json", "web/.env", "web/users.db", "sounds/a.mp3", "logs/log.txt", "dlls/x.txt", "Streamer.bot.exe" })
        {
            var path = Path.Combine(_folder.Root, file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, "x");
        }
        var zip = _folder.ZipAll();
        using (var more = ZipFile.Open(zip, ZipArchiveMode.Update))
            foreach (var bad in new[] { "Streamer.bot/../../outside.html", "Streamer.bot/web/../../../outside.html", @"Streamer.bot\..\outside.html", "Streamer.bot/C:/outside.html" }) more.CreateEntry(bad);
        string root;
        using (var source = StreamerBotSource.Open(zip))
        {
            root = source.Root!;
            Assert.Equal(["sounds/a.mp3", "web/index.html"], Directory.GetFiles(root, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(root, f).Replace('\\', '/')).Order(StringComparer.Ordinal));
        }
        Assert.False(Directory.Exists(root));
        File.Delete(zip);
    }

    [Fact]
    public void The_sign_ins_are_never_opened_and_the_folder_is_not_changed()
    {
        _folder.Basics().File("auth.db", "not a database: opening it would fail").Table("globals.db", "globals", new BsonDocument { ["_id"] = "a", ["value"] = 1 });
        var before = Directory.GetFiles(_folder.Data).Order().Select(f => (f, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))))).ToList();
        StreamerBotSource.Open(_folder.Root);
        Assert.Equal(before, Directory.GetFiles(_folder.Data).Order().Select(f => (f, Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))))));
        Assert.DoesNotContain(StreamerBotSource.Files, f => f.Contains("auth", StringComparison.OrdinalIgnoreCase) || f.Contains("webview", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Another_folder_or_a_broken_file_is_said_plainly()
    {
        Assert.Contains("not a Streamer.bot folder", Assert.Throws<StreamerBotFolderException>(() => StreamerBotSource.Open(_folder.Root)).Message);
        _folder.Basics().File("globals.db", new string('x', 9000));
        Assert.Contains("globals.db", Assert.Throws<StreamerBotFolderException>(() => StreamerBotSource.Open(_folder.Root)).Message);
    }

    [Fact]
    public async Task Items_and_parts_come_over_together_and_a_reward_gets_its_name()
    {
        _folder.Basics();
        StreamerBotWrite? got = null;
        _parts.Add(new FakePart("b", 20, w => got = w));
        _parts.Add(new FakePart("a", 10));
        var import = Import(() => "backup.zip");
        var plan = import.Open(_folder.Root);
        Assert.Equal(["a", "b"], plan.Parts.Select(p => p.PartId));

        var result = await import.ApplyAsync(plan);

        Assert.Equal("backup.zip", result.Items.Backup);
        Assert.Equal(["a done", "b done"], result.Lines);
        var action = Assert.Single(_env.Profile.Profile.Actions);
        Assert.Contains("Hydrate", TransferTestEnv.Canon(action.Triggers));
        Assert.Equal(action.Id, got!.Ids[Guid.Parse(SbFolder.ActionId)]);
        Assert.Equal(Assert.Single(_env.Commands.Snapshot).Id, got.Ids[Guid.Parse(SbFolder.CommandId)]);
    }

    [Fact]
    public void A_deleted_reward_gets_its_name_from_the_history_and_an_unknown_one_keeps_its_id()
    {
        const string gone = "55555555-5555-5555-5555-555555555555";
        _folder.Basics().File("twitch_rewards.json", """{"rewards":[]}""").Table("twitch_data.db", "rewardRedemptions",
            new BsonDocument { ["rewardId"] = gone, ["name"] = "Old name", ["redeemedAt"] = new DateTime(2026, 1, 1) },
            new BsonDocument { ["rewardId"] = gone, ["name"] = "Last name", ["redeemedAt"] = new DateTime(2026, 2, 1) });
        var actions = File.ReadAllText(Path.Combine(_folder.Data, "actions.json"));
        Assert.Equal("44444444-4444-4444-4444-444444444444", Title());   // never empty: that is every reward
        _folder.File("actions.json", actions.Replace("44444444-4444-4444-4444-444444444444", gone, StringComparison.Ordinal));
        Assert.Equal("Last name", Title());

        string Title() => Assert.Single(Assert.Single(Import().Open(_folder.Root).Items!.Bundle.Actions).Triggers).Settings["rewardTitle"];
    }

    [Fact]
    public async Task The_same_folder_twice_gives_no_copies()
    {
        _folder.Basics();
        var import = Import();
        await import.ApplyAsync(import.Open(_folder.Root));
        StreamerBotWrite? got = null;
        _parts.Add(new FakePart("a", 10, w => got = w));
        await import.ApplyAsync(import.Open(_folder.Root));

        Assert.Single(_env.Profile.Profile.Actions);
        Assert.Single(_env.Commands.Snapshot);
        Assert.Equal(_env.Commands.Snapshot[0].Id, got!.Ids[Guid.Parse(SbFolder.CommandId)]);
    }

    [Fact]
    public async Task A_part_that_fails_puts_everything_back()
    {
        _folder.Basics();
        var first = new FakePart("a", 10);
        _parts.Add(first);
        _parts.Add(new FakePart("b", 20, _ => throw new IOException("disk full")));
        var import = Import();
        await Assert.ThrowsAsync<ImportFailedException>(() => import.ApplyAsync(import.Open(_folder.Root)));
        Assert.True(first.Undone);
        Assert.Empty(_env.Profile.Profile.Actions);
        Assert.Empty(_env.Commands.Snapshot);
    }

    [Fact]
    public async Task Without_a_backup_nothing_is_changed_unless_the_user_says_so()
    {
        _folder.Basics();
        var part = new FakePart("a", 10);
        _parts.Add(part);
        var import = Import(() => throw new IOException("no room"));
        var plan = import.Open(_folder.Root);
        await Assert.ThrowsAsync<ImportBackupException>(() => import.ApplyAsync(plan));
        Assert.False(part.Written);
        Assert.Empty(_env.Profile.Profile.Actions);
        await import.ApplyAsync(plan, new ImportOptions { ContinueWithoutBackup = true });
        Assert.True(part.Written);
    }

    private sealed class FakePart(string id, int order, Action<StreamerBotWrite>? write = null) : IStreamerBotPart
    {
        public string Id => id;
        public int Order => order;
        public bool Written { get; private set; }
        public bool Undone { get; private set; }

        public StreamerBotPartPlan Plan(StreamerBotSource source) => new()
        {
            Title = id, Text = id,
            Write = w =>
            {
                write?.Invoke(w);
                Written = true;
                return Task.FromResult(new StreamerBotPartDone([id + " done"], () => { Undone = true; return Task.CompletedTask; }));
            },
        };
    }
}
