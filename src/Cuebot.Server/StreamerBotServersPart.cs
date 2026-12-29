using System.Net;
using System.Text.Json.Nodes;
using Cuebot.Core;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.StreamerBot;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Cuebot.Server.Custom;
using Cuebot.Server.Hosting;
using static Cuebot.Core.Transfer.StreamerBot.Folder.StreamerBotSettingsImport;

namespace Cuebot.Server;

/// <summary>
/// Streamer.bot's own servers become Cuebot's compatible ones on the same ports, so overlays and tools need no change; its WebSocket
/// clients and extra servers keep their names, ids and order. Only settings change: nothing starts, connects or restarts.
/// </summary>
public sealed class StreamerBotServersPart(ServerManager servers, JsonFile<ServerSettings> file, AppPaths paths) : IStreamerBotPart
{
    /// <summary>Copies of web folders that were inside the Streamer.bot folder. Shared by every profile, like the server settings.</summary>
    internal const string WebFolder = StreamerBotFiles.WebFolder;

    private const string Page = "\"Servers\"";

    public string Id => "servers";
    public int Order => 74;

    private ServerSettings Settings => file.Value;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var (webSocket, http, udp) = (StreamerBotNames.Settings(source, "websockets"), StreamerBotNames.Settings(source, "http"), StreamerBotNames.Settings(source, "udp"));
        List<string> made = [], notes = [], toDo = [];
        var folders = WebFolders(source, http, notes, toDo);
        var clients = Named(StreamerBotNames.WebSocketClients(source), "WebSocket client", Url);
        var custom = Named(StreamerBotNames.WebSocketServers(source), "WebSocket server", s => Port(s)?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var unreadable = StreamerBotNames.WebSocketClients(source).Count + StreamerBotNames.WebSocketServers(source).Count - clients.Count - custom.Count;
        if (unreadable > 0) notes.Add($"{Count(unreadable, "WebSocket client or server has", "WebSocket clients or servers have")} no usable address or port and stay out.");
        // 3264 is what Streamer.bot gives a new client.
        if (clients.Any(c => SbJson.Int(c.From, "tlsProtocols") is not (null or 0 or 3264) || SbJson.Bool(c.From, "enableCompression") == true))
            notes.Add("Encryption and compression of WebSocket clients are not brought over: Cuebot picks them itself.");
        if (Settings.CustomClients.Any(c => Find(clients, c.Id, c.Name) is null) || Settings.CustomServers.Any(s => Find(custom, s.Id, s.Name) is null))
            notes.Add("C# code that picks a WebSocket client or server by its number may get another one, because Cuebot already has some of its own before them.");
        var addresses = new[] { webSocket, http }.Concat(custom.Select(s => (JsonObject?)s.From)).Select(s => SbJson.Str(s, "address")?.Trim() ?? "").ToList();
        if (addresses.Any(a => !IsUsable(a))) notes.Add("A server address that is not an IP address stays out: that server listens on this computer only.");
        if (file.SecretsLocked && Password(webSocket).Length > 0) notes.Add("The WebSocket password stays out: Cuebot cannot save passwords right now.");

        if (!Settings.AllowLan && addresses.Any(a => IsUsable(a) && !IsThisComputer(a)))
            toDo.Add($"Streamer.bot's servers could be reached from other devices. If you need that, allow LAN connections in {Page}.");
        if (IsOn(webSocket) && !Settings.AllowLocalFiles)
            toDo.Add($"Cuebot refuses overlays that OBS opens as a local file (file://) or from a website until you allow them in {Page}. Local files also need the WebSocket password.");
        if (IsOn(webSocket) && Password(webSocket).Length == 0 && Settings.WebSocket.Password.Length == 0)
            toDo.Add($"Cuebot makes a password for the WebSocket server when you switch it on. Give it to your overlays and tools, or untick \"Require a password\" in {Page}.");
        int?[] own = [Settings.Api.Port, Settings.Overlays.Port, Settings.Overlays.WidgetPort];
        if (new[] { webSocket, http }.Concat(custom.Select(s => (JsonObject?)s.From)).Any(s => Port(s) is { } port && own.Contains(port)))
            toDo.Add($"A server from Streamer.bot uses the same port as one of Cuebot's own. Change one of them in {Page}.");

        var plan = StreamerBotSettingsImport.Plan("Servers", file, () => Read(webSocket, http, udp, folders, clients, custom, made), notes, toDo);
        if (plan is null) return null;
        return new StreamerBotPartPlan
        {
            Title = plan.Title, Text = plan.Text, Clashes = plan.Clashes, Notes = plan.Notes,
            Write = async write =>
            {
                try
                {
                    var done = await Task.Run(() => plan.Write(write), write.Cancel).ConfigureAwait(false);   // copying a web folder can take a while
                    servers.RaiseSettingsImported();
                    return done with
                    {
                        Undo = async () =>
                        {
                            await done.Undo().ConfigureAwait(false);
                            RemoveCopies(made);
                            servers.RaiseSettingsImported();
                        },
                    };
                }
                catch
                {
                    RemoveCopies(made);
                    throw;
                }
            },
        };
    }

    private List<StreamerBotSetting> Read(JsonObject? webSocket, JsonObject? http, JsonObject? udp, IReadOnlyList<WebMapping> folders,
        IReadOnlyList<Item> clients, IReadOnlyList<Item> custom, List<string> made)
    {
        const string start = $"Switch on the servers you need in {Page}, so overlays and tools made for Streamer.bot can use Cuebot. Close Streamer.bot first: two programs cannot use the same port.";
        List<StreamerBotSetting> all = [];
        if (webSocket is not null)
            all.Add(StreamerBotSetting.Of("the WebSocket server", Settings.WebSocket, s =>
            {
                if (ServerAddress(webSocket, s.Address) is { } address) s.Address = address;
                if (Port(webSocket) is { } port) s.Port = port;
                if (Endpoint(webSocket, s.Endpoint) is { } endpoint) s.Endpoint = endpoint;
                if (SbJson.Bool(webSocket, "enableAuth") is { } auth) s.AuthenticationEnabled = auth;
                if (SbJson.Bool(webSocket, "authEnforce") is { } enforce && SbJson.Bool(webSocket, "enableAuth") == true) s.EnforceAuthentication = enforce;
                if (!file.SecretsLocked && Password(webSocket) is { Length: > 0 } password) s.Password = password;
            }, s => s.Enabled = false, start, IsOn(webSocket) && !Settings.WebSocket.Enabled));
        if (http is not null)
            all.Add(StreamerBotSetting.Of("the HTTP server", Settings.Http, s =>
            {
                if (ServerAddress(http, s.Address) is { } address) s.Address = address;
                if (Port(http) is { } port) s.Port = port;
            }, s => s.Enabled = false, start, IsOn(http) && !Settings.Http.Enabled));
        if (udp is not null)
            all.Add(StreamerBotSetting.Of("the UDP server", Settings.Udp, s =>
            {
                if (Port(udp) is { } port) s.Port = port;
            }, s => s.Enabled = false, start, IsOn(udp) && !Settings.Udp.Enabled));
        all.AddRange(folders.Select(f => Folder(f, made)).OfType<StreamerBotSetting>());

        foreach (var item in clients)
        {
            void Take(CustomWebSocketClientDefinition c)
            {
                (c.Name, c.Url) = (item.Name, Url(item.From)!);
                if (SbJson.Bool(item.From, "reconnectOnDisconnect", "autoReconnect") is { } again) c.AutoReconnect = again;
                if (SbJson.Int(item.From, "retryInterval") is > 0 and var seconds) c.ReconnectSeconds = Math.Min(seconds, 3600);
            }
            const string connect = $"Connect the WebSocket clients you need in {Page}. They do not connect by themselves yet.";
            if (Settings.CustomClients.FirstOrDefault(c => c.Id == item.Id) is { } same) all.Add(StreamerBotSetting.Of("WebSocket clients", same, Take, c => c.AutoConnect = false, connect, IsOn(item.From) && !same.AutoConnect));
            else if (Settings.CustomClients.FirstOrDefault(c => Same(c.Name, item.Name)) is { } twin) all.Add(StreamerBotSetting.Of("WebSocket clients", twin, Take, c => c.AutoConnect = false, connect, IsOn(item.From) && !twin.AutoConnect));
            else
                all.Add(StreamerBotSetting.Change("WebSocket clients", clash: false, () =>
                {
                    var client = new CustomWebSocketClientDefinition { Id = item.Id };
                    Take(client);
                    Settings.CustomClients.Add(client);
                }, connect));
        }
        foreach (var item in custom)
        {
            void Take(CustomWebSocketServerDefinition s)
            {
                s.Name = item.Name;
                if (ServerAddress(item.From, s.Address) is { } address) s.Address = address;
                if (Port(item.From) is { } port) s.Port = port;
                if (Endpoint(item.From, s.Endpoint) is { } endpoint) s.Endpoint = endpoint;
            }
            const string begin = $"Start the extra WebSocket servers you need in {Page}. They do not start by themselves yet.";
            if ((Settings.CustomServers.FirstOrDefault(s => s.Id == item.Id) ?? Settings.CustomServers.FirstOrDefault(s => Same(s.Name, item.Name))) is { } same)
                all.Add(StreamerBotSetting.Of("extra WebSocket servers", same, Take, s => s.AutoStart = false, begin, IsOn(item.From) && !same.AutoStart));
            else
                all.Add(StreamerBotSetting.Change("extra WebSocket servers", clash: false, () =>
                {
                    var server = new CustomWebSocketServerDefinition { Id = item.Id };
                    Take(server);
                    Settings.CustomServers.Add(server);
                }, begin));
        }
        return all;
    }

    // ---- Lists -----------------------------------------------------------------------------------------------------

    private sealed record Item(Guid Id, string Name, JsonObject From);

    private static List<Item> Named(IReadOnlyList<JsonObject> list, string what, Func<JsonObject, string?> needs)
    {
        List<Item> items = [];
        foreach (var from in list.Where(i => needs(i) is not null))
        {
            var id = Guid.TryParse(SbJson.Str(from, "id"), out var known) && known != Guid.Empty ? known : Guid.NewGuid();
            var name = StreamerBotNames.NameOf(from) is { Length: > 0 } given ? given : $"{what} {items.Count + 1}";
            if (!items.Any(i => i.Id == id || Same(i.Name, name))) items.Add(new Item(id, name, from));
        }
        return items;
    }

    private static Item? Find(IEnumerable<Item> items, Guid id, string name) => items.FirstOrDefault(i => i.Id == id || Same(i.Name, name));

    // ---- Web folders -----------------------------------------------------------------------------------------------

    /// <param name="Folder">Where the files are now.</param>
    /// <param name="Copy">The files to copy; null when the folder is used where it is.</param>
    /// <param name="Name">What the copy is called: like the folder, because imported C# code finds its files by that name.</param>
    private sealed record WebMapping(string Path, string Folder, string Name, IReadOnlyList<string>? Copy);

    private static List<WebMapping> WebFolders(StreamerBotSource source, JsonObject? http, List<string> notes, List<string> toDo)
    {
        List<WebMapping> all = [];
        int outside = 0, own = 0, big = 0, missing = 0, leftOut = 0;
        foreach (var (key, value) in SbJson.Obj(http, "mapping", "mappings") ?? [])
        {
            if (SbJson.AsString(value)?.Trim() is not { Length: > 0 } text) continue;
            var path = NetworkPolicy.NormalizePath(key);
            if (StreamerBotFiles.Resolve(source.Root, text) is not { } folder) { if (source.Root is null) outside++; else missing++; }
            // Only what is copied out of a zip stays after the import.
            else if (source.IsZip && source.Root is not null && StreamerBotFiles.Below(source.Root, folder) is not null && !Directory.Exists(folder)) missing++;
            else if (StreamerBotFiles.IsOwn(source.Root, folder)) own++;
            else if (!Path.Exists(folder)) missing++;
            else if (StreamerBotFiles.Below(source.Root, folder) is null || File.Exists(folder)) all.Add(new WebMapping(path, folder, "", null));
            else if (StreamerBotFiles.HasLink(source.Root!, folder)) Stay();
            else
            {
                try
                {
                    var scan = StreamerBotFiles.List(folder);
                    if (scan.TooMuch) Stay();
                    else all.Add(new WebMapping(path, folder, StreamerBotFiles.Below(source.Root, folder)!, scan.Files));
                    leftOut += scan.LeftOut;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { missing++; }
            }

            void Stay()
            {
                big++;
                all.Add(new WebMapping(path, folder!, "", null));
            }
        }
        if (leftOut > 0) notes.Add($"Left out of your web folders: {Count(leftOut, "file or folder", "files and folders")}. Cuebot does not copy databases, logins, programs, logs, hidden files or links.");
        if (outside > 0) toDo.Add($"Add {Count(outside, "web folder", "web folders")} of Streamer.bot's HTTP server yourself in {Page}: this zip does not have those files, or too many of them.");
        if (own > 0) toDo.Add($"{Count(own, "web address shows", "web addresses show")} Streamer.bot's own folder, with its data and logins. That is not brought over. Put the pages in a folder of their own and add it in {Page}.");
        if (missing > 0) toDo.Add($"{Count(missing, "web folder", "web folders")} of Streamer.bot's HTTP server cannot be found or read. Add what you still need in {Page}.");
        if (big > 0) toDo.Add($"{Count(big, "web folder is", "web folders are")} too big to copy or a link, so Cuebot uses the files in the Streamer.bot folder. Do not delete that folder.");
        return all;
    }

    private StreamerBotSetting? Folder(WebMapping web, List<string> made)
    {
        const string name = "web folders";
        var now = Settings.Http.Mappings.FirstOrDefault(m => Same(NetworkPolicy.NormalizePath(m.Path), web.Path));
        if (now is not null && now.Folder.Trim().Length > 0)
        {
            var there = Path.GetFullPath(now.Folder.Trim());
            if (Same(there, web.Folder) && web.Copy is null || web.Copy is { } files && IsCopy(there) && StreamerBotFiles.Same(web.Folder, there, files)) return null;
        }
        return StreamerBotSetting.Change(name, clash: now is { Folder.Length: > 0 }, () =>
        {
            var folder = web.Folder;
            if (web.Copy is { } copy)
            {
                folder = StreamerBotFiles.FreeName(paths.GetSharedDirectory(WebFolder), web.Name);
                made.Add(folder);
                Directory.CreateDirectory(folder);
                StreamerBotFiles.Copy(web.Folder, folder, copy, CancellationToken.None);
            }
            if (now is null) Settings.Http.Mappings.Add(now = new HttpMapping { Path = web.Path });
            now.Folder = folder;
        });
    }

    private bool IsCopy(string folder) => StreamerBotFiles.Below(Path.Combine(paths.Shared, WebFolder), folder) is { Length: > 0 };

    private static void RemoveCopies(List<string> made)
    {
        foreach (var folder in made.Where(Directory.Exists)) Directory.Delete(folder, recursive: true);
        made.Clear();
    }

    // ---- Fields ----------------------------------------------------------------------------------------------------

    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
    private static bool IsOn(JsonObject? settings) => SbJson.Bool(settings, "autoStart", "autoConnect") == true;
    private static string Password(JsonObject? settings) => SbJson.Str(settings, "authPassword") ?? "";
    private static bool IsUsable(string address) => IsThisComputer(address) || address is "*" or "+" || IPAddress.TryParse(address, out _);
    private static string? ServerAddress(JsonObject from, string current) => Address(from, current, "address") is { } address && IsUsable(address) ? address : null;

    private static string? Endpoint(JsonObject from, string current) =>
        SbJson.Str(from, "endpoint") is { } endpoint && NetworkPolicy.NormalizePath(endpoint) is var path && path != NetworkPolicy.NormalizePath(current) ? path : null;

    /// <summary>A client's address; Streamer.bot also takes one without "ws://".</summary>
    private static string? Url(JsonObject from)
    {
        if (SbJson.Str(from, "endpoint", "url", "address")?.Trim() is not { Length: > 0 } text) return null;
        if (!text.Contains("://", StringComparison.Ordinal)) text = "ws://" + text;
        return Uri.TryCreate(text, UriKind.Absolute, out var uri) && uri.Scheme is "ws" or "wss" && uri.Host.Length > 0 ? text : null;
    }
}
