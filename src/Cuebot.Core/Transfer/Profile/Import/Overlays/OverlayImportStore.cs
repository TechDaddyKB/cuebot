using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>An overlay as import data. Its token is private, so it is not part of this and never gets into undo data.</summary>
internal sealed record ImportedOverlay(string Name, int Width, int Height);

/// <summary>A layer with the library item and the code it uses.</summary>
internal sealed record ImportedLayer(Guid Overlay, OverlayLayer Layer, OverlayElement? Element, WidgetCode? Code);

/// <summary>
/// Overlays and the layers an import puts on them. They share one store, because a layer needs its overlay: "page/id" is an
/// overlay, "layer/id" a layer. Edited scripts get a separate library item for each version.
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

    // Showing a layer or approving its code is not a change to what was imported.
    public string Print(string json) => ImportJson.Hash(IsLayer(json) ? Shown(json, _ => true, _ => null) : json);

    public string Update(string now, string imported, bool mayBeOn)
    {
        if (!IsLayer(imported)) return imported;
        var old = ImportJson.Read<ImportedLayer>(now).Element;
        // An approval stands for exact code, so it stays only with the same version.
        return Shown(imported, _ => mayBeOn && IsShown(now), item => item.Id == old?.Id ? old.Review?.Approved : null);
    }

    public string Restore(string now, string before) => IsLayer(before) ? Shown(before, shown => shown && IsShown(now), item => item.Review?.Approved) : before;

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
                for (; done < steps.Count; done++)
                {
                    if (NewStatic(steps[done]) is not { } first)
                    {
                        Apply(steps[done].Key, steps[done].Before, steps[done].After);
                        continue;
                    }
                    // Each update saves the whole page. Add neighbouring static layers in drawing order in one edit.
                    var layers = new List<OverlayLayer> { first.Layer };
                    while (done + 1 < steps.Count && NewStatic(steps[done + 1]) is { } next && next.Overlay == first.Overlay)
                    {
                        layers.Add(next.Layer);
                        done++;
                    }
                    if (!Overlays.Update(first.Overlay, o => o.Layers.AddRange(layers)))
                        throw new InvalidOperationException("The overlay of a layer is gone.");
                }
            }
            catch
            {
                for (; done >= 0; done--)
                    if (done < steps.Count) Apply(steps[done].Key, steps[done].After, steps[done].Before);
                throw;
            }
        }
        return Task.CompletedTask;
    }

    private static ImportedLayer? NewStatic(ImportWrite write) =>
        write.Before is null && write.After is not null && !IsPage(write.Key) &&
        ImportJson.Read<ImportedLayer>(write.After) is { Element: null, Layer.ElementId: null } item ? item : null;

    public Exception? TrySave() => Elements.TrySave() ?? Overlays.TrySave();

    private void Apply(string key, string? before, string? json)
    {
        var id = IdOf(key);
        if (IsPage(key)) ApplyPage(id, json is null ? null : ImportJson.Read<ImportedOverlay>(json));
        else
        {
            // The stale check verified this placement. Avoid copying every overlay for each layer.
            var previous = before is null ? null : ImportJson.Read<ImportedLayer>(before);
            var next = json is null ? null : ImportJson.Read<ImportedLayer>(json);
            if (previous is not null && previous.Overlay != next?.Overlay) Library.RemoveLayer(previous.Overlay, id);
            if (next is not null) Put(next, previous?.Layer.ElementId);
            if (previous?.Layer.ElementId is { } old && old != next?.Layer.ElementId) DeleteOwned(id, old);
        }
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

    // New code must never replace the version on a visible layer, including one reused from the library.
    internal static Guid CodeId(Guid layer, WidgetCode code) =>
        SourceProfileIds.Derive(layer.ToString("D"), ImportJson.Hash(ImportJson.Write(code)));

    private void DeleteOwned(Guid layer, Guid element)
    {
        if (element == layer || element == CodeId(layer, Code.Read(element))) Library.Delete(element);
    }

    private void Put(ImportedLayer item, Guid? previous)
    {
        if (item is { Element: { } element, Code: { } panes })
        {
            if (previous != element.Id && Elements.Get(element.Id) is not null)
            {
                // Undo can point back at a version that another layer still uses. Leave the streamer's edits alone.
                if (Code.Read(element.Id) != panes) throw new ImportStaleException();
                if (element.Review is not null) Elements.Update(element.Id, e => e.Review ??= new CodeReview());
            }
            else
            {
                Code.Write(element.Id, panes);
                if (!Elements.Update(element.Id, e => (e.Name, e.Type, e.Settings, e.Review) = (element.Name, element.Type, element.Settings, element.Review))) Elements.Add(element);
            }
        }
        if (!Overlays.Update(item.Overlay, o =>
        {
            var at = o.Layers.FindIndex(l => l.Id == item.Layer.Id);
            if (at < 0) o.Layers.Add(item.Layer);
            else o.Layers[at] = item.Layer;
        })) throw new InvalidOperationException("The overlay of a layer is gone.");
    }

    private static string Shown(string json, Func<bool, bool> visible, Func<OverlayElement, string?> approved)
    {
        var item = ImportJson.Read<ImportedLayer>(json);
        item.Layer.Visible = visible(item.Layer.Visible);
        if (item.Element is { Review: not null } element) element.Review = new CodeReview { Approved = approved(element) };
        return ImportJson.Write(item);
    }

    private static bool IsShown(string json) => ImportJson.Read<ImportedLayer>(json).Layer.Visible;

    /// <summary>The texts of an overlay and of a layer: only the last one has a layer.</summary>
    private static bool IsLayer(string json) => ImportJson.Read<ImportedLayer>(json).Layer is not null;
    private static bool IsPage(string key) => key.StartsWith(Page, StringComparison.Ordinal);
    private static Guid IdOf(string key) => Guid.Parse(key[(key.IndexOf('/', StringComparison.Ordinal) + 1)..]);
}
