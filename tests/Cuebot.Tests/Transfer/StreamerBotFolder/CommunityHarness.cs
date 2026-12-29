using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Quotes;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Cuebot.Core.Actions;
using Cuebot.Tests.Users.YouTube;

namespace Cuebot.Tests.Transfer.StreamerBotFolder;

/// <summary>The stores on disk, the parts over them and made-up Streamer.bot data. Now is 2026-03-01.</summary>
internal sealed class CommunityHarness : IDisposable
{
    public CommunityHarness()
    {
        Globals = new GlobalVariables(H.Paths, H.Log);
        Commands = new CommandStore(H.Paths, H.Log);
        Quotes = new QuoteStore(H.Paths, H.Log, H.Bus, H.Clock);
        H.Bus.Subscribe(Events.Add);
        H.Variables.Changed += _ => VariableTriggers++;
        Globals.VariableChanged += c => VariableTriggers += c.Quiet ? 0 : 1;
        H.Users.UserSeen += _ => VariableTriggers++;
        Viewers = new SbViewers(H.Users, H.Keeper, H.Clock) { WasErased = (platform, id) => Erased.Contains(platform + ":" + id) };
    }

    public KeeperHarness H { get; } = new();
    public GlobalVariables Globals { get; }
    public CommandStore Commands { get; }
    public QuoteStore Quotes { get; }
    public SbViewers Viewers { get; }
    public HashSet<string> Erased { get; } = [];
    public List<BotEvent> Events { get; } = [];
    public int VariableTriggers { get; private set; }

    public GlobalVariablesPart GlobalsPart => new(Globals);
    public ViewersPart ViewersPart => new(Viewers, H.Users);
    public ViewerVariablesPart VariablesPart => new(Viewers, H.Variables, H.Points);
    public GroupsPart GroupsPart => new(Viewers, H.Groups);
    public CommandCountersPart CountersPart => new(Viewers, Commands);
    public QuotesPart QuotesPart => new(Viewers, Quotes);

    public static StreamerBotSource Source(object? users = null, SbRow[]? globals = null, SbRow[]? userGlobals = null, object? quotes = null, object? commands = null, SbRow[]? usage = null)
    {
        var json = new Dictionary<string, JsonObject>();
        if (users is not null) json[StreamerBotSource.Users] = Node(users);
        if (quotes is not null) json[StreamerBotSource.Quotes] = Node(quotes);
        if (commands is not null) json[StreamerBotSource.Commands] = Node(commands);
        return StreamerBotSource.Of(json, new Dictionary<(string, string), IReadOnlyList<SbRow>>
        {
            [(StreamerBotSource.GlobalsDb, "globals")] = globals ?? [], [(StreamerBotSource.GlobalsDb, "user_globals")] = userGlobals ?? [],
            [(StreamerBotSource.CommandsDb, "commandUsage")] = usage ?? [],
        });

        static JsonObject Node(object value) => (JsonObject)JsonSerializer.SerializeToNode(value)!;
    }

    public static object User(string platform, string id, string name, string lastActive, string? firstMessage = null, int role = 1, bool subscribed = false, bool exempt = false) =>
        new { id, name = name.ToLowerInvariant(), display = name, role, subscribed, type = platform, present = false, previousActive = lastActive, lastActive, exempt, firstMessage };

    public static SbRow Row(params (string Field, object? Value)[] fields) => new(fields.Select(f => KeyValuePair.Create(f.Field, f.Value)));

    public static SbRow Global(string name, object? value, string written = "2026-02-01") => Row(("_id", name), ("value", value), ("lastWrite", Day(written)));

    public static SbRow UserGlobal(string platform, string id, string name, object? value, string written = "2026-02-01") =>
        Row(("_id", platform + id + name), ("platform", platform), ("userId", id), ("name", name), ("value", value), ("lastWrite", Day(written)));

    public static SbRow Use(Guid command, string platform, string id, string at = "2026-02-20") =>
        Row(("commandId", command.ToString()), ("platform", platform), ("userId", id), ("source", 1L), ("usedAt", Day(at)));

    public static DateTimeOffset Day(string text) => DateTimeOffset.Parse(text + "T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture);

    public static Task<StreamerBotPartDone> Write(StreamerBotPartPlan? plan, bool replace = false, Dictionary<Guid, Guid>? ids = null) =>
        plan!.Write(new StreamerBotWrite { Replace = replace, Ids = ids ?? [], Actions = [] });

    /// <summary>What is on the disk, to compare before and after.</summary>
    public string File(string name) => System.IO.File.Exists(H.PathOf(name)) ? System.IO.File.ReadAllText(H.PathOf(name)) : "";

    public void Dispose()
    {
        Globals.Dispose();
        Commands.Dispose();
        Quotes.Dispose();
        H.Dispose();
    }
}
