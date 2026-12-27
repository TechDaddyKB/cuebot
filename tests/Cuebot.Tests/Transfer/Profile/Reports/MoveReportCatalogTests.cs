using System.Globalization;
using System.Text.Json.Nodes;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Core.Transfer.Profile.Reports;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Reports;

public sealed class MoveReportCatalogTests
{
    private static readonly ProfileDestinationCatalog Catalog = ProfileDestinationCatalog.Default;

    [Fact]
    public async Task Every_event_and_command_rule_reaches_its_own_destination()
    {
        using var f = new SourceFixture();
        foreach (var start in SourceSchema.Choices(SourceSchema.EventTypes))
            f.AddCommand("EventCommandModel", 2, new() { ["Name"] = start.Name, ["EventType"] = start.Number }, [Step("ChatActionModel", 1, new() { ["ChatText"] = "Hi" })]);
        foreach (var rule in SourceSchema.Records.Where(t => t.Is(SourceSchema.Requirement) && t.Name != SourceSchema.Requirement))
            f.AddCommand("ChatCommandModel", 1, new()
            {
                ["Name"] = rule.Name,
                ["Requirements"] = new JsonObject { ["Requirements"] = new JsonArray(new JsonObject { ["$type"] = rule.Name }) },
            }, [Step("ChatActionModel", 1, new() { ["ChatText"] = "Hi" })]);
        using var profile = await f.ReadAsync();
        var report = MoveReportBuilder.Build(profile);
        Assert.Equal(f.Commands.Count, report.Commands());
        foreach (var row in Catalog.ByArea[DestinationArea.Event].Concat(Catalog.ByArea[DestinationArea.Requirement]))
        {
            if (row.Key == SourceSchema.Requirements) continue; // the container, not a rule
            Assert.Contains(report.Kinds, k => k.Key == $"{row.Area} {row.Key}" && k.Count == 1);
            var item = Assert.Single(report.Items, i => i.Name == row.Key.Split(':')[^1]);
            Assert.True(item.Outcome >= Minimum(row), row.Key);
        }
    }

    [Fact]
    public async Task Every_readable_step_mode_reaches_its_own_destination()
    {
        using var f = new SourceFixture();
        foreach (var row in Catalog.ByArea[DestinationArea.Action])
        {
            var type = int.Parse(row.Key.Split(':')[0], CultureInfo.InvariantCulture);
            if (type is 0 or 15 or 16) continue; // placeholder or obsolete with no saved class
            var kind = SourceSchema.Choice(SourceSchema.StepTypes, type).Name + "ActionModel";
            var mode = row.Key[(row.Key.IndexOf('/') + 1)..];
            var fields = new JsonObject();
            if (int.TryParse(mode.Split(' ')[0], CultureInfo.InvariantCulture, out var number))
                fields[type switch { 10 => "ProviderType", 11 => "ResponseType", _ => "ActionType" }] = number;
            switch (type)
            {
                case 1: fields["IsWhisper"] = mode == "whisper"; fields["SendAsStreamer"] = mode == "message as streamer"; break;
                case 2: fields[mode.EndsWith("inventory", StringComparison.Ordinal) ? "InventoryID" : mode.EndsWith("pass", StringComparison.Ordinal) ? "StreamPassID" : "CurrencyID"] = Coins; break;
                case 4 when mode.Contains("mouse", StringComparison.Ordinal): fields["Mouse"] = 1; fields["ActionType"] = 1; break;
                case 5: Overlay(mode, fields); break;
                case 18:
                    if (mode.StartsWith("target:", StringComparison.Ordinal))
                    {
                        fields["StreamingSoftwareType"] = int.Parse(mode.Split(':')[1], CultureInfo.InvariantCulture);
                        fields["ActionType"] = 0;
                    }
                    else fields["StreamingSoftwareType"] = 1;
                    break;
            }
            f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = row.Key }, [Step(kind, type, fields)]);
        }
        using var profile = await f.ReadAsync();
        var report = MoveReportBuilder.Build(profile);
        var steps = new StepDestinations(Catalog);
        var items = report.Items.Where(i => MoveReport.IsCommand(i.Group)).ToDictionary(i => i.Name);
        foreach (var command in profile.Commands)
        {
            var entry = Catalog.Lookup(DestinationArea.Action, command.Name);
            Assert.Contains(steps.Find(Assert.Single(command.Steps)), e => e.Key == entry.Key);
            if (!entry.Key.StartsWith("1:Chat/message", StringComparison.Ordinal))
                Assert.True(items[entry.Key].Outcome >= Minimum(entry), entry.Key);
        }
    }

    private static MoveOutcome Minimum(ProfileDestinationEntry entry) => entry.Status switch
    {
        DestinationStatus.Works => MoveOutcome.Ready,
        DestinationStatus.Differs => MoveOutcome.Differs,
        DestinationStatus.Planned when entry.PlanStage.StartsWith("phase4", StringComparison.Ordinal) => MoveOutcome.Later,
        DestinationStatus.Planned => MoveOutcome.Ready,
        DestinationStatus.NeedsYou or DestinationStatus.Secret => MoveOutcome.NeedsYou,
        DestinationStatus.Kept or DestinationStatus.LeftOut => MoveOutcome.StaysOff,
        _ => MoveOutcome.NeedsALook,
    };

    private static void Overlay(string mode, JsonObject fields)
    {
        if (mode.StartsWith("show ", StringComparison.Ordinal))
        {
            fields["OverlayItemV3"] = new JsonObject { ["Type"] = int.Parse(mode.Split([' ', '('])[^1].TrimEnd(')'), CultureInfo.InvariantCulture) };
            return;
        }
        fields[mode.Split(' ')[0] switch
        {
            "widget" => "WidgetID", "stream" => "StreamBossID", "goal" => "GoalID", "timer" => "PersistentTimerID",
            "end" => "EndCreditsID", "event" => "EventListID", "wheel" => "WheelID", "run" => "RunWidgetFunctionID",
            _ => throw new InvalidOperationException(mode),
        }] = Coins;
        if (mode == "timer pause/unpause") fields["PauseUnpausePersistentTimer"] = true;
        if (mode == "end credits add line") fields["EndCreditsSectionID"] = Coins;
    }
}
