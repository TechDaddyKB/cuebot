using System.Diagnostics;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Overlays;
using Cuebot.Core.Logging;
using Cuebot.Core.Transfer;

namespace Cuebot.Tests.Transfer;

/// <summary>What an import needs, what is there, and what picking something else changes (and what it must not).</summary>
public sealed class ImportDependencyTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("cuebot-import-needs-").FullName;
    private readonly FakeSource _fake = new();
    private readonly List<ImportAccount> _accounts = [];
    private readonly OverlayStore _overlays = new(null, new AppLog());
    private readonly TransferTestEnv _env;

    public ImportDependencyTests()
    {
        _env = new TransferTestEnv(sources: () => [_fake, new CoreDependencySource(() => _accounts, () => [], () => _overlays, () => null)]);
    }

    /// <summary>A fake OBS and voice list: what is not in <see cref="Known"/> is missing, or unknown while offline.</summary>
    private sealed class FakeSource : IImportDependencySource
    {
        public Dictionary<(DependencyKind, string Connection), string[]> Known { get; } = [];
        public bool Offline { get; set; }
        public List<DependencyQuery> Asked { get; } = [];

        public IReadOnlyCollection<DependencyKind> Kinds { get; } =
            [DependencyKind.ObsConnection, DependencyKind.ObsScene, DependencyKind.ObsSource, DependencyKind.ObsInput, DependencyKind.Voice, DependencyKind.ObsFile];

        public DependencyAnswer Check(DependencyQuery query)
        {
            Asked.Add(query);
            return Offline
                ? DependencyAnswer.Unknown("offline")
                : DependencyAnswer.Of(query.Value, Known.GetValueOrDefault((query.Kind, query.Connection)) ?? [], StringComparer.Ordinal);
        }
    }

    private static SubActionDefinition Step(string type, params (string Key, string Value)[] parameters) =>
        new() { Type = type, Parameters = parameters.ToDictionary(p => p.Key, p => p.Value) };

    private static ActionDefinition Act(string name, params SubActionDefinition[] steps) => new() { Name = name, SubActions = [.. steps] };

    private ImportPlan Plan(params ActionDefinition[] actions) => Plan(new TransferBundle { Actions = [.. actions] });
    private ImportPlan Plan(TransferBundle bundle) => _env.Service.Preview(TransferCodec.Encode(bundle));

    private ImportDependency Need(ImportPlan plan, DependencyKind kind, string value) =>
        _env.Service.Dependencies(plan).Single(d => d.Key.Kind == kind && d.Key.Value == value);

    private ActionDefinition Applied(string name) => _env.Profile.Snapshot.FindAction(name)!;

    [Theory]
    [InlineData("obs.setScene", "scene", DependencyKind.ObsScene)]
    [InlineData("obs.duplicateSceneItem", "destinationScene", DependencyKind.ObsScene)]
    [InlineData("obs.setSourceVisibility", "source", DependencyKind.ObsSource)]
    [InlineData("obs.hideGroupSources", "group", DependencyKind.ObsSource)]
    [InlineData("obs.setInputMute", "input", DependencyKind.ObsInput)]
    [InlineData("obs.getStats", "connection", DependencyKind.ObsConnection)]
    [InlineData("obs.setTransition", "transition", DependencyKind.ObsTransition)]
    [InlineData("obs.setProfile", "profile", DependencyKind.ObsProfile)]
    [InlineData("obs.setSceneCollection", "sceneCollection", DependencyKind.ObsSceneCollection)]
    [InlineData("obs.setMediaFile", "file", DependencyKind.ObsFile)]
    [InlineData("slobs.setScene", "scene", DependencyKind.StreamlabsScene)]
    [InlineData("slobs.setText", "source", DependencyKind.StreamlabsSource)]
    [InlineData("audio.playSound", "file", DependencyKind.File)]
    [InlineData("audio.playSoundFromFolder", "folder", DependencyKind.Folder)]
    [InlineData("core.runProgram", "path", DependencyKind.File)]
    [InlineData("speech.speak", "alias", DependencyKind.Voice)]
    [InlineData("core.runAction", "action", DependencyKind.Action)]
    [InlineData("core.cancelRuns", "action", DependencyKind.Action)]
    [InlineData("core.setActionQueuePause", "queue", DependencyKind.Queue)]
    [InlineData("commands.setState", "command", DependencyKind.Command)]
    [InlineData("timers.setState", "timer", DependencyKind.Timer)]
    public async Task A_step_s_own_parameter_is_found_and_the_only_one_rewritten(string type, string key, DependencyKind kind)
    {
        // Every other parameter holds the same text; only the bound one may change.
        var plan = Plan(Act("A", Step(type, (key, "Old"), ("message", "Old"), ("text", "Old"), ("value", "Old"), ("note", "say Old %x%"))));
        var need = Need(plan, kind, "Old");
        Assert.True(need.CanMap);
        Assert.Equal("A", Assert.Single(need.UsedBy).Name);
        plan.Map(need.Key, "New");
        await _env.Service.ApplyAsync(plan);
        var p = Assert.Single(Applied("A").SubActions).Parameters;
        Assert.Equal("New", p[key]);
        Assert.Equal(("Old", "Old", "Old", "say Old %x%"), (p["message"], p["text"], p["value"], p["note"]));
    }

    [Fact]
    public async Task An_action_s_queue_is_found_and_rewritten()
    {
        _env.Edit(p => p.Queues.Add(new QueueDefinition { Name = "Mine" }));
        var plan = Plan(new ActionDefinition { Name = "A", Queue = "Alerts", SubActions = [Step("core.log", ("message", "Alerts"))] });
        var need = Need(plan, DependencyKind.Queue, "Alerts");
        Assert.Equal(DependencyState.Missing, need.State);
        Assert.Contains("Mine", need.Choices);
        plan.Map(need.Key, "Mine");
        Assert.Equal(DependencyState.Present, Need(plan, DependencyKind.Queue, "Alerts").State);
        await _env.Service.ApplyAsync(plan);
        Assert.Equal("Mine", Applied("A").Queue);
        Assert.Equal("Alerts", Applied("A").SubActions[0].Parameters["message"]);
    }

    [Fact]
    public void What_the_import_brings_or_the_profile_has_is_there_until_it_is_left_out()
    {
        _env.Edit(p => p.Timers.Add(new TimerDefinition { Name = "mine" }));
        var bundle = new TransferBundle
        {
            Actions =
            [
                new ActionDefinition { Name = "Caller", Queue = "Q", SubActions = [Step("core.runAction", ("action", "Helper")), Step("timers.setState", ("timer", "Mine"))] },
                Act("Helper"),
            ],
            Queues = [new QueueDefinition { Name = "Q" }],
        };
        var plan = Plan(bundle);
        Assert.All(_env.Service.Dependencies(plan), d => Assert.Equal(DependencyState.Present, d.State));

        plan.Items.Single(i => i.Name == "Helper").Include = false;
        plan.Items.Single(i => i.Name == "Q").Include = false;
        Assert.Equal(DependencyState.Missing, Need(plan, DependencyKind.Action, "Helper").State);
        Assert.Equal(DependencyState.Missing, Need(plan, DependencyKind.Queue, "Q").State);
        Assert.Equal(DependencyState.Present, Need(plan, DependencyKind.Timer, "Mine").State);

        plan.Items.Single(i => i.Name == "Caller").Include = false;
        Assert.Empty(_env.Service.Dependencies(plan));   // what stays out needs nothing
    }

    [Fact]
    public async Task Nested_branches_and_parallel_lanes_follow_and_templates_do_not()
    {
        var branch = Step("core.if");
        branch.Branches["True"] = [Step("obs.setScene", ("scene", "Raid"))];
        var lanes = Step("core.parallel", ("lanes", "2"));
        lanes.Branches["Lane 1"] = [branch];
        lanes.Branches["Lane 2"] = [Step("obs.setScene", ("scene", "Raid %game%")), Step("obs.setScene", ("scene", "~Raid~")), Step("obs.setScene", ("scene", "$upper(Raid)$"))];
        var plan = Plan(Act("A", lanes));

        var need = Assert.Single(_env.Service.Dependencies(plan), d => d.Key.Kind == DependencyKind.ObsScene);
        Assert.Equal("Raid", need.Key.Value);
        plan.Map(need.Key, "New raid");
        await _env.Service.ApplyAsync(plan);
        var saved = Applied("A").SubActions[0];
        Assert.Equal("New raid", saved.Branches["Lane 1"][0].Branches["True"][0].Parameters["scene"]);
        Assert.Equal(["Raid %game%", "~Raid~", "$upper(Raid)$"], saved.Branches["Lane 2"].Select(s => s.Parameters["scene"]));
        Assert.Throws<ArgumentException>(() => plan.Map(need.Key, "%scene%"));
    }

    [Fact]
    public async Task The_same_scene_name_on_two_connections_is_two_things()
    {
        _fake.Known[(DependencyKind.ObsScene, "")] = ["Main"];
        _fake.Known[(DependencyKind.ObsScene, "Stream PC")] = ["BRB"];
        _fake.Known[(DependencyKind.ObsConnection, "")] = ["OBS", "Stream PC"];
        var plan = Plan(Act("A", Step("obs.setScene", ("scene", "BRB")), Step("obs.setScene", ("scene", "BRB"), ("connection", "Stream PC")),
            Step("obs.setSourceVisibility", ("scene", "Main"), ("source", "BRB")), Step("obs.setScene", ("scene", "brb"))));
        var scenes = _env.Service.Dependencies(plan).Where(d => d.Key is { Kind: DependencyKind.ObsScene, Value: "BRB" }).ToList();
        Assert.Equal([DependencyState.Missing, DependencyState.Present], scenes.Select(s => s.State));

        plan.Map(scenes[0].Key, "Main");
        await _env.Service.ApplyAsync(plan);
        var steps = Applied("A").SubActions;
        Assert.Equal(["Main", "BRB", "Main", "brb"], steps.Select(s => s.Parameters["scene"]));
        Assert.Equal("BRB", steps[2].Parameters["source"]);   // a source of that name is something else
    }

    [Fact]
    public async Task A_mapped_connection_is_where_its_scenes_are_looked_for()
    {
        _fake.Known[(DependencyKind.ObsConnection, "")] = ["OBS"];
        _fake.Known[(DependencyKind.ObsScene, "OBS")] = ["BRB"];
        var plan = Plan(Act("A", Step("obs.setScene", ("scene", "BRB"), ("connection", "Second PC"))));
        Assert.Equal(DependencyState.Missing, Need(plan, DependencyKind.ObsScene, "BRB").State);
        plan.Map(Need(plan, DependencyKind.ObsConnection, "Second PC").Key, "OBS");
        Assert.All(_env.Service.Dependencies(plan), d => Assert.Equal(DependencyState.Present, d.State));
        var changes = await _env.Service.ApplyAsync(plan);
        Assert.Empty(changes.Unresolved);
        Assert.Equal("OBS", Applied("A").SubActions[0].Parameters["connection"]);
    }

    [Fact]
    public void While_obs_is_offline_nothing_is_called_missing()
    {
        _fake.Offline = true;
        var plan = Plan(Act("A", Step("obs.setScene", ("scene", "Raid")), Step("obs.setInputMute", ("input", "Mic"))));
        Assert.All(_env.Service.Dependencies(plan), d => Assert.Equal((DependencyState.Unknown, true), (d.State, d.IsUnresolved)));
        _fake.Offline = false;
        Assert.All(_env.Service.Dependencies(plan), d => Assert.Equal(DependencyState.Missing, d.State));
    }

    [Fact]
    public void A_scene_a_step_creates_is_not_missing()
    {
        var plan = Plan(Act("A", Step("obs.createScene", ("name", "Fresh")), Step("obs.setScene", ("scene", "Fresh"))));
        Assert.Equal(DependencyState.Unknown, Need(plan, DependencyKind.ObsScene, "Fresh").State);
    }

    [Fact]
    public void Triggers_are_checked_too()
    {
        var plan = Plan(new ActionDefinition
        {
            Name = "A", Triggers =
            [
                new TriggerDefinition { Type = "obs.sceneChanged", Settings = { ["scene"] = "Raid" } },
                new TriggerDefinition { Type = "speech.started", Settings = { ["alias"] = "Bob" } },
                new TriggerDefinition { Type = "command.triggered", Settings = { ["command"] = "so" } },
            ],
        });
        Assert.Equal([DependencyKind.ObsScene, DependencyKind.Voice, DependencyKind.Command], _env.Service.Dependencies(plan).Select(d => d.Key.Kind));
        Assert.True(_fake.Asked.First(q => q.Kind == DependencyKind.ObsScene).OnlyTriggers);
    }

    [Fact]
    public async Task Files_and_folders_are_looked_up_on_this_computer_only()
    {
        var file = Path.Combine(_folder, "here.wav");
        File.WriteAllText(file, "x");
        var network = OperatingSystem.IsWindows() ? "//attacker/share/x.wav" : "/net/attacker/x.wav";
        var gone = Path.Combine(_folder, "gone.wav");
        var plan = Plan(Act("A", Step("audio.playSound", ("file", file)), Step("audio.playSound", ("file", gone)),
            Step("audio.playSound", ("file", @"\\attacker\share\x.wav")), Step("audio.playSound", ("file", network)), Step("audio.playSound", ("file", "x.wav")),
            Step("audio.playSoundFromFolder", ("folder", _folder)), Step("streamDeck.setBackground", ("image", "https://example.com/a.png"))));
        Assert.Equal([DependencyState.Present, DependencyState.Missing, DependencyState.Unknown, DependencyState.Unknown, DependencyState.Unknown, DependencyState.Present],
            _env.Service.Dependencies(plan).Select(d => d.State));
        plan.Map(Need(plan, DependencyKind.File, gone).Key, file);
        await _env.Service.ApplyAsync(plan);
        Assert.Equal(file, Applied("A").SubActions[1].Parameters["file"]);
        Assert.True(ImportFiles.IsNetworkPath(@"\??\UNC\attacker\x", windows: true));
        Assert.True(ImportFiles.IsNetworkPath(@"\\?\UNC\attacker\x", windows: true));
        if (!OperatingSystem.IsWindows()) Assert.True(ImportFiles.IsNetworkPath("/tmp/../net/attacker", windows: false));   // Path.GetFullPath follows the system's rules
        Assert.False(ImportFiles.IsNetworkPath(@"C:\Sounds\a.wav", windows: true));
        Assert.False(ImportFiles.IsNetworkPath("/home/me/a.wav", windows: false));
    }

    [Fact]
    public async Task Accounts_are_reported_and_a_missing_bot_can_be_replaced_by_the_streamer()
    {
        _accounts.AddRange([new("Twitch", () => true, true), new("Twitch bot", () => false), new("Kick", () => false, true), new("Kick bot", () => false)]);
        var plan = Plan(Act("A", Step("twitch.sendMessage", ("sendAs", "Bot"), ("message", "Bot")), Step("kick.sendMessage", ("useBot", "true"), ("fallback", "true")),
            Step("chat.send", ("platform", "Kick"), ("message", "Kick"))));
        Assert.Equal(DependencyState.Present, Need(plan, DependencyKind.Account, "Twitch").State);
        Assert.False(Need(plan, DependencyKind.Account, "Twitch").CanMap);
        Assert.DoesNotContain(_env.Service.Dependencies(plan), d => d.Key.Value == "Kick bot");   // it falls back by itself
        var bot = Need(plan, DependencyKind.Account, "Twitch bot");
        Assert.Equal(["Broadcaster"], bot.Choices);
        var chat = _env.Service.Dependencies(plan).Single(d => d.Key.Connection == DependencyKey.ChatScope);
        Assert.Equal(["All", "Twitch"], chat.Choices);
        plan.Map(bot.Key, "Broadcaster");
        plan.Map(chat.Key, "Twitch");
        Assert.Equal(["Kick"], _env.Service.Dependencies(plan).Where(d => d.IsUnresolved).Select(d => d.Key.Value));   // the Kick step itself
        await _env.Service.ApplyAsync(plan);
        var steps = Applied("A").SubActions;
        Assert.Equal(("Broadcaster", "Bot"), (steps[0].Parameters["sendAs"], steps[0].Parameters["message"]));
        Assert.Equal("true", steps[1].Parameters["useBot"]);
        Assert.Equal(("Twitch", "Kick"), (steps[2].Parameters["platform"], steps[2].Parameters["message"]));
    }

    [Fact]
    public void Overlay_steps_check_the_page_and_the_exact_layer()
    {
        var page = _overlays.Create("Welcome");
        var label = OverlayLayerTypes.NewStatic("text", page);
        _overlays.Update(page.Id, o => o.Layers.Add(label));
        var layer = OverlayLive.Target(page.Id, label.Id, label.Name);
        var other = Guid.NewGuid().ToString();
        var plan = Plan(Act("A", Step("overlays.layer", ("layer", layer)), Step("overlays.showOnce", ("overlay", page.Id.ToString())),
            Step("overlays.stopOnce", ("overlay", other))));
        Assert.Equal(DependencyState.Present, Need(plan, DependencyKind.Overlay, layer).State);
        Assert.Equal(DependencyState.Present, Need(plan, DependencyKind.Overlay, page.Id.ToString()).State);
        Assert.Equal(DependencyState.Missing, Need(plan, DependencyKind.Overlay, other).State);
        _overlays.Update(page.Id, o => o.Layers[0].Name = "Changed");
        Assert.Equal(DependencyState.Missing, Need(plan, DependencyKind.Overlay, layer).State);
    }

    [Fact]
    public void Globals_overlays_placeholders_and_code_are_reported()
    {
        _env.Globals.SetValue("have", 1L, persist: true);
        var here = _overlays.Create("Mine");
        var gone = Guid.NewGuid();
        var placeholder = Step("core.comment", (BundleImporter.PlaceholderMarkerKey, "streamerbot"), (BundleImporter.PlaceholderTypeKey, "9999"), ("text", "~no~"));
        var plan = Plan(Act("A", Step("core.log", ("message", "~have~ ~set~ ~gone~")), Step("core.setGlobal", ("name", "set")), Step("core.getGlobal", ("name", "other")),
            Step("core.getGlobal", ("name", "withDefault"), ("defaultValue", "0")), placeholder, Step("overlays.showAlert"),
            Step("obs.setBrowserUrl", ("url", $"http://127.0.0.1:7474/o/{here.Id:D}?token=x")), Step("obs.setBrowserUrl", ("url", $"http://localhost:7474/o/{gone:D}?token=x"))));
        (DependencyState, bool) S(DependencyKind kind, string value) => Need(plan, kind, value) is var d ? (d.State, d.CanMap) : default;
        Assert.Equal((DependencyState.Present, false), S(DependencyKind.Global, "have"));
        Assert.Equal((DependencyState.Present, false), S(DependencyKind.Global, "set"));
        Assert.Equal((DependencyState.Missing, false), S(DependencyKind.Global, "gone"));
        Assert.Equal((DependencyState.Missing, false), S(DependencyKind.Global, "other"));
        Assert.Equal((DependencyState.Missing, false), S(DependencyKind.Step, "Streamer.bot type 9999"));
        Assert.Equal((DependencyState.Missing, false), S(DependencyKind.Overlay, CoreDependencySource.AlertBox));
        Assert.Equal((DependencyState.Present, false), S(DependencyKind.Overlay, here.Id.ToString()));
        Assert.Equal((DependencyState.Missing, false), S(DependencyKind.Overlay, gone.ToString()));
        Assert.DoesNotContain(_env.Service.Dependencies(plan), d => d.Key.Value is "no" or "withDefault");

        // Code may set a global, and is itself only reported.
        plan = Plan(Act("A", Step("core.log", ("message", "~gone~")), Step("code.csharp", ("code", "CPH.ObsSetScene(\"Raid\");"), ("name", "Raid"))));
        Assert.Equal(DependencyState.Unknown, Need(plan, DependencyKind.Global, "gone").State);
        var code = Need(plan, DependencyKind.Script, "code.csharp");
        Assert.Equal((DependencyState.Unknown, false, false), (code.State, code.CanMap, code.IsUnresolved));
    }

    [Fact]
    public async Task Code_and_raw_requests_stay_exactly_as_they_are()
    {
        const string code = "CPH.ObsSetScene(\"Raid\"); // scene Raid";
        var plan = Plan(Act("A", Step("obs.setScene", ("scene", "Raid")), Step("code.csharp", ("code", code), ("scene", "Raid")),
            Step("obs.rawRequest", ("requestData", "{\"sceneName\":\"Raid\"}"))));
        plan.Map(Need(plan, DependencyKind.ObsScene, "Raid").Key, "New");
        await _env.Service.ApplyAsync(plan);
        var steps = Applied("A").SubActions;
        Assert.Equal("New", steps[0].Parameters["scene"]);
        Assert.Equal((code, "Raid"), (steps[1].Parameters["code"], steps[1].Parameters["scene"]));
        Assert.Equal("{\"sceneName\":\"Raid\"}", steps[2].Parameters["requestData"]);
    }

    [Theory]
    [InlineData("goxlr.sendCommand")]
    [InlineData("vtubestudio.rawRequest")]
    [InlineData("meldstudio.sendCommand")]
    public void Every_raw_request_the_review_flags_is_listed_as_needing_a_look(string type)
    {
        var plan = Plan(Act("A", Step(type, ("command", "x"))));
        Assert.Contains(_env.Service.Dependencies(plan), d => d.Key.Kind == DependencyKind.Script && d.Key.Value == type);
    }

    [Fact]
    public void A_type_this_cuebot_does_not_have_is_reported()
    {
        using var env = new TransferTestEnv(registry: new Registry([], []));
        var plan = env.Service.Preview(TransferCodec.Encode(new TransferBundle { Actions = [Act("A", Step("future.thing"))] }));
        var need = Assert.Single(env.Service.Dependencies(plan));
        Assert.Equal((DependencyKind.Step, "future.thing", DependencyState.Missing), (need.Key.Kind, need.Key.Value, need.State));
    }

    [Fact]
    public async Task A_renamed_copy_is_followed_and_a_pick_wins_over_it()
    {
        _env.Edit(p => p.Queues.Add(new QueueDefinition { Name = "Alerts" }));
        var bundle = new TransferBundle
        {
            Queues = [new QueueDefinition { Name = "Alerts" }],
            Actions = [new ActionDefinition { Name = "A", Queue = "Alerts", SubActions = [Step("core.setActionQueuePause", ("queue", "Alerts"))] }],
        };
        var copy = Plan(bundle);
        copy.Of(TransferKind.Queue).Single().Mode = ImportMode.AddAsNew;
        await _env.Service.ApplyAsync(copy);
        Assert.Equal(("Alerts (2)", "Alerts (2)"), (Applied("A").Queue, Applied("A").SubActions[0].Parameters["queue"]));

        bundle.Actions[0].Name = "B";
        bundle.Actions[0].Id = Guid.NewGuid();
        var plan = Plan(bundle);
        plan.Map(Need(plan, DependencyKind.Queue, "Alerts").Key, "Default");
        await _env.Service.ApplyAsync(plan);
        Assert.Equal("Default", Applied("B").Queue);
    }

    [Fact]
    public async Task The_report_after_the_import_names_what_is_left_and_switching_on_needs_a_choice()
    {
        var bundle = new TransferBundle
        {
            Actions =
            [
                new ActionDefinition { Name = "Ready", Triggers = [new TriggerDefinition { Type = "command.triggered" }], SubActions = [Step("core.log")] },
                new ActionDefinition { Name = "Direct", Triggers = [new TriggerDefinition { Type = "command.triggered" }], SubActions = [Step("obs.setScene", ("scene", "Raid"))] },
                new ActionDefinition { Name = "Through", Triggers = [new TriggerDefinition { Type = "command.triggered" }], SubActions = [Step("core.runAction", ("action", "Helper"))] },
                Act("Helper", Step("speech.speak", ("alias", "Bob")), Step("core.runAction", ("action", "Through"))),
            ],
        };
        var changes = await _env.Service.ApplyAsync(Plan(bundle));
        Assert.Equal(["Direct", "Through", "Helper"], changes.Unresolved.Select(u => u.Name));   // Helper came in on
        Assert.Equal("Voice 'Bob' (missing)", Assert.Single(changes.Unresolved[1].Needs).ToString());
        Assert.Contains("3 with something to settle", changes.Summary);
        Assert.Equal([0, 1, 1], changes.SwitchedOff.Select(i => i.Unresolved.Count));

        var refused = await Assert.ThrowsAsync<ImportUnresolvedException>(() => _env.Service.EnableAsync(changes.SwitchedOff));
        Assert.Equal(["Direct", "Through"], refused.Items.Select(i => i.Name));
        Assert.False(Applied("Ready").Enabled);   // nothing at all yet

        // Fixed meanwhile: what counts is how it is now.
        _fake.Known[(DependencyKind.Voice, "")] = ["Bob"];
        Assert.Equal(["Direct"], _env.Service.Recheck(changes).Select(u => u.Name));
        Assert.Equal(2, await _env.Service.EnableAsync([.. changes.SwitchedOff.Where(i => i.Name != "Direct")]));
        Assert.False(Applied("Direct").Enabled);
        Assert.Equal(1, await _env.Service.EnableAsync(changes.SwitchedOff, evenUnresolved: true));
        Assert.True(Applied("Direct").Enabled);
    }

    [Fact]
    public async Task Switching_profile_during_the_review_keeps_the_import_out()
    {
        (string? Id, bool Switching) profile = ("one", false);
        _env.Service.ActiveProfile = () => profile;
        var bundle = new TransferBundle { Actions = [new ActionDefinition { Name = "A", Triggers = [new TriggerDefinition { Type = "command.triggered" }] }] };
        var plan = Plan(bundle);
        profile = ("two", false);
        await Assert.ThrowsAsync<ImportProfileChangedException>(() => _env.Service.ApplyAsync(plan));
        profile = ("one", true);
        await Assert.ThrowsAsync<ImportProfileChangedException>(() => _env.Service.ApplyAsync(plan));
        Assert.Empty(_env.Profile.Snapshot.Actions);

        profile = ("one", false);
        var changes = await _env.Service.ApplyAsync(plan);
        profile = ("two", false);
        await Assert.ThrowsAsync<ImportProfileChangedException>(() => _env.Service.EnableAsync(changes.SwitchedOff, evenUnresolved: true));
        Assert.False(Applied("A").Enabled);

        // Also when it starts while the backup is being made.
        profile = ("one", false);
        plan = Plan(bundle);
        plan.Items[0].Mode = ImportMode.Overwrite;
        _env.Service.BackupBeforeReplace = () => { profile = ("one", true); return "b.zip"; };
        bundle.Actions[0].Group = "changed";
        await Assert.ThrowsAsync<ImportProfileChangedException>(() => _env.Service.ApplyAsync(plan));
    }

    [Fact]
    public void A_source_that_cannot_answer_makes_it_unknown()
    {
        using var env = new TransferTestEnv(sources: () => [new Throwing()]);
        var plan = env.Service.Preview(TransferCodec.Encode(new TransferBundle { Actions = [Act("A", Step("speech.speak", ("alias", "Bob")))] }));
        Assert.Equal(DependencyState.Unknown, Assert.Single(env.Service.Dependencies(plan)).State);
    }

    private sealed class Throwing : IImportDependencySource
    {
        public IReadOnlyCollection<DependencyKind> Kinds { get; } = [DependencyKind.Voice];
        public DependencyAnswer Check(DependencyQuery query) => throw new IOException("busy");
    }

    [Fact]
    public async Task A_large_bundle_is_checked_once_per_thing_and_quickly()
    {
        var actions = Enumerable.Range(0, 2000).Select(i => Act($"Action {i}", Enumerable.Range(0, 10)
            .Select(s => Step("obs.setScene", ("scene", $"Scene {s}"))).Append(Step("core.runAction", ("action", $"Action {i + 1}"))).ToArray())).ToArray();
        var plan = Plan(actions);
        _fake.Known[(DependencyKind.ObsScene, "")] = [.. Enumerable.Range(0, 10).Select(i => $"Scene {i}")];
        var clock = Stopwatch.StartNew();
        var needs = _env.Service.Dependencies(plan);
        Assert.Equal(10, _fake.Asked.Count);
        Assert.Equal(2000, needs.Single(d => d.Key.Value == "Scene 3").UsedBy.Count);
        Assert.Equal("Action 2000", Assert.Single(needs, d => d.IsUnresolved).Key.Value);
        Assert.Equal(2000, _env.Service.Unresolved(plan).Count);   // every one reaches it through the next
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20), clock.Elapsed.ToString());
        plan.Map(needs.Single(d => d.Key.Value == "Scene 3").Key, "Scene 4");
        await _env.Service.ApplyAsync(plan);
        Assert.All(_env.Profile.Snapshot.Actions, a => Assert.Equal("Scene 4", a.SubActions[3].Parameters["scene"]));
    }

    public void Dispose()
    {
        _env.Dispose();
        _overlays.Dispose();
        Directory.Delete(_folder, recursive: true);
    }
}
