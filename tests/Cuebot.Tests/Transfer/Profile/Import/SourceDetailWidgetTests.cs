using System.Text.Json.Nodes;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Core.Subathon;
using Cuebot.Core.Transfer.Profile;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class SourceDetailWidgetTests : SourceDetailRun
{
    private static readonly (int Type, string Fields)[] Widgets =
    [
        (0, "'Text':'Hi'"), (1, "'FilePath':'https://example.invalid/a.png'"), (2, "'FilePath':'https://example.invalid/a.mp4','Volume':0.5"), (4, "'HTML':'<b>x</b>'"), (999, "'HTML':'<b>x</b>'"), (998, "'Javascript':'go()'"),
        (8, "'InitialAmount':60"), (9, "'Displays':{'NewFollower':{'Type':2,'IsEnabled':true,'Format':'{Username}'}}"), (10, "'BaseHealth':500"),
        (11, "'Segments':[{'Name':'One','Amount':10},{'Name':'Two','Amount':20}]"), (11, "'GoalType':2,'Segments':[{'Name':'One','Amount':10},{'Name':'Two','Amount':20}]"), (12, "'FontSize':20"), (13, "'Sections':[{'Type':10,'Name':'Subs'}]"),
        (14, "'TotalToShow':4"), (15, "'TotalToShow':4"), (16, "'LeaderboardType':2,'TotalToShow':5"), (17, "'EqualProbabilityForOutcomes':false,'Outcomes':[{'Name':'A','Probability':50,'Color':'#112233'},{'Name':'B','Probability':50,'Color':'#112233'}]"),
        (19, "'EmoteWidth':50,'AnimationType':0"), (20, "'UseWithTwitchPolls':true"),
    ];

    private static JsonObject Parse(string fields) => JsonNode.Parse("{" + fields.Replace('\'', '"') + "}")!.AsObject();

    [Fact]
    public async Task Every_detail_of_a_widget() => Check(await InPartsAsync((w, isMine) =>
    {
        var cases = new List<SourceDetailCase>();
        // Every other kind of widget stays behind.
        var others = SourceSchema.Choices("OverlayItemV3Type").Where(t => SourceSchema.Find($"Overlay{t.Name}V3Model") is not null && !Widgets.Any(w => w.Type == t.Number)).Select(t => ((int)t.Number, ""));
        foreach (var (type, fields) in Widgets.Concat(others).Where((_, i) => isMine(i)))
        {
            var kind = $"Overlay{SourceSchema.Choice("OverlayItemV3Type", type).Name}V3Model";
            var item = Parse("'FontName':'Arial','FontSize':30,'FontColor':'#445566','Width':500,'Height':80,'PositionType':2,'XPosition':30,'YPosition':40,'TextAlignment':0");
            // One note stands for the place of what fills the whole overlay.
            if (type is 13 or 19) foreach (var place in new[] { "Width", "Height", "PositionType", "XPosition", "YPosition" }) item.Remove(place);
            foreach (var (name, value) in Parse(fields)) item[name] = value?.DeepClone();
            (item["$type"], item["Type"]) = (kind, type);
            cases.AddRange(SourceDetailBench.Vary(kind, item, w.Ids).Select(c => c with { Name = $"{kind} {c.Name}" }));
        }
        var widgets = new JsonArray();
        w.World.Source.Json["OverlayWidgetsV3"] = widgets;
        return w.RunAsync(cases, (name, item) =>
        {
            item["ID"] = $"f0000000-0000-4000-8000-{widgets.Count + 1:D12}";
            item["Layer"] ??= 0;
            // Each change of a page saves all of it, so many small pages are quicker than a big one.
            item["OverlayEndpointID"] = SourceDetailWorld.Page(widgets.Count / 25 % 40 + 1);
            widgets.Add(new JsonObject { ["Name"] = name, ["IsEnabled"] = true, ["Item"] = item });
        }, () => Widget(w.World.Host));
    }), "OverlaySoundV3Model");

    private static Func<string, object?> Widget(ImportHost host)
    {
        var layers = host.Get<OverlayStore>().All().SelectMany(o => o.Layers).ToLookup(l => l.Name);
        var (code, elements, subathon) = (host.Get<WidgetCodeStore>(), host.Get<ElementStore>(), host.Get<SubathonService>());
        var (timers, goals) = (subathon.Timers().ToDictionary(t => t.Name), subathon.Goals().ToDictionary(g => g.Name));
        return name => new
        {
            // The code of the streamer is a second layer under almost the same name.
            Layers = layers[name].Concat(layers[name + " (your code)"]).Select(l => (l, l.ElementId is { } id ? (code.Read(id), elements.Get(id)?.Settings) : default)).Select(l => new { l.l, l.Item2.Item1, l.Item2.Settings }).ToArray(),
            Timer = timers.GetValueOrDefault(name), Goal = goals.GetValueOrDefault(name),
        };
    }
}
