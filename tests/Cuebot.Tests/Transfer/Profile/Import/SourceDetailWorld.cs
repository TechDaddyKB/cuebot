using System.Text.Json.Nodes;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>What the import did with one detail: "moved", "told" also when the item stays off because of it, "behind" with an item that stays behind for a stated reason, "silent" when nobody hears of it, or "both" when it moved and the report says it did not.</summary>
internal sealed record SourceDetailResult(SourceDetailCase Case, string Verdict, string Said);

/// <summary>A profile to put items in that differ in one detail. No detail that the streamer had set may get lost without a word.</summary>
internal sealed class SourceDetailWorld : IAsyncDisposable
{
    public const string Stars = "c0000000-0000-4000-8000-000000000002";

    private sealed class Links : IImportLinks
    {
        public string? Currency(SourceCurrency currency) => currency.Name;
        public (string Currency, string Rank)? Rank(SourceCurrency system, string rank) => (system.Name, rank);
    }

    private sealed class Audio : IImportAudio
    {
        public IReadOnlyList<(string Id, string Name)> Devices() => [("speakers-1", "Test speakers")];
        public void AddVoice(ProfileImportDraft item, string name, ImportedVoice voice) { }
    }

    public SourceDetailWorld()
    {
        var file = Path.Combine(World.Host.Folder, "zebra.wav");
        File.WriteAllText(file, "");
        var json = World.Source.Json;
        json["DefaultStreamingSoftware"] = 1;
        json["Currency"]![Coins]!["Ranks"] = Ranks();
        json["Currency"]![Stars] = new JsonObject { ["ID"] = Stars, ["Name"] = "Stars", ["SpecialIdentifier"] = "stars", ["ResetInterval"] = 0, ["Ranks"] = Ranks() };
        json["CooldownGroupAmounts"] = new JsonObject { ["Together"] = 5, ["Apart"] = 9 };
        json["OverlayEndpointsV3"] = new JsonArray([.. Enumerable.Range(1, 40).Select(n => new JsonObject { ["ID"] = Page(n), ["Name"] = "Page " + n })]);
        var target = World.AddChat("Target", "target", [ImportWorld.Say("hi")]);
        Ids = new()
        {
            ["CommandID"] = target, ["DefaultOutcomeCommand"] = target, ["CurrencyID"] = Stars, ["RankSystemID"] = Stars, ["InventoryID"] = Bag, ["ItemID"] = Apple, ["StreamPassID"] = Pass,
            ["UserID"] = World.Source.AddViewer("77", "ada"), ["FilePath"] = file,
        };

        static JsonArray Ranks() => new(new JsonObject { ["Name"] = "Low", ["Amount"] = 10 }, new JsonObject { ["Name"] = "zebra", ["Amount"] = 20 });
    }

    public ImportWorld World { get; } = new(s => s.AddSingleton<IImportAudio>(new Audio()).AddSingleton<IImportLinks, Links>());

    /// <summary>What an id may point at, by the end of the field's name.</summary>
    public Dictionary<string, string> Ids { get; }

    public static string Page(int number) => $"a0000000-0000-4000-8000-{number:D12}";

    public ValueTask DisposeAsync() => World.DisposeAsync();

    /// <summary>The actions of Cuebot by name.</summary>
    public Func<string, object?> Actions()
    {
        var actions = World.Host.Profile.Snapshot.Actions.ToDictionary(a => a.Name);
        return name => actions.GetValueOrDefault(name);
    }

    private static bool IsHeld(ProfileImportItem item) => item is { Placeholders.Count: > 0 } or { Status: ProfileImportStatus.Skipped, Why.Length: > 0 };

    /// <summary>Imports each item without and with its detail and looks at what became of the detail.</summary>
    /// <param name="add">Puts an item with a name into the profile.</param>
    /// <param name="look">After the import: finds what Cuebot has under a name.</param>
    public async Task<List<SourceDetailResult>> RunAsync(IEnumerable<SourceDetailCase> all, Action<string, JsonObject> add, Func<Func<string, object?>> look)
    {
        var cases = all.Select(c => (Case: c, Before: c.Before.ToJsonString())).ToList();
        var bases = new Dictionary<string, string>();
        foreach (var (made, before) in cases)
            if (bases.TryAdd(before, $"zqb{bases.Count}q")) add($"zqb{bases.Count - 1}q", made.Before.DeepClone().AsObject());
        // The reason of an item that stays behind stands for all of it.
        var held = (await World.ImportAsync()).Plan.Items.Where(IsHeld).ToDictionary(i => i.Name, i => i.Placeholders.Concat(i.Reasons.Select(r => r.Text)).Append(i.Why).Any(t => t.Length > 0) ? "behind" : "silent");
        var results = cases.Where(c => held.ContainsKey(bases[c.Before])).Select(c => new SourceDetailResult(c.Case, held[bases[c.Before]], "")).ToList();
        cases.RemoveAll(c => held.ContainsKey(bases[c.Before]));
        for (var i = 0; i < cases.Count; i++) add($"zqc{i}q", cases[i].Case.After.DeepClone().AsObject());

        var items = (await World.ImportAsync()).Plan.Items.Where(i => i.Name.StartsWith("zq", StringComparison.Ordinal)).ToDictionary(i => i.Name);
        var known = World.Host.Profile.Snapshot.Actions.Select(a => (a.Id, a.Name)).Concat(World.Host.Commands.Snapshot.Select(c => (c.Id, c.Name)))
            .Where(i => !i.Name.StartsWith("zq", StringComparison.Ordinal)).ToDictionary(i => i.Id, i => i.Name);
        var show = look();
        for (var i = 0; i < cases.Count; i++)
        {
            var (before, after) = (bases[cases[i].Before], $"zqc{i}q");
            var moved = SourceDetailBench.Show(show(before), before, known) != SourceDetailBench.Show(show(after), after, known);
            var (was, says) = (SourceDetailBench.Told(items[before], before), SourceDetailBench.Told(items[after], after));
            var named = SourceDetailBench.Left(says).Intersect(cases[i].Case.Labels).Any();
            // A rule that lets nobody through and the mark of a text that was taken out are changes too, and no proof that the detail came over.
            var stopped = items[after].KeptOff.Count > items[before].KeptOff.Count
                || SourceDetailBench.CountTaken(show(after)) > SourceDetailBench.CountTaken(show(before));
            var verdict = IsHeld(items[after]) || stopped ? "told" : moved ? named ? "both" : "moved" : named || !was.SetEquals(says) ? "told" : "silent";
            results.Add(new(cases[i].Case, verdict, string.Join(' ', says.Except(was))));
        }
        return results;
    }
}
