using System.Text.Json.Nodes;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Core.Subathon;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Feeds every detail of every kind of item to the import. In more than one class, so that they run side by side.</summary>
public abstract class SourceDetailRun
{
    /// <summary>An import takes longer the more it brings over, so a long list goes through several profiles side by side.</summary>
    /// <param name="part">Runs the part with this number of so many.</param>
    private protected static async Task<List<SourceDetailResult>> InPartsAsync(Func<SourceDetailWorld, Func<int, bool>, Task<List<SourceDetailResult>>> part)
    {
        const int parts = 4;
        var all = await Task.WhenAll(Enumerable.Range(0, parts).Select(n => Task.Run(async () =>
        {
            await using var world = new SourceDetailWorld();
            return await part(world, i => i % parts == n);
        })));
        return [.. all.SelectMany(r => r)];
    }

    /// <summary>Compares what became of each detail with what TestData/source-details.txt says about it.</summary>
    /// <summary>Types that are in items of several kinds. What one kind cannot use may move with another.</summary>
    private protected static readonly string[] Shared = ["RoleRequirementModel", "DurationSpan", "ResetTracker", "CommandModelBase", "ChatCommandModel", "OverlayItemV3ModelBase", "OverlayOutputV3Model", "OverlaySoundV3Model"];

    private protected static void Check(IReadOnlyCollection<SourceDetailResult> results)
    {
        Assert.NotEmpty(results);
        var wrong = new List<string>();
        foreach (var row in results.GroupBy(r => r.Case.Row))
        {
            var known = SourceDetailRow.All[row.Key];
            // The list gives a reason when a value may change nothing that Cuebot has or says.
            if (known.Why.Length == 0) wrong.AddRange(row.Where(r => r.Verdict == "silent").Select(r => $"Nothing is said about {r.Case.Name}."));
            wrong.AddRange(row.Where(r => r.Verdict == "both").Select(r => $"It moved, and the report says it did not: {r.Case.Name}. {r.Said}"));
            var became = row.Any(r => r.Verdict is "moved" or "both") ? "moved" : row.All(r => r.Verdict == "behind") ? "behind" : "told";
            if (became != known.Decision && !(became != "moved" && Shared.Contains(known.Type))) wrong.Add($"{row.Key} is \"{known.Decision}\" in the list and was {became}.");
        }
        Assert.True(wrong.Count == 0, $"{wrong.Count} details:\n" + string.Join('\n', wrong.Take(40)));
    }
}

public sealed partial class SourceDetailTests : SourceDetailRun
{
    [System.Text.RegularExpressions.GeneratedRegex("[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}")]
    private static partial System.Text.RegularExpressions.Regex Ids();

    private Func<string, object?> Commands(SourceDetailWorld w)
    {
        var (actions, commands) = (w.Actions(), w.World.Host.Commands.Snapshot.ToLookup(c => c.Name));
        var timers = w.World.Host.Profile.Snapshot.TimerGroups.SelectMany(g => g.Members.Select(m => (g.Name, g.IntervalSeconds, m))).ToLookup(m => m.m.ActionId);
        return name => (actions(name), commands[name].ToArray(), actions(name) is Core.Actions.ActionDefinition a ? timers[a.Id].Select(m => m.m).ToArray() : null) is var all ? new { all.Item1, all.Item2, all.Item3 } : null;
    }

    [Fact]
    public async Task Every_detail_of_a_rule()
    {
        await using var w = new SourceDetailWorld();
        var cases = new List<SourceDetailCase>();
        void Add(string type, JsonObject fields)
        {
            fields["$type"] = type;
            cases.AddRange(SourceDetailBench.Vary(type, fields, w.Ids).Select(c => c with { Name = $"{type} {c.Name}" }));
        }
        Add("RoleRequirementModel", new() { ["UserRole"] = 600, ["StreamingPlatform"] = 99999 });
        Add("RoleRequirementModel", new() { ["UserRoleList"] = new JsonArray(600), ["StreamingPlatform"] = 99999 });
        Add("CooldownRequirementModel", new() { ["Type"] = 0, ["IndividualAmount"] = 5 });
        Add("CooldownRequirementModel", new() { ["Type"] = 2, ["GroupName"] = "Together" });
        Add("CurrencyRequirementModel", new() { ["CurrencyID"] = Coins, ["RequirementType"] = 0, ["MinAmount"] = 5 });
        Add("CurrencyRequirementModel", new() { ["CurrencyID"] = Coins, ["RequirementType"] = 2, ["MinAmount"] = 5, ["MaxAmount"] = 50 });
        Add("RankRequirementModel", new() { ["RankSystemID"] = Coins, ["RankName"] = "Low", ["MatchType"] = 0 });
        Add("ArgumentsRequirementModel", new() { ["Items"] = new JsonArray(new JsonObject { ["Name"] = "who", ["Type"] = 0 }) });
        Add("ThresholdRequirementModel", new() { ["Amount"] = 3, ["TimeSpan"] = 30 });
        Add("InventoryRequirementModel", new() { ["InventoryID"] = Bag, ["ItemID"] = Apple, ["Amount"] = 2 });
        Add("SettingsRequirementModel", []);
        Check(await w.RunAsync(cases, (name, rule) => w.World.AddChat(name, name, [ImportWorld.Say("hi")], [rule]), () => Commands(w)));
    }

    [Fact]
    public async Task Every_detail_of_a_command()
    {
        await using var w = new SourceDetailWorld();
        var cases = new List<SourceDetailCase>();
        foreach (var kind in SourceSchema.Choices(SourceSchema.CommandTypes).Select(c => c.Name + "CommandModel").Where(k => SourceSchema.Find(k) is { } type && !type.Is("GameCommandModelBase")))
        {
            var fields = new JsonObject { ["$type"] = kind, ["IsEnabled"] = true, ["Actions"] = new JsonArray(ImportWorld.Say("hi")), ["Triggers"] = new JsonArray("go"), ["IncludeExclamation"] = true, ["EventType"] = 1,
                ["StartingAmount"] = 1, ["EndingAmount"] = 100, ["Requirements"] = new JsonObject { ["Requirements"] = new JsonArray() } };
            foreach (var strange in fields.Select(f => f.Key).Where(f => f[0] != '$' && !SourceSchema.Find(kind)!.Fields.ContainsKey(f)).ToArray()) fields.Remove(strange);
            cases.AddRange(SourceDetailBench.Vary(kind, fields, w.Ids, f => f is "EventType" or "GameType").Select(c => c with { Name = $"{kind} {c.Name}" }));
        }
        Check(await w.RunAsync(cases, (name, command) =>
        {
            var kind = (string)command["$type"]!;
            command["Name"] = name;
            if (command["Triggers"] is JsonArray { Count: 1 } one) one[0] = name;
            var number = kind == "EventCommandModel" ? 2 : SourceSchema.Named(SourceSchema.CommandTypes, kind.Replace("CommandModel", ""))?.Number ?? 0;
            w.World.Source.AddCommand(kind, number, command, command["Actions"]?.DeepClone().AsArray());
        }, () => Commands(w)));
    }

    [Fact]
    public async Task Every_detail_of_a_game()
    {
        await using var w = new SourceDetailWorld();
        var cases = new List<SourceDetailCase>();
        foreach (var game in SourceSchema.Choices("GameCommandTypeEnum"))
        {
            var kind = game.Name + "GameCommandModel";
            if (SourceSchema.Find(kind) is null) continue;
            var fields = ImportGameTests.Fields((int)game.Number);
            (fields["$type"], fields["IsEnabled"]) = (kind, true);
            cases.AddRange(SourceDetailBench.Vary(kind, fields, w.Ids, f => f is "GameType" or "Requirements").Select(c => c with { Name = $"{kind} {c.Name}" }));
        }
        Check(await w.RunAsync(cases, (name, command) =>
        {
            command["Name"] = name;
            if (command["Triggers"] is JsonArray { Count: 1 } one) one[0] = name;
            w.World.Source.AddCommand((string)command["$type"]!, 5, command, command["Actions"]?.DeepClone().AsArray());
        }, () =>
        {
            var games = w.World.Host.Profile.Snapshot.ChatGames.ToDictionary(g => g.Name);
            var actions = w.World.Host.Profile.Snapshot.Actions.ToDictionary(a => a.Id);
            return name => games.GetValueOrDefault(name) is { } game
                ? new { game, Runs = Ids().Matches(System.Text.Json.JsonSerializer.Serialize(game)).Select(m => actions.GetValueOrDefault(Guid.Parse(m.Value))).ToArray() } : null;
        }));
    }

    [Fact]
    public async Task Every_detail_of_a_currency()
    {
        await using var w = new SourceDetailWorld();
        var id = 0;
        var item = new JsonObject { ["SpecialIdentifier"] = "points", ["AcquireAmount"] = 5, ["AcquireInterval"] = 10, ["MaxAmount"] = int.MaxValue, ["ResetInterval"] = 0, ["Ranks"] = new JsonArray(new JsonObject { ["Name"] = "Low", ["Amount"] = 10 }) };
        Check(await w.RunAsync([.. SourceDetailBench.Vary("CurrencyModel", item, w.Ids)], (name, currency) =>
        {
            (currency["ID"], currency["Name"]) = ($"c0000000-0000-4000-8000-{++id + 100:D12}", name);
            w.World.Source.Json["Currency"]![(string)currency["ID"]!] = currency;
        }, () =>
        {
            var all = w.World.Host.Points.Currencies.ToDictionary(c => c.Name);
            foreach (var currency in all.Values) currency.VariableName = "";
            return all.GetValueOrDefault;
        }));
    }

    [Fact]
    public async Task Every_detail_of_an_overlay_page()
    {
        await using var w = new SourceDetailWorld();
        var pages = w.World.Source.Json["OverlayEndpointsV3"]!.AsArray();
        Check(await w.RunAsync([.. SourceDetailBench.Vary("OverlayEndpointV3Model", [], w.Ids)], (name, page) =>
        {
            (page["ID"], page["Name"]) = ($"a0000000-0000-4000-8000-{pages.Count + 1:D12}", name);
            pages.Add(page);
        }, () =>
        {
            var all = w.World.Host.Get<OverlayStore>().All().ToDictionary(o => o.Name);
            return name => new { Layers = all[name].Layers.Select(l => new { l, Code = l.ElementId is { } id ? w.World.Host.Get<WidgetCodeStore>().Read(id) : null }) };
        }));
    }
}
