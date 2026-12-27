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
    private sealed class Links : IImportLinks
    {
        public string? Currency(SourceCurrency currency) => "Stars";
    }

    private sealed class Audio : IImportAudio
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
        });
        var kinds = w.Host.Get<IEnumerable<ISourceStepTranslator>>().SelectMany(t => t.Kinds).ToHashSet();
        var sound = Path.Combine(w.Host.Folder, "a.wav");
        await File.WriteAllTextAsync(sound, "");
        var other = w.AddChat("Other", "other", [ImportWorld.Say("hi")], [ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 0, ["IndividualAmount"] = 5 })],
            fields: new() { ["GroupName"] = "Fun" });
        var rows = ProfileDestinationCatalog.Default.ByArea[DestinationArea.Action]
            .Where(r => kinds.Contains(r.Key[(r.Key.IndexOf(':') + 1)..r.Key.IndexOf('/')] + "ActionModel")).ToArray();
        foreach (var row in rows)
        {
            var (type, mode) = (int.Parse(row.Key.Split(':')[0], CultureInfo.InvariantCulture), row.Key[(row.Key.IndexOf('/') + 1)..]);
            var kind = row.Key[(row.Key.IndexOf(':') + 1)..row.Key.IndexOf('/')] + "ActionModel";
            var fields = new JsonObject
            {
                ["ChatText"] = "hi", ["Amount"] = "1", ["FilePath"] = sound, ["TransferText"] = "word", ["LineIndex"] = "1", ["SearchText"] = "x", ["Text"] = "hi",
                ["Url"] = "https://example.invalid/", ["Script"] = "x", ["TimeoutAmount"] = "10", ["CommandID"] = other, ["CommandGroupName"] = "Fun", ["Arguments"] = "5",
                ["CounterName"] = "wins", ["SpecialIdentifierName"] = "word", ["ReplacementText"] = "x", ["UsernameOrID"] = "x", ["Platform"] = 2, ["VirtualKey"] = 65,
                ["Clauses"] = new JsonArray(new JsonObject { ["ComparisionType"] = 0, ["Value1"] = "a", ["Value2"] = "a" }), ["Operator"] = 0,
                ["IsWhisper"] = mode == "whisper", ["SendAsStreamer"] = mode == "message as streamer",
            };
            if (int.TryParse(mode.Split(' ')[0], CultureInfo.InvariantCulture, out var number)) fields[type switch { 10 => "ProviderType", 11 => "ResponseType", _ => "ActionType" }] = number;
            if (type == 2) fields[mode.EndsWith("inventory", StringComparison.Ordinal) ? "InventoryID" : mode.EndsWith("pass", StringComparison.Ordinal) ? "StreamPassID" : "CurrencyID"] = Coins;
            if (mode.Contains("mouse", StringComparison.Ordinal)) (fields["Mouse"], fields["ActionType"]) = (1, 1);
            foreach (var strange in fields.Select(f => f.Key).Where(f => !SourceSchema.Find(kind)!.Fields.ContainsKey(f)).ToArray()) fields.Remove(strange);
            w.AddChat(row.Key, "x" + w.Source.Commands.Count, [Step(kind, type, fields)]);
        }
        var plan = (await w.ImportAsync()).Plan;
        Assert.All(rows, row => Assert.Contains(plan.Report.Kinds, k => k.Key == $"Action {row.Key}"));
        Assert.All(rows, row => Agrees(plan, row.Key, w.Host.Action(row.Key)));
        Assert.Equal(linked ? 0 : 8, rows.Count(r => plan.Items.Single(i => i.Name == r.Key).KeptOff.Any(k => k.StartsWith("Link this currency", StringComparison.Ordinal))));
        // What works needs no words.
        foreach (var row in rows.Where(r => linked && r.Status == DestinationStatus.Works && r.Key.Split(':')[0] is not ("2" or "3" or "4" or "22")))
            Assert.Empty(plan.Report.Items.Single(i => i.Name == row.Key).Reasons);
    }
}
