using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Core.Transfer.Profile.Reports;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class OverlayStepImportTests
{
    private const string Page = "00000000-0000-4000-8000-000000000001";
    private const string Title = "00000000-0000-4000-8000-000000000002";
    private const string Code = "00000000-0000-4000-8000-000000000003";

    [Fact]
    public async Task Widget_actions_use_the_imported_page_and_layer_and_do_not_approve_code()
    {
        await using var w = new ImportWorld();
        w.Source.Json["OverlayEndpointsV3"] = new JsonArray(new JsonObject { ["ID"] = Page, ["Name"] = "Main" });
        w.Source.Json["OverlayWidgetsV3"] = new JsonArray(Widget(Title, "Text", 0), Widget(Code, "HTML", 4));
        foreach (var (name, id, show) in new[] { ("on", Title, true), ("off", Title, false), ("own", Code, true), ("gone", Page, false) })
            w.AddChat(name, name, [Step("OverlayActionModel", 5, new() { ["WidgetID"] = id, ["ShowWidget"] = show })]);
        var plan = (await w.ImportAsync()).Plan;
        var overlay = Assert.Single(w.Host.Get<OverlayStore>().All());
        var title = overlay.Layers.Single(l => l.Type == "text");
        foreach (var (name, mode) in new[] { ("on", "Show"), ("off", "Hide") })
        {
            var action = w.Host.Action(name);
            Assert.True(StepApproval.IsLocked(action));
            var step = Assert.Single(action.SubActions);
            Assert.Equal("overlays.layer", step.Type);
            Assert.Equal(OverlayLive.Target(overlay.Id, title.Id, title.Name), step.Parameters["layer"]);
            Assert.Equal(mode, step.Parameters["mode"]);
            Assert.Empty(plan.Items.Single(i => i.Name == name).Placeholders);
        }
        var code = overlay.Layers.Single(l => l.Type == "custom");
        Assert.False(code.Visible);
        var live = w.Host.Get<OverlayLive>();
        var assets = w.Host.Get<AssetStore>();
        var layer = new LayerStep(live, w.Host.Get<OverlayStore>(), assets);
        var stepForCode = Assert.Single(w.Host.Action("own").SubActions);
        Assert.Equal("overlays.layer", stepForCode.Type);
        Assert.Equal(AfterMiss.NextStep, stepForCode.AfterMiss);
        bool Change(string mode, bool save = false)
        {
            var settings = new Dictionary<string, string>(stepForCode.Parameters) { ["mode"] = mode, ["save"] = save.ToString(), ["x"] = "25" };
            return live.Change(ParameterValues.From(layer.Parameters, settings), assets);
        }
        var widgets = w.Host.Get<WidgetLibrary>();
        Assert.Null(Assert.Throws<InvalidOperationException>(() => Change("Show")).Miss());
        Assert.False(Change("Hide"));
        Assert.False(Change("Hide", true));
        Assert.True(widgets.Review.Approve(code, widgets.Review.Read(code).Hash));
        Assert.True(Change("Show"));
        Assert.True(Change("Move or resize", true));
        w.Host.Get<WidgetCodeStore>().Write(code.ElementId!.Value, WidgetCode.Empty);
        Assert.Throws<InvalidOperationException>(() => Change("Show", true));
        Assert.False(Change("Hide"));
        Assert.Equal("note", ServiceStepTable.Show(Assert.Single(w.Host.Action("gone").SubActions)));
        Assert.Contains(plan.Items.Single(i => i.Name == "gone").Reasons, r => r.Text.Contains("no single matching layer", StringComparison.Ordinal));

        static JsonObject Widget(string id, string kind, int type) => new()
        {
            ["Name"] = kind, ["IsEnabled"] = true, ["Item"] = new JsonObject
            {
                ["$type"] = $"Overlay{kind}V3Model", ["ID"] = id, ["OverlayEndpointID"] = Page,
                ["Type"] = type, [type == 4 ? "HTML" : "Text"] = "Hello",
            },
        };
    }

    [Fact]
    public async Task Playing_the_end_credits_hides_and_shows_their_layer_and_a_line_of_text_stays_a_note()
    {
        await using var w = new ImportWorld();
        w.Source.Json["OverlayEndpointsV3"] = new JsonArray(new JsonObject { ["ID"] = Page, ["Name"] = "Main" });
        w.Source.Json["OverlayWidgetsV3"] = new JsonArray(Widget(Title, "Text", 0), Widget(Code, "EndCredits", 13));
        w.AddChat("roll", "roll", [Step("OverlayActionModel", 5, new() { ["EndCreditsID"] = Code })]);
        w.AddChat("line", "line", [Step("OverlayActionModel", 5, new() { ["EndCreditsID"] = Code, ["EndCreditsSectionID"] = Page, ["EndCreditsItemText"] = "Thanks" })]);
        foreach (var (name, id) in new[] { ("other", Title), ("gone", Page) })
            w.AddChat(name, name, [Step("OverlayActionModel", 5, new() { ["EndCreditsID"] = id })]);
        var result = await w.ImportAsync();

        var overlay = Assert.Single(w.Host.Get<OverlayStore>().All());
        var credits = overlay.Layers.Single(l => l.Type == "custom");
        var action = w.Host.Action("roll");
        Assert.True(StepApproval.IsLocked(action));
        var steps = Assert.Single(action.SubActions).Branches[GroupSubAction.Steps];   // one step before, one box now
        // An overlay page skips a state it had no time to show, so the layer must stay away for a moment.
        Assert.Equal(["overlays.layer Hide", "core.delay 1000", "overlays.layer Show"],
            steps.Select(s => $"{s.Type} {s.Parameters.GetValueOrDefault(s.Type == "core.delay" ? "milliseconds" : "mode", "1000")}"));
        foreach (var step in steps.Where(s => s.Type == "overlays.layer"))
            Assert.Equal(OverlayLive.Target(overlay.Id, credits.Id, credits.Name), step.Parameters["layer"]);
        Assert.Contains("roll from the start", Reasons("roll"), StringComparison.Ordinal);

        foreach (var name in new[] { "line", "other", "gone" })
            Assert.Equal("note", ServiceStepTable.Show(Assert.Single(w.Host.Action(name).SubActions)));
        Assert.Contains("take no lines of your own", Reasons("line"), StringComparison.Ordinal);
        foreach (var name in new[] { "other", "gone" })
            Assert.Contains("no single matching credits roll", Reasons(name), StringComparison.Ordinal);

        string Reasons(string name) => string.Join("\n", result.Plan.Items.Single(i => i.Name == name).Reasons.Select(r => r.Text));
        static JsonObject Widget(string id, string kind, int type) => new()
        {
            ["Name"] = kind, ["IsEnabled"] = true, ["Item"] = new JsonObject
            {
                ["$type"] = $"Overlay{kind}V3Model", ["ID"] = id, ["OverlayEndpointID"] = Page, ["Type"] = type,
            },
        };
    }

    [Fact]
    public async Task A_named_overlay_gets_percentages_and_the_report_only_offers_steps_that_can_run()
    {
        await using var w = new ImportWorld();
        w.Source.Json["OverlayEndpointsV3"] = new JsonArray(new JsonObject { ["ID"] = Page, ["Name"] = "Main" });
        foreach (var (name, page, time) in new[] { ("play", Page, "3"), ("missing", Title, "3"), ("invalid", "", "0") })
        {
            w.AddChat(name, name, [Step("OverlayActionModel", 5, new()
            {
                ["Duration"] = time,
                ["OverlayItemV3"] = new JsonObject
                {
                    ["$type"] = "OverlayTextV3Model", ["Type"] = 0, ["OverlayEndpointID"] = page,
                    ["PositionType"] = 1, ["XPositionExpression"] = "33", ["YPosition"] = 66,
                    ["Text"] = "Hello", ["HTML"] = "<p>Example</p>",
                },
            })]);
        }
        var result = await w.ImportAsync();
        var pageId = Assert.Single(w.Host.Get<OverlayStore>().All()).Id;
        var step = Assert.Single(w.Host.Action("play").SubActions);
        Assert.Equal(pageId.ToString("D"), step.Parameters["overlay"]);
        Assert.Equal("Percent", step.Parameters["position"]);
        Assert.Equal("33", step.Parameters["x"]);
        Assert.Equal("66", step.Parameters["y"]);
        var moved = result.Plan.Items.Single(i => i.Name == "play");
        Assert.Contains(moved.Notes, n => n.Contains("page code stays behind", StringComparison.Ordinal));
        Assert.All(moved.Notes, note => Assert.Contains(moved.Reasons, r => note.EndsWith(r.Text, StringComparison.Ordinal)));
        foreach (var name in new[] { "missing", "invalid" })
            Assert.Equal("note", ServiceStepTable.Show(Assert.Single(w.Host.Action(name).SubActions)));
    }

    [Theory]
    [InlineData("Text", 0, "'Text':'<b>plain</b>','FontSize':39,'FontColor':'#2a3344'", "text=<b>plain</b>, color=#2a3344, fontSize=39")]
    [InlineData("Image", 1, "'FilePath':'https://example.invalid/test.png'", "media=https://example.invalid/test.png")]
    [InlineData("Video", 2, "'FilePath':'https://example.invalid/test.webm','Volume':0.5725,'StartTime':'3','Loop':true", "media=https://example.invalid/test.webm, volume=57.25, start=3, loop=true")]
    [InlineData("YouTube", 3, "'VideoID':'abc12345_-X','Volume':57,'StartTime':'6'", "youtube=abc12345_-X, volume=57, start=6")]
    public async Task Temporary_visuals_keep_time_size_pixel_position_and_supported_animations(string kind, int type, string extra, string expected)
    {
        await using var w = new ImportWorld();
        var item = JsonNode.Parse("{" + extra.Replace('\'', '"') + "}")!.AsObject();
        (item["$type"], item["Type"]) = ($"Overlay{kind}V3Model", type);
        (item["PositionType"], item["XPosition"], item["YPosition"]) = (2, -15, 99);
        (item["Width"], item["Height"]) = (640, 360);
        w.AddChat("show", "show", [Step("OverlayActionModel", 5, new()
        {
            ["OverlayItemV3"] = item, ["Duration"] = "2.75",
            ["EntranceAnimation"] = new JsonObject { ["AnimateCSSAnimation"] = 32 },
            ["ExitAnimation"] = new JsonObject { ["AnimateCSSAnimation"] = 45 },
        })]);
        var result = await w.ImportAsync();
        var action = w.Host.Action("show");
        Assert.True(StepApproval.IsLocked(action));
        var step = Assert.Single(action.SubActions);
        Assert.Equal($"overlays.showOnce(overlay=page, kind={kind}, seconds=2.75, {expected}, position=Pixels, x=-15, y=99, width=640, height=360, enter=fadeIn, exit=fadeOut)", ServiceStepTable.Show(step));
        Assert.Equal(Assert.Single(w.Host.Get<OverlayStore>().All()).Id.ToString("D"), step.Parameters["overlay"]);
        var itemPlan = result.Plan.Items.Single(i => i.Name == "show");
        Assert.Empty(itemPlan.KeptOff);
        Assert.All(itemPlan.Notes, note => Assert.Contains(itemPlan.Reasons, r => note.EndsWith(r.Text, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Unsafe_files_need_a_picker_and_unavailable_options_are_reported()
    {
        await using var w = new ImportWorld();
        foreach (var (name, type, number) in new[] { ("picture", "Image", 1), ("own", "HTML", 4), ("long", "Text", 0) })
        {
            var item = new JsonObject { ["$type"] = $"Overlay{type}V3Model", ["Type"] = number };
            if (type == "Image")
            {
                item["FilePath"] = "file:///private.png";
                (item["PositionType"], item["XPosition"], item["XMaximum"]) = (3, 2, 8);
            }
            w.AddChat(name, name, [Step("OverlayActionModel", 5, new()
            {
                ["OverlayItemV3"] = item, ["Duration"] = name == "long" ? "601" : "4",
                ["EntranceAnimation"] = new JsonObject { ["WoahCSSAnimation"] = 2 },
            })]);
        }
        var result = await w.ImportAsync();
        var image = Assert.Single(w.Host.Action("picture").SubActions);
        Assert.Equal("", image.Parameters["media"]);
        Assert.Equal("$math(rUnid(2,7))$", image.Parameters["x"]);
        Assert.False(image.Parameters.ContainsKey("enter"));
        var moved = result.Plan.Items.Single(i => i.Name == "picture");
        Assert.Contains(moved.Reasons, r => r.Text.Contains("animation is unavailable", StringComparison.Ordinal));
        Assert.Contains(moved.KeptOff, r => r.Contains(OverlayStepPlan.PickFile, StringComparison.Ordinal));
        Assert.All(moved.Notes.Concat(moved.KeptOff), note => Assert.Contains(moved.Reasons, r => note.EndsWith(r.Text, StringComparison.Ordinal)));
        foreach (var name in new[] { "own", "long" })
            Assert.Equal("note", ServiceStepTable.Show(Assert.Single(w.Host.Action(name).SubActions)));
    }
}
