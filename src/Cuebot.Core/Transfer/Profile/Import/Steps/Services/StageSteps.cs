using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Programs around the stream: Meld Studio, lights in Lumia Stream, PolyPop, mtion studio, thrown items and Warudo.</summary>
internal sealed class StageSteps() : ServiceStep("MeldStudioActionModel", "LumiaStreamActionModel", "PolyPopActionModel", "MtionStudioActionModel", "TITSActionModel", "WarudoActionModel")
{
    protected override IReadOnlyList<SubActionDefinition>? Make(SourceStep step, SourceFields f, long? mode, SourceStepContext context) => step.Kind switch
    {
        "MeldStudioActionModel" => Meld(f, mode, context),
        "LumiaStreamActionModel" when mode == 0 => [context.Make("lumia.sendCommand", ("command", context.Text(f.Text("CommandName"))),
            ("commandType", f.Choice("CommandType")?.Number switch { 1 => "twitch-points", 2 => "twitch-extension", _ => "chat-command" }))],
        "LumiaStreamActionModel" when mode == 1 => [context.Make("lumia.setColor", [("color", context.Text(f.Text("ColorHex"))), .. Filled(("brightness", StepChecks.Words(f, "ColorBrightness")),
            ("duration", Times(StepChecks.Words(f, "ColorDuration"), 1000)), ("transition", Times(StepChecks.Words(f, "ColorTransition"), 1000))), ("hold", YesNo(f.Flag("ColorHold")))])],
        "PolyPopActionModel" => [context.Make("polypop.triggerAlert", ("alertName", context.Text(f.Text("AlertName"))),
            ("variables", string.Join('\n', f.Map("Variables").Select(v => $"{v.Key}={context.Text(v.Value.Text)}"))))],
        "MtionStudioActionModel" => [context.Make("mtion.sendTrigger", ("trigger", f.Text("TriggerID") ?? ""), ("parameters", Parameters(f, context)))],
        "TITSActionModel" when mode == 0 => [context.Make("tits.throwItem", [("item", f.Text("ThrowItemID") ?? ""), .. Filled(("delay", StepChecks.Words(f, "ThrowDelayTime"))),
            ("amount", Text(f, "ThrowAmount", context) is { } amount && amount.Trim().Length > 0 ? amount : "1")])],
        "TITSActionModel" when mode == 1 => [context.Make("tits.activateTrigger", ("trigger", f.Text("TriggerID") ?? ""))],
        "WarudoActionModel" when mode == 0 => [context.Make("warudo.webSocketMessage", ("message", context.Text(f.Text("Message"))))],
        _ => null,
    };

    private static SubActionDefinition[]? Meld(SourceFields f, long? mode, SourceStepContext context)
    {
        SubActionDefinition Do(string type, params (string, string)[] settings) => context.Make("meldstudio." + type, settings);
        (string, string) Scene() => ("scene", context.Text(f.Text("SceneName")));
        (string, string) Layer() => ("layer", context.Text(f.Text("LayerName")));
        (string, string) Track() => ("track", context.Text(f.Text("AudioTrackName")));
        return mode switch
        {
            0 => [Do("showScene", Scene())],
            1 => [Do("setLayerVisibility", Scene(), Layer(), ("state", Switch(f, "State", "Visible", "Hidden")))],
            2 => [Do("setEffectState", Scene(), Layer(), ("effect", context.Text(f.Text("EffectName"))), ("state", Switch(f, "State", "Enabled", "Disabled")))],
            3 => [Do("setTrackMuted", Track(), ("state", Switch(f, "State", "Muted", "Not Muted")))],
            4 => [Do("setTrackMonitoring", Track(), ("state", Switch(f, "State", "Monitoring", "Not Monitoring")))],
            5 => [Do("setTrackGain", Track(), ("gain", Gain(f.Number("AudioTrackGain"))))],
            6 => [Do("takeScreenshot")],
            7 => [Do("streaming", ("state", Switch(f, "State", "Start", "Stop")))],
            8 => [Do("recording", ("state", Switch(f, "State", "Start", "Stop")))],
            9 => [Do("recordClip")],
            _ => null,
        };
    }

    /// <summary>Decibels, where 0 is full and -60 is silent, as the part of the full volume Meld Studio takes.</summary>
    internal static string Gain(double decibels) =>
        decibels <= -60 ? "0" : StepTexts.Text(Math.Round((decimal)Math.Pow(10, Math.Min(decibels, 0) / 20), 4));

    /// <summary>The trigger has its values in an order and no names; one left empty keeps what the trigger has.</summary>
    private static string Parameters(SourceFields f, SourceStepContext context)
    {
        SourceReads.Same(f, "ClubhouseID");   // where the streamer found the trigger
        foreach (var parameter in f.List("Parameters")) SourceReads.Same(parameter.Fields, "Type");   // every value is sent as text
        return string.Join('\n', f.List("Parameters").Select((p, i) => (Value: context.Text(StepChecks.Words(p.Fields, "Value")), Index: i))
            .Where(p => p.Value.Length > 0).Select(p => $"{Commands.ChatArgs.Invariant(p.Index)}={p.Value}"));
    }
}
