using System.Text.Json.Nodes;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Settings and the small lists: what is said to come over changes something, and everything else has a reason.</summary>
public sealed class SourceDetailSettingTests
{
    private sealed class Audio : IImportAudio
    {
        public IReadOnlyList<(string Id, string Name)> Devices() => [("speakers", "Test speakers")];
        public void AddVoice(ProfileImportDraft item, string name, ImportedVoice voice) { }
    }

    private const string Settings = "SettingsV3Model";

    /// <summary>These rows have a part of the report for themselves, or say which profile it is.</summary>
    private static readonly string[] Parts = ["ID", "Name", "Version", "CommandGroups", "CooldownGroupAmounts", "Currency", "Inventory", "StreamPass", "Counters", "HotKeys", "OverlayEndpointsV3", "OverlayWidgetsV3",
        "OverlayWidgets", "RedemptionStoreProducts", "RedemptionStorePurchases"];

    /// <summary>A profile with something for every setting that Cuebot uses.</summary>
    private static ImportWorld World()
    {
        var w = new ImportWorld(s => s.AddSingleton<IImportAudio>(new Audio()));
        var hi = ImportWorld.Say("hi");
        w.AddChat("Limits", "limits", [hi.DeepClone()], [ImportWorld.Rule("RoleRequirementModel", new() { ["UserRole"] = 500, ["StreamingPlatform"] = 99999 }), ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 0, ["IndividualAmount"] = 5 })]);
        w.AddChat("Steps", "steps", [
            Step("SoundActionModel", 6, new() { ["FilePath"] = "bell.wav" }),
            Step("StreamingSoftwareActionModel", 18, new() { ["StreamingSoftwareType"] = 0, ["ActionType"] = 0, ["ItemName"] = "Game" }),
            Step("SAMMIActionModel", 44, new() { ["ActionType"] = 1, ["ButtonID"] = "b" }),
            Step("ConditionalActionModel", 24, new() { ["Operator"] = 0, ["Clauses"] = new JsonArray(new JsonObject { ["ComparisionType"] = 13, ["Value1"] = "a", ["Value2"] = "a|b;c" }), ["Actions"] = new JsonArray(hi.DeepClone()) }),
        ]);
        w.AddChat("Clean", "clean", [hi.DeepClone()], [ImportWorld.Rule("SettingsRequirementModel")]);
        w.Source.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Clock" }, [hi.DeepClone()]);
        foreach (var number in new[] { 220, 222, 250, 1 }) w.Source.AddCommand("EventCommandModel", 2, new() { ["Name"] = "Event " + number, ["EventType"] = number }, [hi.DeepClone()]);
        var welcome = w.AddChat("Welcome", "welcome", [hi.DeepClone()]);
        w.Source.AddViewer("77", "ada", fields: new() { ["EntranceCommandID"] = welcome, ["OnlineViewingMinutes"] = 600 });
        w.AddChat("Join", "join", [Step("GameQueueActionModel", 9, new() { ["ActionType"] = 0 })]);
        w.Source.Json["ModerationCapsBlockCount"] = 5;
        w.Source.Json["ModerationPunctuationBlockCount"] = 5;
        w.Source.Json["ModerationBlockLinks"] = true;
        w.Source.Json["FilteredWords"] = new JsonArray("zebra");
        return w;
    }

    private static async Task<ProfileImportPlan> PlanAsync(ImportWorld w) => w.Host.Import.Planner.Plan(await w.ReadAsync());

    private static string Print(ProfileImportPlan plan) => plan.Signature + string.Join('\n', plan.Items.Where(i => i.Name != "Settings you did not use")
        .SelectMany(i => i.Notes.Concat(i.KeptOff).Append(i.Status is ProfileImportStatus.Skipped or ProfileImportStatus.Inside ? "" : i.Name)));

    private static IEnumerable<string> Said(ProfileImportPlan plan) => plan.Items.SelectMany(i => i.Reasons.Select(r => r.Text).Append(i.Why));

    [Fact]
    public async Task A_setting_that_comes_over_changes_something()
    {
        var rows = SourceDetailRow.All.Values.Where(r => r.Type == Settings && r.Decision == "moved").ToList();
        Assert.NotEmpty(rows);
        await using var w = World();
        var ids = new Dictionary<string, string> { ["CommandID"] = w.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Queued" }, [ImportWorld.Say("queue")]) };
        // A new line in the report (even an empty one) is not evidence that anything was written.
        // The initial on/off switch is stored alongside the timer group's content.
        static string Written(ProfileImportPlan plan) => plan.Signature + string.Join(',', plan.SwitchedOff.Where(i => i.WasOn).Select(i => i.Id));
        var before = Written(await PlanAsync(w));
        var silent = new List<string>();
        foreach (var row in rows)
        {
            var changed = false;
            foreach (var one in SourceDetailBench.Vary(Settings, new() { [row.Field] = w.Source.Json[row.Field]?.DeepClone() }, ids, f => f != row.Field))
            {
                var was = w.Source.Json[row.Field]?.DeepClone();
                w.Source.Json[row.Field] = one.After[row.Field]?.DeepClone();
                changed |= Written(await PlanAsync(w)) != before;
                w.Source.Json[row.Field] = was;
            }
            if (!changed) silent.Add(row.Field);
        }
        Assert.True(silent.Count == 0, "Nothing changes with " + string.Join(", ", silent));
    }

    [Fact]
    public async Task Command_and_timer_settings_with_nothing_to_apply_them_to_stay_behind()
    {
        await using var w = new ImportWorld();
        w.Source.Json["TimerCommandsInterval"] = 0;
        w.Source.Json["RunTimersOnlyWhenLive"] = false;
        w.Source.Json["DelimitedArgumentsSeparator"] = "";
        w.Source.Json["TwitchUpcomingAdCommandTriggerAmount"] = 3;
        w.Source.Json["DeleteChatCommandsWhenRun"] = true;
        w.Source.Json["IncludeUsernameWithRequirementErrors"] = true;
        var plan = await PlanAsync(w);
        var options = plan.Items.Where(i => i.Group == MoveGroup.Settings && i.Kind == "Setting" && i.Name != "Settings you did not use").ToList();
        Assert.Equal(6, options.Count);
        Assert.All(options, i => Assert.True(i.Status == ProfileImportStatus.Skipped && i.Why.Length > 0, i.Name));
    }

    [Fact]
    public async Task Empty_dates_and_untouched_settings_do_not_fill_the_report()
    {
        await using var w = new ImportWorld();
        w.Source.Json["BackupWarningLastShown"] = "0001-01-01T00:00:00+00:00";
        w.Source.Json["SettingsLastBackup"] = "0001-01-01T00:00:00Z";
        w.Source.Json["TimerCommandsInterval"] = 10;
        w.Source.Json["RunTimersOnlyWhenLive"] = true;
        w.Source.Json["DelimitedArgumentsSeparator"] = "|";
        w.Source.Json["TwitchUpcomingAdCommandTriggerAmount"] = 5;
        w.Source.Json["GiveawayRequireClaim"] = true;
        w.Source.Json["GiveawayCommand"] = "giveaway";
        w.Source.Json["MaxMessagesInChat"] = 100;
        w.Source.Json["DeleteChatCommandsWhenRun"] = false;
        w.AddChat("Simple", "simple", [ImportWorld.Say("hello")]);
        var plan = await PlanAsync(w);
        Assert.DoesNotContain(plan.Items, i => i.Group == MoveGroup.Settings && i.Kind == "Setting" && i.Name != "Settings you did not use");
        Assert.Equal(0, plan.Report.LeftBehindCount);
    }

    [Fact]
    public async Task Every_other_setting_has_a_reason()
    {
        await using var w = new ImportWorld();
        var rows = SourceDetailRow.All.Values.Where(r => r.Type == Settings && r.Decision != "moved" && !Parts.Contains(r.Field)).ToList();
        foreach (var row in rows)
            if (SourceDetailBench.Vary(Settings, [], new Dictionary<string, string>(), f => f != row.Field).Select(c => c.After[row.Field]).FirstOrDefault() is { } value) w.Source.Json[row.Field] = value.DeepClone();
        var plan = await PlanAsync(w);

        var named = SourceSchema.Find(Settings)!.Fields.Keys.ToHashSet();
        var items = plan.Items.Where(i => i.Group == MoveGroup.Settings && i.Name is not ("Settings you did not use" or "Auto-moderation")).ToList();
        Assert.Equal(plan.Profile.Settings.Count(s => rows.Any(r => r.Field == s.Key)), items.Count(i => i.Kind == "Setting"));
        Assert.All(items, i => Assert.True(i.Status == ProfileImportStatus.Skipped && i.Why.Length > 0 && i.Reasons.Count > 0, i.Name));
        Assert.All(items, i => Assert.DoesNotContain(i.Name, named));
    }

    [Fact]
    public async Task What_was_never_changed_is_one_line_and_a_switch_that_was_turned_off_is_not_in_it()
    {
        await using var w = World();
        w.Source.Json["YouTubeOnlyPublicVideos"] = true;
        w.Source.Json["MaxMessagesInChat"] = 100;
        w.Source.Json["RunTimersOnlyWhenLive"] = false;
        var plan = await PlanAsync(w);
        Assert.DoesNotContain(plan.Items, i => i.Name is "You tube only public videos" or "Max messages in chat");
        Assert.Contains(plan.Items, i => i.Name == "Run timers only when live" && i.Status == ProfileImportStatus.Inside);
    }

    [Theory]
    [InlineData("Counters", "wins", "CounterModel", """{"Name":"wins","Amount":7}""")]
    [InlineData("HotKeys", "a", "HotKeyConfiguration", """{"CommandID":"@","Trigger":0,"VirtualKey":112,"Modifiers":1}""")]
    public async Task Every_detail_of_a_counter_and_a_hotkey(string list, string key, string type, string json)
    {
        await using var w = World();
        var ids = new Dictionary<string, string> { ["CommandID"] = w.Source.Commands[1].Id };
        var item = JsonNode.Parse(json.Replace("@", w.Source.Commands[0].Id))!.AsObject();
        async Task<string> With(JsonObject one)
        {
            w.Source.Json[list] = new JsonObject { [key] = one.DeepClone() };
            var plan = await PlanAsync(w);
            return Print(plan) + string.Join('\n', Said(plan));
        }
        var before = await With(item);
        foreach (var one in SourceDetailBench.Vary(type, item, ids))
        {
            Assert.True(await With(one.After) != before || SourceDetailRow.All[one.Row].Why.Length > 0, one.Name);
            Assert.Contains(SourceDetailRow.All[one.Row].Decision, new[] { "moved", "told" });
        }
    }

    [Fact]
    public async Task The_time_after_which_a_widget_loaded_again_is_named()
    {
        await using var w = World();
        w.Source.Json["OverlayWidgetsV3"] = new JsonArray(new JsonObject
        {
            ["Name"] = "Hello", ["IsEnabled"] = true, ["RefreshTime"] = 30, ["Item"] = new JsonObject { ["$type"] = Space + "OverlayTextV3Model, Other", ["ID"] = Bag, ["Type"] = 0, ["Text"] = "Hi" },
        });
        var item = (await PlanAsync(w)).Items.Single(i => i.Name == "Hello");
        Assert.Contains("Not brought over: refresh time.", item.Notes);
        Assert.Contains(item.Reasons, r => r.Text == "Not brought over: refresh time.");
    }

    /// <summary>One reason stands for all of an item that Cuebot has no place for.</summary>
    [Fact]
    public async Task Lists_that_stay_behind_say_why()
    {
        await using var w = World();
        var json = w.Source.Json;
        json["StreamPass"] = new JsonObject { [Pass] = new JsonObject { ["ID"] = Pass, ["Name"] = "Season", ["MaxLevel"] = 9 } };
        json["RedemptionStoreProducts"] = new JsonObject { [Apple] = new JsonObject { ["ID"] = Apple, ["Name"] = "Sticker" } };
        json["RedemptionStorePurchases"] = new JsonArray(new JsonObject { ["ID"] = Bag, ["ProductID"] = Apple });
        json["PreMadeChatCommandSettings"] = new JsonArray(new JsonObject { ["Name"] = "Uptime", ["IsEnabled"] = true });
        json["UserTitles"] = new JsonArray(new JsonObject { ["Name"] = "Hero", ["UserRole"] = 600 });
        json["SerialDevices"] = new JsonArray(new JsonObject { ["PortName"] = "COM3", ["BaudRate"] = 9600 });
        json["OverlayWidgets"] = new JsonArray(new JsonObject { ["Name"] = "Old one", ["IsEnabled"] = true, ["Item"] = new JsonObject { ["$type"] = Space + "OverlayTextItemModel, Other", ["Text"] = "Hi" } });
        var items = (await PlanAsync(w)).Items;
        foreach (var name in new[] { "Bag", "Season", "Sticker", "Shop purchases", "Built-in chat commands", "User titles", "Serial devices", "Old one" })
            Assert.Contains(items, i => i.Name == name && i.Status == ProfileImportStatus.Skipped && i.Why.Length > 0 && i.Outcome > MoveOutcome.Differs);
    }
}
