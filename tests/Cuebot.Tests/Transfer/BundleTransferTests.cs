using System.Text;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer;

namespace Cuebot.Tests.Transfer;

public sealed class BundleTransferTests : IDisposable
{
    private readonly TransferTestEnv _source = new();
    private readonly TransferTestEnv _target = new();

    private readonly Guid _helperId = Guid.NewGuid();
    private readonly Guid _mainId = Guid.NewGuid();
    private readonly Guid _commandId = Guid.NewGuid();
    private readonly Guid _timerId = Guid.NewGuid();
    private readonly Guid _queueId = Guid.NewGuid();

    public BundleTransferTests()
    {
        _source.Edit(p =>
        {
            p.Queues.Add(new QueueDefinition { Id = _queueId, Name = "Alerts", Blocking = true });
            p.Timers.Add(new TimerDefinition { Id = _timerId, Name = "Promo", IntervalSeconds = 600, MinChatLines = 3 });
            p.Actions.Add(new ActionDefinition
            {
                Id = _mainId, Name = "Main", Group = "Demo", Queue = "Alerts",
                Triggers =
                [
                    new TriggerDefinition { Type = "command.triggered", Settings = { ["command"] = _commandId.ToString() } },
                    new TriggerDefinition { Type = "core.timer", Settings = { ["timer"] = "Promo" } },
                ],
                SubActions =
                [
                    new SubActionDefinition { Type = "chat.send", Parameters = { ["message"] = "Hello %user%" } },
                    new SubActionDefinition
                    {
                        Type = "core.if", Parameters = { ["left"] = "%user%", ["operator"] = "equals", ["right"] = "bob" },
                        Branches = { ["True"] = [new SubActionDefinition { Type = "core.runAction", Parameters = { ["action"] = "Helper" } }], ["False"] = [] },
                    },
                    new SubActionDefinition { Type = "core.runAction", Parameters = { ["action"] = "%dynamic%" } },
                ],
                Layout = new NodeLayout(10, 20),
            });
            p.Actions.Add(new ActionDefinition
            {
                Id = _helperId, Name = "Helper",
                SubActions = [new SubActionDefinition { Type = "code.csharp", Parameters = { ["code"] = "return true;" } }],
            });
            p.Actions.Add(new ActionDefinition { Name = "Unrelated" });
        });
        _source.Commands.Save(new CommandDefinition { Id = _commandId, Name = "Hello", Commands = ["!hello", "!hi"], GlobalCooldownSeconds = 5 });
        _source.Commands.Save(new CommandDefinition { Name = "Other", Commands = ["!other"] });
        _source.Globals.SetValue("count", 5L, persist: true);
        _source.Globals.SetValue("label", "x", persist: false);
    }

    private ExportSelection SelectMain() => new()
    {
        ActionIds = { _mainId }, GlobalNames = { "count", "label" },
        Header = new TransferHeader { Name = "Demo pack", Author = "Kris", Description = "Test", BundleVersion = "1.0" },
    };

    [Fact]
    public async Task A_shared_marked_action_keeps_the_rule_but_waits_for_local_review()
    {
        var action = new ActionDefinition
        {
            Name = "Shared", SubActions =
            [
                new() { Type = "points.remove", AfterMiss = AfterMiss.NextStep },
                new() { Type = "core.log", AfterMiss = AfterMiss.EndList },
            ],
        };
        _source.Edit(p => p.Actions.Add(action));
        var plan = _target.Service.Preview(_source.Service.ExportString(new ExportSelection { ActionIds = { action.Id } }));
        Assert.True(Assert.Single(plan.Of(TransferKind.Action)).StartsOff);
        await _target.Service.ApplyAsync(plan);
        var copy = _target.Profile.Snapshot.FindAction("Shared")!;
        Assert.True(StepApproval.IsLocked(copy));
        Assert.Equal(AfterMiss.NextStep, copy.SubActions[0].AfterMiss);
        Assert.Null(copy.SubActions[1].AfterMiss);
    }

    [Fact]
    public async Task Group_bundles_include_their_actions_and_relink_copied_groups_and_actions()
    {
        var group = new TimerGroupDefinition
        {
            Name = "Default", IntervalSeconds = 90, MinChatLines = 2, OnlyWhileLive = true, Shuffle = true,
            Platforms = ["Kick", "Twitch"],
            Members =
            [
                new() { ActionId = _mainId },
                new() { Message = "Remember to hydrate", Enabled = false, Platforms = ["Kick"] },
            ],
        };
        var empty = new TimerGroupDefinition { Name = "Empty" };
        _source.Edit(p =>
        {
            p.TimerGroups = [group, empty];
            p.Actions.Single(a => a.Id == _mainId).SubActions.Add(new SubActionDefinition
            {
                Type = "timers.runNextInGroup", Parameters = { ["group"] = group.Id.ToString() },
            });
        });
        _target.Edit(p =>
        {
            p.TimerGroups = [new TimerGroupDefinition { Name = group.Name }];
            p.Actions.Add(new ActionDefinition { Name = "Main" });
        });

        var actionExport = _source.Service.Export(new ExportSelection { ActionIds = { _mainId } });
        Assert.Equal(group.Id, Assert.Single(actionExport.TimerGroups!).Id);
        var bareExport = _source.Service.Export(new ExportSelection { TimerGroupIds = { group.Id }, IncludeDependencies = false });
        Assert.Empty(bareExport.Actions);
        var plan = _target.Service.Preview(_source.Service.ExportString(new ExportSelection { TimerGroupIds = { group.Id, empty.Id } }));
        Assert.Equal(2, plan.Of(TransferKind.TimerGroup).Count());
        Assert.Contains(plan.Bundle.Actions, a => a.Id == _mainId);
        Assert.Contains(plan.Bundle.Actions, a => a.Id == _helperId);
        await _target.Service.ApplyAsync(plan);

        var imported = _target.Profile.Snapshot.TimerGroups.Single(g => g.Name == "Default (2)");
        Assert.False(imported.Enabled);
        Assert.Equal(90, imported.IntervalSeconds);
        Assert.Equal(2, imported.MinChatLines);
        Assert.True(imported.OnlyWhileLive);
        Assert.True(imported.Shuffle);
        Assert.Equal(group.Platforms, imported.Platforms);
        Assert.False(imported.Members[1].Enabled);
        Assert.Equal("Remember to hydrate", imported.Members[1].Message);
        Assert.Equal(["Kick"], imported.Members[1].Platforms);
        Assert.Empty(_target.Profile.Snapshot.TimerGroups.Single(g => g.Name == "Empty").Members);
        var action = _target.Profile.Snapshot.FindAction("Main (2)")!;
        Assert.Equal(action.Id, imported.Members[0].ActionId);
        Assert.Equal(imported.Id.ToString(), action.SubActions.Single(s => s.Type == "timers.runNextInGroup").Parameters["group"]);
    }

    [Fact]
    public void Export_includes_dependencies_of_the_selected_actions()
    {
        var bundle = _source.Service.Export(SelectMain());
        Assert.Equal(["Main", "Helper"], bundle.Actions.Select(a => a.Name));
        Assert.Equal("Alerts", Assert.Single(bundle.Queues).Name);
        Assert.Equal("Hello", Assert.Single(bundle.Commands).Name);
        Assert.Equal("Promo", Assert.Single(bundle.Timers).Name);
        Assert.Equal(2, bundle.Globals.Count);
        Assert.Equal("Kris", bundle.Header.Author);
        Assert.StartsWith("Cuebot", bundle.Header.Generator);

        var bare = _source.Service.Export(new ExportSelection { ActionIds = { _mainId }, IncludeDependencies = false });
        Assert.Single(bare.Actions);
        Assert.Empty(bare.Queues);
        Assert.Empty(bare.Commands);
    }

    [Fact]
    public async Task An_imported_action_still_understands_its_old_codes_after_a_round_trip()
    {
        _source.Edit(p => p.Actions.Single(a => a.Id == _mainId).SourceText = true);
        var text = _source.Service.ExportString(SelectMain());
        await _target.Service.ApplyAsync(_target.Service.Preview(text));
        Assert.True(_target.Profile.Snapshot.FindAction("Main")!.SourceText);
        Assert.Null(_target.Profile.Snapshot.FindAction("Helper")!.SourceText);
    }

    [Fact]
    public async Task Round_trip_into_a_fresh_profile_equals_the_original()
    {
        var text = _source.Service.ExportString(SelectMain());
        Assert.StartsWith(TransferCodec.StringPrefix, text);

        var plan = _target.Service.Preview(text);
        Assert.Equal(PayloadKind.Cuebot, plan.Source);
        Assert.All(plan.Items, i => Assert.False(i.HasConflict));
        Assert.Contains(plan.Items, i => i.Name == "Helper" && i.ContainsCode);
        foreach (var item in plan.Items) item.Enable = true; // off otherwise
        var changes = await _target.Service.ApplyAsync(plan);
        Assert.Equal(7, changes.Added);
        Assert.Empty(changes.SwitchedOff);

        var src = _source.Profile.Snapshot;
        var dst = _target.Profile.Snapshot;
        foreach (var name in new[] { "Main", "Helper" })
            Assert.Equal(TransferTestEnv.Canon(src.FindAction(name)), TransferTestEnv.Canon(dst.FindAction(name)));
        Assert.Equal(TransferTestEnv.Canon(src.Queues), TransferTestEnv.Canon(dst.Queues));
        Assert.Equal(TransferTestEnv.Canon(src.Timers), TransferTestEnv.Canon(dst.Timers));
        Assert.Equal(TransferTestEnv.Canon(_source.Commands.Get(_commandId)), TransferTestEnv.Canon(_target.Commands.Get(_commandId)));
        Assert.Equal(5L, _target.Globals.GetValue("count"));
        Assert.False(_target.Globals.IsPersisted("label"));
        Assert.Null(dst.FindAction("Unrelated"));
    }

    [Fact]
    public async Task Command_rules_are_opt_in_and_survive_store_and_bundle_copies()
    {
        var command = _source.Commands.Get(_commandId)!;
        Assert.DoesNotContain("extraRules", TransferTestEnv.Canon(command));
        command.ExtraRules = new()
        {
            Routing = new() { OwnerId = "42", OwnerPlatform = "Twitch" },
            Requirements =
            [
                new() { Kind = RequirementKind.Cost, Currency = "coins", Amount = 8 },
                new() { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.PersonInGroup, Name = "fun", Seconds = 5 },
                new() { Kind = RequirementKind.Cost, Currency = "stars", Amount = 1 },
                new() { Kind = RequirementKind.Unsupported, Name = "pass" },
            ],
            RefundOnFailure = true,
        };
        _source.Commands.Save(command);
        var expected = TransferTestEnv.Canon(command.ExtraRules);
        command.ExtraRules.Requirements.Clear();
        var plan = _target.Service.Preview(_source.Service.ExportString(SelectMain()));
        await _target.Service.ApplyAsync(plan);
        Assert.Equal(expected, TransferTestEnv.Canon(_target.Commands.Get(_commandId)!.ExtraRules));
    }

    [Fact]
    public void File_form_is_plain_json_and_reads_back()
    {
        var bundle = _source.Service.Export(SelectMain());
        var json = TransferCodec.ToJson(bundle);
        Assert.Contains("\"format\": \"cuebot.bundle\"", json);
        var back = TransferCodec.DecodeBundle(json);
        Assert.Equal(TransferTestEnv.Canon(bundle), TransferTestEnv.Canon(back));
        // Line-wrapped strings (pasted from chat or email) still decode.
        var wrapped = string.Join("\n", TransferCodec.Encode(bundle).Chunk(60).Select(c => new string(c)));
        Assert.Equal(TransferTestEnv.Canon(bundle), TransferTestEnv.Canon(TransferCodec.DecodeBundle(wrapped)));
    }

    [Fact]
    public async Task Add_as_new_renames_and_remaps_references()
    {
        // The target already has a different "Helper" and a "Hello" command with another id.
        var existingHelper = Guid.NewGuid();
        _target.Edit(p => p.Actions.Add(new ActionDefinition { Id = existingHelper, Name = "Helper" }));
        _target.Commands.Save(new CommandDefinition { Name = "Hello", Commands = ["!hello"] });

        var plan = _target.Service.Preview(_source.Service.ExportString(SelectMain()));
        var helper = plan.Items.Single(i => i.Kind == TransferKind.Action && i.Name == "Helper");
        var command = plan.Items.Single(i => i.Kind == TransferKind.Command);
        Assert.Equal(ConflictKind.SameName, helper.Conflict);
        Assert.Equal(existingHelper, helper.ConflictTargetId);
        Assert.Equal(ConflictKind.SameName, command.Conflict);
        Assert.Equal(ImportMode.AddAsNew, helper.Mode); // the default replaces nothing
        Assert.Equal(ImportMode.AddAsNew, command.Mode);

        var changes = await _target.Service.ApplyAsync(plan);
        Assert.Contains("Helper → Helper (2)", changes.Renamed);
        var snapshot = _target.Profile.Snapshot;
        Assert.Equal(2, snapshot.Actions.Count(a => a.Name.StartsWith("Helper", StringComparison.Ordinal)));
        var copy = snapshot.FindAction("Helper (2)")!;
        Assert.NotEqual(_helperId, copy.Id);
        Assert.NotEqual(_source.Profile.Snapshot.FindAction("Helper")!.SubActions[0].Id, copy.SubActions[0].Id);

        var main = snapshot.FindAction("Main")!;
        Assert.Equal("Helper (2)", main.SubActions[1].Branches["True"][0].Parameters["action"]);
        Assert.Equal("%dynamic%", main.SubActions[2].Parameters["action"]); // runtime references are left alone
        var newCommand = _target.Commands.Snapshot.Single(c => c.Name == "Hello (2)");
        Assert.NotEqual(_commandId, newCommand.Id);
        Assert.Equal(newCommand.Id.ToString(), main.Triggers[0].Settings["command"]);
    }

    [Fact]
    public async Task Overwrite_replaces_in_place_and_keeps_the_existing_id()
    {
        var existing = Guid.NewGuid();
        _target.Edit(p =>
        {
            p.Actions.Add(new ActionDefinition { Name = "Before" });
            p.Actions.Add(new ActionDefinition { Id = existing, Name = "helper", Group = "old" });
        });
        var plan = _target.Service.Preview(_source.Service.ExportString(SelectMain()));
        var helper = plan.Items.Single(i => i.Kind == TransferKind.Action && i.Name == "Helper");
        helper.Mode = ImportMode.Overwrite;

        var changes = await _target.Service.ApplyAsync(plan);
        Assert.Equal(1, changes.Overwritten);
        var snapshot = _target.Profile.Snapshot;
        Assert.Equal(existing, snapshot.Actions[1].Id);
        Assert.Equal("Helper", snapshot.Actions[1].Name);
        Assert.Equal("code.csharp", Assert.Single(snapshot.Actions[1].SubActions).Type);
        Assert.Equal(3, snapshot.Actions.Count);

        // Importing the same string again: everything conflicts by id and overwrites, nothing is duplicated.
        var again = _target.Service.Preview(_source.Service.ExportString(SelectMain()));
        Assert.Contains(again.Items, i => i.Kind == TransferKind.Action && i.Name == "Main" && i.Conflict == ConflictKind.SameId);
        foreach (var item in again.Items) item.Mode = ImportMode.Overwrite;
        await _target.Service.ApplyAsync(again);
        Assert.Equal(3, _target.Profile.Snapshot.Actions.Count);
        Assert.Single(_target.Commands.Snapshot);
    }

    [Fact]
    public async Task Skip_and_excluded_items_are_not_imported_and_references_fall_back()
    {
        _target.Edit(p => p.Actions.Add(new ActionDefinition { Name = "HELPER" }));
        var plan = _target.Service.Preview(_source.Service.ExportString(SelectMain()));
        plan.Items.Single(i => i.Name == "Helper").Mode = ImportMode.Skip;
        plan.Items.Single(i => i.Kind == TransferKind.Timer).Include = false;
        plan.Items.Single(i => i.Name == "label").Include = false;

        var changes = await _target.Service.ApplyAsync(plan);
        Assert.Equal(3, changes.Skipped);
        var snapshot = _target.Profile.Snapshot;
        Assert.Equal(2, snapshot.Actions.Count);
        Assert.Empty(snapshot.Timers);
        Assert.Equal("HELPER", snapshot.FindAction("Main")!.SubActions[1].Branches["True"][0].Parameters["action"]);
        Assert.Null(_target.Globals.GetValue("label"));
    }

    [Fact]
    public void Preview_warns_about_references_that_do_not_resolve()
    {
        var plan = _target.Service.Preview(_source.Service.ExportString(new ExportSelection { ActionIds = { _mainId }, IncludeDependencies = false }));
        var main = Assert.Single(plan.Items);
        Assert.Contains(main.Warnings, w => w.Contains("'Helper'"));
        Assert.Contains(main.Warnings, w => w.Contains("'Alerts'"));
        Assert.Contains(main.Warnings, w => w.Contains("'Promo'"));
        Assert.DoesNotContain(main.Warnings, w => w.Contains("%dynamic%"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("hello world, not an import")]
    [InlineData("CUEBOT1:not*base64!")]
    [InlineData("CUEBOT1:aGVsbG8=")] // valid base64, not gzip
    [InlineData("{ \"format\": \"cuebot.bundle\", \"actions\": 5 }")]
    [InlineData("{ broken json")]
    [InlineData("[1,2,3]")]
    public void Corrupted_input_is_rejected_safely(string text) =>
        Assert.Throws<TransferFormatException>(() => _target.Service.Preview(text));

    [Fact]
    public void Truncated_string_is_rejected()
    {
        var text = _source.Service.ExportString(SelectMain());
        Assert.Throws<TransferFormatException>(() => _target.Service.Preview(text[..(text.Length / 2)]));
    }

    [Fact]
    public void Newer_format_versions_are_refused()
    {
        var ex = Assert.Throws<TransferFormatException>(() =>
            TransferCodec.DecodeBundle("{\"format\":\"cuebot.bundle\",\"version\":99}"));
        Assert.Contains("newer", ex.Message);
    }

    [Fact]
    public void Zip_bombs_are_rejected_by_the_decompressed_size_cap()
    {
        var bomb = TransferTestEnv.Gzip(new byte[TransferCodec.MaxDecompressedBytes + 1024]);
        Assert.True(bomb.Length < 100_000);
        var cuebot = Assert.Throws<TransferFormatException>(() => TransferCodec.Decode(TransferCodec.StringPrefix + Convert.ToBase64String(bomb)));
        Assert.Contains("MB", cuebot.Message);
        var sb = Assert.Throws<TransferFormatException>(() =>
            TransferCodec.Decode(Convert.ToBase64String([.. "SBAE"u8.ToArray(), .. bomb])));
        Assert.Contains("MB", sb.Message);
    }

    [Fact]
    public void Oversized_input_is_rejected_before_decoding()
    {
        var huge = new StringBuilder(TransferCodec.MaxInputChars + 2).Append('A', TransferCodec.MaxInputChars + 1).ToString();
        Assert.Throws<TransferFormatException>(() => TransferCodec.Decode(huge));
    }

    [Fact]
    public void Unique_names_count_up()
    {
        var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "A", "a (2)" };
        Assert.Equal("A (3)", BundleImporter.UniqueName("A", taken));
        Assert.Equal("B", BundleImporter.UniqueName("B", taken));
    }

    public void Dispose()
    {
        _source.Dispose();
        _target.Dispose();
    }
}
