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
        var audio = true;
        OverlayMessage? silent = null;
        foreach (var client in pages)
        {
            if (client.Token != design.Token) continue;
            state["audio"] = audio;
            var message = audio ? new OverlayMessage(state.ToJsonString(), id) : silent ??= new OverlayMessage(state.ToJsonString(), id);
            client.Outbox.Render(revision, message);
            audio = false;
        }
    }
}
