using Cuebot.Core.Actions;

namespace Cuebot.Core.Overlays;

public sealed partial class OverlayLive
{
    // Keep only the fields a step changed. Saving one must never save another step's temporary text or visibility.
    private sealed record Edit(string Name, string Type, Guid? Element)
    {
        public Dictionary<string, Action<OverlayLayer>> Fields { get; } = [];

        public bool Matches(Overlay page, Guid id) =>
            page.Layers.Any(l => l.Id == id && l.Name == Name && l.Type == Type && l.ElementId == Element);

        public bool Hides { get; set; }

        public bool Apply(OverlayLayer layer, bool approved)
        {
            if (approved)
                foreach (var set in Fields.Values) set(layer);
            else if (Hides) layer.Visible = false;
            else return false;
            return true;
        }
    }

    private readonly Dictionary<(Guid Page, Guid Layer), Edit> _edits = [];

    public static string Target(Guid overlay, Guid layer, string name) => $"{overlay:D}/{layer:D}/{name}";

    public static OverlayLayer? Find(Overlay page, string target) =>
        page.Layers.FirstOrDefault(l => Target(page.Id, l.Id, l.Name) == target);

    public bool Change(ParameterValues p, AssetStore assets)
    {
        var target = p["layer"];
        var parts = target.Split('/', 3);
        if (parts.Length != 3 || !Guid.TryParse(parts[0], out var page) || !Guid.TryParse(parts[1], out _))
            throw new ArgumentException("Choose a layer first.");
        lock (_gate)
        {
            Limit();
            var design = _store.Get(page);
            const string gone = "That overlay layer was deleted or renamed. Choose it again.";
            if (design is null || Find(design, target) is not { } layer) throw new InvalidOperationException(gone).AsMiss(StepMiss.TargetNotFound);
            var key = (page, layer.Id);
            var edit = _edits.GetValueOrDefault(key) ?? new Edit(layer.Name, layer.Type, layer.ElementId);
            var original = layer.Visible;
            var approved = p["mode"] != "Hide" && _widgets.MayRun(layer);
            if (edit.Matches(design, layer.Id)) edit.Apply(layer, approved);
            else edit = new Edit(layer.Name, layer.Type, layer.ElementId);
            if (p["mode"] == "Read") return layer.Visible;
            if (p["mode"] == "Reset")
            {
                _edits.Remove(key);
                Changed?.Invoke(page);
                return original;
            }
            var hiding = p["mode"] == "Hide" || p["mode"] == "Toggle" && layer.Visible;
            if (!hiding && !approved)
                throw new InvalidOperationException("A step cannot change imported widget code that needs review.");
            var fields = Changes(p, assets, layer);
            if (p.GetBool("save"))
            {
                if (!_store.Update(page, o =>
                {
                    if (!edit.Matches(o, layer.Id) || Find(o, target) is not { } saved) throw new InvalidOperationException(gone).AsMiss(StepMiss.TargetNotFound);
                    if (!hiding && !_widgets.MayRun(saved))
                        throw new InvalidOperationException("Review this widget in the overlay designer first.");
                    foreach (var (name, set) in fields)
                    {
                        set(saved);
                        edit.Fields.Remove(name);
                        if (name == "visible") edit.Hides = false;
                    }
                })) throw new InvalidOperationException(gone).AsMiss(StepMiss.TargetNotFound);
                if (edit.Fields.Count == 0) _edits.Remove(key);
            }
            else
            {
                if (_edits.Count >= 128 && !_edits.ContainsKey(key)) throw new InvalidOperationException("Reset a live layer before changing another.");
                foreach (var (name, set) in fields) edit.Fields[name] = set;
                if (fields.ContainsKey("visible")) edit.Hides = hiding;
                _edits[key] = edit;
            }
            foreach (var set in fields.Values) set(layer);
            Changed?.Invoke(page);
            return layer.Visible;
        }
    }

    private static Dictionary<string, Action<OverlayLayer>> Changes(ParameterValues p, AssetStore assets, OverlayLayer layer)
    {
        Dictionary<string, Action<OverlayLayer>> fields = [];
        switch (p["mode"])
        {
            case "Show" or "Hide" or "Toggle":
                var visible = p["mode"] == "Show" || p["mode"] == "Toggle" && !layer.Visible;
                fields["visible"] = l => l.Visible = visible;
                break;
            case "Text" when layer.Type == "text":
                var text = OverlayInputs.Text(p);
                fields["text"] = l => (l.Settings ??= [])["text"] = text;
                break;
            case "Colour" when layer.Type == "text":
                var color = OverlayInputs.Color(p);
                fields["color"] = l => (l.Settings ??= [])["color"] = color;
                break;
            case "Image" when layer.Type == "image":
            case "Video" when layer.Type == "video":
                var url = OverlayInputs.Media(p, assets, p["mode"]);
                fields["url"] = l => (l.Settings ??= [])["url"] = url;
                break;
            case "Move or resize":
                Add("x", -16000, (l, v) => l.X = v);
                Add("y", -16000, (l, v) => l.Y = v);
                Add("width", 1, (l, v) => l.Width = v);
                Add("height", 1, (l, v) => l.Height = v);
                if (fields.Count == 0) throw new ArgumentException("Fill in at least one position or size.");
                break;
            default: throw new ArgumentException("Choose a change that fits this layer type.");
        }
        return fields;

        void Add(string name, int min, Action<OverlayLayer, double> set)
        {
            if (p[name].Length == 0) return;
            var value = OverlayInputs.Number(p, name, min, min < 0 ? 16000 : OverlayStore.MaxSize);
            fields[name] = l => set(l, value);
        }
    }

    // The caller owns this copy. Never send widget code, tokens or unrelated design settings in a live update.
    public IReadOnlyList<OverlayLayer> Overrides(Overlay design)
    {
        lock (_gate)
        {
            List<OverlayLayer> result = [];
            foreach (var layer in design.Layers)
            {
                if (!_edits.TryGetValue((design.Id, layer.Id), out var edit) || !edit.Matches(design, layer.Id)) continue;
                if (edit.Apply(layer, _widgets.MayRun(layer))) result.Add(layer);
            }
            return result;
        }
    }
}
