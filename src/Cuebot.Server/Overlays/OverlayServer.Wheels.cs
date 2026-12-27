using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;

namespace Cuebot.Server.Overlays;

public sealed partial class OverlayServer
{
    private readonly System.Collections.Concurrent.ConcurrentDictionary<Guid, bool> _brokenWheels = new();

    private OverlayMessage HelloMessage(Overlay overlay, JsonObject message)
    {
        if (WheelViews(overlay, null) is { } wheels) message["wheels"] = wheels;
        return new(message.ToJsonString(), overlay.Id);
    }

    private JsonObject? WheelViews(Overlay design, OverlayClient? first)
    {
        JsonObject? views = null;
        HashSet<Guid> heard = [];
        foreach (var layer in design.Layers)
        {
            if (!layer.Visible || layer.ElementId is not { } id ||
                BuiltInWidgets.KindOf(_services.Elements?.Get(id)) != "wheel" || _services.Wheels is not { } wheels) continue;
            JsonNode view;
            try { view = wheels.Snapshot(id); }
            catch (Exception ex) when (ex is InvalidOperationException or JsonException)
            {
                // Settings of one wheel that cannot be read must not keep the rest of the overlay off the stream.
                if (_brokenWheels.TryAdd(id, true)) _services.Log.Warn("Overlays", $"The wheel \"{layer.Name}\" is not shown: {ex.Message}");
                continue;
            }
            _brokenWheels.TryRemove(id, out _);
            view["audio"] = first is not null && heard.Add(id) && !_clients.Values.Any(c =>
                c.Order > 0 && c.Order < first.Order && !c.Preview && c.OverlayId != design.Id && ShowsWheel(c, id));
            (views ??= [])[layer.Id.ToString("D")] = view;
        }
        return views;
    }

    private bool ShowsWheel(OverlayClient client, Guid id)
    {
        var design = _services.Overlays?.Get(client.OverlayId);
        if (design is null || client.Token != design.Token) return false;
        _services.OverlayLive?.Overrides(design);
        return design.Layers.Any(l => l.Visible && l.ElementId == id);
    }
}
