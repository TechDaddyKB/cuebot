using System.Text.Json.Nodes;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>
/// The things in a Streamer.bot folder that steps and triggers refer to by id (OBS connections, WebSocket clients, watchers and so on),
/// and the names they get in Cuebot. An export text has only the ids.
/// </summary>
public static class StreamerBotNames
{
    /// <summary>The field that tells the importer the name behind an id; "" is Cuebot's default one.</summary>
    internal const string Field = "cuebotName";

    private static readonly string[] IdFields = ["connectionId", "obsId", "sdId", "meldStudioId", "clientId", "serverId", "watcherId", "fileTailId", "device", "midiDevice", "commandId"];

    public static IReadOnlyList<JsonObject> ObsConnections(StreamerBotSource source) => List(source.Json(StreamerBotSource.Obs), "connections");
    public static IReadOnlyList<JsonObject> MeldConnections(StreamerBotSource source) => List(source.Json(StreamerBotSource.MeldStudio), "connections");
    public static IReadOnlyList<JsonObject> StreamlabsConnections(StreamerBotSource source) => List(Settings(source, "slobsSettings"), "connections");
    public static IReadOnlyList<JsonObject> WebSocketClients(StreamerBotSource source) => List(Settings(source, "websockets"), "connections");
    public static IReadOnlyList<JsonObject> WebSocketServers(StreamerBotSource source) => List(Settings(source, "websockets"), "servers");

    /// <summary>File watchers have no name in Streamer.bot. These copies get one after their folder, because triggers in Cuebot find a watcher by its name.</summary>
    public static IReadOnlyList<JsonObject> FileWatchers(StreamerBotSource source)
    {
        var taken = FileTails(source).Select(NameOf).Concat(WatchedPrograms(source)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return [.. List(Settings(source, "fileWatcherSettings"), "watchers").Select(w =>
        {
            var copy = w.DeepClone().AsObject();
            var folder = SbJson.Str(w, "folderPath")?.TrimEnd('/', '\\').Split('/', '\\')[^1].Trim();
            var wanted = NameOf(w) is { Length: > 0 } given ? given : string.IsNullOrEmpty(folder) ? "Folder" : folder;
            var name = wanted;
            for (var i = 2; !taken.Add(name); i++) name = $"{wanted} {i}";
            copy["name"] = name;
            return copy;
        })];
    }

    public static IReadOnlyList<JsonObject> FileTails(StreamerBotSource source) => List(Settings(source, "fileTails"), "fileTails");
    public static IReadOnlyList<JsonObject> VoiceCommands(StreamerBotSource source) => List(Settings(source, "speechToText"), "commands");
    public static IReadOnlyList<JsonObject> MidiInputs(StreamerBotSource source) => List(source.Json(StreamerBotSource.Midi), "inDevices");
    public static IReadOnlyList<JsonObject> MidiOutputs(StreamerBotSource source) => List(source.Json(StreamerBotSource.Midi), "outDevices");

    /// <summary>A block of settings.json.</summary>
    public static JsonObject? Settings(StreamerBotSource source, string block) => SbJson.Obj(source.Json(StreamerBotSource.Settings), block);

    public static string NameOf(JsonObject item) => SbJson.Str(item, "name")?.Trim() ?? "";

    /// <summary>The connection steps without one use: the one marked as default, else the first.</summary>
    public static JsonObject? DefaultOf(IReadOnlyList<JsonObject> connections) =>
        connections.FirstOrDefault(c => SbJson.Bool(c, "default", "isDefault") == true) ?? connections.FirstOrDefault();

    /// <summary>The programs process triggers watch; Streamer.bot has no list of them.</summary>
    public static IReadOnlyList<string> WatchedPrograms(StreamerBotSource source) =>
        [.. SbJson.Objects(SbJson.Arr(source.Json(StreamerBotSource.Actions), "actions")).SelectMany(a => SbJson.Objects(SbJson.Arr(a, "triggers")))
            .Select(ProgramOf).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];

    private static IReadOnlyList<JsonObject> List(JsonObject? block, string name) => [.. SbJson.Objects(SbJson.Arr(block, name))];

    private static string? ProgramOf(JsonObject trigger) =>
        SbJson.Int(trigger, "type") is 703 or 704 && SbJson.Str(trigger, "processName")?.Trim() is { Length: > 0 } program ? program : null;

    /// <summary>Writes the names next to the ids, so the importer can use them.</summary>
    internal static void AddTo(JsonArray? actions, StreamerBotSource source)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in new[] { WebSocketClients(source), WebSocketServers(source), FileWatchers(source), FileTails(source), VoiceCommands(source), MidiInputs(source),
                     MidiOutputs(source), ObsConnections(source) }.SelectMany(l => l)) Add(item, NameOf(item), needsName: true);
        // Cuebot has one Meld Studio and one Streamlabs Desktop, and the default OBS connection needs no name.
        foreach (var connections in new[] { ObsConnections(source), MeldConnections(source), StreamlabsConnections(source) })
            if (DefaultOf(connections) is { } first) Add(first, "", needsName: false);
        foreach (var action in SbJson.Objects(actions))
        {
            foreach (var trigger in SbJson.Objects(SbJson.Arr(action, "triggers"))) Name(trigger);
            Steps(action);
        }

        void Add(JsonObject item, string name, bool needsName)
        {
            if (SbJson.Str(item, "id") is { } id && StreamerBotMappingTable.IsRealId(id) && (name.Length > 0 || !needsName)) names[id] = name;
        }

        void Steps(JsonObject parent)
        {
            foreach (var step in SbJson.Objects(StreamerBotMappingTable.ChildArray(parent)))
            {
                Name(step);
                Steps(step);
            }
        }

        void Name(JsonObject item)
        {
            var name = ProgramOf(item) ?? IdFields.Select(f => SbJson.Str(item, f)).OfType<string>().Select(names.GetValueOrDefault).FirstOrDefault(n => n is not null);
            if (name is not null) item[Field] = name;
        }
    }
}
