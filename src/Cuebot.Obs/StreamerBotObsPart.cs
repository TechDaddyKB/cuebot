using System.Text.Json.Nodes;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.StreamerBot;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Cuebot.Obs.Streamlabs;

namespace Cuebot.Obs;

/// <summary>
/// The OBS connections of a Streamer.bot folder. Its default one becomes Cuebot's default, the others are matched by name, so imported
/// steps find them (<see cref="StreamerBotNames"/>). None of them connects by itself because of the import.
/// </summary>
public sealed class StreamerBotObsPart(ObsService obs, JsonFile<ObsSettings> file) : IStreamerBotPart
{
    private const string Where = "\"OBS & Stream Apps\"";

    public string Id => "obs";
    public int Order => 70;

    private sealed record Found(string Name, JsonObject From, ObsConnection? Into, StreamerBotSetting? Setting);

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var connections = StreamerBotNames.ObsConnections(source);
        if (connections.Count == 0) return null;
        List<string> notes = [];
        var unnamed = connections.Count(c => c != StreamerBotNames.DefaultOf(connections) && StreamerBotNames.NameOf(c).Length == 0);
        if (unnamed > 0) notes.Add($"{StreamerBotSettingsImport.Count(unnamed, "OBS connection has", "OBS connections have")} no name and stay out: steps in Cuebot find a connection by its name.");
        var twins = connections.Count - unnamed - Read(connections).Count;
        if (twins > 0) notes.Add($"{StreamerBotSettingsImport.Count(twins, "OBS connection has", "OBS connections have")} the same name as another one and stay out.");
        if (connections.Count > 1 && StreamerBotNames.DefaultOf(connections) != connections[0] || obs.Connections.Count > 1 && !obs.Connections.Skip(1).Select(c => c.Name)
                .SequenceEqual(Read(connections).Skip(1).Select(f => f.Name), StringComparer.OrdinalIgnoreCase))
            notes.Add("C# code that picks an OBS connection by its number may get another one: in Cuebot 0 is the default and the others follow in the order of the list.");
        var old = connections.Count(c => SbJson.Int(c, "obsVersion") == 0 || SbJson.Int(c, "port") == 4444);
        if (old > 0) notes.Add("An OBS connection is made for the old plugin of OBS 27 and older. Cuebot needs the WebSocket server that is in OBS 28 and newer (port 4455), so check its port.");
        if (file.SecretsLocked && connections.Any(c => Password(c).Length > 0)) notes.Add("The OBS password stays out: Cuebot cannot save passwords right now.");

        var found = Read(connections);
        var clashes = found.Count(f => f.Setting?.Clash == true);
        return new StreamerBotPartPlan
        {
            Title = "OBS connections",
            Text = $"{StreamerBotSettingsImport.Count(found.Count, "connection", "connections")} with address, port and password. The password is stored protected.",
            Clashes = clashes, Notes = notes,
            Write = write => WriteAsync(connections, write),
        };
    }

    // Fresh every time: the user can edit a connection while the preview is open.
    private List<Found> Read(IReadOnlyList<JsonObject> connections)
    {
        var first = StreamerBotNames.DefaultOf(connections);
        List<Found> found = [];
        // A default nobody set up yet also takes the name, unless another connection has it.
        var name = StreamerBotNames.NameOf(first!);
        var rename = name.Length > 0 && IsUntouched(obs.Default.Settings) && !obs.Connections.Skip(1).Any(c => Same(c.Name, name));
        found.Add(new Found(rename ? name : obs.Default.Name, first!, obs.Default, StreamerBotSetting.Of("the default connection", obs.Default.Settings, s =>
        {
            Take(first!, s);
            if (rename) s.Name = name;
        }, Stop)));
        foreach (var from in connections.Where(c => c != first))
        {
            var other = StreamerBotNames.NameOf(from);
            if (other.Length == 0 || found.Any(f => Same(f.Name, other))) continue;
            var into = obs.Connections.Skip(1).FirstOrDefault(c => Same(c.Name, other));
            found.Add(new Found(other, from, into, into is null ? null : StreamerBotSetting.Of("a connection", into.Settings, s => Take(from, s), Stop)));
        }
        return found;
    }

    private void Take(JsonObject from, ObsConnectionSettings to)
    {
        if (StreamerBotSettingsImport.Address(from, to.Host, "host", "address") is { } host) to.Host = host;
        if (StreamerBotSettingsImport.Port(from) is { } port) to.Port = port;
        if (!file.SecretsLocked && Password(from) is { Length: > 0 } password) to.Password = password;
    }

    private static string Password(JsonObject from) => SbJson.Str(from, "password") ?? "";
    private static void Stop(ObsConnectionSettings settings) => settings.AutoConnect = false;
    private static bool Same(string a, string b) => a.Equals(b, StringComparison.OrdinalIgnoreCase);
    private static bool IsUntouched(ObsConnectionSettings s) => new ObsConnectionSettings() is var fresh && s.Name == fresh.Name && s.Host == fresh.Host && s.Port == fresh.Port && s.Password.Length == 0 && !s.AutoConnect;

    private async Task<StreamerBotPartDone> WriteAsync(IReadOnlyList<JsonObject> connections, StreamerBotWrite write)
    {
        var found = Read(connections);
        var added = found.Where(f => f.Into is null).ToList();
        var changed = found.Where(f => f.Setting is { Differs: true } s && (write.Replace || !s.Clash)).ToList();
        var kept = found.Count(f => f.Setting is { Differs: true }) - changed.Count;

        List<ObsConnection> made = [];
        Func<Task> undo;
        try
        {
            undo = StreamerBotSettingsImport.Save(file, () =>
            {
                foreach (var f in changed) f.Setting!.Write();
                foreach (var f in added)
                {
                    var connection = obs.AddConnection(f.Name);
                    made.Add(connection);
                    Take(f.From, connection.Settings);
                }
            });
        }
        catch
        {
            await RemoveAsync().ConfigureAwait(false);
            throw;
        }

        List<string> lines = [];
        var written = added.Count + changed.Count;
        if (written > 0) lines.Add($"{StreamerBotSettingsImport.Count(written, "OBS connection", "OBS connections")} brought over.");
        if (kept > 0) lines.Add($"{StreamerBotSettingsImport.Count(kept, "OBS connection", "OBS connections")} kept as they are in Cuebot.");
        if (lines.Count == 0) lines.Add("OBS connections: Cuebot has the same ones already.");
        return new StreamerBotPartDone(lines, async () =>
        {
            await RemoveAsync().ConfigureAwait(false);
            await undo().ConfigureAwait(false);
        }, written == 0 && (SbJson.Bool(found[0].From, "autoConnect") != true || obs.Default.Settings.AutoConnect) ? null : [$"Connect OBS in {Where} and switch on connecting by itself there. OBS can stay connected to Streamer.bot at the same time."]);

        async Task RemoveAsync()
        {
            foreach (var connection in made) await obs.RemoveConnectionAsync(connection).ConfigureAwait(false);
        }
    }
}

/// <summary>Streamlabs Desktop's address and token. Cuebot has one such connection.</summary>
public sealed class StreamerBotStreamlabsPart(JsonFile<StreamlabsSettings> file) : IStreamerBotPart
{
    public string Id => "streamlabs-desktop";
    public int Order => 71;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var connections = StreamerBotNames.StreamlabsConnections(source);
        if (StreamerBotNames.DefaultOf(connections) is not { } from) return null;
        List<string> notes = [];
        if (connections.Count > 1) notes.Add("Only the first Streamlabs Desktop connection comes over, because Cuebot has one.");
        if (file.SecretsLocked) notes.Add("The Streamlabs Desktop token stays out: Cuebot cannot save passwords right now.");
        return StreamerBotSettingsImport.Plan("Streamlabs Desktop", file, () =>
        [
            StreamerBotSetting.Of("the connection", file.Value, s =>
            {
                if (StreamerBotSettingsImport.Address(from, s.Host, "host", "address") is { } host) s.Host = host;
                if (StreamerBotSettingsImport.Port(from) is { } port) s.Port = port;
                if (!file.SecretsLocked && SbJson.Str(from, "token", "apiToken") is { Length: > 0 } token) s.Token = token;
            }, s => s.AutoConnect = false, "Connect Streamlabs Desktop in \"OBS & Stream Apps\".", SbJson.Bool(from, "autoConnect") == true && !file.Value.AutoConnect),
        ], notes);
    }
}
