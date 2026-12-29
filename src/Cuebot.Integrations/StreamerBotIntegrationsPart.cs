using System.Text.Json.Nodes;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.StreamerBot;
using Cuebot.Core.Transfer.StreamerBot.Folder;

namespace Cuebot.Integrations;

/// <summary>VTube Studio's address, the HypeRate id, and which of the other apps Streamer.bot connected. Their sign-ins are never copied.</summary>
public sealed class StreamerBotIntegrationsPart(JsonFile<IntegrationsSettings> file) : IStreamerBotPart
{
    private const string Where = "in \"Apps & devices\"";

    public string Id => "apps";
    public int Order => 73;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var now = file.Value;
        List<string> toDo = [];
        Say("voiceModSettings", now.Voicemod.AutoConnect, $"Connect Voicemod {Where}. It needs your own Control API key there.");
        Say("pulsoid", now.Pulsoid.AccessToken.Length > 0, $"Connect Pulsoid {Where} with a new access token.");
        Say("streamLoots", now.StreamLoots.AlertsUrl.Length > 0, $"Connect StreamLoots {Where} with the address of its alerts widget.");
        Say("crowdcontrol", now.CrowdControl.OverlayUrl.Length > 0, $"Connect Crowd Control {Where} with its overlay address.");
        return StreamerBotSettingsImport.Plan("Apps", file, () => Read(source), toDo: toDo);

        void Say(string block, bool done, string what)
        {
            if (!done && IsOn(StreamerBotNames.Settings(source, block))) toDo.Add(what);
        }
    }

    private List<StreamerBotSetting> Read(StreamerBotSource source)
    {
        var now = file.Value;
        List<StreamerBotSetting> all = [];
        if (StreamerBotNames.Settings(source, "vTubeStudioSettings") is { } vts)
            all.Add(StreamerBotSetting.Of("VTube Studio", now.VTubeStudio, s =>
            {
                if (StreamerBotSettingsImport.Address(vts, s.Host) is { } host) s.Host = host;
                if (StreamerBotSettingsImport.Port(vts) is { } port) s.Port = port;
            }, s => s.AutoConnect = false, $"Connect VTube Studio {Where} and allow Cuebot in VTube Studio.", IsOn(vts) && !now.VTubeStudio.AutoConnect));
        if (StreamerBotNames.Settings(source, "hypeRate") is { } hype && SbJson.Str(hype, "hypeRateId")?.Trim() is { Length: > 0 } id)
            all.Add(StreamerBotSetting.Of("HypeRate", now.HypeRate, s => s.SessionId = id, s => s.AutoConnect = false,
                $"Connect HypeRate {Where}. It needs your own API key there.", IsOn(hype) && !now.HypeRate.AutoConnect));
        return all;
    }

    private static bool IsOn(JsonObject? settings) => SbJson.Bool(settings, "autoConnect") == true;
}
