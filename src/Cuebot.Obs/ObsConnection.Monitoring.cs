using System.Globalization;
using System.Text.Json;
using Cuebot.Core.Events;
using Cuebot.Obs.Protocol;

namespace Cuebot.Obs;

/// <summary>
/// "Monitor only" on OBS 33 and newer. OBS 33 has no such setting any more: monitoring is on or off, and a request for
/// MONITOR_ONLY gives MONITOR_AND_OUTPUT, so the sound goes to the stream too (measured with OBS 33.0.3 and
/// obs-websocket 5.7.6, 2026-12-28). There Cuebot switches all audio tracks of the source off, and puts them back for
/// the other choices. OBS keeps the tracks off across restarts, so the earlier tracks are kept in OBS as well
/// (SetPersistentData), where they survive a restart of Cuebot.
/// </summary>
public sealed partial class ObsConnection
{
    private const int FirstVersionWithoutMonitorOnly = 33;
    private const string EarlierTracksSlot = "cuebot.tracksBeforeMonitorOnly.";

    private static readonly string[] TrackNumbers = ["1", "2", "3", "4", "5", "6"];

    // Reading, remembering and changing the tracks must not mix with another step's.
    private readonly SemaphoreSlim _monitorGate = new(1, 1);

    public async Task SetAudioMonitorTypeAsync(string inputName, ObsMonitorType type, CancellationToken ct = default)
    {
        await _monitorGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var version = (await RequestAsync("GetVersion", ct: ct).ConfigureAwait(false)).GetStringOrNull("obsVersion");
            if (MajorVersion(version) is null && type == ObsMonitorType.MonitorOnly)
                throw new InvalidOperationException("OBS did not tell its version, so Cuebot cannot make sure that only you hear the sound. Nothing was changed.");
            if (!LacksMonitorOnly(version))
                await RequestMonitorTypeAsync(inputName, type, ct).ConfigureAwait(false);
            else if (type == ObsMonitorType.MonitorOnly)
                await MonitorWithoutTracksAsync(inputName, ct).ConfigureAwait(false);
            else
            {
                await RestoreTracksAsync(inputName, ct).ConfigureAwait(false);
                await RequestMonitorTypeAsync(inputName, type, ct).ConfigureAwait(false);
            }
        }
        finally
        {
            _monitorGate.Release();
        }
    }

    private Task RequestMonitorTypeAsync(string inputName, ObsMonitorType type, CancellationToken ct) =>
        RequestAsync("SetInputAudioMonitorType", new { inputName, monitorType = MonitorTypeName(type) }, ct);

    // Remember, then tracks off, then monitoring on: a failure on the way never lets the sound out to the stream as
    // "monitor only", and never leaves tracks off that Cuebot does not know about.
    private async Task MonitorWithoutTracksAsync(string inputName, CancellationToken ct)
    {
        var tracks = await GetTracksAsync(inputName, ct).ConfigureAwait(false);
        if (tracks.Count == 0) throw new InvalidOperationException($"OBS did not tell the audio tracks of '{inputName}', so Cuebot cannot make sure that only you hear it. Nothing was changed.");
        // All off already: by an earlier "monitor only" (whose tracks are remembered) or by the user (nothing to put back).
        var changed = tracks.ContainsValue(true);
        if (changed)
        {
            await SetPersistentDataAsync(ObsDataRealm.Global, await EarlierTracksSlotAsync(inputName, ct).ConfigureAwait(false),
                JsonSerializer.SerializeToElement(tracks), ct).ConfigureAwait(false);
            await SetTracksAsync(inputName, TrackNumbers.ToDictionary(t => t, _ => false), ct).ConfigureAwait(false);
        }
        try
        {
            await RequestMonitorTypeAsync(inputName, ObsMonitorType.MonitorAndOutput, ct).ConfigureAwait(false);
        }
        catch (ObsRequestException) when (changed)
        {
            // OBS refused (it cannot monitor on this computer): the source goes back to how it was.
            await RestoreTracksAsync(inputName, ct).ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Puts back the tracks "monitor only" switched off, unless the user changed the tracks since. Says so when the source stays silent.</summary>
    private async Task RestoreTracksAsync(string inputName, CancellationToken ct)
    {
        var tracks = await GetTracksAsync(inputName, ct).ConfigureAwait(false);
        var slot = await EarlierTracksSlotAsync(inputName, ct).ConfigureAwait(false);
        var earlier = ReadTracks(await GetPersistentDataAsync(ObsDataRealm.Global, slot, ct).ConfigureAwait(false));
        if (AllOff(tracks) && earlier.ContainsValue(true)) await SetTracksAsync(inputName, earlier, ct).ConfigureAwait(false);
        else if (AllOff(tracks))
            _log.Warn(LogSource, $"All audio tracks of '{inputName}' are off, so your stream and recording do not hear it. Cuebot did not switch them off, " +
                "or no longer knows which were on, and leaves them. To change that, tick the tracks in OBS under Advanced Audio Properties.");
        await ForgetTracksAsync(slot, earlier, ct).ConfigureAwait(false);
    }

    // The user (or another program) switched a track on: what Cuebot remembered is out of date, also if they are all
    // switched off again later.
    private async Task ForgetReplacedTracksAsync(string inputName, CancellationToken ct)
    {
        await _monitorGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!(await GetTracksAsync(inputName, ct).ConfigureAwait(false)).ContainsValue(true)) return;
            var slot = await EarlierTracksSlotAsync(inputName, ct).ConfigureAwait(false);
            await ForgetTracksAsync(slot, ReadTracks(await GetPersistentDataAsync(ObsDataRealm.Global, slot, ct).ConfigureAwait(false)), ct).ConfigureAwait(false);
        }
        finally
        {
            _monitorGate.Release();
        }
    }

    // obs-websocket cannot delete a slot and refuses null, so false stands for "nothing remembered".
    private Task ForgetTracksAsync(string slot, Dictionary<string, bool> remembered, CancellationToken ct) => remembered.Count == 0
        ? Task.CompletedTask
        : SetPersistentDataAsync(ObsDataRealm.Global, slot, JsonSerializer.SerializeToElement(false), ct);

    // By UUID, so a renamed source keeps its tracks.
    private async Task<string> EarlierTracksSlotAsync(string inputName, CancellationToken ct) =>
        EarlierTracksSlot + ((await RequestAsync("GetInputList", ct: ct).ConfigureAwait(false)).GetArray("inputs")
            .FirstOrDefault(i => i.GetStringOrNull("inputName") == inputName).GetStringOrNull("inputUuid") ?? inputName);

    private async Task<Dictionary<string, bool>> GetTracksAsync(string inputName, CancellationToken ct) =>
        (await RequestAsync("GetInputAudioTracks", new { inputName }, ct).ConfigureAwait(false)).TryGetProperty("inputAudioTracks", out var tracks) ? ReadTracks(tracks) : [];

    private Task SetTracksAsync(string inputName, Dictionary<string, bool> inputAudioTracks, CancellationToken ct) =>
        RequestAsync("SetInputAudioTracks", new { inputName, inputAudioTracks }, ct);

    private static Dictionary<string, bool> ReadTracks(JsonElement tracks) =>
        TrackNumbers.Where(t => tracks.GetBoolOrNull(t) is not null).ToDictionary(t => t, t => tracks.GetBoolOrNull(t) == true);

    private static bool AllOff(Dictionary<string, bool> tracks) => tracks.Count > 0 && !tracks.ContainsValue(true);

    private static int? MajorVersion(string? obsVersion) =>
        int.TryParse(obsVersion?.Split('.')[0], NumberStyles.None, CultureInfo.InvariantCulture, out var major) ? major : null;

    private static bool LacksMonitorOnly(string? obsVersion) => MajorVersion(obsVersion) >= FirstVersionWithoutMonitorOnly;

    /// <summary>The choice name of what OBS reports; on OBS 33+ monitoring without any track is "MonitorOnly", which OBS itself no longer says.</summary>
    private static string DescribeMonitoring(string? monitorType, JsonElement tracks, string? obsVersion)
    {
        var type = MonitorTypeFromName(monitorType);
        return type == nameof(ObsMonitorType.MonitorAndOutput) && LacksMonitorOnly(obsVersion) && AllOff(ReadTracks(tracks))
            ? nameof(ObsMonitorType.MonitorOnly)
            : type;
    }

    /// <summary>The "Audio monitoring changed" event of OBS 33+, once the tracks tell which kind of monitoring it is.</summary>
    private void PublishMonitoringInBackground(ObsEvent e) => _ = Task.Run(async () =>
    {
        var inputName = e.EventData.GetStringOrNull("inputName") ?? "";
        var type = MonitorTypeFromName(e.EventData.GetStringOrNull("monitorType"));
        try
        {
            if (AllOff(await GetTracksAsync(inputName, _lifetime.Token).ConfigureAwait(false))) type = nameof(ObsMonitorType.MonitorOnly);
        }
        catch (Exception ex)
        {
            _log.Warn(LogSource, $"Could not read the audio tracks of '{inputName}': {ex.Message}");
        }
        Publish(new BotEvent(ObsEvents.AudioMonitorChanged, new Dictionary<string, object?> { ["inputName"] = inputName, ["monitorType"] = type }));
    });
}
