using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Avatars and voices: VTube Studio, Voicemod, veadotube, RahiTuber and the sounds of VTS P.O.G.</summary>
internal sealed class AvatarSteps() : ServiceStep("VTubeStudioActionModel", "VoicemodActionModel", "VeadotubeActionModel", "RahiTuberActionModel", "VTSPogActionModel")
{
    protected override IReadOnlyList<SubActionDefinition>? Make(SourceStep step, SourceFields f, long? mode, SourceStepContext context) => step.Kind switch
    {
        "VTubeStudioActionModel" => mode switch
        {
            0 => [context.Make("vtubestudio.loadModel", ("model", f.Text("ModelID") ?? ""))],
            // A place that was left empty stays where the model is.
            1 => [context.Make("vtubestudio.moveModel", [("time", StepChecks.Words(f, "MovementTimeInSeconds") is { Length: > 0 } time ? time : "0"), ("relative", YesNo(f.Flag("MovementRelative"))),
                .. Filled(("positionX", StepChecks.Words(f, "MovementX")), ("positionY", StepChecks.Words(f, "MovementY")), ("rotation", StepChecks.Words(f, "Rotation")), ("size", StepChecks.Words(f, "Size")))])],
            2 => [context.Make("vtubestudio.triggerHotkey", ("hotkey", f.Text("HotKeyID") ?? ""))],
            3 => [context.Make("vtubestudio.triggerHotkey", ("hotkey", context.Text(f.Text("HotKeyName"))))],
            _ => null,
        },
        "VoicemodActionModel" => mode switch
        {
            0 => [context.Make("voicemod.setVoiceChanger", ("state", Switch(f, "State", "On", "Off")))],
            1 => [context.Make("voicemod.selectVoice", ("voice", f.Text("VoiceID") ?? ""))],
            8 => [context.Make("voicemod.setMute", ("state", Switch(f, "State", "On", "Off")))],
            _ => null,   // the numbers between moved between versions
        },
        "VeadotubeActionModel" => mode switch
        {
            0 or 1 or 2 or 3 => [context.Make("veadotube.changeState", ("mode", mode switch { 0 => "Set", 1 => "Push", 2 => "Pop", _ => "Toggle" }), ("state", Avatar(f, context)))],
            4 => [context.Make("veadotube.changeState", ("mode", "Random"))],
            5 => [context.Make("veadotube.setSwitch", ("state", f.Choice("PushToTalkType")?.Number switch { 0 => "On", 1 => "Off", _ => "Toggle" }))],
            _ => null,
        },
        "RahiTuberActionModel" when mode is 0 or 1 => [context.Make("rahituber.state", ("state", context.Text(f.Text("State"))), ("how", mode == 0 ? "Press" : "Release"))],
        "VTSPogActionModel" when mode == 2 => [context.Make("audio.playSound", ("file", context.Text(f.Text("AudioFilePath"))), ("wait", StepTexts.No))],
        _ => null,
    };

    private static string Avatar(SourceFields f, SourceStepContext context) =>
        context.Text(f.Text("StateName")) is { } name && name.Trim().Length > 0 ? name : f.Text("StateID") ?? "";
}

/// <summary>What a command does on the overlay. Plays sounds, adjusts timers and adds goal points.</summary>
internal sealed class OverlayStep() : ServiceStep("OverlayActionModel")
{
    private const long Sound = 7;

    protected override IReadOnlyList<SubActionDefinition>? Make(SourceStep step, SourceFields f, long? mode, SourceStepContext context)
    {
        if (context.Rules.Timer(f) is { } timer)
        {
            var id = OverlayImport.TimerId(context.Builder, timer);
            return f["PauseUnpausePersistentTimer"]?.Flag is { } pause
                ? [context.Make("subathon.control", ("timer", id), ("mode", pause ? "Pause" : "Resume"))]
                : [context.Make("subathon.addTime", ("timer", id), ("seconds", Text(f, "TimeAmount", context)), ("useMultiplier", StepTexts.No))];
        }
        if (context.Rules.Goal(f) is { } goal)
            return [context.Make("goals.addPoints", ("goal", OverlayImport.TimerId(context.Builder, goal)), ("points", Text(f, "GoalAmount", context)), ("useMultiplier", StepTexts.No))];
        var item = f.Map("OverlayItemV3");
        if (item.Choice("Type")?.Number != Sound) return null;
        var volume = Math.Clamp(item.Number("Volume", 1) * 100, 0, 100);   // saved as a part of 1
        return [context.Make("audio.playSound", ("file", context.Text(item.Text("FilePath"))), ("volume", Commands.ChatArgs.Invariant((int)Math.Round(volume, MidpointRounding.AwayFromZero))), ("wait", StepTexts.No))];
    }
}
