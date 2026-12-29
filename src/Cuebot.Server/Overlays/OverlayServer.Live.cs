using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Overlays;

namespace Cuebot.Server.Overlays;

public sealed partial class OverlayServer
{
    private long _order;
    private long _revision;

    // Register before taking the snapshot. An overlapping newer snapshot wins, including an empty one.
    private void Render(Guid id)
    {
        RenderPage(id);
        // A library wheel can be on several overlays. Reassign audio when a page hides or loses its copy.
        if (_services.Overlays?.Get(id) is not { } design) return;
        var wheels = design.Layers.Select(l => l.ElementId).OfType<Guid>()
            .Where(key => Cuebot.Core.Overlays.Widgets.BuiltInWidgets.KindOf(_services.Elements?.Get(key)) == "wheel").ToHashSet();
        if (wheels.Count == 0) return;
        foreach (var other in _clients.Values.Select(c => c.OverlayId).Distinct())
            if (other != id && _services.Overlays.Get(other)?.Layers.Any(l => l.ElementId is { } key && wheels.Contains(key)) == true)
                RenderPage(other);
    }

    private void RenderPage(Guid id)
    {
        var revision = Interlocked.Increment(ref _revision);
        var pages = _clients.Values.Where(c => c.OverlayId == id && c.Order != 0).OrderBy(c => c.Preview).ThenBy(c => c.Order).ToArray();
        if (pages.Length == 0 || _services.OverlayLive is not { } live || _services.Overlays?.Get(id) is not { } design) return;
        var state = new JsonObject
        {
            ["type"] = "render",
            ["version"] = design.Modified.ToString("O", CultureInfo.InvariantCulture),
            ["layers"] = new JsonArray([.. live.Overrides(design).Select(l => (JsonNode)OverlayWidgetHost.LayerConfig(l, _services.Widgets))]),
            ["items"] = JsonSerializer.SerializeToNode(live.Playing(id), JsonSerializerOptions.Web),
        };
        var wheels = WheelViews(design, pages.FirstOrDefault(c => !c.Preview && c.Token == design.Token));
        var audio = true;
        OverlayMessage? silent = null;
        foreach (var client in pages)
        {
            if (client.Token != design.Token) continue;
            if (wheels is not null)
            {
                if (!audio) foreach (var view in wheels) view.Value!["audio"] = false;
                state["wheels"] = wheels;
            }
            state["audio"] = audio;
            var message = audio ? new OverlayMessage(state.ToJsonString(), id) : silent ??= new OverlayMessage(state.ToJsonString(), id);
            client.Outbox.Render(revision, message);
            audio = false;
        }
    }
}
