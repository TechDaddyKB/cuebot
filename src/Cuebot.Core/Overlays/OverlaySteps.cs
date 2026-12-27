using Cuebot.Core.Actions;

namespace Cuebot.Core.Overlays;

public abstract class OverlayStep(OverlayStore store, AssetStore assets) : ISubActionHandler
{
    public abstract string TypeId { get; }
    public abstract string DisplayName { get; }
    public string Category => OverlayCategories.Overlays;
    public abstract IReadOnlyList<ParameterDescriptor> Parameters { get; }
    public abstract Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues parameters, CancellationToken ct);
    public AssetStore Assets => assets;
    protected OverlayStore Store => store;

    // Populate only in the editor. The engine, preview and catalog need no copy of the user's designs.
    public ParameterDescriptor Picker(ParameterDescriptor descriptor, string value)
    {
        var names = new Dictionary<string, string>();
        foreach (var o in store.All())
        {
            if (descriptor.Key == "layer")
            {
                foreach (var (i, l) in o.Layers.Index())
                    names[OverlayLive.Target(o.Id, l.Id, l.Name)] = $"{o.Name} › {i + 1}. {l.Name} ({l.Type})";
            }
            else names[o.Id.ToString("D")] = o.Name;
        }
        if (value.Length != 0) names.TryAdd(value, "Missing or renamed — choose again");
        return descriptor with { Choices = [.. names.Keys], ChoiceLabels = names };
    }

    protected static ParameterDescriptor Page => new("overlay", "Overlay", ParameterKind.Choice) { ResolveVariables = false };
    protected static ParameterDescriptor File => new("media", "File or web link") { ResolveVariables = false };
    protected static ParameterDescriptor Colour => new("color", "Text colour") { DefaultValue = "#ffffff" };
    protected static ParameterDescriptor Choice(string key, string label, params IReadOnlyList<string> choices) =>
        new(key, label, ParameterKind.Choice) { Choices = choices, DefaultValue = choices[0], ResolveVariables = false };
    protected static ParameterDescriptor Number(string key, string label, string value = "") =>
        new(key, label, ParameterKind.Number) { DefaultValue = value };
}

public sealed class LayerStep(OverlayLive live, OverlayStore store, AssetStore assets) : OverlayStep(store, assets)
{
    public override string TypeId => "overlays.layer";
    public override string DisplayName => "Show, hide or change a layer";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        new("layer", "Overlay and layer", ParameterKind.Choice) { ResolveVariables = false },
        Choice("mode", "Change", "Show", "Hide", "Toggle", "Read", "Reset", "Text", "Colour", "Image", "Video", "Move or resize"),
        new("text", "Text", ParameterKind.Multiline), Colour, File,
        Number("x", "Left"), Number("y", "Top"), Number("width", "Width"), Number("height", "Height"),
        new("save", "Save in the design", ParameterKind.Boolean) { DefaultValue = "false", ResolveVariables = false },
    ];

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues parameters, CancellationToken ct)
    {
        context.Args["layerVisible"] = live.Change(parameters, Assets);
        return Task.FromResult(SubActionResult.Next);
    }
}

public sealed class ShowOnceStep(OverlayLive live, OverlayStore store, AssetStore assets) : OverlayStep(store, assets)
{
    public override string TypeId => "overlays.showOnce";
    public override string DisplayName => "Show once on an overlay";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        Page, Choice("kind", "Show", "Text", "Image", "Video", "Sound", "YouTube"),
        new("text", "Text", ParameterKind.Multiline), Colour, Number("fontSize", "Text size", "48"),
        File, new("youtube", "YouTube link or video ID"),
        Number("seconds", "Show for (seconds)", "5"), Number("start", "Start at (seconds)", "0"),
        Number("volume", "Volume (%)", "100"), new("loop", "Repeat until time runs out", ParameterKind.Boolean) { DefaultValue = "false" },
        Choice("position", "Position", "Percent", "Pixels"), Number("x", "Across", "50"), Number("y", "Down", "50"),
        Number("width", "Width", "640"), Number("height", "Height", "360"),
        Choice("enter", "Entrance", OverlayLayerTypes.EnterAnimations), Choice("exit", "Exit", OverlayLayerTypes.ExitAnimations),
        Choice("overlap", "When another item is playing", "Together", "Replace", "Queue"),
        new("wait", "Wait for it to finish", ParameterKind.Boolean) { DefaultValue = "false" },
        Number("timeout", "Wait at most (seconds)", "60"),
    ];

    public override async Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues parameters, CancellationToken ct)
    {
        var timeout = parameters.GetBool("wait") ? OverlayInputs.Number(parameters, "timeout", 0.01, 610) : 0;
        Guid id;
        Task<string> finished;
        try { (id, finished) = live.Show(parameters, Assets); }
        catch (FileNotFoundException)
        {
            context.Args["overlayItemId"] = "";
            context.Args["overlayItemStatus"] = "File missing";
            return SubActionResult.Next;
        }
        context.Args["overlayItemId"] = id.ToString("D");
        context.Args["overlayItemStatus"] = timeout == 0 ? "Scheduled" : await live.WaitAsync(finished, timeout, ct).ConfigureAwait(false);
        return SubActionResult.Next;
    }
}

public sealed class StopOnceStep(OverlayLive live, OverlayStore store, AssetStore assets) : OverlayStep(store, assets)
{
    public override string TypeId => "overlays.stopOnce";
    public override string DisplayName => "Stop temporary overlay items";
    public override IReadOnlyList<ParameterDescriptor> Parameters { get; } =
    [
        Page, Choice("which", "Stop", "One", "All"), new("item", "Item") { DefaultValue = "%overlayItemId%" },
    ];

    public override Task<SubActionResult> ExecuteAsync(ActionRunContext context, ParameterValues parameters, CancellationToken ct)
    {
        if (!Guid.TryParse(parameters["overlay"], out var page) || Store.Get(page) is null)
            throw new ArgumentException("Choose an overlay that still exists.");
        if (parameters["which"] == "All") live.Stop(page, null);
        else if (Guid.TryParse(parameters["item"], out var id)) live.Stop(page, id);
        else if (parameters["item"].Length != 0) throw new ArgumentException("Use the item from a Show once step, or choose All.");
        return Task.FromResult(SubActionResult.Next);
    }
}
