using System.Text.Json.Nodes;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Core.Subathon;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;
using TimerState = Cuebot.Core.Subathon.TimerState;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class OverlayImportTests : IAsyncLifetime
{
    private const string Place = "'Width':500,'Height':80,'PositionType':2,'XPosition':30,'YPosition':40";
    private const string Style = "'FontName':'Bebas Neue','FontSize':40,'FontColor':'#112233','Bold':true,'TextAlignment':0," + Place;
    private readonly ImportWorld _w = new();
    private readonly string _page = Id(1);

    private ImportHost Host => _w.Host;
    private OverlayStore Overlays => Host.Get<OverlayStore>();
    private Overlay Overlay => Assert.Single(Overlays.All());

    public Task InitializeAsync()
    {
        _w.Source.Json["OverlayEndpointsV3"] = new JsonArray(new JsonObject { ["ID"] = _page, ["Name"] = "Main", ["HTML"] = "{HTML}" });
        _w.Source.Json["OverlayWidgetsV3"] = new JsonArray();
        return Task.CompletedTask;
    }

    public Task DisposeAsync() => _w.DisposeAsync().AsTask();

    private static string Id(int number) => $"00000000-0000-4000-8000-{number:D12}";

    private JsonObject Add(string type, int number, string fields, string name = "Mine", int id = 10)
    {
        var item = JsonNode.Parse("{" + fields.Replace('\'', '"') + "}")!.AsObject();
        item["$type"] = Space + "Overlay" + type + "V3Model, Other";
        (item["ID"], item["OverlayEndpointID"], item["Type"]) = (Id(id), _page, number);
        _w.Source.Json["OverlayWidgetsV3"]!.AsArray().Add(new JsonObject { ["Name"] = name, ["IsEnabled"] = true, ["Item"] = item });
        return item;
    }

    private JsonObject Data(OverlayLayer layer) => WidgetCode.ParseObject(Host.Get<WidgetCodeStore>().Read(layer.ElementId!.Value).Data);
    [Fact]
    public async Task Secrets_in_widget_code_and_settings_do_not_reach_files_logs_reports_or_exports()
    {
        const string marker = "SamplePrivateValue123456789";
        var widget = Add("Custom", 999, "");
        widget["HTML"] = "<p>https://discord.com/api/webhooks/123/" + marker + "</p>";
        widget["CSS"] = "body{background:url(https://streamelements.com/overlay/" + marker + ")}";
        widget["Javascript"] = "const token = '" + marker + "';";
        Add("Image", 1, "", "Image", 11)["FilePath"] = "https://example.invalid/media?token=" + marker;
        var source = await _w.ReadAsync();
        var report = MoveReportBuilder.Build(source);
        await Host.ImportAsync(source);
        var texts = new List<string> { Host.State(), MoveReportText.Text(report), MoveReportText.Html(report), MoveReportText.Anonymous(report) };
        texts.AddRange(Host.Log.Recent().Select(e => e.ToString()));
        texts.AddRange(Directory.GetFiles(Host.Folder, "*", SearchOption.AllDirectories).Select(ImportWorld.ReadShared));
        using var file = new MemoryStream();
        Host.Get<Cuebot.Core.Overlays.Sharing.OverlayPackages>().ExportOverlay(Overlay.Id, file, includeCustomCode: true);
        using var package = new System.IO.Compression.ZipArchive(file, System.IO.Compression.ZipArchiveMode.Read);
        foreach (var entry in package.Entries)
        {
            using var reader = new StreamReader(entry.Open());
            var text = await reader.ReadToEndAsync();
            Assert.DoesNotContain(Overlay.Token, text);
            texts.Add(text);
        }
        Assert.DoesNotContain(texts, text => text.Contains(marker, StringComparison.Ordinal));
        Assert.DoesNotContain(Overlay.Layers, l => l.Visible);
    }

    [Fact]
    public async Task Thousands_of_widgets_are_imported_in_layer_order_and_do_not_change_on_repeat()
    {
        var updates = 0;
        Overlays.Changed += _ => updates++;
        for (var i = 0; i < 2000; i++) Add("Text", 0, $"'Text':'{i}'", "Text", i + 10)["Layer"] = 2000 - i;
        var source = await _w.ReadAsync();
        var plan = Host.Import.Planner.Plan(source);
        Assert.Equal(2000, plan.Items.Count(i => i.Kind == "Widget" && i.IsWritten));
        await Host.Import.ApplyAsync(plan);
        var layers = Overlay.Layers;
        Assert.Equal(2000, layers.Count);
        Assert.Equal("1999", layers[0].Settings!["text"]!.ToString());
        Assert.Equal("0", layers[^1].Settings!["text"]!.ToString());
        Assert.InRange(updates, 1, 2);
        Assert.False(Host.Import.Planner.Plan(source).HasChanges);
    }

    [Fact]
    public async Task A_missing_widget_id_cannot_bind_to_another_widget_by_position()
    {
        Add("Text", 0, "'Text':'A'").Remove("ID");
        var item = (await _w.ImportAsync()).Plan.Items.Single(i => i.Kind == "Widget");
        Assert.Equal(ProfileImportStatus.Skipped, item.Status);
        Assert.Contains(item.Reasons, r => r.Text == item.Why);
    }

    [Fact]
    public async Task A_step_with_two_different_overlay_targets_never_changes_the_wrong_one()
    {
        Add("PersistentTimer", 8, "'InitialAmount':60", "Clock", 10);
        Add("Goal", 11, "'Segments':[{'Name':'Finish','Amount':10}]", "Goal", 11);
        _w.AddChat("Both", "both", [Step("OverlayActionModel", 5, new()
        {
            ["PersistentTimerID"] = Id(10), ["TimeAmount"] = "30", ["GoalID"] = Id(11), ["GoalAmount"] = "2",
        })]);
        var item = (await _w.ImportAsync()).Plan.Items.Single(i => i.Name == "Both");
        Assert.Equal("note", ServiceStepTable.Show(Host.Action("Both").SubActions.Single()));
        Assert.Contains(item.Reasons, r => r.Outcome >= MoveOutcome.NeedsYou);
    }

    [Fact]
    public async Task Every_service_mode_reaches_the_report_and_import_through_the_reader()
    {
        var catalog = ProfileDestinationCatalog.Default;
        var entries = catalog.ByArea[DestinationArea.Action].Where(e =>
            int.Parse(e.Key.Split(':')[0], System.Globalization.CultureInfo.InvariantCulture) is 5 or 14 or 18 or 19 or >= 23 and <= 36 or >= 41 and <= 47 or >= 49 and <= 57).ToList();
        Assert.Equal(295, entries.Count);
        var seen = new HashSet<string>();
        _w.Source.Json["DefaultStreamingSoftware"] = 1;
        Add("PersistentTimer", 8, "'InitialAmount':60", "Clock", 10);
        Add("Goal", 11, "'Segments':[{'Name':'Next','Amount':10}]", "Goals", 11);
        foreach (var row in ServiceStepWorld.All) Chat(row.Step());
        foreach (var target in new[] { 2, 5 })
            Chat(Step("StreamingSoftwareActionModel", 18, new() { ["StreamingSoftwareType"] = target, ["ActionType"] = 0, ["ItemName"] = "Game" }));
        Chat(Step("StreamingSoftwareActionModel", 18, new() { ["StreamingSoftwareType"] = 1, ["ActionType"] = 17, ["ItemName"] = "Game" }));
        Chat(Step("VelumAvatarsActionModel", 57, new()));
        foreach (var number in new[] { 0, 1, 2, 3, 4, 5, 6, 18 })
        {
            var type = catalog.LookupOverlayWidget(number).Key.Split(':')[1];
            OverlayAction(new() { ["OverlayItemV3"] = new JsonObject { ["$type"] = $"Overlay{type}V3Model", ["Type"] = number } });
        }
        foreach (var field in new[] { "WidgetID", "StreamBossID", "EndCreditsID", "EventListID", "WheelID", "RunWidgetFunctionID" })
            OverlayAction(new() { [field] = Id(10) });
        OverlayAction(new() { ["EndCreditsID"] = Id(10), ["EndCreditsSectionID"] = Id(11) });
        OverlayAction(new() { ["GoalID"] = Id(11), ["GoalAmount"] = "5" });
        OverlayAction(new() { ["PersistentTimerID"] = Id(10), ["TimeAmount"] = "5" });
        OverlayAction(new() { ["PersistentTimerID"] = Id(10), ["PauseUnpausePersistentTimer"] = true });

        var source = await _w.ReadAsync();
        var rules = new StepDestinations(catalog, 1, source.Widgets);
        var items = (await Host.ImportAsync(source)).Plan.Items.Where(i => i.Group == MoveGroup.ChatCommands).ToDictionary(i => i.Name);
        foreach (var command in source.Commands)
        {
            var step = Assert.Single(command.Steps);
            var item = items[command.Name];
            var matches = rules.Find(step);
            foreach (var entry in matches.Where(e => e.IsKnown)) seen.Add(entry.Key);
            var note = matches.Any(e => !e.IsKnown || e.Status is DestinationStatus.Kept or DestinationStatus.Secret or DestinationStatus.Planned)
                || rules.Checks(step).Any(c => c.Blocks);
            Assert.Equal((command.Name, note), (command.Name, ServiceStepTable.Show(Host.Action(command.Name).SubActions.Single()) == "note"));
            Assert.Equal(note, item.Placeholders.Count != 0);
            Assert.All(item.Placeholders, reason => Assert.Contains(item.Reasons, r => reason.EndsWith(r.Text, StringComparison.Ordinal)));
        }
        Assert.Empty(entries.Select(e => e.Key).Except(seen));

        void Chat(JsonObject step)
        {
            var name = "command" + _w.Source.Commands.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
            _w.AddChat(name, name, [step]);
        }
        void OverlayAction(JsonObject fields) => Chat(Step("OverlayActionModel", 5, fields));
    }

    [Fact]
    public async Task Wheel_maps_prize_and_fallback_to_locked_actions_and_discards_page_code()
    {
        var prize = _w.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Prize", ["IsEmbedded"] = true }, [ImportWorld.Say("$outcomename")]);
        var other = _w.AddChat("Other", "other", [ImportWorld.Say("Hello")]);
        Add("Wheel", 17, $"'Size':650,'EqualProbabilityForOutcomes':true,'Javascript':'doNotLoad()', 'DefaultOutcomeCommand':'{other}'," +
            $"'Outcomes':[{{'Name':'A','Color':'#112233','CommandID':'{prize}'}},{{'Name':'B'}},{{'Name':'C'}}]");
        _w.AddChat("Spin", "spin", [Step("OverlayActionModel", 5, new() { ["WheelID"] = Id(10) })]);
        var source = await _w.ReadAsync();
        var plan = (await Host.ImportAsync(source)).Plan;
        var layer = Assert.Single(Overlay.Layers);
        Assert.Equal(650, layer.Width);
        var wheel = Cuebot.Core.Overlays.Wheels.Wheel.From(Host.Get<ElementStore>().Get(layer.ElementId!.Value))!;
        Assert.Equal([33.34m, 33.33m, 33.33m], wheel.Prizes.Select(p => p.Chance));
        Assert.Equal(Host.Action("Prize").Id, wheel.Prizes[0].Action);
        Assert.Equal(Host.Action("Other").Id, wheel.Fallback);
        Assert.False(Host.Action("Prize").Enabled);
        Assert.True(Host.Action("Prize").Review!.FromProfile);
        var spin = Assert.Single(Host.Action("Spin").SubActions);
        Assert.Equal("wheel.spin", spin.Type);
        Assert.Equal(layer.ElementId.ToString(), spin.Parameters["wheel"]);
        Assert.DoesNotContain("doNotLoad", Host.Get<WidgetCodeStore>().Read(layer.ElementId.Value).Js);
        Assert.Contains(plan.Items.Single(i => i.Kind == "Widget").Notes, note => note.Contains("changed page code"));
        Assert.False(Host.Import.Planner.Plan(source).HasChanges);
    }

    [Fact]
    public async Task Import_and_undo_wait_until_nobody_has_a_spin_open()
    {
        Add("Wheel", 17, "'EqualProbabilityForOutcomes':true,'Outcomes':[{'Name':'A'},{'Name':'B'}]");
        var source = await _w.ReadAsync();
        await Host.ImportAsync(source);
        var wheels = Host.Get<Cuebot.Core.Overlays.Wheels.WheelService>();
        var id = Assert.Single(Overlay.Layers).ElementId!.Value;
        wheels.SpinWheel(id, new("twitch", "1", "Ann"));
        _w.AddChat("Later", "later", [ImportWorld.Say("Hi")]);
        var newer = Host.Import.Planner.Plan(await _w.ReadAsync());
        var before = Host.State();
        var refused = await Assert.ThrowsAsync<ImportFailedException>(() => Host.Import.ApplyAsync(newer));
        Assert.Contains("prize wheel", refused.Message);
        Assert.Contains("prize wheel", (await Assert.ThrowsAsync<ImportFailedException>(Host.Import.UndoAsync)).Message);
        Assert.Equal(before, Host.State());
        Host.Get<ElementStore>().Delete(id);   // the spin on screen still counts
        Assert.True(wheels.IsOpen);
    }

    [Theory]
    [InlineData("'Outcomes':[{'Name':'A','Probability':50},{'Name':'B','Probability':40}]")]
    [InlineData("'Outcomes':[{'Name':'A','Probability':-10},{'Name':'B','Probability':110}]")]
    [InlineData("'Outcomes':[{'Name':'A','Probability':'NaN'},{'Name':'B','Probability':100}]")]
    [InlineData("'Outcomes':[{'Name':'A','Probability':33.333},{'Name':'B','Probability':66.667}]")]
    [InlineData("'Outcomes':[{'Name':'A','Probability':1e300},{'Name':'B','Probability':0}]")]
    [InlineData("'Outcomes':[{'Name':'A','Probability':50,'Modifier':-5},{'Name':'B','Probability':50}]")]
    [InlineData("'Outcomes':[{'Name':'A','Probability':100}]")]
    public async Task A_wheel_whose_chances_do_not_fit_stays_behind_and_the_report_says_the_same(string fields)
    {
        Add("Wheel", 17, fields);
        _w.AddChat("Spin", "spin", [Step("OverlayActionModel", 5, new() { ["WheelID"] = Id(10) })]);
        var source = await _w.ReadAsync();
        var report = MoveReportText.Text(MoveReportBuilder.Build(source));
        var plan = (await Host.ImportAsync(source)).Plan;
        var item = plan.Items.Single(i => i.Kind == "Widget");
        Assert.Equal(ProfileImportStatus.Skipped, item.Status);
        Assert.False(string.IsNullOrWhiteSpace(item.Why));
        Assert.Contains(item.Why!, report);
        Assert.False(Host.Action("Spin").Enabled);
        Assert.DoesNotContain(Host.Action("Spin").SubActions, s => s.Type == "wheel.spin");
    }

    [Fact]
    public async Task A_missing_prize_keeps_the_wheel_off_and_cannot_select_the_fallback()
    {
        var fallback = _w.AddChat("Other", "other", [ImportWorld.Say("Hello")]);
        Add("Wheel", 17, $"'DefaultOutcomeCommand':'{fallback}','Outcomes':[" +
            $"{{'Name':'First','Probability':60,'Modifier':-5,'CommandID':'{Id(99)}'}}," +
            "{'Name':'Second','Probability':40,'Modifier':5}]");
        var source = await _w.ReadAsync();
        var report = MoveReportText.Text(MoveReportBuilder.Build(source));
        var item = (await Host.ImportAsync(source)).Plan.Items.Single(i => i.Kind == "Widget");
        var warning = Assert.Single(item.KeptOff, text => text.Contains("prize action is missing"));
        Assert.Contains(warning, report);
        var layer = Assert.Single(Overlay.Layers);
        Assert.False(layer.Visible);
        var wheel = Cuebot.Core.Overlays.Wheels.Wheel.From(Host.Get<ElementStore>().Get(layer.ElementId!.Value))!;
        Assert.Equal([60m, 40m], wheel.Prizes.Select(p => p.Chance));
        Assert.Equal([-5m, 5m], wheel.Prizes.Select(p => p.Change));
        Assert.Equal(Guid.Empty, wheel.Prizes[0].Action);
        Assert.Equal(Host.Action("Other").Id, wheel.Fallback);
    }

    [Fact]
    public async Task Every_widget_kind_has_a_matching_report_and_import_decision()
    {
        var entries = ProfileDestinationCatalog.Default.ByArea[DestinationArea.OverlayWidget];
        Assert.Equal(24, entries.Count);
        foreach (var entry in entries)
        {
            var number = int.Parse(entry.Key.Split(':')[0], System.Globalization.CultureInfo.InvariantCulture);
            var fields = number switch
            {
                0 => "'Text':'Hello'",
                1 or 2 => "'FilePath':'https://example.invalid/media'",
                4 or 998 or 999 => "'Javascript':'hello()'",
                8 => "'InitialAmount':60",
                9 => "'Displays':{'2':{'Type':2,'IsEnabled':true}}",
                11 => "'Segments':[{'Name':'Finish','Amount':10}]",
                16 => "'LeaderboardType':2",
                17 => "'EqualProbabilityForOutcomes':true,'Outcomes':[{'Name':'A'},{'Name':'B'}]",
                20 => "'UseWithTwitchPolls':true",
                _ => "",
            };
            Add(entry.Key.Split(':')[1], number, fields, entry.Key, number + 100);
        }
        var items = (await _w.ImportAsync()).Plan.Items.Where(i => i.Kind == "Widget").ToDictionary(i => i.Name);
        Assert.Equal(entries.Count, items.Count);
        foreach (var entry in entries)
        {
            var item = items[entry.Key];
            var kept = item.Status == ProfileImportStatus.Skipped;
            Assert.Equal(kept, Overlay.Layers.All(l => l.Name != item.Name));
            if (kept) Assert.Contains(item.Reasons, r => r.Text == item.Why);
            else Assert.All(item.Notes.Concat(item.KeptOff), text => Assert.Contains(item.Reasons, r => text == r.Text));
            Assert.Equal((entry.Key, entry.Status is DestinationStatus.Kept or DestinationStatus.LeftOut or DestinationStatus.Planned), (entry.Key, kept));
        }
    }

    [Fact]
    public async Task A_changed_script_is_hidden_before_the_overlay_can_reload_it()
    {
        var widget = Add("Custom", 999, "'Javascript':'first()'");
        await _w.ImportAsync();
        Overlays.Update(Overlay.Id, o => o.Layers.Single().Visible = true);
        var shownAtReload = false;
        Host.Get<WidgetCodeStore>().Changed += id => shownAtReload |= Overlay.Layers.Any(l => l.Visible && l.ElementId == id);
        widget["Javascript"] = "second()";
        await _w.ImportAsync();
        Assert.False(shownAtReload);
        Assert.False(Overlay.Layers.Single().Visible);
        await Host.Import.UndoAsync();
        Assert.False(Overlay.Layers.Single().Visible);
    }

    [Fact]
    public async Task Imported_code_waits_for_approval_and_approving_is_not_an_edit()
    {
        var widget = Add("Custom", 999, "'Javascript':'first()'", "Own", 10);
        Add("Chat", 12, Style, "Chat", 11);
        await _w.ImportAsync();
        var library = Host.Get<WidgetLibrary>();
        var own = Overlay.Layers.Single(l => l.Name == "Own");
        Assert.True(own.CodeNeedsApproval);
        Assert.NotNull(Host.Get<ElementStore>().Get(own.ElementId!.Value)!.Review);
        var chat = Overlay.Layers.Single(l => l.Name == "Chat");
        Assert.False(chat.CodeNeedsApproval);
        Assert.Null(Host.Get<ElementStore>().Get(chat.ElementId!.Value)!.Review);
        Assert.True(library.MayRun(chat));

        // Showing it approves nothing.
        Overlays.Update(Overlay.Id, o => o.Layers.Single(l => l.Name == "Own").Visible = true);
        own = Overlay.Layers.Single(l => l.Name == "Own");
        Assert.False(library.MayRun(own));
        Assert.True(library.Review.Approve(own, library.Review.Read(own).Hash));

        // The same backup again: nothing to do, and the approval stays.
        Assert.False((await _w.ImportAsync()).Plan.HasChanges);
        Assert.True(library.MayRun(Overlay.Layers.Single(l => l.Name == "Own")));

        // Other code from a new backup waits again, and so does the old code after an undo that brings it back.
        widget["Javascript"] = "second()";
        await _w.ImportAsync();
        own = Overlay.Layers.Single(l => l.Name == "Own");
        Assert.Equal("second()", library.Review.Read(own).Code.Js);
        Assert.False(library.MayRun(own));
    }

    [Fact]
    public async Task An_undo_brings_back_the_approval_of_exactly_the_code_it_brings_back()
    {
        var widget = Add("Custom", 999, "'Javascript':'first()'", "Own", 10);
        await _w.ImportAsync();
        var library = Host.Get<WidgetLibrary>();
        Assert.True(library.Review.Approve(Overlay.Layers.Single(), library.Review.Read(Overlay.Layers.Single()).Hash));
        widget["Javascript"] = "second()";
        await _w.ImportAsync();
        Assert.False(library.MayRun(Overlay.Layers.Single()));
        await Host.Import.UndoAsync();
        Assert.Equal("first()", library.CodeToRun(Overlay.Layers.Single())?.Js);
    }

    [Fact]
    public async Task A_layer_from_an_import_before_approvals_existed_is_locked_by_the_next_import()
    {
        Add("Custom", 999, "'Javascript':'first()'", "Own", 10);
        await _w.ImportAsync();
        var store = Host.Get<IEnumerable<IImportStore>>().Single(s => s.Kind == "overlay");
        var key = "layer/" + Overlay.Layers.Single().Id.ToString("D");
        string Print() => store.Print(store.Read([key])[key]);
        var locked = Print();
        Host.Get<ElementStore>().Update(Overlay.Layers.Single().ElementId!.Value, e => e.Review = null);
        Overlays.Update(Overlay.Id, o => o.Layers.Single().CodeNeedsApproval = false);
        Assert.Null(Overlays.TrySave() ?? Host.Get<ElementStore>().TrySave());
        CopyWithCode("older");
        // The import records of that time know the layer without the lock.
        var ledger = Path.Combine(Path.GetDirectoryName(Host.Folder)!, "older", "import-ledger.json");
        Assert.Contains(locked, File.ReadAllText(ledger));
        File.WriteAllText(ledger, File.ReadAllText(ledger).Replace(locked, Print(), StringComparison.Ordinal));

        var older = _w.Open("older");
        OverlayLayer Layer() => Assert.Single(Assert.Single(older.Get<OverlayStore>().All()).Layers);
        Assert.True(older.Get<WidgetLibrary>().MayRun(Layer()));
        await older.ImportAsync(await _w.ReadAsync());
        Assert.False(older.Get<WidgetLibrary>().MayRun(Layer()));
    }

    [Fact]
    public async Task After_a_restart_the_approval_still_stands_and_changed_code_still_waits()
    {
        Add("Custom", 999, "'Javascript':'first()'", "Own", 10);
        Add("Custom", 999, "'Javascript':'other()'", "Other", 11);
        await _w.ImportAsync();
        var library = Host.Get<WidgetLibrary>();
        var own = Overlay.Layers.Single(l => l.Name == "Own");
        Assert.True(library.Review.Approve(own, library.Review.Read(own).Hash));
        CopyWithCode("again");
        CopyWithCode("changed");
        File.WriteAllText(Directory.GetFiles(CodeFolder("changed"), "*.js", SearchOption.AllDirectories).Single(f => File.ReadAllText(f) == "first()"), "changed()");

        var same = _w.Open("again");
        var layers = Assert.Single(same.Get<OverlayStore>().All()).Layers.ToDictionary(l => l.Name);
        Assert.Equal("first()", same.Get<WidgetLibrary>().CodeToRun(layers["Own"])?.Js);
        Assert.False(same.Get<WidgetLibrary>().MayRun(layers["Other"]));

        var changed = _w.Open("changed");
        layers = Assert.Single(changed.Get<OverlayStore>().All()).Layers.ToDictionary(l => l.Name);
        Assert.False(changed.Get<WidgetLibrary>().MayRun(layers["Own"]));
        Assert.Equal("changed()", changed.Get<WidgetLibrary>().Review.Read(layers["Own"]).Code.Js);
    }

    private string CodeFolder(string name) =>
        Path.Combine(Path.GetDirectoryName(Host.Folder)!, name, Path.GetRelativePath(Host.Folder, Host.Get<WidgetCodeStore>().Folder));

    private void CopyWithCode(string name)
    {
        _w.Copy(name);
        var from = Host.Get<WidgetCodeStore>().Folder;
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
        {
            var copy = Path.Combine(CodeFolder(name), Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(copy)!);
            File.Copy(file, copy, overwrite: true);
        }
    }

    [Fact]
    public async Task New_code_cannot_run_on_a_layer_the_streamer_added_from_the_library()
    {
        var widget = Add("Custom", 999, "'Javascript':'first()'");
        await _w.ImportAsync();
        var second = Overlays.Create("Second");
        var element = Overlays.All().First(o => o.Id != second.Id).Layers.Single().ElementId!.Value;
        var copy = Host.Get<WidgetLibrary>().AddFromLibrary(second.Id, element)!;
        widget["Javascript"] = "second()";
        await _w.ImportAsync();
        Assert.Equal("first()", Host.Get<WidgetCodeStore>().Read(copy.ElementId!.Value).Js);
        Assert.True(Overlays.Get(second.Id)!.Layers.Single().Visible);
    }

    [Fact]
    public async Task Changes_to_a_running_timer_keep_its_deadline_and_undo_keeps_the_streamers_layer()
    {
        var timer = Add("PersistentTimer", 8, "'InitialAmount':60", "Timer", 10);
        Add("Goal", 11, "'Segments':[{'Name':'Finish','Amount':10}]", "Goal", 11);
        await _w.ImportAsync();
        var service = Host.Get<SubathonService>();
        var id = service.Timers().Single().Id;
        service.Start(id);
        var deadline = service.Timer(id)!.EndsAt;
        timer["InitialAmount"] = 500;
        Overlays.Update(Overlay.Id, o => o.Layers.Single(l => l.Name == "Goal").X = 123);
        await _w.ImportAsync();
        Assert.Equal(deadline, service.Timer(id)!.EndsAt);
        await Host.Import.UndoAsync();
        Assert.Equal(deadline, service.Timer(id)!.EndsAt);
        Assert.Equal(123, Overlay.Layers.Single(l => l.Name == "Goal").X);
    }

    [Fact]
    public async Task Undo_preserves_the_streamers_goal_progress_and_manual_time_changes()
    {
        Add("PersistentTimer", 8, "'InitialAmount':60", "Timer", 10);
        Add("Goal", 11, "'Segments':[{'Name':'Finish','Amount':10}]", "Goal", 11);
        await _w.ImportAsync();
        var service = Host.Get<SubathonService>();
        service.SetTime(service.Timers().Single().Id, 120);
        service.AddPoints(service.Goals().Single().Id, 3);
        Assert.Equal(2, service.History(new()).Count);
        await Host.Import.UndoAsync();
        Assert.Equal(2, service.History(new()).Count);
        Assert.Equal(3, Assert.Single(service.Goals()).Points);
        Assert.Equal(120, Assert.Single(service.Timers()).RemainingSeconds);
        Assert.Equal(2, Overlay.Layers.Count);
    }

    [Fact]
    public async Task Very_large_widget_code_is_reported_and_never_written()
    {
        Add("Custom", 999, "")["HTML"] = new string('a', WidgetCode.MaxBytes + 1);
        var item = (await _w.ImportAsync()).Plan.Items.Single(i => i.Kind == "Widget");
        Assert.Equal(ProfileImportStatus.Skipped, item.Status);
        Assert.Contains(item.Reasons, r => r.Text == item.Why);
        Assert.Empty(Overlay.Layers);
    }

    [Fact]
    public async Task Timers_and_goals_with_matching_names_each_show_their_own_progress()
    {
        Add("PersistentTimer", 8, "'InitialAmount':60", "Live", 10);
        Add("PersistentTimer", 8, "'InitialAmount':120", "LIVE", 11);
        Add("Goal", 11, "'Segments':[{'Amount':10}]", "Target", 12);
        Add("Goal", 11, "'Segments':[{'Amount':20}]", "Target", 13);
        await _w.ImportAsync();
        var service = Host.Get<SubathonService>();
        Assert.Equal(["Live", "LIVE (2)"], service.Timers().Select(t => t.Name));
        Assert.Equal(["Target", "Target (2)"], service.Goals().Select(g => g.Name));
        Assert.Equal(["Live", "LIVE (2)", "Target", "Target (2)"], Overlay.Layers.Select(l => (Data(l)["timer"] ?? Data(l)["goal"])!.ToString()));
        Assert.False((await _w.ImportAsync()).Plan.HasChanges);
    }

    [Fact]
    public async Task Unnamed_goals_keep_their_thresholds()
    {
        Add("Goal", 11, "'Segments':[{'Amount':10},{'Name':'Finish','Amount':25}]");
        await _w.ImportAsync();
        Assert.Equal([10d, 35d], Host.Get<SubathonService>().Goals().Single().Steps.Select(s => s.Points));
    }

    [Theory]
    [InlineData("PersistentTimer", 8, "'InitialAmount':1e100")]
    [InlineData("Goal", 11, "'Segments':[{'Name':'A','Amount':1e308},{'Name':'B','Amount':1e308}]")]
    public async Task Impossible_amounts_are_reported_before_a_timer_or_goal_is_created(string type, int number, string fields)
    {
        Add(type, number, fields);
        var item = (await _w.ImportAsync()).Plan.Items.Single(i => i.Kind == "Widget");
        Assert.Equal(ProfileImportStatus.Skipped, item.Status);
        Assert.Contains(item.Reasons, r => r.Text == item.Why);
        Assert.Empty(Overlay.Layers);
    }


    // One row for each kind of widget that comes over: its settings, what it becomes, and the differences told.
    [Theory]
    [InlineData("Label", 9, "'Displays':{'2':{'Type':2,'IsEnabled':true,'Format':'New: {Username}!'}}", "label", "{'type':'follower','show':'latest','prefix':'New: ','suffix':'!','fontSize':40,'fontWeight':'700','align':'left','fontFamily':'Bebas Neue','textColor':'#112233'}")]
    [InlineData("Label", 9, "'Displays':{'7':{'Type':7,'IsEnabled':true,'Format':'{Username} - {Amount}'},'8':{'Type':8,'IsEnabled':true}}", "label", "{'type':'tip','show':'latestAmount'}", "several texts in turn")]
    [InlineData("StreamBoss", 10, "'BaseHealth':5000,'KillBonusHealth':250,'SelfHealingMultiplier':1,'FollowAmount':5,'TwitchSubscriptionsAmount':{'1':100,'2':200,'3':500},'TwitchBitsAmount':2,'KickKicksAmount':2,'RaidPerViewAmount':3,'HealthColor':'red'", "hypeboss", "{'startHp':5000,'hpIncrease':250,'selfHeal':true,'perFollow':5,'perSub':100,'perBit':2,'perRaider':3,'hpColor':'red'}", "damage of tier 1")]
    [InlineData("Goal", 11, "'GoalType':2,'Segments':[{'Name':'Next','Amount':500}],'ProgressColor':'#00ff00'", "goal", "{'type':'follower','title':'Next','goal':500,'period':'total','measure':'count','barColor':'#00ff00'}", "counts all platforms")]
    [InlineData("Goal", 11, "'GoalType':0,'SegmentType':0,'Segments':[{'Name':'One','Amount':10},{'Name':'Two','Amount':20}],'FollowAmount':1", "goalladder", "{'goal':'Mine'}")]
    [InlineData("Chat", 12, "'AddMessagesToTop':true,'MessageRemovalTime':30,'HideExclamationMessages':true,'UsernamesToIgnore':['one','two'],'BackgroundColor':'#000000'", "", "{'direction':'top','hideAfter':30,'hideCommands':true,'ignoredUsers':'one, two','background':'#000000','showAlerts':false}")]
    [InlineData("EndCredits", 13, "'RunEndlessly':true,'Header':{'Text':'Thanks'},'Sections':[{'Type':21}]", "credits", "{'title':'Thanks','loop':true,'nameSize':40}", "speed", "fills the whole overlay")]
    [InlineData("EndCredits", 13, "'Sections':[{'Type':60},{'Type':900}]", "credits", "{'loop':false}", "speed", "cannot tell what it showed", "other parts stay behind", "fills the whole overlay")]
    [InlineData("EventList", 15, "'Follows':true,'KickSubscriptions':true,'TotalToShow':9,'AddToTop':true", "eventlist", "{'showFollower':true,'showSubscriber':true,'showRaid':false,'maxItems':9,'direction':'top'}", "writes the lines")]
    [InlineData("Leaderboard", 16, "'LeaderboardType':2,'TwitchBitsDataRange':1,'TotalToShow':5,'Header':{'Text':'Top'}", "topspenders", "{'period':'week','platform':'Twitch','count':5,'title':'Top'}", "all spending on Twitch")]
    [InlineData("PersistentEmoteEffect", 19, "'AnimationType':1,'PerEmoteShown':4,'EmoteWidth':50,'Duration':8", "emoterain", "{'style':'float','perMessage':4,'size':50,'duration':8,'command':'','alertBursts':false}", "fills the whole overlay")]
    [InlineData("PersistentEmoteEffect", 19, "'AnimationType':4", "emoterain", "{'style':'rain'}", "fall like rain", "fills the whole overlay")]
    [InlineData("Poll", 20, "'UseWithTwitchPolls':true,'BarColor':'#abcdef'", "poll", "{'show':'poll','source':'twitch','barColor':'#abcdef','textSize':40}")]
    [InlineData("GameQueue", 14, "'TotalToShow':1,'BackgroundColor':'#000000','BorderColor':'red'", "viewerqueue", "{'title':'','joinText':'','maxItems':1,'showNumbers':false,'textSize':40,'textColor':'#112233','bold':true,'align':'left','background':'#000000','borderColor':'red'}", "in one box")]
    [InlineData("PersistentTimer", 8, "'InitialAmount':3600", "subathon", "{'timer':'Mine','timeSize':40,'timeColor':'#112233'}", "waits until you start it")]
    public async Task A_widget_becomes_the_widget_of_Cuebot(string type, int number, string fields, string kind, string settings, params string[] told)
    {
        Add(type, number, fields + "," + (number == 19 ? Place : Style));
        var item = (await _w.ImportAsync()).Plan.Items.Single(i => i.Kind == "Widget");
        var layer = Assert.Single(Overlay.Layers);
        Assert.Equal(("Mine", OverlayLayerTypes.Custom, true), (layer.Name, layer.Type, layer.Visible));
        Assert.Equal(kind, Host.Get<ElementStore>().Get(layer.ElementId!.Value)!.Settings["builtIn"]?.ToString() ?? "");
        Assert.NotEmpty(Host.Get<WidgetCodeStore>().Read(layer.ElementId.Value).Js);
        Assert.Equal(kind is "credits" or "emoterain" ? (0, 0, 1920, 1080) : (30, 40, 500, 80), (layer.X, layer.Y, layer.Width, layer.Height));
        var data = Data(layer);
        var known = Host.Get<WidgetCodeStore>().Read(layer.ElementId.Value).FieldData();
        foreach (var (name, value) in JsonNode.Parse(settings.Replace('\'', '"'))!.AsObject()) Assert.Equal((name, value!.ToJsonString()), (name, data[name]?.ToJsonString()));
        Assert.All(data, d => Assert.Contains($"\"{d.Key}\"", Host.Get<WidgetCodeStore>().Read(layer.ElementId.Value).Fields));
        Assert.NotEmpty(known);
        Told(item, told);
    }

    [Theory]
    [InlineData("'TotalToShow':3,", 3)]
    [InlineData("", 5)]
    public async Task The_queue_is_as_high_as_all_its_names(string fields, int count)
    {
        System.Globalization.CultureInfo.CurrentCulture = new("de-DE");
        Add("GameQueue", 14, fields + Place);
        await _w.ImportAsync();
        var layer = Assert.Single(Overlay.Layers);
        Assert.Equal((500, 80 * count), (layer.Width, layer.Height));
        Assert.True(Host.Get<WidgetLibrary>().MayRun(layer));
    }

    [Theory]
    [InlineData("Text", 0, "'Text':'Hello'," + Style, "text", "{'text':'Hello','font':'Bebas Neue','size':40,'color':'#112233','weight':'700','align':'left'}", true)]
    [InlineData("Text", 0, "'Text':'Now: $streamgame'," + Style, "text", "{'text':'Now: $streamgame'}", false, "does not fill those in")]
    [InlineData("Image", 1, "'FilePath':'https://example.invalid/a.png'," + Place, "image", "{'url':'https://example.invalid/a.png'}", true)]
    [InlineData("Image", 1, "'FilePath':'C:\\\\Users\\\\Somebody\\\\a.png'," + Place, "image", "{'url':''}", false, "Choose the image again in the overlay: a.png")]
    [InlineData("Video", 2, "'FilePath':'https://example.invalid/a.mp4','Loop':true,'Volume':0.5," + Place, "video", "{'url':'https://example.invalid/a.mp4','loop':true,'muted':false,'volume':50}", true)]
    public async Task Text_and_media_become_layers(string type, int number, string fields, string kind, string settings, bool visible, params string[] told)
    {
        Add(type, number, fields);
        var item = (await _w.ImportAsync()).Plan.Items.Single(i => i.Kind == "Widget");
        var layer = Assert.Single(Overlay.Layers);
        Assert.Equal((kind, visible), (layer.Type, layer.Visible));
        Assert.Empty(Host.Get<ElementStore>().All());
        foreach (var (name, value) in JsonNode.Parse(settings.Replace('\'', '"'))!.AsObject()) Assert.Equal(value!.ToJsonString(), layer.Settings![name]?.ToJsonString());
        Told(item, told);
        Assert.DoesNotContain(item.Notes.Concat(item.KeptOff), t => t.Contains("Somebody", StringComparison.Ordinal));
    }

    /// <summary>The import tells these differences and no others, and the report tells them too.</summary>
    private static void Told(ProfileImportItem item, string[] told)
    {
        // SourceDetailWidgetTests has every detail that is only named.
        string[] import = [.. item.Notes.Concat(item.KeptOff).Where(t => !t.StartsWith("Not brought over: ", StringComparison.Ordinal))];
        Assert.True(told.Length == import.Length, string.Join('\n', import));
        Assert.All(told, words => Assert.Contains(import, t => t.Contains(words, StringComparison.Ordinal)));
        Assert.All(import, t => Assert.Contains(item.Reasons, r => r.Text == t));
        Assert.True(item.Outcome is MoveOutcome.Differs or MoveOutcome.NeedsYou, item.Outcome.ToString());
    }

    [Theory]
    [InlineData("YouTube", 3, "'VideoID':'x'")]
    [InlineData("Wheel", 17, "'Size':1")]
    [InlineData("DiscordReactiveVoice", 21, "'UserWidth':1")]
    [InlineData("Label", 9, "'Displays':{'100':{'Type':100,'IsEnabled':true}}")]
    [InlineData("Label", 9, "'Displays':{'10':{'Type':10,'IsEnabled':true}}")]
    [InlineData("Goal", 11, "'GoalType':1,'Segments':[{'Amount':5}]")]
    [InlineData("Leaderboard", 16, "'LeaderboardType':0")]
    [InlineData("Poll", 20, "'UseWithBetGameCommand':true")]
    [InlineData("HTML", 4, "'HTML':'\\n'")]
    [InlineData("Timer", 5, "'CountUp':true")]
    public async Task A_widget_without_an_equal_is_listed_with_the_reason(string type, int number, string fields)
    {
        Add(type, number, fields);
        var item = (await _w.ImportAsync()).Plan.Items.Single(i => i.Kind == "Widget");
        Assert.Equal(ProfileImportStatus.Skipped, item.Status);
        Assert.True(item.Outcome >= MoveOutcome.NeedsYou, item.Outcome.ToString());
        Assert.Contains(item.Reasons, r => r.Text == item.Why);
        Assert.Empty(Overlay.Layers);
    }

    [Fact]
    public async Task Your_own_code_is_kept_and_hidden()
    {
        Add("Custom", 999, "'HTML':'<b>{Word}</b>','CSS':'b{}','Javascript':'go()','Properties':{'Word':'Hi'}", "Own", 10);
        Add("Chat", 12, "'HTML':'<i>changed</i>'," + Style, "Chat", 11);
        _w.Source.Json["OverlayEndpointsV3"]![0]!["Head"] = "<style>p{}</style>";
        var plan = (await _w.ImportAsync()).Plan;
        var layers = Overlay.Layers.ToDictionary(l => l.Name);
        Assert.Equal(["Chat", "Chat (your code)", "Main (your code)", "Own"], layers.Keys.Order());
        Assert.Equal(["Chat"], layers.Values.Where(l => l.Visible).Select(l => l.Name));
        var own = Host.Get<WidgetCodeStore>().Read(layers["Own"].ElementId!.Value);
        Assert.Equal(("<b>{Word}</b>", "b{}", "go()", "Hi"), (own.Html, own.Css, own.Js, own.FieldData()["Word"]!.ToString()));
        Assert.Contains("p{}", Host.Get<WidgetCodeStore>().Read(layers["Main (your code)"].ElementId!.Value).Html);
        Assert.NotEmpty(plan.Items.Single(i => i.Name == "Own").KeptOff);
        Assert.Contains(plan.Items.Single(i => i.Name == "Chat").Notes, n => n.Contains("second, hidden layer", StringComparison.Ordinal));

        // It is the streamer's to show. A new import of the same backup leaves that alone.
        Overlays.Update(Overlay.Id, o => o.Layers.Single(l => l.Name == "Own").Visible = true);
        Assert.False((await _w.ImportAsync()).Plan.HasChanges);
        Assert.True(Overlay.Layers.Single(l => l.Name == "Own").Visible);
    }

    [Fact]
    public void Standard_code_is_known_by_its_digest_and_only_for_its_own_type()
    {
        const string digest = "03515b2682948b0c9bb65c60cebf6033dfb22d56a8171b935d2f686147d43b72";
        Assert.Empty(StandardWidgetCode.Own(Widget(8, digest)));
        Assert.Equal(["Javascript"], StandardWidgetCode.Own(Widget(9, digest)));
        Assert.Equal(["Javascript"], StandardWidgetCode.Own(Widget(8, new string('0', 64))));

        static SourceWidget Widget(long type, string hash) => new()
        {
            Id = new(SourceSection.Widgets, "x"), Kind = "x", Type = new SourceChoice(type, "x", []), CodeHashes = new Dictionary<string, string> { ["Javascript"] = hash },
            Fields = new SourceFields([new("Item", SourceValue.Of(new SourceFields([new("Javascript", SourceValue.Of("code"))])))]),
        };
    }

    [Fact]
    public async Task The_middle_in_percent_becomes_the_corner_in_pixels_and_lower_layers_come_first()
    {
        Add("Text", 0, "'Text':'top','Layer':5,'PositionType':0,'XPosition':50,'YPosition':25", "Top", 10);
        Add("Text", 0, "'Text':'low','Layer':1,'PositionType':1,'XPosition':10,'YPosition':100,'Width':100,'Height':50", "Low", 11);
        await _w.ImportAsync();
        Assert.Equal([("Low", 142, 1055, 100, 50), ("Top", 660, 210, 600, 120)], Overlay.Layers.Select(l => (l.Name, l.X, l.Y, l.Width, l.Height)));
        Assert.Equal("center", Overlay.Layers[1].Settings!["align"]!.ToString());
    }

    [Fact]
    public async Task Timers_and_goals_come_over_with_their_values_and_the_steps_find_them()
    {
        Add("PersistentTimer", 8, "'InitialAmount':3600,'AllowAdjustmentWhilePaused':true,'TwitchSubscriptionsAmount':{'1':300,'2':600,'3':900},'TwitchBitsAmount':0.5,'DonationAmount':60,'YouTubeSuperChatAmount':30,'YouTubeMembershipsAmount':{'Fan':10}", "Marathon", 10);
        Add("Goal", 11, "'SegmentType':0,'Segments':[{'Name':'One','Amount':10},{'Name':'Two','Amount':20}],'StartingAmountCustom':4", "Subs", 11);
        Add("Goal", 11, "'GoalType':2,'Segments':[{'Amount':10}]", "Follows", 12);
        Step("add", "'PersistentTimerID':'" + Id(10) + "','TimeAmount':'90'");
        Step("pause", "'PersistentTimerID':'" + Id(10) + "','PauseUnpausePersistentTimer':true");
        Step("resume", "'PersistentTimerID':'" + Id(10) + "','PauseUnpausePersistentTimer':false");
        Step("goal", "'GoalID':'" + Id(11) + "','GoalAmount':'2'");
        Step("follows", "'GoalID':'" + Id(12) + "','GoalAmount':'2'");
        Step("nobody", "'PersistentTimerID':'" + Id(99) + "','TimeAmount':'90'");
        var plan = (await _w.ImportAsync()).Plan;

        var service = Host.Get<SubathonService>();
        var timer = Assert.Single(service.Timers());
        Assert.Equal(("Marathon", 3600, 3600, true, TimerState.Stopped), (timer.Name, timer.InitialSeconds, timer.RemainingSeconds, timer.AddWhilePaused, timer.State));
        var v = timer.Values;
        Assert.Equal((300, 600, 900, 50, 60, 30, 10, 0), (v.TwitchTier1, v.TwitchTier2, v.TwitchTier3, v.Per100Bits, v.PerCurrencyUnit, v.MoneyValue("YouTube"), v.YouTubeMembership, v.KickSub));
        var goal = Assert.Single(service.Goals());
        Assert.Equal((4, "One 10, Two 30"), (goal.Points, string.Join(", ", goal.Steps.Select(s => $"{s.Name} {s.Points}"))));

        Assert.Equal($"subathon.addTime(timer={timer.Id}, seconds=90, useMultiplier=false)", Shown("add"));
        Assert.Equal($"subathon.control(timer={timer.Id}, mode=Pause)", Shown("pause"));
        Assert.Equal($"subathon.control(timer={timer.Id}, mode=Resume)", Shown("resume"));
        Assert.Equal($"goals.addPoints(goal={goal.Id}, points=2, useMultiplier=false)", Shown("goal"));
        Assert.All(new[] { "add", "pause", "resume", "goal" }, name => Assert.Equal(AfterMiss.NextStep, Host.Action(name).SubActions.Single().AfterMiss));
        Assert.Equal("note", Shown("follows"));
        Assert.Equal("note", Shown("nobody"));
        foreach (var name in new[] { "follows", "nobody" })
        {
            var item = plan.Items.Single(i => i.Name == name);
            Assert.Contains(item.Reasons, r => r.Outcome == MoveOutcome.NeedsYou && item.Placeholders.Any(p => p.EndsWith(r.Text, StringComparison.Ordinal)));
        }

        // A timer that runs is in use: nothing that happened to it is lost.
        service.Start(timer.Id);
        await Host.Import.UndoAsync();
        Assert.Single(service.Timers());
        Assert.Empty(service.Goals());

        void Step(string name, string fields) => _w.AddChat(name, name, [SourceFixture.Step("OverlayActionModel", 5, JsonNode.Parse("{" + fields.Replace('\'', '"') + "}")!.AsObject())]);
        string Shown(string name) => ServiceStepTable.Show(Host.Action(name).SubActions.Single());
    }

    [Fact]
    public async Task An_import_again_changes_nothing_keeps_your_edits_and_can_be_undone()
    {
        Add("Chat", 12, Style, "Chat", 10);
        var text = Add("Text", 0, "'Text':'Hello'," + Style, "Words", 11);
        await _w.ImportAsync();
        var token = Overlay.Token;
        Assert.StartsWith("ov_", token);
        foreach (var file in Directory.GetFiles(Host.Folder, "import-*")) Assert.DoesNotContain(token, File.ReadAllText(file));
        Assert.False((await _w.ImportAsync()).Plan.HasChanges);

        // Only the changed widget is written, on the same overlay with the same address.
        text["Text"] = "Hello again";
        Assert.Equal(["Words"], (await _w.ImportAsync()).Plan.Items.Where(i => i.Status == ProfileImportStatus.Changed).Select(i => i.Name));
        Assert.Equal((token, "Hello again"), (Overlay.Token, Overlay.Layers.Single(l => l.Name == "Words").Settings!["text"]!.ToString()));

        Overlays.Update(Overlay.Id, o => o.Layers.Single(l => l.Name == "Words").X = 900);
        text["Text"] = "Third";
        Assert.Equal(ProfileImportStatus.YouChanged, (await _w.ImportAsync()).Plan.Items.Single(i => i.Name == "Words").Status);
        Assert.Equal(900, Overlay.Layers.Single(l => l.Name == "Words").X);
    }

    [Fact]
    public async Task An_undo_takes_everything_away_but_not_what_you_made()
    {
        Add("Chat", 12, Style);
        await _w.ImportAsync();
        var element = Overlay.Layers.Single().ElementId!.Value;
        await Host.Import.UndoAsync();
        Assert.Empty(Overlays.All());
        Assert.Empty(Host.Get<ElementStore>().All());
        Assert.False(Host.Get<WidgetCodeStore>().Exists(element));

        await _w.ImportAsync();
        Overlays.Update(Overlay.Id, o => o.Layers.Add(new OverlayLayer { Name = "Mine too", Type = OverlayLayerTypes.Text }));
        await Host.Import.UndoAsync();
        Assert.Equal("Mine too", Assert.Single(Overlay.Layers).Name);
    }

    [Theory]
    [InlineData("subathon")]
    [InlineData("overlay")]
    public async Task A_crash_in_the_middle_leaves_nothing_behind(string at)
    {
        Add("PersistentTimer", 8, "'InitialAmount':60", "Marathon", 10);
        Add("Goal", 11, "'Segments':[{'Name':'Finish','Amount':10}]", "Goal", 11);
        Host.Import.Transaction.Written = step =>
        {
            if (step != at) return;
            CopyWithCode("crashed");
        };
        await _w.ImportAsync();
        var other = _w.Open("crashed");
        Assert.Single(other.Get<SubathonService>().Timers());
        Assert.Single(other.Get<SubathonService>().Goals());
        Assert.Equal(at == "overlay" ? 1 : 0, other.Get<OverlayStore>().All().Count);
        Assert.False(other.Import.Recover()!.Finished);
        Assert.Empty(other.Get<SubathonService>().Timers());
        Assert.Empty(other.Get<SubathonService>().Goals());
        Assert.Empty(other.Get<OverlayStore>().All());
    }

    [Fact]
    public async Task The_start_of_Cuebot_does_not_wake_the_services_an_import_writes_to()
    {
        var made = 0;
        await using var w = new ImportWorld(s => s.AddSingleton(sp =>
        {
            made++;
            return new SubathonService(null, null, sp.GetRequiredService<Cuebot.Core.Events.EventBus>(), sp.GetRequiredService<Cuebot.Core.Logging.AppLog>());
        }));
        w.Host.Import.Recover();
        Assert.Equal(0, made);
        await w.ImportAsync();
        Assert.Equal(1, made);
    }

    [Fact]
    public async Task A_deleted_overlay_stays_away_with_its_widgets()
    {
        Add("Chat", 12, Style);
        await _w.ImportAsync();
        Overlays.Delete(Overlay.Id);
        Add("Text", 0, "'Text':'New'", "New", 11);
        var plan = (await _w.ImportAsync()).Plan;
        Assert.Empty(Overlays.All());
        Assert.Equal("You deleted its overlay in Cuebot.", plan.Items.Single(i => i.Name == "New").Why);
    }
}
