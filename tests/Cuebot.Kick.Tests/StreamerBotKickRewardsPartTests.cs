using System.Text.Json.Nodes;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Cuebot.Kick.Transfer;

namespace Cuebot.Kick.Tests;

public sealed class StreamerBotKickRewardsPartTests
{
    private static SbRow Row(params (string Key, object? Value)[] values) => new(values.Select(v => new KeyValuePair<string, object?>(v.Key, v.Value)));

    [Fact]
    public async Task Rewards_come_over_once_and_go_back()
    {
        var dir = Directory.CreateTempSubdirectory("cuebot-sbkick-").FullName;
        using var log = new AppLog();
        using (var file = new JsonFile<KickSettings>(Path.Combine(dir, "kick.json"), log))
        {
            var events = new List<BotEvent>();
            var bus = new EventBus(log);
            bus.Subscribe(events.Add);
            using var http = new HttpClient();
            await using var kick = new KickService(file, http, bus, log);
            var source = StreamerBotSource.Of(new Dictionary<string, JsonObject>(), new Dictionary<(string, string), IReadOnlyList<SbRow>>
            {
                [(StreamerBotSource.KickDb, "channelRewards")] = [Row(("_id", "k1"), ("title", "Dance"), ("persistCounter", true), ("persistUserCounter", false)), Row(("_id", "k2"))],
                [(StreamerBotSource.KickDb, "rewardRedemptionCounts")] = [Row(("_id", "k1"), ("count", 8L))],
                [(StreamerBotSource.KickDb, "rewardRedemptionUserCounts")] = [Row(("_id", "a"), ("rewardId", "k1"), ("userId", "7"), ("count", 2L))],
            });
            var part = new StreamerBotKickRewardsPart(kick, file);
            var write = new StreamerBotWrite { Replace = false, Ids = new Dictionary<Guid, Guid>(), Actions = [] };

            var done = await part.Plan(source)!.Write(write);
            Assert.Equal((8, 2), kick.Counters.GetRewardCounter("k1", "7"));
            Assert.Equal((true, false), kick.Counters.GetPersistence("k1"));
            Assert.Contains("0 updated", (await part.Plan(source)!.Write(write)).Lines[0]);

            kick.Counters.CountRedemption("k1", "7");
            Assert.Equal(1, part.Plan(source)!.Clashes);
            await part.Plan(source)!.Write(write);
            Assert.Equal((9, 3), kick.Counters.GetRewardCounter("k1", "7"));

            await done.Undo();
            Assert.Empty(file.Value.Rewards);
            Assert.Empty(events);
            Assert.Null(part.Plan(StreamerBotSource.Of(new Dictionary<string, JsonObject>())));
        }
        Directory.Delete(dir, recursive: true);
    }
}
