using System.Globalization;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>What the report says about an event or a step is what the import does with it, for the whole list.</summary>
public sealed class ImportCatalogTests
{
    internal sealed class Links : IImportLinks
    {
        public string? Currency(SourceCurrency currency) => "Stars";
    }

    internal sealed class Audio : IImportAudio
    {
        public IReadOnlyList<(string Id, string Name)> Devices() => [];
        public void AddVoice(ProfileImportDraft item, string name, ImportedVoice voice) { }
    }

    private static void Agrees(ProfileImportPlan plan, string name, ActionDefinition action)
    {
        var item = plan.Items.Single(i => i.Name == name);
        var report = plan.Report.Items.Single(i => i.Name == name);
        var held = item.Placeholders.Count + item.KeptOff.Count > 0;
        // Never "works" for something that comes over as a note, and never "needs you" without a reason the import has too.
        Assert.True(!held || report.Outcome >= MoveOutcome.NeedsYou, $"{name}: the report says {report.Outcome}, the import {string.Join(" ", item.Placeholders.Concat(item.KeptOff))}");
        Assert.True(held || report.Outcome <= MoveOutcome.NeedsYou, $"{name}: the report says {report.Outcome}, but the import brought it over. {string.Join(" | ", report.Reasons.Select(r => r.Text))}");
        Assert.True(!StepApproval.Pending(action).Any() || report.Outcome >= MoveOutcome.NeedsYou, $"{name}: has to be approved, and the report does not say so");
        Assert.Equal(report.Outcome, item.Outcome);
        if (item.Placeholders.Count == 0) return;
        if (name is "10:TextToSpeech/6 EdgeTTS" or "10:TextToSpeech/7 GoogleCloudTTS") return; // the same question in other words
        var told = report.Reasons.Select(r => r.Text).ToArray();
        Assert.True(item.Placeholders.All(p => told.Any(p.Contains)), $"{name}: \"{string.Join(" ", item.Placeholders)}\" is not in the report: {string.Join(" ", told)}");
    }

    /// <summary>One step for every row of the list that can be brought over, with settings that make sense.</summary>
    internal static async Task<List<(ProfileDestinationEntry Row, JsonObject Step)>> StepsAsync(ImportWorld w)
    {
        var kinds = w.Host.Get<IEnumerable<ISourceStepTranslator>>().SelectMany(t => t.Kinds).ToHashSet();
        var sound = Path.Combine(w.Host.Folder, "a.wav");
        await File.WriteAllTextAsync(sound, "");
        var other = w.AddChat("Other", "other", [ImportWorld.Say("hi")], [ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 0, ["IndividualAmount"] = 5 })],
            fields: new() { ["GroupName"] = "Fun" });
        var steps = new List<(ProfileDestinationEntry, JsonObject)>();
        foreach (var row in ProfileDestinationCatalog.Default.ByArea[DestinationArea.Action])
        {
            var (type, mode) = (int.Parse(row.Key.Split(':')[0], CultureInfo.InvariantCulture), row.Key[(row.Key.IndexOf('/') + 1)..]);
            var kind = row.Key[(row.Key.IndexOf(':') + 1)..row.Key.IndexOf('/')] + "ActionModel";
            if (!kinds.Contains(kind)) continue;
            var fields = new JsonObject
            {
                ["ChatText"] = "hi", ["Amount"] = "1", ["FilePath"] = sound, ["TransferText"] = "word", ["LineIndex"] = "1", ["SearchText"] = "x", ["Text"] = "hi",
                ["Url"] = "https://example.invalid/", ["Script"] = "x", ["TimeoutAmount"] = "10", ["CommandID"] = other, ["CommandGroupName"] = "Fun", ["Arguments"] = "5",
                ["CounterName"] = "wins", ["SpecialIdentifierName"] = "word", ["ReplacementText"] = "x", ["UsernameOrID"] = "x", ["Platform"] = 2, ["VirtualKey"] = 65,
                ["Clauses"] = new JsonArray(new JsonObject { ["ComparisionType"] = 0, ["Value1"] = "a", ["Value2"] = "a" }), ["Operator"] = 0,
                ["IsWhisper"] = mode == "whisper", ["SendAsStreamer"] = mode == "message as streamer",
            };
            if (int.TryParse(mode.Split(' ')[0], CultureInfo.InvariantCulture, out var number)) fields[type switch { 10 => "ProviderType", 11 => "ResponseType", _ => "ActionType" }] = number;
            if (mode.StartsWith("target:", StringComparison.Ordinal)) (fields["StreamingSoftwareType"], fields["ActionType"], fields["ItemName"]) = (int.Parse(mode.Split(':')[1], CultureInfo.InvariantCulture), 0, "Game");
            if (type == 2) fields[mode.EndsWith("inventory", StringComparison.Ordinal) ? "InventoryID" : mode.EndsWith("pass", StringComparison.Ordinal) ? "StreamPassID" : "CurrencyID"] = Coins;
            if (mode.Contains("mouse", StringComparison.Ordinal)) (fields["Mouse"], fields["ActionType"]) = (1, 1);
            foreach (var strange in fields.Select(f => f.Key).Where(f => !SourceSchema.Find(kind)!.Fields.ContainsKey(f)).ToArray()) fields.Remove(strange);
            steps.Add((row, Step(kind, type, fields)));
        }
        return steps;
    }

    /// <summary>Damaged and made-up values may not stop the import, start anything, or make the report say something else.</summary>
    [Theory]
    [InlineData("null")]
    [InlineData("1e308")]
    [InlineData("-9223372036854775808")]
    [InlineData("18446744073709551616")]
    [InlineData("\"99999999999999999999999999999999\"")]
    [InlineData("\"$math($math((((1/0))))$ %x% ~y~ \\u0000\"")]
    [InlineData("[[],{\"a\":[null]}]")]
    [InlineData("{\"$type\":\"System.IO.FileInfo\",\"a\":{\"b\":1}}")]
    public async Task A_strange_value_in_any_field(string value)
    {
        await using var w = new ImportWorld(s => s.AddSingleton<IImportAudio>(new Audio()).AddSingleton<IImportLinks, Links>());
        var events = new Queue<int>([1, 2, 4, 10, 20, 21, 22, 200, 201, 203, 210, 220, 221, 222, 240, 270, 300, 310, 320]);
        void Command(string kind, int type, JsonObject fields, string field)
        {
            fields[field] = JsonNode.Parse(value);
            w.Source.AddCommand(kind, type, fields, [ImportWorld.Say("hi")]);
        }
        foreach (var (row, step) in await StepsAsync(w))
        {
            foreach (var field in SourceSchema.Find(((string)step["$type"]!).Split('.', ',')[^2])!.Fields.Keys.Where(f => f is not ("ID" or "Type" or "Name")))
            {
                var strange = step.DeepClone().AsObject();
                strange[field] = JsonNode.Parse(value);
                w.AddChat($"{row.Key} {field}", "x" + w.Source.Commands.Count, [strange]);
            }
        }
        foreach (var kind in w.Host.Get<IEnumerable<ISourceStartTranslator>>().SelectMany(t => t.Kinds).Distinct())
            foreach (var field in SourceSchema.Find(kind)!.Fields.Keys.Where(f => f is not ("ID" or "Type")))
                Command(kind, (int)SourceSchema.Named(SourceSchema.CommandTypes, kind == "EventCommandModel" ? "Event" : kind.Replace("CommandModel", ""))!.Number,
                    new() { ["Name"] = $"{kind} {field}", ["EventType"] = kind == "EventCommandModel" ? events.Dequeue() : null }, field);
        var key = w.AddChat("Keys", "keys", [ImportWorld.Say("hi")]);
        w.Source.Json["HotKeys"] = new JsonObject
        {
            ["a"] = new JsonObject { ["CommandID"] = key, ["Trigger"] = 0, ["VirtualKey"] = 112, ["Modifiers"] = JsonNode.Parse(value) },
            ["b"] = new JsonObject { ["CommandID"] = key, ["Trigger"] = 0, ["VirtualKey"] = JsonNode.Parse(value), ["Modifiers"] = 1 },
        };
        foreach (var setting in new[] { "MassGiftedSubsFilterAmount", "TwitchUpcomingAdCommandTriggerAmount", "UserEntranceCommandsOnlyWhenLive", "DefaultAudioOutput" })
            w.Source.Json[setting] = JsonNode.Parse(value);

        var plan = (await w.ImportAsync()).Plan;

        Assert.All(w.Host.Profile.Snapshot.Actions, a => Assert.False(a.Enabled));
        Assert.All(w.Host.Profile.Snapshot.Actions, a => Assert.True(StepApproval.IsLocked(a)));
        var reports = plan.Report.Items.ToLookup(i => i.Name);
        var different = string.Join("\n", plan.Items.Where(i => i.Name.Contains(' ') && i.Placeholders.Count + i.KeptOff.Count > 0 && reports[i.Name].All(r => r.Outcome < MoveOutcome.NeedsYou))
            .Select(i => $"{i.Name}: {string.Join(" ", i.Placeholders.Concat(i.KeptOff))}"));
        Assert.True(different.Length == 0, "Only the import says:\n" + different);
        Assert.False((await w.ImportAsync()).Plan.HasChanges);
    }

    [Fact]
    public async Task Every_event()
    {
        await using var w = new ImportWorld();
        var rows = ProfileDestinationCatalog.Default.ByArea[DestinationArea.Event];
        foreach (var row in rows)
            w.Source.AddCommand("EventCommandModel", 2, new() { ["Name"] = row.Key, ["EventType"] = int.Parse(row.Key.Split(':')[0], CultureInfo.InvariantCulture) }, [ImportWorld.Say("hi")]);
        var plan = (await w.ImportAsync()).Plan;
        Assert.All(rows, row => Agrees(plan, row.Key, w.Host.Action(row.Key)));
        var starts = rows.Count(r => w.Host.Action(r.Key).Triggers.Any(t => t.Enabled));
        // 90 have no trigger in Cuebot, and one says something that Cuebot cannot know.
        Assert.Equal((231, 140), (rows.Count, starts));
        Assert.Equal(4, rows.Count(r => r.Status == DestinationStatus.Differs));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Every_step_that_can_be_brought_over(bool linked)
    {
        await using var w = new ImportWorld(s =>
        {
            s.AddSingleton<IImportAudio>(new Audio());
            if (linked) s.AddSingleton<IImportLinks, Links>();
            else s.AddSingleton<IImportLinks, NoImportLinks>();
        });
        // Overlay steps need widgets to point at; OverlayImportTests has a row for each of them.
        var steps = (await StepsAsync(w)).Where(s => !s.Row.Key.StartsWith("5:", StringComparison.Ordinal)).ToList();
        foreach (var (row, step) in steps) w.AddChat(row.Key, "x" + w.Source.Commands.Count, [step]);
        var rows = steps.Select(s => s.Row).ToArray();
        var plan = (await w.ImportAsync()).Plan;
        Assert.All(rows, row => Assert.Contains(plan.Report.Kinds, k => k.Key == $"Action {row.Key}"));
        Assert.All(rows, row => Agrees(plan, row.Key, w.Host.Action(row.Key)));
        Assert.Equal(linked ? 0 : 8, rows.Count(r => plan.Items.Single(i => i.Name == r.Key).KeptOff.Any(k => k.StartsWith("Link this currency", StringComparison.Ordinal))));
        // What works needs no words. ServiceStepTests has the steps for programs and services, with all their settings.
        foreach (var row in rows.Where(r => linked && r.Status == DestinationStatus.Works && int.Parse(r.Key.Split(':')[0], CultureInfo.InvariantCulture) is not (2 or 3 or 4 or 14 or 18 or 19 or 22 or >= 23 and <= 36 or >= 41 and <= 47 or >= 49) && !StepApproval.Pending(w.Host.Action(r.Key)).Any()))
        {
            // The steps here have settings of every other mode too. SourceDetailStepTests has what is said about those.
            var reasons = plan.Report.Items.Single(i => i.Name == row.Key).Reasons.Where(r => !r.IsLeftBehind).ToList();
            Assert.True(reasons.Count == 0, string.Join(" ", reasons.Select(r => $"{row.Key}: {r.Text}")));
        }
    }
}
