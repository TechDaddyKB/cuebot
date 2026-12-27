using Cuebot.Core.Actions;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Scenes, sources, filters, recording and streaming in OBS, Streamlabs Desktop and Meld Studio.</summary>
internal sealed class StreamingSoftwareStep() : ServiceStep("StreamingSoftwareActionModel")
{
    private const string Toggle = "Toggle";

    protected override IReadOnlyList<SubActionDefinition>? Make(SourceStep step, SourceFields fields, long? mode, SourceStepContext context)
    {
        string item = context.Text(fields.Text("ItemName")), parent = context.Text(fields.Text("ParentName"));
        return context.Rules.SoftwareTarget(fields) switch
        {
            1 => Desktop(new("obs", "input", "sceneCollection", "obsScene"), fields, mode, item, parent, context),
            3 => Desktop(new("slobs", "source", "collection", "slobsScene"), fields, mode, item, parent, context),
            4 => Meld(fields, mode, item, parent, context),
            _ => null,
        };
    }

    /// <summary>How the steps for a program are called, and what their settings are called where the two differ.</summary>
    private sealed record Program(string Id, string Input, string Collection, string SceneVariable)
    {
        public bool IsObs => Id == "obs";
    }

    private static IReadOnlyList<SubActionDefinition>? Desktop(Program app, SourceFields f, long? mode, string item, string parent, SourceStepContext context)
    {
        SubActionDefinition Do(string step, params (string, string)[] settings) => context.Make($"{app.Id}.{step}", settings);
        var url = context.Text(f.Text("SourceURL"));
        switch (mode)
        {
            case 0: return [Do("setScene", ("scene", item))];
            case 1: return Show(Visible(f));
            case 2:
                // The text source of the streaming program reads this file; the other bot never sets the text itself.
                var (path, text) = (f.Text("SourceTextFilePath") ?? "", f.Text("SourceText") ?? "");
                return path.Length == 0 || text.Length == 0 ? Show(Visible(f))
                    : ShowWith(Visible(f), _ => context.Make("core.writeFile", ("path", context.Text(path)), ("content", context.Text(text)), ("mode", "Overwrite"), ("newLine", StepTexts.No)), ask: true);
            case 3: return Show(Visible(f), url.Length == 0 ? null : Do("setBrowserUrl", (app.Input, item), ("url", url)));
            case 4 when app.IsObs:
                var size = f.Map("SourceDimensions");
                if (size.Count == 0) return Show(Visible(f));
                return ShowWith(Visible(f), scene => Do("setSourceTransform", ("scene", scene), ("source", item),
                    ("positionX", Number(size, "X", "0")), ("positionY", Number(size, "Y", "0")), ("scaleX", Number(size, "XScale", "1")), ("scaleY", Number(size, "YScale", "1")), ("rotation", Number(size, "Rotation", "0"))));
            case 5: return [Do("streaming", ("mode", Toggle))];
            case 6: return [Do("replayBuffer", ("mode", "Save"))];
            case 7: return [Do("setSceneCollection", (app.Collection, item))];
            case 8: return [Do("setFilterState", ("source", parent), ("filter", item), ("state", f.Flag("Visible") ? "Enable" : "Disable"))];
            case 9: return [Do("recording", ("mode", Toggle))];
            case 10 or 11 when app.IsObs:
                return Show(Visible(f), url.Length == 0 ? null : Do(mode == 10 ? "setImageFile" : "setMediaFile", ("input", item), ("file", url)));
            case 12 when app.IsObs:
                return [Do("screenshot", [("source", item), ("file", Picture(f, context)), .. Filled(("width", Saved(f, "ImageWidth")), ("height", Saved(f, "ImageHeight")))])];
            case 13: return Show(Toggle);
            case 14 or 15 or 16:
                return [Do(app.IsObs ? "setInputMute" : "setSourceMute", (app.Input, item), ("state", mode == 14 ? "Mute" : mode == 15 ? "Unmute" : Toggle))];
            default: return null;
        }

        IReadOnlyList<SubActionDefinition> Show(string state, SubActionDefinition? before = null) => ShowWith(state, _ => before);

        // No scene means the one that is on now. Cuebot has to ask for its name first. A step that also writes a file always
        // asks, because without the program the other bot did not write it either.
        IReadOnlyList<SubActionDefinition> ShowWith(string state, Func<string, SubActionDefinition?> before, bool ask = false)
        {
            var steps = new List<SubActionDefinition>();
            var scene = parent;
            var isLive = string.IsNullOrWhiteSpace(scene);
            if (isLive || ask) steps.Add(Do("getCurrentScene"));
            if (isLive) scene = $"%{app.SceneVariable}%";
            if (before(scene) is { } first) steps.Add(first);
            steps.Add(Do("setSourceVisibility", ("scene", scene), ("source", item), ("state", state)));
            return steps;
        }
    }

    private static IReadOnlyList<SubActionDefinition>? Meld(SourceFields f, long? mode, string item, string parent, SourceStepContext context) => mode switch
    {
        0 => [context.Make("meldstudio.showScene", ("scene", item))],
        1 or 13 => [context.Make("meldstudio.setLayerVisibility", ("scene", parent), ("layer", item), ("state", mode == 13 ? Toggle : Visible(f)))],
        5 => [context.Make("meldstudio.streaming", ("state", Toggle))],
        6 => [context.Make("meldstudio.recordClip")],
        9 => [context.Make("meldstudio.recording", ("state", Toggle))],
        _ => null,
    };

    private static string Visible(SourceFields f) => f.Flag("Visible") ? "Visible" : "Hidden";
    private static string Saved(SourceFields f, string name) => Reports.StepChecks.Words(f, name);
    private static string Number(SourceFields f, string name, string missing) => Saved(f, name) is { Length: > 0 } number ? number : missing;

    /// <summary>Cuebot reads the kind of picture from the file name.</summary>
    private static string Picture(SourceFields f, SourceStepContext context)
    {
        string file = context.Text(f.Text("ImageFilePath")), format = context.Text(f.Text("ImageFormat")).Trim().TrimStart('.');
        var name = file[(file.LastIndexOfAny(['/', '\\']) + 1)..];
        return format.Length == 0 || name.EndsWith("." + format, StringComparison.OrdinalIgnoreCase) || name.Contains('.') && !name.Contains('%') ? file : $"{file}.{format}";
    }
}
