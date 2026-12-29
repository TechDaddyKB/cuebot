using System.Globalization;
using System.Text.Json;
using Cuebot.Core.Actions;
using Cuebot.Core.Scripting;
using Cuebot.StreamApps.Common;
using static Cuebot.StreamApps.Common.Steps;
using P = Cuebot.StreamApps.Obsbot.ObsbotProtocol;

namespace Cuebot.StreamApps.Obsbot;

/// <summary>OBSBOT triggers (Cuebot extras: Streamer.bot documents none for OBSBOT). Type ids must never change.</summary>
internal sealed class ObsbotTriggers : ITriggerProvider
{
    public const string Category = "OBSBOT";

    public IEnumerable<ITriggerType> GetTriggers() =>
    [
        Trigger(Category, ObsbotService.ConnectedEvent, "Connected"),
        Trigger(Category, ObsbotService.DisconnectedEvent, "Disconnected"),
        Trigger(Category, ObsbotService.DeviceChangedEvent, "Selected camera changed"),
        Trigger(Category, ObsbotService.SleepStateChangedEvent, "Camera slept or woke",
            [new("stateFilter", "State", ParameterKind.Choice) { DefaultValue = "Any", Choices = ["Any", "Awake", "Asleep"] }],
            (e, s) => s["stateFilter"] switch
            {
                "Awake" => e.Flag("obsbot.awake") == true,
                "Asleep" => e.Flag("obsbot.awake") == false,
                _ => true,
            }),
        Trigger(Category, ObsbotService.ZoomChangedEvent, "Zoom changed"),
        Trigger(Category, ObsbotService.GimbalMovedEvent, "Gimbal moved"),
        Trigger(Category, ObsbotService.AiTrackingChangedEvent, "AI tracking locked/unlocked",
            [new("stateFilter", "State", ParameterKind.Choice) { DefaultValue = "Any", Choices = ["Any", "Locked", "Unlocked"] }],
            (e, s) => s["stateFilter"] switch
            {
                "Locked" => e.Flag("obsbot.aiLocked") == true,
                "Unlocked" => e.Flag("obsbot.aiLocked") == false,
                _ => true,
            }),
        Trigger(Category, ObsbotService.MessageEvent, "Other OBSBOT message (advanced)",
            [new("address", "Addresses") { Help = "Comma-separated OSC addresses; empty for any message that is not a state reply" }],
            (e, s) => MatchesList(s["address"], e.Text("obsbot.address"))),
    ];
}

/// <summary>OBSBOT sub-actions: one per OBSBOT Center OSC command family. Type ids are stored in actions.json and must never change.</summary>
internal static class ObsbotSubActions
{
    public static readonly string[] TypeIds =
    [
        "obsbot.selectDevice", "obsbot.wakeSleep", "obsbot.resetGimbal", "obsbot.setZoom", "obsbot.zoomLimit", "obsbot.moveGimbal",
        "obsbot.setGimbalPosition", "obsbot.setView", "obsbot.setMirror", "obsbot.recording", "obsbot.snapshot", "obsbot.setImage",
        "obsbot.aiLock", "obsbot.triggerPreset", "obsbot.setAiMode", "obsbot.setTrackingMode", "obsbot.setTrackingSpeed",
        "obsbot.setAxisLock", "obsbot.setVirtualBackground", "obsbot.setAutoFraming", "obsbot.standardMode", "obsbot.getState",
        "obsbot.sendOsc", "obsbot.setAiEnable",
    ];

    internal const string DeviceKey = "device";
    internal const string StateKey = "state";
    internal const string SpeedKey = "speed";
    internal const string SpeedLabel = "Speed";

    private static readonly string[] Directions = ["Up", "Down", "Left", "Right", "Stop"];
    private static readonly string[] SeriesChoices = ["Auto", "Tiny", "Tail"];

    public static IReadOnlyList<ISubActionHandler> Create(ObsbotService obsbot)
    {
        ParameterDescriptor Device() => new(DeviceKey, "Camera")
        {
            Help = "1 is the first camera in OBSBOT Center's device order; empty = the camera selected in OBSBOT Center",
            Suggestions = () => obsbot.Current.Devices.Where(d => d.Connected).Select(d => (d.Index + 1).ToString(CultureInfo.InvariantCulture)),
        };
        ParameterDescriptor Series() => new("series", "Camera series", ParameterKind.Choice)
        {
            DefaultValue = "Auto", Choices = SeriesChoices, Help = "Auto uses the setting on the OBSBOT card (or guesses from the camera name)",
        };
        Task Send(string address, ParameterValues v, CancellationToken ct, params object[] values) => SendToDevice(obsbot, address, v, ct, values);
        Task SendPlain(string address, CancellationToken ct, params object[] values) => SendChecked(obsbot, address, null, ct, values);
        ObsbotSeries SeriesOf(ParameterValues v) => SeriesFor(obsbot, v);

        return
        [
            Make("obsbot.selectDevice", "Select camera",
                [new(DeviceKey, "Camera") { DefaultValue = "1", Help = "1-4 in OBSBOT Center's device list" }],
                (_, v, ct) => SendPlain(P.General + "SelectDevice", ct, SelectableIndex(v[DeviceKey]))),
            Make("obsbot.wakeSleep", "Wake / sleep camera", [Switch("Wake", "Sleep"), Device()], async (ctx, v, ct) =>
                ctx.Args["obsbot.awake"] = await WakeSleepAsync(obsbot, v, ct).ConfigureAwait(false)),
            Make("obsbot.resetGimbal", "Reset gimbal", [Device()], (_, v, ct) => Send(P.General + "ResetGimbal", v, ct, 0)),
            Make("obsbot.setZoom", "Set zoom",
                [
                    new("zoom", "Zoom (0-100)", ParameterKind.Number) { DefaultValue = "0", Help = "Percent of the zoom range" },
                    new(SpeedKey, "Speed (optional, 0-11)") { Help = "Empty = instant; 0 default speed, 1-11 faster (newer models only; a Tail 2 reached directly: 1-10)" },
                    Device(),
                ],
                (_, v, ct) => SetZoomAsync(obsbot, v, ct)),
            Make("obsbot.zoomLimit", "Zoom to maximum / minimum",
                [new("limit", "Zoom", ParameterKind.Choice) { DefaultValue = "Max", Choices = ["Max", "Min"] }, Device()],
                (_, v, ct) => Send(P.General + (v["limit"] == "Min" ? "SetZoomMin" : "SetZoomMax"), v, ct, 0)),
            Make("obsbot.moveGimbal", "Move gimbal",
                [
                    new("direction", "Direction", ParameterKind.Choice) { DefaultValue = "Up", Choices = Directions },
                    new(SpeedKey, "Speed (1-100)", ParameterKind.Number) { DefaultValue = "50" },
                    new("duration", "Duration (ms, optional)") { Help = "Stop after this long; empty = keep moving until a Stop" },
                    Device(),
                ],
                (_, v, ct) => MoveGimbalAsync(obsbot, v, ct)),
            Make("obsbot.setGimbalPosition", "Set gimbal position",
                [
                    new("pan", "Pan (°, -129..129)", ParameterKind.Number) { DefaultValue = "0", Help = "A Tail 2 reached directly: -159..159" },
                    new("pitch", "Pitch (°, -59..59)", ParameterKind.Number) { DefaultValue = "0", Help = "A Tail 2 reached directly: -62..62" },
                    new(SpeedKey, "Speed (0-90)", ParameterKind.Number) { DefaultValue = "50" },
                    new("precise", "Send decimals", ParameterKind.Boolean) { DefaultValue = "False", Help = "Use SetGimMotorDegreeEx (floats) instead of whole degrees (OBSBOT Center only)" },
                    Device(),
                ],
                (_, v, ct) => SetGimbalPositionAsync(obsbot, v, ct)),
            Make("obsbot.setView", "Set field of view",
                [new("view", "Field of view", ParameterKind.Choice) { DefaultValue = P.Views[0], Choices = P.Views }, Device()],
                (_, v, ct) => Send(P.General + "SetView", v, ct, Index(P.Views, v["view"], "Field of view"))),
            Make("obsbot.setMirror", "Set mirror",
                [new(StateKey, "Mirror", ParameterKind.Choice) { DefaultValue = "On", Choices = ["On", "Off"] }, Device()],
                (_, v, ct) => Send(P.General + "SetMirror", v, ct, ParseSwitch(v[StateKey]) == SwitchMode.Off ? 0 : 1)),
            Make("obsbot.recording", "Recording",
                [
                    new("target", "Recording", ParameterKind.Choice) { DefaultValue = "PC recording", Choices = ["PC recording", "High-fps recording", "Camera recording (Tail)"] },
                    new(StateKey, "State", ParameterKind.Choice) { DefaultValue = "Start", Choices = ["Start", "Stop"] },
                    Device(),
                ],
                (_, v, ct) => RecordingAsync(obsbot, v, ct)),
            Make("obsbot.snapshot", "Take snapshot",
                [new("target", "Snapshot", ParameterKind.Choice) { DefaultValue = "PC snapshot", Choices = ["PC snapshot", "Camera snapshot (Tail)"] }, Device()],
                (_, v, ct) => SnapshotAsync(obsbot, v, ct)),
            Make("obsbot.setImage", "Set image setting",
                [
                    new("setting", "Setting", ParameterKind.Choice) { DefaultValue = "Auto exposure", Choices = [.. P.ImageSettings.Keys] },
                    new("value", "Value") { Help = string.Join("; ", P.ImageSettings.Select(kv => $"{kv.Key}: {kv.Value.Help}")) },
                    new("value2", "Second value") { Help = "Only for Tail focus mode, White balance shift and Red/blue gain" },
                    Device(),
                ],
                (_, v, ct) => SetImageAsync(obsbot, v, ct)),
            Make("obsbot.aiLock", "AI tracking lock (Tiny)", [Switch("Lock", "Unlock"), Device()], async (ctx, v, ct) =>
                ctx.Args["obsbot.aiLocked"] = await AiLockAsync(obsbot, v, ct).ConfigureAwait(false)),
            Make("obsbot.triggerPreset", "Go to preset position",
                [new("preset", "Preset", ParameterKind.Choice) { DefaultValue = "1", Choices = ["1", "2", "3"] }, Series(), Device()],
                (_, v, ct) => Send((P.IsTail(SeriesOf(v)) ? P.Tail : P.Tiny) + "TriggerPreset", v, ct, Range(v["preset"], "Preset", 1, 3) - 1)),
            Make("obsbot.setAiMode", "Set AI mode",
                [new("mode", "AI mode", ParameterKind.Number) { DefaultValue = "1", Help = P.TinyAiModesHelp + " " + P.TailAiModesHelp }, Series(), Device()],
                (_, v, ct) => SetAiModeAsync(obsbot, v, ct)),
            Make("obsbot.setTrackingMode", "Set tracking mode (Tiny)",
                [new("mode", "Tracking mode", ParameterKind.Choice) { DefaultValue = "Standard", Choices = P.TinyTrackingModes, Help = P.TrackingModesHelp }, Device()],
                (_, v, ct) => Send(P.Tiny + "SetTrackingMode", v, ct, Index(P.TinyTrackingModes, v["mode"], "Tracking mode"))),
            Make("obsbot.setTrackingSpeed", "Set tracking speed",
                [
                    new(SpeedKey, SpeedLabel, ParameterKind.Number) { DefaultValue = "1", Help = P.TrackingSpeedHelp + " Pan/tilt axes (Tail 2 only): 1-10." },
                    new("axis", "Axis", ParameterKind.Choice) { DefaultValue = "Both", Choices = ["Both", "Pan", "Tilt"] },
                    Series(),
                    Device(),
                ],
                (_, v, ct) => SetTrackingSpeedAsync(obsbot, v, ct)),
            Make("obsbot.setAxisLock", "Lock pan / tilt axis (Tail 2)",
                [
                    new("axis", "Axis", ParameterKind.Choice) { DefaultValue = "Pan", Choices = ["Pan", "Tilt"] },
                    new(StateKey, "State", ParameterKind.Choice) { DefaultValue = "Lock", Choices = ["Lock", "Unlock"] },
                    Device(),
                ],
                (_, v, ct) => Send(P.Tail + (v["axis"] == "Tilt" ? "SetTiltAxisLock" : "SetPanAxisLock"), v, ct, ParseLock(v[StateKey]) == SwitchMode.Off ? 0 : 1)),
            // Only the Tail 2's own OSC sheet has SetAiEnable; its SetAiMode there is just single/multi-person (0/1).
            Make("obsbot.setAiEnable", "AI tracking on/off (Tail 2 reached directly)",
                [new(StateKey, "AI tracking", ParameterKind.Choice) { DefaultValue = "On", Choices = ["On", "Off"] }],
                (_, v, ct) => SetAiEnableAsync(obsbot, v, ct)),
            Make("obsbot.setVirtualBackground", "Set virtual background (Meet)",
                [new("mode", "Background", ParameterKind.Choice) { DefaultValue = "Blur", Choices = P.VirtualBackgrounds }, Device()],
                (_, v, ct) => Send(P.Meet + "SetVirtualBackground", v, ct, Index(P.VirtualBackgrounds, v["mode"], "Background"))),
            Make("obsbot.setAutoFraming", "Set auto framing (Meet)",
                [new("mode", "Auto framing", ParameterKind.Choice) { DefaultValue = "Single", Choices = P.AutoFramingModes }, Device()],
                (_, v, ct) => Send(P.Meet + "SetAutoFraming", v, ct, Index(P.AutoFramingModes, v["mode"], "Auto framing"))),
            Make("obsbot.standardMode", "Standard mode (Meet)", [Device()], (_, v, ct) => Send(P.Meet + "SetStandardMode", v, ct, 0)),
            Make("obsbot.getState", "Get camera state", [], async (ctx, _, ct) =>
            {
                ctx.Args["obsbot.isConnected"] = obsbot.IsConnected;
                var state = obsbot.CanSend ? await obsbot.RefreshAsync(ct).ConfigureAwait(false) : ObsbotState.Empty;
                foreach (var (key, value) in ObsbotService.StateArgs(state)) ctx.Args[key] = value;
            }),
            Make("obsbot.sendOsc", "Send OSC message (advanced)",
                [
                    new("address", "Address") { Help = "e.g. /OBSBOT/WebCam/General/SetZoom" },
                    new("args", "Arguments") { Help = "Space- or comma-separated (12 → int, 1.5 → float, true/false, other text → string) or a JSON array" },
                ],
                (_, v, ct) => obsbot.SendAsync(new OscMessage(Require(v["address"], "Address"), ParseArgs(v["args"])), ct)),
        ];
    }

    private const string TrackingSpeedCommand = "SetTrackingSpeed";

    // Device commands: through Center with the optional device index; to a Tail reached directly with its own Tail
    // prefix, no index, and only what its OSC definition lists.
    private static Task SendToDevice(ObsbotService obsbot, string address, ParameterValues v, CancellationToken ct, params object[] values) =>
        SendChecked(obsbot, address, obsbot.IsDirect ? null : DeviceIndex(v[DeviceKey]), ct, values);

    private static ObsbotSeries SeriesFor(ObsbotService obsbot, ParameterValues v) => obsbot.IsDirect ? obsbot.Series : v["series"] switch
    {
        "Tiny" => ObsbotSeries.Tiny,
        "Tail" => ObsbotSeries.Tail,
        "Meet" => ObsbotSeries.Meet,
        _ => obsbot.Series,
    };

    private static async Task<bool> WakeSleepAsync(ObsbotService obsbot, ParameterValues v, CancellationToken ct)
    {
        var mode = ParseWake(v[StateKey]);
        var awake = mode == SwitchMode.Toggle ? !await IsAwakeAsync(obsbot, v, ct).ConfigureAwait(false) : mode == SwitchMode.On;
        await SendToDevice(obsbot, P.General + "WakeSleep", v, ct, awake ? 1 : 0).ConfigureAwait(false);
        return awake;
    }

    // DeviceInfo has the run state of the camera selected in OBSBOT Center only, and the sheet has no query for another one.
    // It is asked for now, because the last poll may be about the camera that was selected before.
    private static async Task<bool> IsAwakeAsync(ObsbotService obsbot, ParameterValues v, CancellationToken ct)
    {
        if (obsbot.IsDirect) return true;   // SendChecked refuses the command: a Tail reached directly has none
        var device = DeviceIndex(v[DeviceKey]);
        var answered = await AskSelectedAsync(obsbot, ct).ConfigureAwait(false);
        var state = obsbot.Current;
        if (device is null) return state.Awake ?? true;
        if (answered && state.SelectedDevice == device && state.Awake is { } awake) return awake;
        throw new StreamAppRequestException(answered
            ? $"Toggle cannot be used for camera {device + 1} now: OBSBOT Center only tells if the selected camera is awake, and camera {device + 1} is not selected. Choose Wake or Sleep, or select the camera first."
            : "OBSBOT Center did not answer, so Cuebot does not know if the camera is awake. Choose Wake or Sleep instead of Toggle.");
    }

    private static async Task<bool> AiLockAsync(ObsbotService obsbot, ParameterValues v, CancellationToken ct)
    {
        var mode = ParseLock(v[StateKey]);
        var locked = mode == SwitchMode.Toggle ? !await IsAiLockedAsync(obsbot, v, ct).ConfigureAwait(false) : mode == SwitchMode.On;
        await SendToDevice(obsbot, P.Tiny + "ToggleAILock", v, ct, locked ? 1 : 0).ConfigureAwait(false);
        return locked;
    }

    private static async Task<bool> IsAiLockedAsync(ObsbotService obsbot, ParameterValues v, CancellationToken ct)
    {
        if (obsbot.IsDirect) return false;   // SendChecked refuses the command
        var query = P.Tiny + "GetAiTrackingInfo";
        if (DeviceIndex(v[DeviceKey]) is not { } device)
        {
            await obsbot.AskAsync(new OscMessage(query, 0), m => m.Address == P.AiTrackingInfo, keepOutOfState: false, ct).ConfigureAwait(false);
            return obsbot.Current.AiLocked ?? false;
        }
        // An answer without a camera number is about the selected camera.
        var selected = await AskSelectedAsync(obsbot, ct).ConfigureAwait(false) && obsbot.Current.SelectedDevice == device;
        var answer = await obsbot.AskAsync(new OscMessage(query, device, 0),
            m => m.Address == P.AiTrackingInfo && (m.Args.Count == 2 ? m.Int(0) == device : selected), keepOutOfState: !selected, ct).ConfigureAwait(false);
        return answer?.Int(answer.Args.Count - 1) is { } locked
            ? locked == 1
            : throw new StreamAppRequestException($"OBSBOT Center did not tell if AI tracking of camera {device + 1} is locked. Choose Lock or Unlock instead of Toggle.");
    }

    /// <summary>Reads which camera is selected in OBSBOT Center, and its state, now. False when OBSBOT Center did not answer.</summary>
    private static async Task<bool> AskSelectedAsync(ObsbotService obsbot, CancellationToken ct) =>
        await obsbot.AskAsync(new OscMessage(P.General + "GetDeviceInfo", 0), m => m.Address == P.DeviceInfo, keepOutOfState: false, ct).ConfigureAwait(false) is not null;

    private static Task SetZoomAsync(ObsbotService obsbot, ParameterValues v, CancellationToken ct)
    {
        var zoom = Range(v["zoom"], "Zoom", 0, 100);
        return OptionalNumber(v[SpeedKey], SpeedLabel) is { } speed
            ? SendToDevice(obsbot, P.General + "SetZoomSpeed", v, ct, zoom, (int)Math.Clamp(Math.Round(speed), 0, P.Limits(obsbot.Series).ZoomSpeed))
            : SendToDevice(obsbot, P.General + "SetZoom", v, ct, zoom);
    }

    private static Task SetGimbalPositionAsync(ObsbotService obsbot, ParameterValues v, CancellationToken ct)
    {
        var limits = P.Limits(obsbot.Series);
        var speed = Math.Clamp(Number(v[SpeedKey], SpeedLabel), 0, 90);
        var pan = Math.Clamp(Number(v["pan"], "Pan"), -limits.Pan, limits.Pan);
        var pitch = Math.Clamp(Number(v["pitch"], "Pitch"), -limits.Pitch, limits.Pitch);
        return v.GetBool("precise")
            ? SendToDevice(obsbot, P.General + "SetGimMotorDegreeEx", v, ct, (float)speed, (float)pan, (float)pitch)
            : SendToDevice(obsbot, P.General + "SetGimMotorDegree", v, ct, (int)Math.Round(speed), (int)Math.Round(pan), (int)Math.Round(pitch));
    }

    private static Task RecordingAsync(ObsbotService obsbot, ParameterValues v, CancellationToken ct)
    {
        var on = ParseSwitch(v[StateKey]) == SwitchMode.Off ? 0 : 1;
        return v["target"] switch
        {
            "High-fps recording" => SendChecked(obsbot, P.General + "SetHighfpsRecording", null, ct, on),
            "Camera recording (Tail)" => SendToDevice(obsbot, P.Tail + "SetRecording", v, ct, on),
            _ => SendChecked(obsbot, P.General + "SetPCRecording", null, ct, on),
        };
    }

    private static Task SnapshotAsync(ObsbotService obsbot, ParameterValues v, CancellationToken ct) =>
        v["target"] == "Camera snapshot (Tail)"
            ? SendToDevice(obsbot, P.Tail + "Snapshot", v, ct, 1)
            : SendChecked(obsbot, P.General + "PCSnapshot", null, ct, 1);

    private static async Task MoveGimbalAsync(ObsbotService obsbot, ParameterValues v, CancellationToken ct)
    {
        var direction = v["direction"];
        if (direction == "Stop")
        {
            // 0 stops each direction address; whether Up 0 also stops a downward move is not documented.
            foreach (var d in Directions[..4]) await SendToDevice(obsbot, P.General + "SetGimbal" + d, v, ct, 0).ConfigureAwait(false);
            return;
        }
        var address = P.General + "SetGimbal" + (Directions.Contains(direction) ? direction : throw new ArgumentException($"Unknown direction '{direction}'."));
        await SendToDevice(obsbot, address, v, ct, Range(v[SpeedKey], SpeedLabel, 1, 100)).ConfigureAwait(false);
        if (OptionalNumber(v["duration"], "Duration") is { } ms and > 0)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(Math.Min(ms, 60_000)), ct).ConfigureAwait(false);
            await SendToDevice(obsbot, address, v, CancellationToken.None, 0).ConfigureAwait(false);
        }
    }

    private static Task SetImageAsync(ObsbotService obsbot, ParameterValues v, CancellationToken ct)
    {
        if (!P.ImageSettings.TryGetValue(v["setting"], out var setting)) throw new ArgumentException($"Unknown image setting '{v["setting"]}'.");
        var values = new List<object> { ImageValue(v["value"], "Value", setting.Floats) };
        if (setting.Values == 2) values.Add(v["value2"].Trim().Length == 0 && setting.Address.EndsWith("SetFocusMode", StringComparison.Ordinal)
            ? 0 : ImageValue(v["value2"], "Second value", setting.Floats));
        return SendToDevice(obsbot, setting.Address, v, ct, [.. values]);
    }

    private static Task SetAiModeAsync(ObsbotService obsbot, ParameterValues v, CancellationToken ct)
    {
        var series = SeriesFor(obsbot, v);
        var mode = Range(v["mode"], "AI mode", 0, 9);
        var valid = P.AiModes(P.IsTail(series) ? series : ObsbotSeries.Tiny, ModelOf(obsbot, v));
        if (!valid.Contains(mode)) throw new ArgumentException($"AI mode {mode} does not exist for this camera series (valid: {string.Join(", ", valid)}).");
        return SendToDevice(obsbot, (P.IsTail(series) ? P.Tail : P.Tiny) + "SetAiMode", v, ct, mode);
    }

    private static Task SetTrackingSpeedAsync(ObsbotService obsbot, ParameterValues v, CancellationToken ct)
    {
        var series = SeriesFor(obsbot, v);
        // A Tail 2 reached directly has one five-value command (,iiiii): preset speed 0-5 (5 = custom), then
        // pan auto (0/1), pan speed 1-10, pitch auto (0/1), pitch speed 1-10 for the custom setting.
        if (series == ObsbotSeries.Tail2Direct)
            return v["axis"] switch
            {
                "Pan" => SendToDevice(obsbot, P.Tail + TrackingSpeedCommand, v, ct, 5, 0, Range(v[SpeedKey], SpeedLabel, 1, 10), 1, 5),
                "Tilt" => SendToDevice(obsbot, P.Tail + TrackingSpeedCommand, v, ct, 5, 1, 5, 0, Range(v[SpeedKey], SpeedLabel, 1, 10)),
                _ => SendToDevice(obsbot, P.Tail + TrackingSpeedCommand, v, ct, Range(v[SpeedKey], SpeedLabel, 0, 5), 1, 5, 1, 5),
            };
        return v["axis"] switch
        {
            "Pan" => SendToDevice(obsbot, P.Tail + "SetPanTrackingSpeed", v, ct, Range(v[SpeedKey], SpeedLabel, 1, 10)),
            "Tilt" => SendToDevice(obsbot, P.Tail + "SetTiltTrackingSpeed", v, ct, Range(v[SpeedKey], SpeedLabel, 1, 10)),
            _ => SendToDevice(obsbot, (P.IsTail(series) ? P.Tail : P.Tiny) + TrackingSpeedCommand, v, ct,
                Range(v[SpeedKey], SpeedLabel, 0, P.MaxTrackingSpeed(P.IsTail(series) ? series : ObsbotSeries.Tiny, ModelOf(obsbot, v)))),
        };
    }

    // The camera's name as Center reports it (DeviceInfo), for the per-model limits of its sheet; "" when unknown.
    private static string ModelOf(ObsbotService obsbot, ParameterValues v)
    {
        var index = DeviceIndex(v[DeviceKey]) ?? obsbot.Current.SelectedDevice;
        return obsbot.Current.Devices.FirstOrDefault(d => d.Index == index)?.Name ?? "";
    }

    private static Task SetAiEnableAsync(ObsbotService obsbot, ParameterValues v, CancellationToken ct)
    {
        if (obsbot.Series != ObsbotSeries.Tail2Direct)
            throw new ArgumentException("Only a Tail 2 reached directly can switch AI tracking on or off. Through OBSBOT Center, use Set AI mode.");
        var on = ParseSwitch(v[StateKey]) == SwitchMode.Off ? 0 : 1;
        return SendChecked(obsbot, P.Tail2 + "SetAiEnable", null, ct, on);
    }

    /// <summary>"1" → 0, "2" → 1 and so on (OBSBOT's sheet sets no limit for the camera number of a command); empty → null (the camera selected in Center).</summary>
    internal static int? DeviceIndex(string text)
    {
        var t = text.Trim();
        if (t.Length == 0) return null;
        return int.TryParse(t, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) && n >= 1
            ? n - 1
            : throw new ArgumentException($"Camera must be a number: 1 for the first camera, 2 for the second and so on (got '{text}').");
    }

    // SelectDevice (and DeviceInfo) only have room for four cameras.
    private static int SelectableIndex(string text) => DeviceIndex(text) is var index && index is null or <= 3
        ? index ?? 0
        : throw new ArgumentException($"OBSBOT Center can only select camera 1 to 4 (got '{text}'). The other steps take a higher number in Camera.");

    /// <summary>
    /// Sends a device command: Center's Tail prefix becomes the camera's own when it is reached directly (no device index
    /// then), and a command the camera's OSC definition does not list fails instead of going nowhere.
    /// </summary>
    internal static Task SendChecked(ObsbotService obsbot, string address, int? device, CancellationToken ct, params object[] values)
    {
        var series = obsbot.Series;
        if (P.IsDirect(series) && address.StartsWith(P.Tail, StringComparison.Ordinal)) address = P.TailPrefix(series) + address[P.Tail.Length..];
        if (!P.Supports(series, address))
            throw new ArgumentException($"{(series == ObsbotSeries.Tail2Direct ? "A Tail 2" : "A Tail Air")} reached directly has no {address} " +
                "(it is an OBSBOT Center command). Connect through OBSBOT Center, or send raw OSC.");
        return obsbot.SendAsync(P.Command(address, P.IsDirect(series) ? null : device, values), ct);
    }

    /// <summary>OSC arguments from text: a JSON array, or tokens (ints, floats, true/false, strings).</summary>
    internal static object?[] ParseArgs(string text)
    {
        var t = text.Trim();
        if (t.Length == 0) return [];
        if (t.StartsWith('['))
        {
            using var doc = JsonDocument.Parse(t);
            return doc.RootElement.EnumerateArray().Select(FromJson).ToArray();
        }
        return t.Split([' ', ',', '\n', '\r', '\t'], StringSplitOptions.RemoveEmptyEntries).Select(FromToken).ToArray();
    }

    internal static object? FromJson(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Number when e.TryGetInt32(out var i) && !e.GetRawText().Contains('.') => i,
        JsonValueKind.Number => (float)e.GetDouble(),
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Null => null,
        JsonValueKind.String => e.GetString(),
        _ => e.GetRawText(),
    };

    private static object FromToken(string token)
    {
        if (int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i)) return i;
        if (float.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var f)) return f;
        if (bool.TryParse(token, out var b)) return b;
        return token.Trim('"');
    }

    private static SwitchMode ParseWake(string value) => value.Trim().ToLowerInvariant() switch
    {
        "wake" or "awake" => SwitchMode.On,
        "sleep" or "asleep" => SwitchMode.Off,
        var other => ParseSwitch(other),
    };

    private static SwitchMode ParseLock(string value) => value.Trim().ToLowerInvariant() switch
    {
        "lock" or "locked" => SwitchMode.On,
        "unlock" or "unlocked" => SwitchMode.Off,
        var other => ParseSwitch(other),
    };

    private static double Number(string text, string label) => OptionalNumber(text, label) ?? throw new ArgumentException($"{label} is required.");

    private static int Range(string text, string label, int min, int max)
    {
        var n = (int)Math.Round(Number(text, label));
        return n >= min && n <= max ? n : throw new ArgumentException($"{label} must be between {min} and {max} (got {n}).");
    }

    private static object ImageValue(string text, string label, bool floats) =>
        floats ? (object)(float)Number(text, label) : (int)Math.Round(Number(text, label));

    private static int Index(string[] choices, string value, string label)
    {
        var i = Array.FindIndex(choices, c => string.Equals(c, value.Trim(), StringComparison.OrdinalIgnoreCase));
        return i >= 0 ? i : int.TryParse(value, out var n) && n >= 0 && n < choices.Length ? n : throw new ArgumentException($"Unknown {label.ToLowerInvariant()} '{value}'.");
    }

    private static ISubActionHandler Make(string typeId, string name, IReadOnlyList<ParameterDescriptor> parameters,
        Func<ActionRunContext, ParameterValues, CancellationToken, Task> run) =>
        new StreamAppSubAction(typeId, ObsbotTriggers.Category, name, parameters, run);
}

/// <summary>OBSBOT functions for user scripts.</summary>
internal sealed class ObsbotScriptFunctions(ObsbotService obsbot) : IScriptFunctionProvider
{
    public IEnumerable<ScriptFunction> GetFunctions() =>
    [
        new("obsbot.isConnected", "True while OBSBOT Center answers (UDP) or the TCP connection is up", [], (_, _, _) => Task.FromResult<object?>(obsbot.IsConnected)),
        new("obsbot.connect", "Connect to OBSBOT Center (keeps retrying in the background)", [], async (_, _, ct) =>
        {
            await obsbot.ConnectAsync(ct).ConfigureAwait(false);
            return true;
        }),
        new("obsbot.disconnect", "Disconnect from OBSBOT Center", [], async (_, _, _) =>
        {
            await obsbot.DisconnectAsync().ConfigureAwait(false);
            return true;
        }),
        new("obsbot.getState", "Fresh camera state: zoom, fov, pitch, yaw, AI lock, presets, devices", [], async (_, _, ct) =>
            ObsbotService.StateArgs(await obsbot.RefreshAsync(ct).ConfigureAwait(false))),
        new("obsbot.send", "Send any OSC message, e.g. {address:'/OBSBOT/WebCam/General/SetZoom', args:[50]}", ["address", "args"], async (_, a, ct) =>
        {
            var args = a.GetElement("args") is { ValueKind: JsonValueKind.Array } list ? list.EnumerateArray().Select(ObsbotSubActions.FromJson).ToArray() : [];
            await obsbot.SendAsync(new OscMessage(Require(a.GetString("address"), "address"), args), ct).ConfigureAwait(false);
            return true;
        }),
        new("obsbot.setZoom", "Zoom 0-100 (device number optional)", ["zoom", ObsbotSubActions.DeviceKey], async (_, a, ct) =>
        {
            await ObsbotSubActions.SendChecked(obsbot, P.General + "SetZoom", ObsbotSubActions.DeviceIndex(a.GetString(ObsbotSubActions.DeviceKey)), ct,
                (int)Math.Clamp(Math.Round(Num(a, "zoom")), 0, 100)).ConfigureAwait(false);
            return true;
        }),
        new("obsbot.setGimbal", "Point the gimbal: pan (-129..129), pitch (-59..59), speed (0-90); a Tail 2 reached directly: pan -159..159, pitch -62..62",
            ["pan", "pitch", ObsbotSubActions.SpeedKey, ObsbotSubActions.DeviceKey], async (_, a, ct) =>
        {
            var limits = P.Limits(obsbot.Series);
            await ObsbotSubActions.SendChecked(obsbot, P.General + "SetGimMotorDegree", ObsbotSubActions.DeviceIndex(a.GetString(ObsbotSubActions.DeviceKey)), ct,
                (int)Math.Clamp(Math.Round(Num(a, ObsbotSubActions.SpeedKey, 50)), 0, 90), (int)Math.Clamp(Math.Round(Num(a, "pan")), -limits.Pan, limits.Pan),
                (int)Math.Clamp(Math.Round(Num(a, "pitch")), -limits.Pitch, limits.Pitch)).ConfigureAwait(false);
            return true;
        }),
        new("obsbot.triggerPreset", "Go to preset 1-3", ["preset", ObsbotSubActions.DeviceKey], async (_, a, ct) =>
        {
            await ObsbotSubActions.SendChecked(obsbot, (P.IsTail(obsbot.Series) ? P.Tail : P.Tiny) + "TriggerPreset",
                ObsbotSubActions.DeviceIndex(a.GetString(ObsbotSubActions.DeviceKey)), ct, (int)Math.Clamp(Math.Round(Num(a, "preset", 1)), 1, 3) - 1).ConfigureAwait(false);
            return true;
        }),
    ];

    private static double Num(JsonElement a, string name, double fallback = 0) =>
        a.GetElement(name) is { } e
            ? e.ValueKind == JsonValueKind.Number ? e.GetDouble()
            : double.TryParse(e.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : throw new ArgumentException($"{name} must be a number")
            : fallback;
}
