using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Messages, embeds and files in a Discord channel.</summary>
internal sealed class DiscordStep() : ServiceStep("DiscordActionModel")
{
    protected override IReadOnlyList<SubActionDefinition>? Make(SourceStep step, SourceFields f, long? mode, SourceStepContext context)
    {
        if (mode is not (0 or 3)) return null;
        var channel = ("channel", context.Text(f.Text("ChannelID")));
        var text = Filled(("text", context.Text(f.Text("MessageText"))));
        if (mode == 3)
            text = [.. text, .. Filled(("embedTitle", context.Text(f.Text("EmbedTitle"))), ("embedDescription", context.Text(f.Text("EmbedDescription"))),
                ("embedUrl", context.Text(f.Text("EmbedURL"))), ("embedColor", context.Text(f.Text("EmbedColor"))), ("embedImage", context.Text(f.Text("EmbedImageURL"))))];
        // Cuebot reads the path of a file as it stands, without text codes.
        var files = StepChecks.Files(f).Local;
        if (files.Count == 0) return [context.Make("discord.sendMessage", [channel, .. text])];
        return [.. files.Select((file, i) => context.Make("discord.sendFile", [channel, ("path", file), .. i == 0 ? text : []]))];
    }
}

/// <summary>Services Cuebot reaches over the internet or with a message of its own: IFTTT, Streamlabs, music, SAMMI and Aitum.</summary>
internal sealed class WebServiceSteps() : ServiceStep("IFTTTActionModel", "StreamlabsActionModel", "MusicPlayerActionModel", "SAMMIActionModel", "AitumActionModel")
{
    private const int SammiPort = 9450;

    // The message is read by a program, not a page: quotes and line ends are marked, letters of any language stay as they are.
    private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    protected override IReadOnlyList<SubActionDefinition>? Make(SourceStep step, SourceFields f, long? mode, SourceStepContext context) => step.Kind switch
    {
        "IFTTTActionModel" => [Ifttt(f, context)],
        "StreamlabsActionModel" => mode switch
        {
            0 => [context.Make("streamlabs.spinWheel")],
            1 => [context.Make("streamlabs.emptyJar")],
            2 => [context.Make("streamlabs.rollCredits")],
            _ => null,
        },
        "MusicPlayerActionModel" => mode switch
        {
            0 or 1 or 3 or 5 or 6 => [context.Make("nowplaying.mediaControl", ("command", mode switch { 0 => "PlayPause", 1 => "Play", 3 => "Pause", 5 => "Next", _ => "Previous" }))],
            2 => [context.Make("spotify.addToQueue", ("song", context.Text(f.Text("SearchText"))))],
            7 => [context.Make("spotify.setVolume", ("volume", StepChecks.Words(f, "Volume")))],
            _ => null,
        },
        "SAMMIActionModel" => Sammi(f, mode, context),
        "AitumActionModel" => Aitum(f, mode, context),
        _ => null,
    };

    private static SubActionDefinition Ifttt(SourceFields f, SourceStepContext context)
    {
        var name = ("eventName", context.Text(f.Text("EventName")));
        var values = Enumerable.Range(1, 3).Select(i => context.Text(f.Text($"EventValue{i}"))).ToArray();
        return values[1].Length + values[2].Length == 0
            ? context.Make("ifttt.notificationBasic", [name, .. Filled(("text", values[0]))])
            : context.Make("ifttt.notificationAdvanced", name, ("arguments", string.Join('\n', values.Select((v, i) => $"Value{i + 1}={v}"))));
    }

    /// <summary>SAMMI listens for small JSON messages on this computer.</summary>
    private static List<SubActionDefinition>? Sammi(SourceFields f, long? mode, SourceStepContext context)
    {
        var port = context.Settings.Integer("SAMMIPortNumber") is > 0 and <= 65535 and var saved ? saved : SammiPort;
        SubActionDefinition Send(JsonObject message) => context.Make("core.httpRequest", ("method", "POST"),
            ("url", $"http://localhost:{Commands.ChatArgs.Invariant((int)port)}/api"), ("body", context.Text(message.ToJsonString(Plain))), ("contentType", "application/json"));
        string Button() => f.Text("ButtonID") ?? "";
        switch (mode)
        {
            case 0:
                var steps = f.Map("ButtonVariables").Select(v =>
                    Send(new() { ["request"] = "setVariable", ["name"] = v.Key, ["value"] = v.Value.Text ?? "", ["buttonID"] = Button() })).ToList();
                steps.Add(Send(new() { ["request"] = "triggerButton", ["buttonID"] = Button() }));
                return steps;
            case 1: return [Send(new() { ["request"] = "releaseButton", ["buttonID"] = Button() })];
            case 2: return [Send(new() { ["request"] = "setVariable", ["name"] = f.Text("GlobalVariableName") ?? "", ["value"] = f.Text("GlobalVariableValue") ?? "" })];
            default: return null;
        }
    }

    /// <summary>The Aitum plugins listen for named requests inside OBS.</summary>
    private static SubActionDefinition[]? Aitum(SourceFields f, long? mode, SourceStepContext context)
    {
        var (request, field) = mode switch
        {
            3 => ("switch_scene", "scene"),
            5 => ("start_streaming", null),
            6 => ("stop_streaming", null),
            7 => ("toggle_streaming", null),
            8 => ("start_recording", null),
            9 => ("stop_recording", null),
            10 => ("toggle_recording", null),
            11 => ("pause_recording", null),
            12 => ("unpause_recording", null),
            13 => ("add_chapter", "chapter_name"),
            14 => ("start_backtrack", null),
            15 => ("stop_backtrack", null),
            16 => ("save_backtrack", "filename"),
            17 => ("start_virtual_camera", null),
            18 => ("stop_virtual_camera", null),
            22 => ("start_output", "name"),
            23 => ("stop_output", (string?)"name"),
            _ => ("", null),
        };
        if (request.Length == 0) return null;
        var vertical = f.Choice("Plugin")?.Number == 0;
        var data = new JsonObject();
        if (vertical && mode != 3)
            foreach (var (name, key) in new[] { ("Width", "width"), ("Height", "height") })
                if (f.Integer(name) is > 0 and var size) data[key] = size;
        if (field is not null && f.Text("Value") is var value && (value?.Length > 0 || field != "filename")) data[field] = value ?? "";
        return [context.Make("obs.callVendorRequest", ("vendor", vertical ? "aitum-vertical-canvas" : "aitum-multistream"), ("requestType", request),
            ("requestData", context.Text(data.ToJsonString(Plain))))];
    }
}
