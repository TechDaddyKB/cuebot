using Cuebot.App;
using Cuebot.Core;
using Cuebot.Core.Spending;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Cuebot.Twitch;

namespace Cuebot.UiTests.Transfer;

/// <summary>The platform parts of a Streamer.bot folder in the real app: registered, in order, and written together.</summary>
public sealed class StreamerBotFolderPartsTests
{
    [Fact]
    public async Task The_app_brings_rewards_and_support_history_over_together()
    {
        var root = Directory.CreateTempSubdirectory("cuebot-sbparts-").FullName;
        try
        {
            var data = Directory.CreateDirectory(Path.Combine(root, "sb", "data")).FullName;
            File.WriteAllText(Path.Combine(data, "settings.json"), """{"version":34}""");
            File.WriteAllText(Path.Combine(data, "twitch_rewards.json"), """{"rewards":[{"id":"r1","name":"Hydrate","group":"Fun","persistCounter":true,"persistUserCounter":true}]}""");
            File.WriteAllText(Path.Combine(data, "users.dat"), """{"users":[{"id":"1","name":"ann","display":"Ann","type":"twitch"}]}""");
            using (var db = new LiteDB.LiteDatabase(Path.Combine(data, "twitch_data.db")))
            {
                db.GetCollection("bits").Insert(new LiteDB.BsonDocument { ["_id"] = "b1", ["userId"] = "1", ["amount"] = 500, ["timestamp"] = DateTime.UtcNow.AddDays(-3) });
                db.GetCollection("subCounter").Insert(new LiteDB.BsonDocument { ["_id"] = "counter", ["value"] = 7 });
                db.GetCollection("watchStreak").Insert(new LiteDB.BsonDocument { ["_id"] = "1", ["watchStreak"] = 4 });
            }
            using (var db = new LiteDB.LiteDatabase(Path.Combine(data, "kick_data.db")))
                db.GetCollection("channelRewards").Insert(new LiteDB.BsonDocument { ["_id"] = "k1", ["title"] = "Dance", ["persistCounter"] = true });

            await using var host = AppHost.Create(new AppPaths(Path.Combine(root, "cuebot")));
            var import = host.Get<StreamerBotFolderImport>();
            var plan = import.Open(Path.Combine(root, "sb"));
            string[] mine = ["twitch-rewards", "twitch-sub-counter", "kick-rewards", "support", "history"];
            Assert.Equal(mine, plan.Parts.Select(p => p.PartId).Where(mine.Contains));

            await import.ApplyAsync(plan, new ImportOptions { ContinueWithoutBackup = true });

            var twitch = host.Get<TwitchService>();
            Assert.Equal(("Fun", 7), (twitch.Api.Counters.GetGroup("r1"), twitch.Api.Counters.SubCounter.Count));
            Assert.Equal(5, Assert.Single(host.Get<SpendingLedger>().Top(SpendingPeriod.AllTime).Spenders).Total);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
