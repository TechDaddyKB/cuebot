using System.Text.Json.Nodes;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Core.Overlays.Wheels;
using Cuebot.Core.Subathon;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>The exact places, sizes, volumes, chances and amounts of widgets, each with two values and no two alike.</summary>
public sealed class ExactOverlayTests : IAsyncLifetime
{
    private readonly ImportWorld _w = new();

    public Task InitializeAsync()
    {
        _w.Source.Json["OverlayEndpointsV3"] = new JsonArray(new JsonObject { ["ID"] = Id(1), ["Name"] = "Main" });
        _w.Source.Json["OverlayWidgetsV3"] = new JsonArray();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _w.DisposeAsync().AsTask();

    private static string Id(int number) => $"00000000-0000-4000-8000-{number:D12}";
    private static JsonObject Json(string fields) => JsonNode.Parse("{" + fields.Replace('\'', '"') + "}")!.AsObject();

    /// <summary>A widget with this name; its id is the number of widgets before it plus 10.</summary>
    private string Add(string name, string type, int number, string fields)
    {
        var all = _w.Source.Json["OverlayWidgetsV3"]!.AsArray();
        var (id, item) = (Id(all.Count + 10), Json(fields));
        (item["$type"], item["ID"], item["OverlayEndpointID"], item["Type"]) = ($"{Space}Overlay{type}V3Model, Other", id, Id(1), number);
        all.Add(new JsonObject { ["Name"] = name, ["IsEnabled"] = true, ["Item"] = item });
        return id;
    }

    private async Task<Dictionary<string, OverlayLayer>> LayersAsync()
    {
        await _w.ImportAsync();
        return Assert.Single(_w.Host.Get<OverlayStore>().All()).Layers.ToDictionary(l => l.Name);
    }

    private JsonObject Data(OverlayLayer layer) => WidgetCode.ParseObject(_w.Host.Get<WidgetCodeStore>().Read(layer.ElementId!.Value).Data);

    [Fact]
    public async Task Places_and_sizes()
    {
        // The place is the corner in pixels, or the middle in percent.
        (string Type, int Number, string Fields, (double, double, double, double) Expected)[] rows =
        [
            ("Text", 0, "'PositionType':2,'XPosition':700,'YPosition':15,'Width':64,'Height':320", (700, 15, 64, 320)),
            ("Text", 0, "'PositionType':2,'XPosition':31,'YPosition':902,'Width':512,'Height':48", (31, 902, 512, 48)),
            ("Text", 0, "'PositionType':1,'XPosition':20,'YPosition':70,'Width':100,'Height':40", (334, 736, 100, 40)),
            ("Text", 0, "'PositionType':0,'XPosition':75,'YPosition':10,'Width':300,'Height':60", (1290, 78, 300, 60)),
            ("Text", 0, "'PositionType':3,'XPosition':12,'YPosition':34,'XMaximum':56,'YMaximum':78,'Width':90,'Height':110", (12, 34, 90, 110)),
            ("Image", 1, "'PositionType':2,'XPosition':13,'YPosition':240,'Width':222,'Height':111", (13, 240, 222, 111)),
            ("Wheel", 17, "'EqualProbabilityForOutcomes':true,'Outcomes':[{'Name':'A'},{'Name':'B'}],'PositionType':2,'XPosition':11,'YPosition':22,'Size':300", (11, 22, 300, 300)),
            ("Wheel", 17, "'EqualProbabilityForOutcomes':true,'Outcomes':[{'Name':'A'},{'Name':'B'}],'PositionType':1,'XPosition':50,'YPosition':60,'Size':650", (635, 323, 650, 650)),
        ];
        foreach (var (i, row) in rows.Index()) Add($"Row {i}", row.Type, row.Number, row.Fields);
        var layers = await LayersAsync();
        foreach (var (i, row) in rows.Index())
            Assert.Equal((row.Fields, row.Expected), (row.Fields, ((double)layers[$"Row {i}"].X, (double)layers[$"Row {i}"].Y, (double)layers[$"Row {i}"].Width, (double)layers[$"Row {i}"].Height)));
    }

    [Theory]
    [InlineData("0.35", 35, 33)]
    [InlineData("0.8", 80, 71)]
    public async Task Volumes_and_letter_sizes(string volume, int percent, int size)
    {
        Add("Film", "Video", 2, $"'FilePath':'https://example.invalid/a.mp4','Volume':{volume}");
        Add("Words", "Text", 0, $"'Text':'Hello','FontSize':{size}");
        var layers = await LayersAsync();
        Assert.Equal((percent, size), ((int)layers["Film"].Settings!["volume"]!, (int)layers["Words"].Settings!["size"]!));
    }

    [Fact]
    public async Task Chances_of_a_wheel()
    {
        Add("Two", "Wheel", 17, "'Outcomes':[{'Name':'First','Probability':60,'Modifier':-5},{'Name':'Second','Probability':40,'Modifier':5}]");
        Add("Three", "Wheel", 17, "'Outcomes':[{'Name':'A','Probability':12.5,'Modifier':2},{'Name':'B','Probability':37.5,'Modifier':-1.5},{'Name':'C','Probability':50,'Modifier':-0.5}]");
        Add("Equal", "Wheel", 17, "'EqualProbabilityForOutcomes':true,'Outcomes':[{'Name':'A','Probability':90,'Modifier':3},{'Name':'B','Probability':10,'Modifier':4}]");
        var layers = await LayersAsync();
        Assert.Equal("First 60 -5, Second 40 5", Prizes("Two"));
        Assert.Equal("A 12.5 2, B 37.5 -1.5, C 50 -0.5", Prizes("Three"));
        Assert.Equal("A 50 0, B 50 0", Prizes("Equal"));

        string Prizes(string name) => string.Join(", ", Wheel.From(_w.Host.Get<ElementStore>().Get(layers[name].ElementId!.Value))!.Prizes
            .Select(p => FormattableString.Invariant($"{p.Name} {p.Chance:0.##} {p.Change:0.##}")));
    }

    [Theory]
    [InlineData(3600, 1, 2, 3, 0.5, 0.25, 60, 30, 300, 600, 900, 10, 20)]
    [InlineData(90, 14, 13, 12, 0.01, 0.02, 7, 8, 50, 40, 30, 6, 5)]
    public async Task Amounts_of_a_timer(int start, double follow, double raid, double raider, double bits, double kicks, double tip, double superChat, double one, double two, double three, double member, double kickSub)
    {
        Add("Clock", "PersistentTimer", 8, FormattableString.Invariant($"'InitialAmount':{start},'FollowAmount':{follow},'RaidAmount':{raid},'RaidPerViewAmount':{raider},'TwitchBitsAmount':{bits},'KickKicksAmount':{kicks},'DonationAmount':{tip},'YouTubeSuperChatAmount':{superChat},")
            + FormattableString.Invariant($"'TwitchSubscriptionsAmount':{{'1':{one},'2':{two},'3':{three}}},'YouTubeMembershipsAmount':{{'Fan':{member}}},'KickSubscriptionsAmount':{{'1':{kickSub}}}"));
        await _w.ImportAsync();
        var timer = Assert.Single(_w.Host.Get<SubathonService>().Timers());
        var v = timer.Values;
        Assert.Equal((start, start), (timer.InitialSeconds, timer.RemainingSeconds));
        Assert.Equal((follow, raid, raider), (v.Follow, v.RaidEach, v.RaidPerViewer));
        Assert.Equal((bits * 100, kicks * 100, tip, superChat), (v.Per100Bits, v.Per100Kicks, v.MoneyValue(""), v.MoneyValue("YouTube")));
        Assert.Equal((one, two, three, member, kickSub), (v.TwitchTier1, v.TwitchTier2, v.TwitchTier3, v.YouTubeMembership, v.KickSub));
    }

    [Theory]
    [InlineData(5000, 250, 5, 100, 2, 7, 3)]
    [InlineData(900, 40, 11, 21, 4, 9, 6)]
    public async Task Health_and_damage_of_a_boss(int health, int more, int follow, int sub, int bit, int tip, int raider)
    {
        Add("Boss", "StreamBoss", 10, $"'BaseHealth':{health},'KillBonusHealth':{more},'FollowAmount':{follow},'TwitchSubscriptionsAmount':{{'1':{sub}}},'TwitchBitsAmount':{bit},'DonationAmount':{tip},'RaidPerViewAmount':{raider}");
        var data = Data((await LayersAsync())["Boss"]);
        Assert.Equal([health, more, follow, sub, bit, tip, raider], new[] { "startHp", "hpIncrease", "perFollow", "perSub", "perBit", "perDollar", "perRaider" }.Select(k => (int)data[k]!));
    }

    [Fact]
    public async Task Steps_of_goals_and_what_adds_to_them()
    {
        var one = Add("One", "Goal", 11, "'SegmentType':0,'StartingAmountCustom':4,'Segments':[{'Name':'A','Amount':10},{'Name':'B','Amount':25}]");
        var two = Add("Two", "Goal", 11, "'SegmentType':1,'StartingAmountCustom':9,'Segments':[{'Name':'A','Amount':10},{'Name':'B','Amount':25}]");
        var clock = Add("Clock", "PersistentTimer", 8, "'InitialAmount':60");
        foreach (var (name, fields) in new[]
        {
            ("goal 2", $"'GoalID':'{one}','GoalAmount':'2'"), ("goal 7", $"'GoalID':'{two}','GoalAmount':'7'"),
            ("time 90", $"'PersistentTimerID':'{clock}','TimeAmount':'90'"), ("time 15", $"'PersistentTimerID':'{clock}','TimeAmount':'15'"),
        }) _w.AddChat(name, name.Replace(" ", "", StringComparison.Ordinal), [Step("OverlayActionModel", 5, Json(fields))]);
        await _w.ImportAsync();

        var goals = _w.Host.Get<SubathonService>().Goals().ToDictionary(g => g.Name);
        Assert.Equal((4, "A 10, B 35"), (goals["One"].Points, Show(goals["One"])));
        Assert.Equal((9, "A 10, B 25"), (goals["Two"].Points, Show(goals["Two"])));
        Assert.Equal((goals["One"].Id.ToString(), "2"), Written("goal 2", "goal", "points"));
        Assert.Equal((goals["Two"].Id.ToString(), "7"), Written("goal 7", "goal", "points"));
        Assert.Equal("90", Written("time 90", "timer", "seconds").Item2);
        Assert.Equal("15", Written("time 15", "timer", "seconds").Item2);

        static string Show(GoalLadder goal) => string.Join(", ", goal.Steps.Select(s => $"{s.Name} {s.Points}"));
        (string, string) Written(string name, string target, string amount)
        {
            var step = Assert.Single(_w.Host.Action(name).SubActions).Parameters;
            return (step[target], step[amount]);
        }
    }

    [Theory]
    [InlineData(2, "Pixels", 700, 15, 64, 320, "4", "57")]
    [InlineData(1, "Percent", 20, 71, 512, 48, "9.5", "8")]
    public async Task Place_time_and_volume_of_a_temporary_video(int type, string position, int x, int y, int width, int height, string seconds, string start)
    {
        _w.AddChat("Show", "show", [Step("OverlayActionModel", 5, new()
        {
            ["Duration"] = seconds,
            ["OverlayItemV3"] = Json($"'$type':'OverlayVideoV3Model','Type':2,'FilePath':'https://example.invalid/a.mp4','Volume':0.{width},'StartTime':'{start}','PositionType':{type},'XPosition':{x},'YPosition':{y},'Width':{width},'Height':{height}"),
        })]);
        await _w.ImportAsync();
        var step = ServiceStepTable.Show(Assert.Single(_w.Host.Action("Show").SubActions));
        var volume = (width == 64 ? "64" : "51.2");
        Assert.Equal($"overlays.showOnce(overlay=page, kind=Video, seconds={seconds}, media=https://example.invalid/a.mp4, volume={volume}, start={start}, position={position}, x={x}, y={y}, width={width}, height={height})", step);
    }
}
