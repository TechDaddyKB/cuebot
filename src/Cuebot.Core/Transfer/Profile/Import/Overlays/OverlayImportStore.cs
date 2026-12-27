using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>An overlay as import data. Its token is private, so it is not part of this and never gets into undo data.</summary>
internal sealed record ImportedOverlay(string Name, int Width, int Height);

/// <summary>A layer with the library item and the code it uses.</summary>
internal sealed record ImportedLayer(Guid Overlay, OverlayLayer Layer, OverlayElement? Element, WidgetCode? Code);

/// <summary>
/// Overlays and the layers an import puts on them. They share one store, because a layer needs its overlay: "page/id" is an
/// overlay, "layer/id" a layer. A layer and its library item have the same id.
/// </summary>
internal sealed class OverlayImportStore(Func<OverlayStore> allOverlays, Func<ElementStore> allElements, Func<WidgetCodeStore> allCode, Func<WidgetLibrary> allItems) : IImportStore
{
    public const string Id = "overlay";
    private const string Page = "page/", LayerPart = "layer/";
    private readonly Lock _gate = new();

    // Asked for when an import needs them: the stores of an import are made at the start of Cuebot.
    private OverlayStore Overlays => allOverlays();
    private ElementStore Elements => allElements();
    private WidgetCodeStore Code => allCode();
    private WidgetLibrary Library => allItems();

    public static string PageKey(Guid id) => Page + id.ToString("D");
    public static string LayerKey(Guid id) => LayerPart + id.ToString("D");

    public string Kind => Id;
    public string Title => "overlays";

    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys)
    {
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        if (keys.Count == 0) return found;
        var all = Overlays.All();
        var layers = all.SelectMany(o => o.Layers.Select(l => (Overlay: o.Id, Layer: l))).DistinctBy(l => l.Layer.Id).ToDictionary(l => l.Layer.Id);
        foreach (var key in keys)
        {
            var id = IdOf(key);
            if (IsPage(key))
            {
                if (all.FirstOrDefault(o => o.Id == id) is { } overlay) found[key] = ImportJson.Write(new ImportedOverlay(overlay.Name, overlay.Width, overlay.Height));
            }
            else if (layers.TryGetValue(id, out var at))
            {
                var element = at.Layer.ElementId is { } used ? Elements.Get(used) : null;
                if (at.Layer.ElementId is not null && element is null) continue;
                // The stores set these times themselves.
                if (element is not null) element.Created = element.Modified = default;
                found[key] = ImportJson.Write(new ImportedLayer(at.Overlay, at.Layer, element, element is null ? null : Code.Read(element.Id)));
            }
        }
        return found;
    }

    public string Print(string json) => ImportJson.Hash(IsLayer(json) ? Shown(json, _ => true) : json);

    public string Update(string now, string imported, bool mayBeOn) => IsLayer(imported) ? Shown(imported, _ => mayBeOn && IsShown(now)) : imported;

    public string Restore(string now, string before) => IsLayer(before) ? Shown(before, shown => shown && IsShown(now)) : before;

    public string Name(string key, string json) => IsPage(key) ? ImportJson.Read<ImportedOverlay>(json).Name : ImportJson.Read<ImportedLayer>(json).Layer.Name;

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
    {
        lock (_gate)
        {
            ImportJson.ThrowIfStale(writes, Read([.. writes.Select(w => w.Key)]));
            // An overlay comes before its layers and goes after them.
            var steps = writes.Where(w => IsPage(w.Key) && w.After is not null).Concat(writes.Where(w => !IsPage(w.Key))).Concat(writes.Where(w => IsPage(w.Key) && w.After is null)).ToList();
            var done = 0;
            try
            {
                for (; done < steps.Count; done++) Apply(steps[done].Key, steps[done].After);
            }
            catch
            {
                for (; done >= 0; done--)
                    if (done < steps.Count) Apply(steps[done].Key, steps[done].Before);
                throw;
            }
        }
        return Task.CompletedTask;
    }

    public Exception? TrySave() => Elements.TrySave() ?? Overlays.TrySave();

    private void Apply(string key, string? json)
    {
        var id = IdOf(key);
        if (IsPage(key)) ApplyPage(id, json is null ? null : ImportJson.Read<ImportedOverlay>(json));
        else if (json is null) Remove(id);
        else Put(ImportJson.Read<ImportedLayer>(json));
    }

    private void ApplyPage(Guid id, ImportedOverlay? page)
    {
        if (page is null)
        {
            // What is still on it is the streamer's own, or was changed by them.
            if (Overlays.Get(id) is { Layers.Count: 0 }) Overlays.Delete(id);
        }
        else if (!Overlays.Update(id, o => (o.Name, o.Width, o.Height) = (page.Name, page.Width, page.Height)))
            Overlays.Put(new Overlay { Id = id, Name = page.Name, Width = page.Width, Height = page.Height });
    }

    private void Put(ImportedLayer item)
    {
        if (Overlays.Get(item.Overlay) is null) throw new InvalidOperationException("The overlay of a layer is gone.");
        if (item is { Element: { } element, Code: { } panes })
        {
            Code.Write(element.Id, panes);
            if (!Elements.Update(element.Id, e => (e.Name, e.Type, e.Settings) = (element.Name, element.Type, element.Settings))) Elements.Add(element);
        }
        foreach (var other in Overlays.All().Where(o => o.Id != item.Overlay && o.Layers.Any(l => l.Id == item.Layer.Id)))
            Overlays.Update(other.Id, o => o.Layers.RemoveAll(l => l.Id == item.Layer.Id));
        Overlays.Update(item.Overlay, o =>
        {
            var at = o.Layers.FindIndex(l => l.Id == item.Layer.Id);
            if (at < 0) o.Layers.Add(item.Layer);
            else o.Layers[at] = item.Layer;
        });
    }

    private void Remove(Guid id)
    {
        foreach (var overlay in Overlays.All().Where(o => o.Layers.Any(l => l.Id == id))) Library.RemoveLayer(overlay.Id, id);
        Library.Delete(id);   // stays when the streamer uses it on another layer
    }

    private static string Shown(string json, Func<bool, bool> visible)
    {
        var item = ImportJson.Read<ImportedLayer>(json);
        item.Layer.Visible = visible(item.Layer.Visible);
        return ImportJson.Write(item);
    }

    private static bool IsShown(string json) => ImportJson.Read<ImportedLayer>(json).Layer.Visible;

    /// <summary>The texts of an overlay and of a layer: only the last one has a layer.</summary>
    private static bool IsLayer(string json) => ImportJson.Read<ImportedLayer>(json).Layer is not null;
    private static bool IsPage(string key) => key.StartsWith(Page, StringComparison.Ordinal);
    private static Guid IdOf(string key) => Guid.Parse(key[(key.IndexOf('/', StringComparison.Ordinal) + 1)..]);
}
