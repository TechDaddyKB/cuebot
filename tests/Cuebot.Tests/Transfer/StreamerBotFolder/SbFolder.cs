using System.IO.Compression;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using LiteDB;

namespace Cuebot.Tests.Transfer.StreamerBotFolder;

/// <summary>Builds a made-up Streamer.bot folder on disk. No file in it comes from a real one.</summary>
internal sealed class SbFolder : IDisposable
{
    public SbFolder() => Directory.CreateDirectory(Data);

    public string Root { get; } = Directory.CreateTempSubdirectory("cuebot-sbtest-").FullName;
    public string Data => Path.Combine(Root, "data");

    public SbFolder File(string name, string content)
    {
        System.IO.File.WriteAllText(Path.Combine(Data, name), content);
        return this;
    }

    public SbFolder Table(string database, string table, params BsonDocument[] rows)
    {
        using var db = new LiteDatabase(Path.Combine(Data, database));
        db.GetCollection(table).InsertBulk(rows);
        return this;
    }

    /// <summary>Zips the data files at <paramref name="prefix"/>: "" is Streamer.bot's own backup, "Streamer.bot/data/" the zipped folder.</summary>
    public string Zip(string prefix)
    {
        var path = Path.Combine(Root, "copy.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var file in Directory.GetFiles(Data)) zip.CreateEntryFromFile(file, prefix + Path.GetFileName(file));
        return path;
    }

    /// <summary>Zips the whole folder, as a user would.</summary>
    public string ZipAll(string name = "Streamer.bot")
    {
        var path = Path.Combine(Path.GetTempPath(), $"cuebot-sbtest-{Guid.NewGuid():N}.zip");
        using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
        foreach (var file in Directory.GetFiles(Root, "*", SearchOption.AllDirectories)) zip.CreateEntryFromFile(file, name + "/" + Path.GetRelativePath(Root, file).Replace('\\', '/'));
        return path;
    }

    public StreamerBotSource Open() => StreamerBotSource.Open(Root);

    /// <summary>What a part gets to write with, when no action matters.</summary>
    public static StreamerBotWrite Write(bool replace = false) => new() { Replace = replace, Ids = new Dictionary<Guid, Guid>(), Actions = [] };

    /// <summary>Everything a plan and its result say, to look for what must not be in it.</summary>
    public static string Says(StreamerBotPartPlan plan, StreamerBotPartDone done) => string.Join("\n", [plan.Title, plan.Text, .. plan.Notes, .. done.Lines, .. done.ToDo ?? []]);

    public void Dispose() => Directory.Delete(Root, recursive: true);

    public const string ActionId = "11111111-1111-1111-1111-111111111111", CommandId = "22222222-2222-2222-2222-222222222222";

    /// <summary>One action with a reward trigger, one command, one timer.</summary>
    public SbFolder Basics() => File("actions.json", $$"""
        {"version":24,"t":"2026-03-04T05:06:07Z","groups":[],"queues":[],"actions":[{"id":"{{ActionId}}","queue":"00000000-0000-0000-0000-000000000000","enabled":true,"name":"Hello","group":"",
        "triggers":[{"id":"33333333-3333-3333-3333-333333333333","type":112,"enabled":true,"rewardId":"44444444-4444-4444-4444-444444444444"}],"subActions":[]}]}
        """)
        .File("commands.json", $$"""{"version":7,"commands":[{"id":"{{CommandId}}","name":"Hi","enabled":true,"mode":0,"command":"!hi","sources":1,"globalCooldown":0,"userCooldown":0}]}""")
        .File("settings.json", """{"version":34,"timedActions":{"timers":[]}}""")
        .File("twitch_rewards.json", """{"version":1,"rewards":[{"id":"44444444-4444-4444-4444-444444444444","name":"Hydrate"}]}""");
}
