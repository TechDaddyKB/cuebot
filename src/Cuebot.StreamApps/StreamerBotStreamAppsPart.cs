using System.Text.Json.Nodes;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.StreamerBot;
using Cuebot.Core.Transfer.StreamerBot.Folder;

namespace Cuebot.StreamApps;

/// <summary>Address and port of Meld Studio, PolyPop, T.I.T.S. and Lumia Stream. Nothing connects or listens because of the import.</summary>
public sealed class StreamerBotStreamAppsPart(JsonFile<StreamAppsSettings> file) : IStreamerBotPart
{
    private const string Where = "in \"OBS & Stream Apps\"";

    public string Id => "stream-apps";
    public int Order => 72;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var melds = StreamerBotNames.MeldConnections(source);
        List<string> notes = [];
        if (melds.Count > 1) notes.Add("Only the first Meld Studio connection comes over, because Cuebot has one.");
        List<string> toDo = [];
        if (StreamerBotNames.Settings(source, "lumiaStream") is { } lumia && IsOn(lumia) && SbJson.Str(lumia, "socketToken") is { Length: > 0 } && file.Value.Lumia.Token.Length == 0)
            toDo.Add($"Copy the token from Lumia Stream (Settings, API) into Cuebot {Where}. The import does not copy sign-ins.");
        return StreamerBotSettingsImport.Plan("Stream apps", file, () => Read(source, StreamerBotNames.DefaultOf(melds)), notes, toDo);
    }

    private List<StreamerBotSetting> Read(StreamerBotSource source, JsonObject? meld)
    {
        var now = file.Value;
        List<StreamerBotSetting> all = [];
        if (meld is not null)
            all.Add(StreamerBotSetting.Of("Meld Studio", now.Meld, s =>
            {
                if (StreamerBotNames.NameOf(meld) is { Length: > 0 } name) s.Name = name;
                if (StreamerBotSettingsImport.Address(meld, s.Host, "host", "address") is { } host) s.Host = host;
                if (StreamerBotSettingsImport.Port(meld) is { } port) s.Port = port;
                if (Reconnects(meld) is { } again) s.AutoReconnect = again;
            }, s => s.AutoConnect = false, $"Connect Meld Studio {Where}.", IsOn(meld) && !now.Meld.AutoConnect));

        // Streamer.bot always has these blocks. One that was never switched on is only what it starts with.
        if (StreamerBotNames.Settings(source, "polyPopServerSettings") is { } polyPop && (IsOn(polyPop) || StreamerBotSettingsImport.Port(polyPop) is not (null or 9652)))
            all.Add(StreamerBotSetting.Of("PolyPop", now.PolyPop, s =>
            {
                s.Mode = PolyPopMode.Server;
                if (StreamerBotSettingsImport.Address(polyPop, s.Address) is { } address) s.Address = address;
                if (StreamerBotSettingsImport.Port(polyPop) is { } port) s.Port = port;
                if (SbJson.Str(polyPop, "endpoint") is { Length: > 0 } endpoint) s.Endpoint = "/" + endpoint.Trim().Trim('/');
            }, s => s.AutoStart = false, $"Start the PolyPop connection {Where}. Close Streamer.bot first: both use the same port.", IsOn(polyPop) && !now.PolyPop.AutoStart));
        if (StreamerBotNames.Settings(source, "throwingSystemSettings") is { } tits)
            all.Add(StreamerBotSetting.Of("T.I.T.S.", now.Tits, s =>
            {
                if (StreamerBotSettingsImport.Address(tits, s.Host) is { } host) s.Host = host;
                if (StreamerBotSettingsImport.Port(tits) is { } port) s.Port = port;
                if (IsOn(tits) && Reconnects(tits) is { } again) s.AutoReconnect = again;
            }, s => s.AutoConnect = false, $"Connect T.I.T.S. {Where}.", IsOn(tits) && !now.Tits.AutoConnect));
        return all;
    }

    private static bool IsOn(JsonObject settings) => SbJson.Bool(settings, "autoConnect", "autoStart") == true;
    private static bool? Reconnects(JsonObject settings) => SbJson.Bool(settings, "autoReconnect", "reconnectOnDisconnect");
}
