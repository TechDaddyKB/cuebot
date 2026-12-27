using System.Globalization;
using System.Text;

namespace Cuebot.Core.Actions.Preview;

/// <summary>
/// A planned effect in words, made from the step's settings alone: nothing is sent, opened, asked or looked up.
/// <paramref name="text"/> holds the settings as {key}.
/// </summary>
internal sealed class EffectPreview(string typeId, string text, params PreviewSetting[] settings) : IStepPreview
{
    public string TypeId => typeId;
    public IReadOnlyList<PreviewSetting> Settings => settings;

    /// <summary>Settings the real step fails without (key, label).</summary>
    public (string Key, string Label)[] Required { get; init; } = [];

    /// <summary>Settings that must be a number (key, label).</summary>
    public (string Key, string Label)[] Numbers { get; init; } = [];

    /// <summary>Settings where any other option than the listed ones fails (key, label).</summary>
    public (string Key, string Label)[] Options { get; init; } = [];

    /// <summary>Variables only the real step can fill.</summary>
    public string[] Fills { get; init; } = [];

    /// <summary>A setting that names such a variable.</summary>
    public string? FillsSetting { get; init; }

    public string? Note { get; init; }

    /// <summary>Replaces the sentence, for steps whose settings change what it says.</summary>
    public Func<PreviewCall, string?>? Say { get; init; }

    public PreviewFlow Preview(PreviewCall call)
    {
        foreach (var (key, label) in Required)
            if (call.Text(key) is { Known: true } value && string.IsNullOrWhiteSpace(value.Display)) throw new PreviewFailException($"{label} is required.");
        foreach (var (key, label) in Numbers)
        {
            if (call.Text(key) is { Known: true } value && !double.TryParse(value.Display.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out _))
                throw new PreviewFailException($"{label} must be a number (got '{value.Display}').");
        }
        foreach (var (key, label) in Options)
        {
            var choices = settings.First(s => s.Key == key).Choices;
            if (call.Text(key) is { Known: true } value && !choices.Contains(value.Display))
                throw new PreviewFailException($"{label} must be one of {string.Join(", ", choices)} (got '{value.Display}').");
        }

        call.Say((Say?.Invoke(call) ?? Fill(call)) + Where(call));
        call.Note(Note ?? "Planned only: nothing was sent");
        const string real = "only known when the step really runs";
        foreach (var name in Fills) call.Scope.Set(name, PreviewValue.Not(real));
        if (FillsSetting is { } setting)
        {
            var name = call.Text(setting);
            if (!name.Known) call.Scope.LoseArgs(real);
            else if (name.Display.Trim() is { Length: > 0 } variable) call.Scope.Set(variable, PreviewValue.Not(real));
        }
        return PreviewFlow.Done(call.Scope);
    }

    private string Fill(PreviewCall call)
    {
        var result = new StringBuilder();
        for (var i = 0; i < text.Length;)
        {
            var open = text.IndexOf('{', i);
            var close = open < 0 ? -1 : text.IndexOf('}', open);
            if (close < 0)
            {
                result.Append(text, i, text.Length - i);
                break;
            }
            result.Append(text, i, open - i).Append(FlowPreviews.Quote(call.Text(text[(open + 1)..close])));
            i = close + 1;
        }
        return result.ToString();
    }

    private string Where(PreviewCall call)
    {
        var where = "";
        foreach (var key in new[] { "connection", "canvas" })
        {
            if (settings.All(s => s.Key != key)) continue;
            if (call.Text(key).Display is { Length: > 0 } value) where += $", {key} {FlowPreviews.Quote(value)}";
        }
        return where;
    }
}

/// <summary>Chat messages, and changes to scenes, sources and filters in OBS.</summary>
internal static class EffectPreviews
{
    private static readonly PreviewSetting Message = new("message");
    private static readonly PreviewSetting SendAs = new("sendAs", "Default", "Default", "Bot", "Broadcaster");
    private static readonly PreviewSetting ReplyTo = new("messageId", "%messageId%");
    private static readonly PreviewSetting UseBot = new("useBot", "false");
    private static readonly PreviewSetting Fallback = new("fallback", "true");
    private static readonly PreviewSetting Connection = new("connection");
    private static readonly PreviewSetting Canvas = new("canvas");
    private static readonly PreviewSetting Scene = new("scene");
    private static readonly PreviewSetting Group = new("group");
    private static readonly PreviewSetting Source = new("source");
    private static readonly PreviewSetting Filter = new("filter");
    private static readonly PreviewSetting Input = new("input");
    private static readonly PreviewSetting NewName = new("newName");
    private static readonly PreviewSetting Json = new("settings");
    private static readonly PreviewSetting Overlay = new("overlay", "true");
    private static readonly PreviewSetting Switch = new("state", "Toggle", "Enable", "Disable", "Toggle");

    private static readonly (string, string) NeedsScene = ("scene", "Scene");
    private static readonly (string, string) NeedsSource = ("source", "Source");
    private static readonly (string, string) NeedsFilter = ("filter", "Filter");
    private static readonly (string, string) NeedsInput = ("input", "Input");
    private static readonly (string, string) State = ("state", "State");

    private static readonly string[] Transform =
        ["positionX", "positionY", "scaleX", "scaleY", "rotation", "cropLeft", "cropTop", "cropRight", "cropBottom", "boundsWidth", "boundsHeight"];

    private static readonly string[] QueueFills = ["queuePosition", "queueTotal", "queueOpen", "queueReason"];

    private static PreviewSetting Result(string variable) => new("resultArgument", variable);

    public static IReadOnlyList<EffectPreview> All { get; } =
    [
        new("chatGame.close", "Close chat game {game}, round {round}", new("game"), new("round"))
            { Fills = ["success", "roundId", "players", "pot"], Note = "Preview only. No bets change." },
        new("chatGame.cancel", "Cancel chat game {game}, round {round}", new("game"), new("round"))
            { Fills = ["success", "roundId", "players", "pot"], Note = "Preview only. No bets change." },
        new("chatGame.status", "Check chat game {game}, round {round}", new("game"), new("round"))
            { Fills = ["success", "roundId", "players", "pot"], Note = "Preview only. No bets change." },
        new("viewerQueue.clear", "Empty the viewer queue") { Fills = ["queueCleared", .. QueueFills], Note = "Preview only. Nobody lost their place." },
        new("viewerQueue.open", "{mode} the viewer queue", new("mode", "Open", "Open", "Close", "Switch"), new("empty", "false"))
        {
            Fills = QueueFills, Note = "Preview only. The queue did not change.",
            Say = c => $"{(c.Raw("mode") == "Switch" ? "Open or close" : c.Raw("mode"))} the viewer queue{(c.Raw("empty") == "true" ? " and empty it" : "")}",
        },
        new("wheel.spin", "Spin wheel {wheel}", new PreviewSetting("wheel") { Raw = true, OpenList = true }, new("wait", "false"))
            { Fills = ["spinId", "prize", "chance", "wheel"], Note = "No spin or prize action runs." },
        new("wheel.get", "Read wheel {wheel}", new PreviewSetting("wheel") { Raw = true, OpenList = true })
            { Fills = ["wheel", "spinning", "queueDepth", "needsReset", "chances"], Note = "No spins or chances change." },
        new("wheel.resetOdds", "Reset chances on {wheel}", new PreviewSetting("wheel") { Raw = true, OpenList = true })
            { Fills = ["wheel", "spinning", "queueDepth", "needsReset", "chances"], Note = "No spins or chances change." },
        new("wheel.cancelPending", "Cancel waiting spins on {wheel}", new PreviewSetting("wheel") { Raw = true, OpenList = true })
            { Fills = ["wheel", "spinning", "queueDepth", "needsReset", "chances"], Note = "No spins or chances change." },
        new("overlays.layer", "Overlay layer change", new("layer") { Raw = true, OpenList = true },
            new("mode", "Show", "Show", "Hide", "Toggle", "Read", "Reset", "Text", "Colour", "Image", "Video", "Move or resize") { Raw = true },
            new("text"), new("color", "#ffffff"), new("media") { Raw = true }, new("x"), new("y"), new("width"), new("height"),
            new("save", "false") { Raw = true })
            { Fills = ["layerVisible"], Say = c => $"Overlay layer · {c.Raw("mode")} {c.Raw("layer")}", Note = "No overlay was changed" },
        new("overlays.showOnce", "Show once for {seconds} seconds (0 uses media length)", new("overlay") { Raw = true, OpenList = true },
            new("kind", "Text", "Text", "Image", "Video", "Sound", "YouTube") { Raw = true }, new("text"), new("color", "#ffffff"),
            new("fontSize", "48"), new("media") { Raw = true }, new("youtube"), new("seconds", "5"), new("start", "0"),
            new("volume", "100"), new("loop", "false"), new("position", "Percent", "Percent", "Pixels") { Raw = true },
            new("x", "50"), new("y", "50"), new("width", "640"), new("height", "360"),
            new("enter", "none") { Raw = true, OpenList = true }, new("exit", "none") { Raw = true, OpenList = true },
            new("overlap", "Together", "Together", "Replace", "Queue") { Raw = true }, new("wait", "false"), new("timeout", "60"))
            { Fills = ["overlayItemId", "overlayItemStatus"], Note = "Nothing was shown or played" },
        new("overlays.stopOnce", "Stop temporary overlay items", new("overlay") { Raw = true, OpenList = true },
            new("which", "One", "One", "All") { Raw = true }, new("item", "%overlayItemId%")) { Note = "Nothing was stopped" },

        // ---- chat ----
        new("chat.send", "", new("platform", "All") { OpenList = true }, Message, new("sameAsTrigger", "false")) { Say = SendTo, Fills = ["sentTo"] },
        new("twitch.sendMessage", "Send to Twitch chat: {message}", Message, SendAs, new("messageIdVariable")) { FillsSetting = "messageIdVariable" },
        new("twitch.sendPinnedMessage", "Send to Twitch chat and pin for 20 minutes: {message}", Message),
        new("twitch.replyToMessage", "Reply in Twitch chat: {message}", Message, ReplyTo, SendAs),
        new("twitch.sendAnnouncement", "Announce in Twitch chat: {message}", Message,
            new("color", "primary", "primary", "blue", "green", "orange", "purple")),
        new("youtube.sendMessage", "Send to YouTube chat: {message}", Message, UseBot, Fallback, new("broadcastId")),
        new("kick.sendMessage", "Send to Kick chat: {message}", Message, UseBot, Fallback) { Fills = ["kickMessageId"] },
        new("kick.replyToMessage", "Reply in Kick chat: {message}", Message, new("replyTo", "%messageId%"), UseBot, Fallback) { Fills = ["kickMessageId"] },
        new("rumble.sendMessage", "Send to Rumble chat: {message}", Message),

        // ---- OBS scenes ----
        new("obs.setScene", "OBS: switch to scene {scene}", Connection, Scene) { Required = [NeedsScene] },
        new("obs.setPreviewScene", "OBS: set the preview scene to {scene}", Connection, Scene) { Required = [NeedsScene] },
        new("obs.createScene", "OBS: create scene {name}", Connection, new("name")) { Required = [("name", "Scene name")] },
        new("obs.removeScene", "OBS: delete scene {scene}", Connection, Scene, Canvas) { Required = [NeedsScene] },
        new("obs.renameScene", "OBS: rename scene {scene} to {newName}", Connection, Scene, NewName, Canvas) { Required = [NeedsScene, ("newName", "New name")] },

        // ---- OBS sources ----
        new("obs.setSourceVisibility", "OBS: set source {source} in scene {scene} to {state}", Connection, Scene, Source,
            new("state", "Toggle", "Visible", "Hidden", "Toggle"), new("copy", "Bottom", "Bottom", "Top", "All"), Canvas)
            { Required = [NeedsScene, NeedsSource], Options = [State] },
        new("obs.hideSceneSources", "OBS: hide all sources in scene {scene}", Connection, Scene, Canvas) { Required = [NeedsScene] },
        new("obs.hideGroupSources", "OBS: hide all sources in group {group}", Connection, Group, Canvas) { Required = [("group", "Group")] },
        new("obs.randomSceneSource", "OBS: show one of the sources in scene {scene}", Connection, Scene, Result("obsSourceName"), Canvas)
            { Required = [NeedsScene], FillsSetting = "resultArgument" },
        new("obs.randomGroupSource", "OBS: show one of the sources in group {group}", Connection, Group, Result("obsSourceName"), Canvas)
            { Required = [("group", "Group")], FillsSetting = "resultArgument" },
        new("obs.setSourceTransform", "", [Connection, Scene, Source, .. Transform.Select(f => new PreviewSetting(f)), Canvas])
            { Required = [NeedsScene, NeedsSource], Say = Move },
        new("obs.flipSource", "OBS: flip source {source} in scene {scene}, {axis}", Connection, Scene, Source, new("axis", "Horizontal", "Horizontal", "Vertical"), Canvas)
            { Required = [NeedsScene, NeedsSource], Options = [("axis", "Axis")] },
        new("obs.rotateSource", "OBS: rotate source {source} in scene {scene}, degrees {degrees}", Connection, Scene, Source, new("degrees", "90"),
            new("relative", "true"), Canvas) { Required = [NeedsScene, NeedsSource], Numbers = [("degrees", "Degrees")] },
        new("obs.setSourceOrder", "OBS: move source {source} in scene {scene} to {order}", Connection, Scene, Source,
            new("order", "Top", "Top", "Bottom", "Up", "Down", "Position"), new("position", "0"), Canvas)
            { Required = [NeedsScene, NeedsSource], Options = [("order", "Move to")], Fills = ["obsSourceIndex"] },
        new("obs.setSourceLocked", "OBS: set the lock of source {source} in scene {scene} to {state}", Connection, Scene, Source,
            new("state", "Lock", "Lock", "Unlock", "Toggle"), Canvas) { Required = [NeedsScene, NeedsSource] },
        new("obs.setBlendMode", "OBS: set the blend mode of source {source} in scene {scene} to {blendMode}", Connection, Scene, Source,
            new("blendMode", "Normal", "Normal", "Additive", "Subtract", "Screen", "Multiply", "Lighten", "Darken"), Canvas)
            { Required = [NeedsScene, NeedsSource], Options = [("blendMode", "Blend mode")] },
        new("obs.addSceneItem", "OBS: add source {source} to scene {scene}", Connection, Scene, Source, new("visible", "true"), Result("obsSceneItemId"), Canvas)
            { Required = [NeedsScene, NeedsSource], FillsSetting = "resultArgument" },
        new("obs.removeSceneItem", "OBS: remove source {source} from scene {scene}", Connection, Scene, Source, Canvas) { Required = [NeedsScene, NeedsSource] },
        new("obs.duplicateSceneItem", "OBS: duplicate source {source} of scene {scene}", Connection, Scene, Source, new("destinationScene"),
            Result("obsSceneItemId"), Canvas) { Required = [NeedsScene, NeedsSource], FillsSetting = "resultArgument" },
        new("obs.removeInput", "OBS: delete source {input}", Connection, Input) { Required = [NeedsInput] },
        new("obs.renameInput", "OBS: rename source {input} to {newName}", Connection, Input, NewName) { Required = [NeedsInput, ("newName", "New name")] },
        new("obs.setText", "OBS: set the text of source {input} to {text}", Connection, Input, new("text")) { Required = [("input", "Text source")] },
        new("obs.setBrowserUrl", "OBS: set the address of source {input} to {url}", Connection, Input, new("url")) { Required = [("input", "Browser source")] },
        new("obs.refreshBrowser", "OBS: refresh source {input}", Connection, Input) { Required = [("input", "Browser source")] },
        new("obs.setImageFile", "OBS: set the file of source {input} to {file}", Connection, Input, new("file")) { Required = [("input", "Image source")] },
        new("obs.setMediaFile", "OBS: set the file of source {input} to {file}", Connection, Input, new("file")) { Required = [("input", "Media source")] },
        new("obs.setColor", "OBS: set the colour of source {input} to {color}", Connection, Input, new("color", "#FFFFFF"))
            { Required = [("input", "Color source"), ("color", "Color")] },
        new("obs.setInputMute", "OBS: set the sound of source {input} to {state}", Connection, Input, new("state", "Toggle", "Mute", "Unmute", "Toggle"))
            { Required = [NeedsInput], Options = [State] },
        new("obs.setInputVolume", "OBS: set the volume of source {input}, {mode} {value}", Connection, Input,
            new("mode", "SetDb", "SetDb", "SetMultiplier", "AdjustDb"), new("value", "0"))
            { Required = [NeedsInput], Options = [("mode", "Mode")], Numbers = [("value", "Value")] },

        // ---- OBS filters ----
        new("obs.setFilterState", "OBS: set filter {filter} of {source} to {state}", Connection, Source, Filter, Switch, Canvas)
            { Required = [NeedsSource, NeedsFilter], Options = [State] },
        new("obs.setRandomFilterState", "OBS: set one of the filters of {source} to {state}", Connection, Source,
            new("state", "Enable", "Enable", "Disable", "Toggle"), Result("obsFilterName"), Canvas)
            { Required = [NeedsSource], Options = [State], FillsSetting = "resultArgument" },
        new("obs.setAllFiltersState", "OBS: set all filters of {source} to {state}", Connection, Source, new("state", "Disable", "Enable", "Disable"), Canvas)
            { Required = [NeedsSource] },
        new("obs.setFilterSettings", "OBS: change the settings of filter {filter} of {source}", Connection, Source, Filter, Json, Overlay, Canvas)
            { Required = [NeedsSource, NeedsFilter, ("settings", "Settings")] },
        new("obs.removeFilter", "OBS: remove filter {filter} of {source}", Connection, Source, Filter, Canvas) { Required = [NeedsSource, NeedsFilter] },
        new("obs.renameFilter", "OBS: rename filter {filter} of {source} to {newName}", Connection, Source, Filter, NewName, Canvas)
            { Required = [NeedsSource, NeedsFilter, ("newName", "New name")] },
        new("obs.setFilterOrder", "OBS: move filter {filter} of {source} to position {position}", Connection, Source, Filter, new("position", "0"), Canvas)
            { Required = [NeedsSource, NeedsFilter] },
    ];

    private static string SendTo(PreviewCall call)
    {
        var to = call.Text("platform");
        var same = call.Text("sameAsTrigger");
        var platform = to.Display;
        if (!same.Known) platform = "[not known]";
        else if (bool.TryParse(same.Display, out var fromTrigger) && fromTrigger && call.Scope.Arg("platform") is { } origin)
        {
            if (!origin.Known) platform = "[not known]";
            else if (origin.Value is string { Length: > 0 } name) platform = name;
        }
        var where = string.Equals(platform, "All", StringComparison.OrdinalIgnoreCase) ? "every connected chat" : $"{platform} chat";
        return $"Send to {where}: {FlowPreviews.Quote(call.Text("message"))}";
    }

    private static string Move(PreviewCall call)
    {
        var changes = new List<string>();
        foreach (var field in Transform)
            if (call.Text(field).Display is { Length: > 0 } value) changes.Add($"{field} {FlowPreviews.Quote(value)}");
        return $"OBS: move source {FlowPreviews.Quote(call.Text("source"))} in scene {FlowPreviews.Quote(call.Text("scene"))}"
            + (changes.Count > 0 ? $": {string.Join(", ", changes)}" : "");
    }
}
