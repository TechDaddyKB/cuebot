using System.Text.Json.Nodes;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Logging;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Cuebot.Core.Variables;

namespace Cuebot.Tests.Transfer.StreamerBotFolder;

public sealed class StreamerBotHistoryPartTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-sbhistory-").FullName;
    private readonly AppLog _log = new();
    private readonly Dictionary<(string, string), IReadOnlyList<SbRow>> _tables = [];
    private readonly UserVariables _variables;
    private int _changes;

    public StreamerBotHistoryPartTests()
    {
        _variables = new UserVariables(new AppPaths(_dir), _log);
        _variables.Changed += _ => _changes++;
    }

    public void Dispose()
    {
        _variables.Dispose();
        _log.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private static SbRow Row(params (string Key, object? Value)[] values) => new(values.Select(v => new KeyValuePair<string, object?>(v.Key, v.Value is int i ? (long)i : v.Value)));

    private static SbRow Sub(string user, int day, int months) =>
        Row(("userId", user), ("userName", "Viewer" + user), ("cumulativeMonths", months), ("subscribedAt", new DateTimeOffset(2026, 1, day, 0, 0, 0, TimeSpan.Zero)));

    private void Fill()
    {
        _tables[(StreamerBotSource.TwitchDb, "watchStreak")] = [Row(("_id", "1"), ("watchStreak", 12)), Row(("_id", "2"), ("watchStreak", 3)), Row(("_id", "3"))];
        _tables[(StreamerBotSource.TwitchDb, "subscriptionHistory")] = [Sub("1", 9, 7), Sub("1", 2, 6), Sub("4", 3, 0), Row(("userId", "5"))];
    }

    private StreamerBotPartPlan? Plan() => new StreamerBotHistoryPart(_variables).Plan(StreamerBotSource.Of(new Dictionary<string, JsonObject>
    {
        [StreamerBotSource.Users] = new() { ["users"] = new JsonArray(new JsonObject { ["id"] = "1", ["name"] = "ann", ["display"] = "Ann", ["type"] = "twitch" }) },
    }, _tables));

    private static Task<StreamerBotPartDone> Write(StreamerBotPartPlan plan, bool replace = false) =>
        plan.Write(new StreamerBotWrite { Replace = replace, Ids = new Dictionary<Guid, Guid>(), Actions = [] });

    private string? Get(string id, string name) => _variables.GetText("twitch", id, name);

    [Fact]
    public async Task Watch_streaks_and_the_latest_sub_months_become_saved_viewer_variables()
    {
        Fill();
        var plan = Plan()!;
        Assert.Contains("2 watch streak or sub records without a viewer or a number stay out.", plan.Notes);
        var done = await Write(plan);
        Assert.Equal(("12", "3", "7", null), (Get("1", "twitchWatchStreak"), Get("2", "twitchWatchStreak"), Get("1", "twitchSubMonths"), Get("4", "twitchSubMonths")));
        Assert.Equal("Ann", _variables.Snapshot("twitch", "1")[0].UserName);
        Assert.Equal(0, _changes);   // no "variable changed" trigger
        using (var saved = new UserVariables(new AppPaths(_dir), _log)) Assert.Equal("12", saved.GetText("twitch", "1", "twitchWatchStreak"));

        Assert.Equal(0, Plan()!.Clashes);
        Assert.Contains("0 viewer variables written", (await Write(Plan()!)).Lines[0]);
        await done.Undo();
        Assert.Empty(_variables.Snapshot());
    }

    [Theory]
    [InlineData(false, "99")]
    [InlineData(true, "12")]
    public async Task Another_value_in_Cuebot_is_a_clash_and_undo_gives_it_back(bool replace, string expected)
    {
        Fill();
        _variables.Set("twitch", "1", "Ann", "twitchWatchStreak", 99, true);
        var plan = Plan()!;
        Assert.Equal(1, plan.Clashes);
        var done = await Write(plan, replace);
        Assert.Equal(expected, Get("1", "twitchWatchStreak"));
        await done.Undo();
        Assert.Equal("99", Get("1", "twitchWatchStreak"));
        Assert.Single(_variables.Snapshot());
    }

    [Fact]
    public async Task Undo_leaves_a_value_somebody_changed_since()
    {
        Fill();
        var done = await Write(Plan()!);
        _variables.Set("twitch", "2", "Bo", "twitchWatchStreak", 4, true);
        await done.Undo();
        Assert.Equal("4", Assert.Single(_variables.Snapshot()).Text);
    }

    [Fact]
    public void Everything_that_stays_out_is_said()
    {
        IReadOnlyList<SbRow> two = [Row(("_id", "a")), Row(("_id", "b"))];
        foreach (var table in (string[])["rewardRedemptions", "powerUpsRedemptionCollection", "raidHistory", "hypeTrainHistory", "moderators", "settings", "bits"]) _tables[(StreamerBotSource.TwitchDb, table)] = two;
        _tables[(StreamerBotSource.KickDb, "subscribers")] = two;
        _tables[(StreamerBotSource.YouTubeDb, "somethingNew")] = two;
        _tables[(StreamerBotSource.TrovoDb, "spells")] = two;
        var notes = string.Join("\n", Plan()!.Notes);
        foreach (var said in (string[])["2 reward redemptions", "2 records of used power-ups", "2 past raids", "2 past hype trains", "Lists of moderators", "settings (twitch_data.db, 2)", "somethingNew (youtube_data.db, 2)", "no Trovo"])
            Assert.Contains(said, notes);
        Assert.DoesNotContain("bits (", notes);
        _tables.Clear();
        Assert.Null(Plan());
    }

    /// <summary>Triggers hold a reward's id. Cuebot's Kick filter needs the title; its custom power-up filter also takes the id.</summary>
    [Fact]
    public async Task Triggers_for_one_Kick_reward_or_custom_power_up_stay_limited_to_it()
    {
        const string powerUp = "55555555-5555-5555-5555-555555555555";
        using var folder = new SbFolder().Basics().File("actions.json", $$"""
            {"version":24,"actions":[{"id":"{{SbFolder.ActionId}}","enabled":true,"name":"Hello","subActions":[],"triggers":[
            {"id":"33333333-3333-3333-3333-333333333333","type":35024,"enabled":true,"rewardId":"kick-1"},
            {"id":"33333333-3333-3333-3333-333333333334","type":496,"enabled":true,"customPowerUpId":"{{powerUp}}"}]}]}
            """).Table("kick_data.db", "channelRewards", new LiteDB.BsonDocument { ["_id"] = "kick-1", ["title"] = "Dance" });
        using var env = new TransferTestEnv();
        var import = new StreamerBotFolderImport(env.Service, () => [], env.Log);
        await import.ApplyAsync(import.Open(folder.Root), new ImportOptions { ContinueWithoutBackup = true });
        var triggers = Assert.Single(env.Profile.Profile.Actions).Triggers;
        Assert.Equal("Dance", triggers.Single(t => t.Type == "kick.rewardRedemption").Settings["reward"]);
        Assert.Equal(powerUp, triggers.Single(t => t.Type == "twitch.customPowerUpRedemption").Settings["powerUp"]);
    }
}
