using System.Text.Json.Nodes;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ImportAuditTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_backup_with_all_kinds_survives_the_whole_move(bool finish)
    {
        await using var w = new ViewerWorld();
        using var seed = new SourceFixture();
        var made = ProfileMaker.Write(seed.Folder, new(Unknowns: true, EditCommand: command =>
        {
            if ((int)command["Type"]! == 1)
            {
                var rules = command["Requirements"]!["Requirements"]!;
                rules[2]!["CurrencyID"] = Coins;
                rules[3]!["InventoryID"] = Bag;
                rules[3]!["ItemID"] = Apple;
                rules[4]!["RankSystemID"] = Coins;
            }
            if ((int)command["Type"]! is 1 or 4 or 10)
                w.Source.Commands.Add(((string)command["ID"]!, (int)command["Type"]!, command.ToJsonString()));
        }));
        var settings = JsonNode.Parse(File.ReadAllText(made.SettingsPath))!.AsObject();
        foreach (var (key, value) in settings)
            if (SecretNames.IsNeverRead(key)) w.Source.Json[key] = value?.DeepClone();
        var viewer = AddRows(w);
        var backup = WriteBackup(w, 1);
        using var source = await w.Source.Reader().ReadAsync(backup);
        Assert.Equal(w.Source.Commands.Count, source.Commands.Count);
        Assert.Equal(SourceSchema.Choices(SourceSchema.CommandTypes).Select(c => c.Number).Order(),
            source.Commands.Where(c => c.Type?.Number != 98765).Select(c => c.Type!.Number).Distinct().Order());
        Assert.Equal(SourceSchema.Choices(SourceSchema.EventTypes).Select(c => c.Number).Order(),
            source.EventCommands.Select(c => c.EventType!.Number).Order());
        Assert.Equal(55, source.Commands.SelectMany(c => c.AllSteps()).Where(s => s.IsKnown).Select(s => s.Type?.Number).Distinct().Count());
        Assert.Equal(8, source.Commands.SelectMany(c => c.Requirements).Select(r => r.Kind).Distinct().Count());
        Assert.Contains(source.Report.Unknown, u => u.Type == "Database" && u.Count == 1);
        Assert.Equal(Enum.GetValues<ViewerKind>(), ViewerPeople.Of(source).People.Select(p => p.Kind).Distinct().Order());
        var preview = w.Host.Import.Planner.Plan(source);
        Assert.Empty(w.Host.Profile.Snapshot.Actions);
        Assert.Equal(0, preview.Report.NotAccountedFor);
        var standalone = MoveReportBuilder.Build(source);
        Assert.Equal(standalone.Totals, preview.Report.Totals);
        Assert.Equal(standalone.Items.Select(i => (i.Section, i.Name, i.Outcome, i.Count)),
            preview.Report.Items.Select(i => (i.Section, i.Name, i.Outcome, i.Count)));
        var plan = (await w.Host.Import.ApplyAsync(preview)).Plan;
        var report = plan.Report;
        Compare(plan);
        Assert.Equal(["Queues for imported actions", "Timers that take turns", "Numbers of new quotes"],
            plan.Items.Skip(report.Items.Count).Select(i => i.Name));
        Assert.Equal(source.Commands.Select(c => c.Id.Key).Order(), plan.Items.Where(i => i.Source.Section == SourceSection.Commands).Select(i => i.Source.Key).Order());
        Assert.Equal(5, w.Host.Profile.Snapshot.ChatGames.Count);
        foreach (var command in source.Commands.Where(c => !c.IsGame))
        {
            var id = SourceProfileIds.Derive(source.Info.Id.ToString("D"), $"Commands/{command.Id.Key}/action");
            var actions = w.Host.Profile.Snapshot.Actions.Where(a => a.Id == id);
            if (plan.Items.Single(i => i.Source == command.Id).IsWritten)
                Assert.Equal(command.Steps.Count, Assert.Single(actions).SubActions.Count);
            else Assert.Empty(actions);
        }
        Assert.Contains(plan.Items, i => i.Name == "Unused" && i.Status == ProfileImportStatus.Skipped
            && i.Outcome == MoveOutcome.StaysOff && i.Reasons.Any(r => r.Text == i.Why));
        Assert.DoesNotContain(plan.Items, i => i.Status == ProfileImportStatus.Waiting && i.Outcome == MoveOutcome.Ready);
        Assert.DoesNotContain(plan.Items.SelectMany(i => i.KeptOff), text => text.Contains("later part of the move", StringComparison.Ordinal));
        Assert.Contains(plan.Items, i => i.Name == "TrovoSpell" && i.IsWritten && i.Outcome == MoveOutcome.StaysOff);
        Assert.Contains(plan.Items, i => i.Name == "Plant" && i.Reasons.Any(r => r.Text.Contains("leaves the chat message in place", StringComparison.Ordinal)));
        Assert.All(plan.Items.Where(i => !i.IsWritten), i => Assert.NotEmpty(i.Why));
        foreach (var section in new[] { SourceSection.Inventories, SourceSection.StreamPasses, SourceSection.StoreProducts, SourceSection.StorePurchases, SourceSection.Statistics })
        {
            var item = Assert.Single(plan.Items, i => i.Source.Section == section);
            Assert.Equal(ProfileImportStatus.Skipped, item.Status);
            Assert.Contains("only in your original backup", item.Why);
        }
        Assert.Contains(plan.Items, i => i.Status == ProfileImportStatus.Skipped && i.Why.Contains("Giveaway rules stay behind", StringComparison.Ordinal));
        CheckNumbers(w, plan, 100);
        CheckPrivacy(w, report, made);
        Assert.Equal(3, w.Host.Get<AutoModService>().GetStrikes("Twitch", "101"));
        Assert.Equal(2, w.Viewers.Waiting().Sum(v => v.Strikes));

        await w.World.RestartAsync();
        Assert.Null(w.Host.Import.Recover());
        CheckNumbers(w, plan, 100);
        var before = w.Host.State() + w.State();
        using var same = await w.Source.Reader().ReadAsync(backup);
        var again = await w.Host.ImportAsync(same);
        Assert.False(again.Plan.HasChanges);
        Compare(again.Plan);
        Assert.Equal(before, w.Host.State() + w.State());

        w.Change(viewer, 125);
        using var later = await w.Source.Reader().ReadAsync(WriteBackup(w, 2));
        Assert.True(later.Info.Saved > source.Info.Saved);
        var changed = await w.Host.ImportAsync(later);
        Compare(changed.Plan);
        CheckNumbers(w, changed.Plan, 125);
        CheckPrivacy(w, changed.Plan.Report, made);
        w.Viewers.SetSwitched(true);
        if (finish)
        {
            Assert.NotNull(await w.Host.Import.FinishAsync());
            Assert.Empty(w.Viewers.Waiting());
            Assert.Null(w.Host.Import.PreviewUndo());
            await w.World.RestartAsync();
            Assert.Equal(125, w.Own("twitch", "101"));
            Assert.NotNull(w.Viewers.Finished);
        }
        else
        {
            Assert.NotNull(await w.Host.Import.UndoAsync());
            await w.World.RestartAsync();
            Assert.Equal(100, w.Own("twitch", "101"));
        }
    }

    private static void Compare(ProfileImportPlan plan)
    {
        var report = plan.Report;
        Assert.Equal(0, report.NotAccountedFor);
        var sourceItems = plan.Items.Take(report.Items.Count).ToArray();
        Assert.Equal(report.Items.Select(i => (i.Section, i.Name, i.Outcome, i.Count)),
            sourceItems.Select(i => (i.Source.Section, i.Name, i.Outcome, i.Count)));
        foreach (var section in report.Totals)
        {
            Assert.True(section.Found > 0, section.Section.ToString());
            Assert.Equal(section.Found, sourceItems.Where(i => i.Source.Section == section.Section).Sum(i => i.Count));
        }
        var ids = report.Items.Where(i => i.Id.HasValue).Select(i => i.Id!.Value).ToArray();
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.Equal(ids, sourceItems.Where(i => i.Source.Key.Length > 0).Select(i => i.Source));
    }

    private static string WriteBackup(ViewerWorld w, int day)
    {
        w.Source.Write("CREATE TABLE Statistics (ID TEXT); INSERT INTO Statistics VALUES ('old'); CREATE TABLE FutureStuff (ID TEXT); INSERT INTO FutureStuff VALUES ('future');");
        var path = w.Source.Backup();
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, day, 0, 0, 0, DateTimeKind.Utc));
        return path;
    }

    private static string AddRows(ViewerWorld w)
    {
        var f = w.Source;
        f.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Unused" }, [ImportWorld.Say("Unused")]);
        var welcome = f.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Welcome" }, [ImportWorld.Say("Hello")]);
        var stars = Guid.NewGuid().ToString();
        f.Json["Currency"]![stars] = new JsonObject { ["ID"] = stars, ["Name"] = "Stars", ["SpecialIdentifier"] = "stars" };
        var viewer = f.AddViewer("101", ViewerWorld.MarkerName, 100, new()
        {
            ["ModerationStrikes"] = 3, ["EntranceCommandID"] = welcome, ["Notes"] = ViewerWorld.Marker,
        });
        f.AddViewer("", "pending", 7, new()
        {
            ["ModerationStrikes"] = 2, ["CurrencyAmounts"] = new JsonObject { [Coins] = 7, [stars] = 13 },
        });
        w.Add("Kick:10 Twitch:102", 11, 12, excluded: true);
        w.Add("Twitch:102", 5, 13);
        w.Add("YouTube:" + ViewerWorld.Channel(2), 6, 14);
        w.Add("Trovo:7", 3, 2);
        w.Add("", 4, 8);
        w.Add("Twitch:103", -1, 10);
        w.Add("Twitch:105 Kick:11", 10, 4);
        w.Add("Twitch:106 Kick:11", 20, 6);
        var id = Guid.NewGuid().ToString();
        f.Pending.Add((id, $$$"""{"ID":"{{{id}}}","Platform":2,"PlatformID":"104","CurrencyAmounts":{"{{{Coins}}}":9},"OnlineViewingMinutes":3}"""));
        f.Quotes.Add((1, "Hello", "Game", "2025-01-12"));
        f.Quotes.Add((7, "Bye", null, null));
        f.Json["CooldownGroupAmounts"] = new JsonObject { ["garden"] = 30 };
        f.Json["CommandGroups"] = new JsonObject { ["garden"] = new JsonObject { ["Name"] = "garden", ["TimerInterval"] = 5 } };
        f.Json["OverlayWidgets"] = new JsonArray(new JsonObject { ["ID"] = Pass, ["Name"] = "Old", ["ItemType"] = 0 });
        f.Json["GameQueueSubPriority"] = true;
        f.Json["GameQueueUserJoinedCommandID"] = welcome;
        f.Json["ModerationBlockLinks"] = true;
        f.Json["GiveawayMaximumEntries"] = 5;
        f.Json["RedemptionStoreProducts"] = new JsonObject { [Apple] = new JsonObject { ["ID"] = Apple, ["Name"] = "Fruit" } };
        f.Json["RedemptionStorePurchases"] = new JsonArray(new JsonObject { ["ID"] = Pass, ["UserID"] = viewer, ["ProductID"] = Apple });
        f.Json["FutureSetting"] = "unknown";
        f.Json["OBSStudioServerPassword"] = "private-connection-marker";
        f.Json["Currency"]![Coins]!["Ranks"] = new JsonArray(new JsonObject { ["Name"] = "Bud", ["Amount"] = 5 });
        f.Json["HotKeys"] = new JsonObject { ["Test"] = new JsonObject { ["CommandID"] = welcome, ["VirtualKey"] = 112, ["Modifiers"] = 1, ["Trigger"] = 0 } };
        f.Json["OverlayEndpointsV3"] = new JsonArray(new JsonObject { ["ID"] = Bag, ["Name"] = "Page" });
        f.Json["OverlayWidgetsV3"] = JsonNode.Parse($$$"""
            [{"Name":"Wheel","IsEnabled":true,"Item":{"$type":"OverlayWheelV3Model","ID":"{{{Apple}}}","Type":17,"OverlayEndpointID":"{{{Bag}}}",
              "EqualProbabilityForOutcomes":true,"Outcomes":[{"Name":"A"},{"Name":"B"}]}}]
            """);
        foreach (var e in SourceSchema.Choices(SourceSchema.EventTypes))
            f.AddCommand("EventCommandModel", 2, new() { ["Name"] = e.Name, ["EventType"] = e.Number }, [ImportWorld.Say("Event")]);
        foreach (var game in SourceSchema.Choices("GameCommandTypeEnum"))
        {
            var fields = ImportGameTests.Fields((int)game.Number, game.Number == 12 ? 0 : 2);
            fields["Name"] = game.Name;
            fields["Triggers"] = new JsonArray("play" + game.Name);
            f.AddCommand(game.Name + "GameCommandModel", 5, fields);
        }
        foreach (var kind in SourceSchema.Choices(SourceSchema.CommandTypes).Where(k => k.Number is > 5 and not 10 || k.Number == 3))
        {
            var fields = new JsonObject { ["Name"] = kind.Name };
            switch (kind.Number)
            {
                case 1000: fields["UserID"] = viewer; fields["Triggers"] = new JsonArray("personal"); break;
                case 7 or 14: fields["ChannelPointRewardID"] = Pass; break;
                case 16: fields["CustomPowerUpID"] = Apple; break;
                case 13: fields["EffectID"] = "test"; break;
                case 12 or 15: fields["StartingAmount"] = 1; fields["EndingAmount"] = 5; break;
            }
            f.AddCommand(kind.Name + "CommandModel", kind.Number, fields, [ImportWorld.Say("Test")]);
        }
        f.AddCommand("FutureCommandModel", 98765, new() { ["Name"] = "Unknown" });
        return viewer;
    }

    private static void CheckNumbers(ViewerWorld w, ProfileImportPlan plan, int coins)
    {
        var totals = plan.Viewers!;
        Assert.Equal(11, totals.Entries);
        Assert.Equal(totals.Entries, totals.Written + totals.Merged + totals.Waiting.Sum(i => i.Viewers) + totals.LeftOut.Sum(i => i.Viewers));
        Assert.Equal(2, totals.Points.Count);
        var balance = totals.Points.Single(s => s.Name == "Coins");
        Assert.Equal(13, totals.Points.Single(s => s.Name == "Stars").Waiting);
        Assert.Equal(coins + 74, balance.Source);
        Assert.Equal(192, totals.Minutes.Source);
        foreach (var sum in totals.Points.Append(totals.Minutes))
            Assert.Equal(sum.Source, sum.Written + sum.Waiting + sum.LeftOut.Sum(i => i.Sum));
        Assert.Equal(balance.Written, w.Variables.ExactValues(w.Coins.VariableName).Values.Sum(v => (decimal)(long)v.Value!));
        Assert.Equal(totals.Minutes.Written, w.Watch.ExactMinutes().Values.Sum(m => (decimal)m.Minutes));
        var waiting = w.Viewers.Waiting();
        var ambiguous = Assert.Single(waiting, v => v.Reason == ViewerWaitReason.Unclear);
        Assert.Equal(30, ambiguous.Points["Coins"]);
        Assert.Equal(10, ambiguous.Minutes);
        Assert.Equal(13, waiting.Sum(v => (decimal)v.Points.GetValueOrDefault("Stars")));
        Assert.Equal(balance.Waiting, waiting.Sum(v => (decimal)v.Points.GetValueOrDefault("Coins")));
        Assert.Equal(totals.Minutes.Waiting, waiting.Sum(v => (decimal)v.Minutes));
        Assert.Equal(5, w.Host.Get<AutoModService>().GetStrikes("Twitch", "101") + waiting.Sum(v => v.Strikes));
    }

    private static void CheckPrivacy(ViewerWorld w, MoveReport report, ProfileMaker made)
    {
        var publicText = MoveReportText.Anonymous(report) + string.Join('\n', w.Source.Log.Recent()) + string.Join('\n', w.Host.Log.Recent());
        var files = Directory.GetFiles(w.Host.Folder, "*", SearchOption.AllDirectories);
        var saved = string.Concat(files.Select(ImportWorld.ReadShared));
        foreach (var file in files)
        {
            var path = Path.GetRelativePath(w.Host.Folder, file);
            if (path == ViewerNotes.FileName || path.StartsWith("import-viewers", StringComparison.Ordinal)) continue;
            var text = ImportWorld.ReadShared(file);
            Assert.False(text.Contains(ViewerWorld.Marker, StringComparison.OrdinalIgnoreCase), path);
            if (path is not ("user-variables.json" or "watch-time-viewers.json" or AutoModService.DataFile))
                Assert.False(text.Contains(ViewerWorld.MarkerName, StringComparison.OrdinalIgnoreCase), path);
        }
        foreach (var (field, marker) in made.Secrets.Append(new KeyValuePair<string, string>("password", "private-connection-marker")))
            Assert.False((publicText + saved).Contains(marker, StringComparison.OrdinalIgnoreCase), field);
        foreach (var marker in new[] { ViewerWorld.Marker, ViewerWorld.MarkerName })
            Assert.False(publicText.Contains(marker, StringComparison.OrdinalIgnoreCase));
    }
}
