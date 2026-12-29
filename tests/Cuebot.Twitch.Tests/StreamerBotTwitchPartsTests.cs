using System.Text.Json.Nodes;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Cuebot.Twitch.Tests.Support;
using Cuebot.Twitch.Transfer;

namespace Cuebot.Twitch.Tests;

/// <summary>Rewards and the sub counter of a made-up Streamer.bot folder.</summary>
public sealed class StreamerBotTwitchPartsTests : IAsyncDisposable
{
    private const string Db = StreamerBotSource.TwitchDb;
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-sbtwitch-").FullName;
    private readonly AppLog _log = new();
    private readonly JsonFile<TwitchSettings> _file;
    private readonly TwitchService _twitch;
    private readonly List<BotEvent> _events = [];
    private readonly Dictionary<(string, string), IReadOnlyList<SbRow>> _tables = [];
    private int _requests;

    public StreamerBotTwitchPartsTests()
    {
        _file = new JsonFile<TwitchSettings>(Path.Combine(_dir, "twitch.json"), _log);
        var bus = new EventBus(_log);
        bus.Subscribe(_events.Add);
        _twitch = new TwitchService(_file, new HttpClient(new FakeHttpHandler(_ =>
        {
            _requests++;
            return new HttpResponseMessage(System.Net.HttpStatusCode.NotFound);
        })), bus, _log);
    }

    public async ValueTask DisposeAsync()
    {
        await _twitch.DisposeAsync();
        _file.Dispose();
        _log.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private static SbRow Row(params (string Key, object? Value)[] values) => new(values.Select(v => new KeyValuePair<string, object?>(v.Key, v.Value is int i ? (long)i : v.Value)));

    private void Rewards()
    {
        _tables[(Db, "rewardRedemptionCounts")] = [Row(("_id", "r1"), ("count", 33)), Row(("_id", "r2"))];
        _tables[(Db, "rewardRedemptionUserCounts")] = [Row(("_id", "x"), ("rewardId", "r1"), ("userId", "1"), ("count", 4)), Row(("_id", "y"), ("rewardId", "r1"), ("userId", "2"), ("count", 5)), Row(("_id", "z"), ("count", 5))];
    }

    private StreamerBotSource Source() => StreamerBotSource.Of(new Dictionary<string, JsonObject>
    {
        [StreamerBotSource.Rewards] = (JsonObject)JsonNode.Parse("""
            {"rewards":[{"id":"r1","name":"Hydrate","group":"Fun","persistCounter":true,"persistUserCounter":true},{"id":"r3","name":"Plain","group":"","persistCounter":false,"persistUserCounter":false}],
             "autoRewards":[{"type":"x"}]}
            """)!,
    }, _tables);

    private static Task<StreamerBotPartDone> Write(StreamerBotPartPlan plan, bool replace = false) =>
        plan.Write(new StreamerBotWrite { Replace = replace, Ids = new Dictionary<Guid, Guid>(), Actions = [] });

    private StreamerBotPartPlan RewardPlan() => new StreamerBotTwitchRewardsPart(_twitch, _file).Plan(Source())!;
    private StreamerBotPartPlan? CounterPlan() => new StreamerBotSubCounterPart(_twitch, _file).Plan(Source());
    private TwitchCounters Counters => _twitch.Api.Counters;

    [Fact]
    public async Task Groups_counts_and_settings_come_over_once_and_go_back()
    {
        Rewards();
        var before = Json.Clone(_file.Value.Rewards);
        var plan = RewardPlan();
        Assert.Equal(0, plan.Clashes);
        Assert.Contains("2 reward counts are damaged and stay out.", plan.Notes);
        Assert.Equal(before.Count, _file.Value.Rewards.Count);   // a plan changes nothing
        var done = await Write(plan);

        Assert.Equal((33, 4), Counters.GetRewardCounter("r1", "1"));
        Assert.Equal("Fun", Counters.GetGroup("r1"));
        Assert.Equal((true, true), Counters.GetPersistence("r1"));
        Assert.Contains(done.ToDo!, t => t.Contains("only the app that made a reward change it", StringComparison.Ordinal));
        using (var saved = new JsonFile<TwitchSettings>(Path.Combine(_dir, "twitch.json"), _log)) Assert.Equal(5, saved.Value.Rewards["r1"].UserCounters["2"]);

        var again = RewardPlan();
        Assert.Equal(0, again.Clashes);
        Assert.Contains("0 updated", (await Write(again)).Lines[0]);
        Assert.Equal((33, 4), Counters.GetRewardCounter("r1", "1"));

        await done.Undo();
        Assert.Empty(_file.Value.Rewards);
        Assert.Empty(_events);
        Assert.Equal(0, _requests);   // Twitch is never asked
    }

    [Theory]
    [InlineData(false, 40, 9, "Mine")]
    [InlineData(true, 33, 4, "Fun")]
    public async Task Other_values_in_Cuebot_are_kept_or_replaced(bool replace, int count, int user, string group)
    {
        Rewards();
        _file.Value.Rewards["r1"] = new TwitchRewardState { Group = "Mine", Counter = 40, PersistCounter = true, PersistUserCounter = true, UserCounters = { ["1"] = 9, ["3"] = 1 } };
        var before = Json.Clone(_file.Value.Rewards["r1"]);
        var plan = RewardPlan();
        Assert.Equal(1, plan.Clashes);
        var done = await Write(plan, replace);
        Assert.Equal((count, user), Counters.GetRewardCounter("r1", "1"));
        Assert.Equal(group, Counters.GetGroup("r1"));
        Assert.Equal((5, 1), (Counters.GetRewardCounter("r1", "2").UserCounter, Counters.GetRewardCounter("r1", "3").UserCounter));
        await done.Undo();
        Assert.True(Json.Same(before, Assert.Single(_file.Value.Rewards).Value));
    }

    [Fact]
    public async Task What_cannot_be_saved_is_taken_back()
    {
        Rewards();
        _tables[(Db, "subCounter")] = [Row(("_id", "counter"), ("value", 7))];
        var (rewards, counter) = (RewardPlan(), CounterPlan()!);
        Directory.CreateDirectory(Path.Combine(_dir, "twitch.json.tmp"));
        await Assert.ThrowsAsync<IOException>(() => Write(rewards));
        await Assert.ThrowsAsync<IOException>(() => Write(counter));
        Assert.Empty(_file.Value.Rewards);
        Assert.Equal(new SubCounterState(0, 0, 0), Counters.SubCounter);
        Directory.Delete(Path.Combine(_dir, "twitch.json.tmp"));
    }

    [Fact]
    public async Task The_sub_counter_comes_over_and_never_starts_a_row_of_rollovers()
    {
        Assert.Null(CounterPlan());
        _tables[(Db, "subCounter")] = [Row(("_id", "counter"), ("value", 20)), Row(("_id", "rolloverThreshold"), ("value", 50))];
        var done = await Write(CounterPlan()!);
        Assert.Equal(new SubCounterState(20, 50, 0), Counters.SubCounter);
        Assert.Equal(0, CounterPlan()!.Clashes);
        await done.Undo();
        Assert.Equal(new SubCounterState(0, 0, 0), Counters.SubCounter);

        _tables[(Db, "subCounter")] = [Row(("_id", "counter"), ("value", 170)), Row(("_id", "rolloverThreshold"), ("value", 50))];
        await Write(CounterPlan()!);
        Assert.Equal(new SubCounterState(20, 50, 3), Counters.SubCounter);
        Assert.Equal(0, CounterPlan()!.Clashes);

        Counters.SetSubCount(21);
        Assert.Equal(1, CounterPlan()!.Clashes);
        await Write(CounterPlan()!);
        Assert.Equal(21, Counters.SubCounter.Count);
        var replaced = await Write(CounterPlan()!, replace: true);
        Assert.Equal(20, Counters.SubCounter.Count);
        await replaced.Undo();
        Assert.Equal(new SubCounterState(21, 50, 3), Counters.SubCounter);
        Assert.Empty(_events);
    }
}
