using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Desktop.Hotkeys;
using Cuebot.Core.Events;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>All or nothing: crashes, full disks, undo, and a plan that is no longer right.</summary>
public sealed class ImportSafetyTests : IAsyncLifetime
{
    private readonly ImportWorld _w = new();
    private readonly string _hello;

    public ImportSafetyTests()
    {
        _hello = _w.AddChat("Hello", "hello", [Say("Hello there")]);
        _w.Source.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Tip" }, [Say("Drink water")]);
        H.Edit(p =>
        {
            p.Queues.Add(new() { Name = "Mine" });
            p.Actions.Add(new() { Name = "Mine", Queue = "Mine", SubActions = [new() { Type = "core.comment", Parameters = { ["text"] = "x" } }] });
        });
        H.Commands.Save(new() { Name = "Mine", Commands = ["!mine"] });
        H.Globals.Set("mine", "1", persist: true);
    }

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => _w.DisposeAsync().AsTask();

    private ImportHost H => _w.Host;
    private string PathOf(string file) => Path.Combine(H.Folder, file);

    /// <summary>A second version of everything the first import brought.</summary>
    private void NewerSource()
    {
        _w.Change(_hello, c => (c["Triggers"], c["Actions"]) = (new JsonArray("newer"), new JsonArray(Say("Newer"))));
        _w.Source.Json["Counters"]!["wins"]!["Amount"] = 9;
        _w.Source.Json["TimerCommandsInterval"] = 25;
        _w.AddChat("Second", "second", [Say("2")]);
    }

    /// <summary>Copies the data folder after every write, as a crash at that moment would leave it.</summary>
    private List<string> CrashEverywhere(string prefix)
    {
        var copies = new List<string>();
        H.Import.Transaction.Written = step => copies.Add(_w.Copy($"{prefix}{copies.Count:00}-{step.Replace(':', '-')}"));
        return copies;
    }

    private static void AssertRepaired(ImportHost host, string before, string after, string copy)
    {
        var found = host.Import.Recover();
        var finished = copy.EndsWith("-ledger", StringComparison.Ordinal) || copy.EndsWith("-complete", StringComparison.Ordinal);
        Assert.True((finished ? after : before) == host.State(), $"{copy}: not as it was {(finished ? "after" : "before")} it");
        if (!copy.EndsWith("-complete", StringComparison.Ordinal)) Assert.Equal((finished, 0), (found!.Finished, found.Kept.Count));
        Assert.False(File.Exists(Path.Combine(host.Folder, ImportJournal.RunningName)));
        Assert.Null(host.Import.Recover());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task After_a_crash_at_any_write_the_import_is_either_there_or_not(bool second)
    {
        if (second)
        {
            await _w.ImportAsync();
            NewerSource();
        }
        H.Save();
        var before = H.State();
        var copies = CrashEverywhere(second ? "b" : "a");
        await _w.ImportAsync();
        var after = H.State();

        string[] steps = ["begin", "queue", "action", "command", "timerGroup", "global", "currency", "todo", "ledger", "complete"];
        Assert.Equal(steps.Where(s => !second || s is not ("queue" or "currency" or "todo")), copies.Select(c => c[4..]).Where(s => !second || s != "todo"));
        foreach (var copy in copies)
        {
            var host = _w.Open(copy);
            AssertRepaired(host, before, after, copy);
            // And it goes on as if nothing had happened.
            await host.ImportAsync(await _w.ReadAsync());
            Assert.Equal(after, host.State());
        }
    }

    [Fact]
    public async Task After_a_crash_at_any_write_an_undo_is_either_done_or_not()
    {
        await _w.ImportAsync();
        NewerSource();
        var undone = H.State();
        await _w.ImportAsync();
        var imported = H.State();
        var copies = CrashEverywhere("u");
        await H.Import.UndoAsync();
        Assert.Equal(undone, H.State());

        Assert.True(copies.Count > 5);
        foreach (var copy in copies)
        {
            var host = _w.Open(copy);
            AssertRepaired(host, imported, undone, copy);
            Assert.Equal(copy.EndsWith("-ledger", StringComparison.Ordinal) || copy.EndsWith("-complete", StringComparison.Ordinal), host.Import.PreviewUndo() is null);
        }
    }

    /// <summary>Stands in for the voices of the speech module: the import only knows them as one more store.</summary>
    private sealed class Voices : IImportAudio, IImportStore
    {
        public Dictionary<string, string> Aliases { get; } = new(StringComparer.OrdinalIgnoreCase);
        public string Kind => "voiceAlias";
        public string Title => "voice aliases";
        public IReadOnlyList<(string Id, string Name)> Devices() => [];
        Cuebot.Core.Transfer.Profile.Voices.ImportVoiceList IImportAudio.Voices() => new()
        {
            Local = [new("windows", "One", "One", "en-US"), new("windows", "Two", "Two", "en-US")],
            Aliases = [.. Aliases.Select(a => (a.Key, Voice: ImportJson.Read<ImportedVoice>(a.Value)!))
                .Select(a => new Cuebot.Core.Transfer.Profile.Voices.ExistingVoiceAlias(a.Voice.ImportId, a.Key, a.Voice.Engine, a.Voice.Voice))],
        };
        public void AddVoice(ProfileImportDraft item, string name, ImportedVoice voice) => item.Put(Kind, "voice", voice, name);
        public string Name(string key, string json) => key;
        public string Print(string json) => ImportJson.Hash(json);
        public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys) => Aliases.Where(a => keys.Contains(a.Key)).ToDictionary();
        public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
        {
            ImportJson.ThrowIfStale(writes, Read([.. writes.Select(w => w.Key)]));
            foreach (var write in writes)
                if (write.After is null) Aliases.Remove(write.Key);
                else Aliases[write.Key] = write.After;
            return Task.CompletedTask;
        }
        public Exception? TrySave() => null;
    }

    private static JsonObject Speak(string voice) => SourceFixture.Step("TextToSpeechActionModel", 10, new() { ["ProviderType"] = 0, ["Text"] = "hi", ["Voice"] = voice });

    [Fact]
    public async Task An_undo_keeps_a_voice_that_something_still_speaks_with()
    {
        var voices = new Voices();
        await using var w = new ImportWorld(s => s.AddSingleton<IImportAudio>(voices).AddSingleton<IImportStore>(voices));
        w.AddChat("Kept", "kept", [Speak("One")]);
        w.AddChat("Gone", "gone", [Speak("Two")]);
        await w.ImportAsync();
        Assert.Equal(2, voices.Aliases.Count);
        Assert.False((await w.ImportAsync()).Plan.HasChanges);
        w.Host.Edit(p => p.Actions.Single(a => a.Name == "Kept").Name = "My own");

        await w.Host.Import.UndoAsync();

        var action = Assert.Single(w.Host.Profile.Snapshot.Actions);
        Assert.Equal(Assert.Single(voices.Aliases).Key, TransferReferences.Walk(action.SubActions).Single(s => s.Type == "speech.speak").Parameters["alias"]);
    }

    [Fact]
    public async Task After_a_crash_the_keys_and_the_actions_they_start_belong_together()
    {
        _w.Source.Json["HotKeys"] = new JsonObject { ["Keys"] = new JsonObject { ["CommandID"] = _hello, ["Trigger"] = 0, ["VirtualKey"] = 112, ["Modifiers"] = 6 } };
        H.Globals.Set("wins", "3", persist: true); // so the counter gets another name
        H.Save();
        static int Keys(ImportHost host) => host.Get<HotkeyService>().Hotkeys.Count;
        foreach (var undo in new[] { false, true })
        {
            var (before, keysBefore) = (H.State(), Keys(H));
            var copies = CrashEverywhere(undo ? "l" : "k");
            if (undo) await H.Import.UndoAsync();
            else await _w.ImportAsync();
            var (after, keysAfter) = (H.State(), Keys(H));
            Assert.Equal(1, keysBefore + keysAfter);
            Assert.Contains(copies, c => c.EndsWith("-hotkey", StringComparison.Ordinal));
            foreach (var copy in copies)
            {
                var host = _w.Open(copy);
                AssertRepaired(host, before, after, copy);
                Assert.Equal(host.State() == after ? keysAfter : keysBefore, Keys(host));
            }
        }
        Assert.Equal("3", H.Globals.Get("wins")?.ToString());
        Assert.Null(H.Globals.Get("wins2"));
    }

    [Fact]
    public async Task A_crash_while_putting_things_back_is_repaired_too()
    {
        H.Save();
        var before = H.State();
        var copies = CrashEverywhere("r");
        Directory.CreateDirectory(PathOf("globals.json.tmp"));
        await Assert.ThrowsAsync<ImportFailedException>(() => _w.ImportAsync());

        var back = copies.Where(c => c.Contains("back-")).ToArray();
        Assert.NotEmpty(back);
        foreach (var copy in back)
        {
            var host = _w.Open(copy);
            host.Import.Recover();
            Assert.Equal(before, host.State());
        }
    }

    [Theory]
    [InlineData(ImportJournal.RunningName)]
    [InlineData("actions.json")]
    [InlineData("commands.json")]
    [InlineData("globals.json")]
    [InlineData(ImportToDoList.FileName)]
    [InlineData(ImportLedger.FileName)]
    public async Task When_a_file_cannot_be_written_nothing_is_imported(string file)
    {
        H.Save();
        var before = H.State();
        Directory.CreateDirectory(PathOf(file + ".tmp"));   // the save writes there first

        var error = await Assert.ThrowsAsync<ImportFailedException>(() => _w.ImportAsync());

        Assert.True(error.RolledBack, error.Message);
        Assert.Equal(before, H.State());
        Assert.Null(H.Import.PreviewUndo());

        // The disk works again: the next import repairs what is left, and does all of it.
        Directory.Delete(PathOf(file + ".tmp"));
        await _w.ImportAsync();
        Assert.NotNull(H.Action("Hello"));
        Assert.False(File.Exists(PathOf(ImportJournal.RunningName)));
        await _w.RestartAsync();
        Assert.False(H.Import.Planner.Plan(await _w.ReadAsync()).HasChanges);
    }

    [Fact]
    public async Task Undo_puts_everything_back()
    {
        var before = H.State();
        Assert.Null(H.Import.PreviewUndo());
        Assert.Null(await H.Import.UndoAsync());
        await _w.ImportAsync();
        await _w.RestartAsync();

        var undo = H.Import.PreviewUndo()!;
        Assert.Equal((0, 0), (undo.PutBack, undo.Kept.Count));
        // Two actions, their two queues, a command, a timer group, a counter and a currency.
        Assert.Equal(8, undo.Removed);
        await H.Import.UndoAsync();

        Assert.Equal(before, H.State());
        Assert.Null(H.Import.PreviewUndo());
        Assert.Contains(H.Import.Planner.Plan(await _w.ReadAsync()).Items, i => i is { Name: "Hello", Status: ProfileImportStatus.New });
    }

    [Fact]
    public async Task Undo_of_a_newer_backup_gives_the_older_version_back_and_switches_nothing_on()
    {
        await _w.ImportAsync();
        H.Edit(p => p.Actions.Single(a => a.Name == "Hello").Enabled = true);
        NewerSource();
        await _w.ImportAsync();
        H.Edit(p => p.Actions.Single(a => a.Name == "Hello").Enabled = false);

        var undo = (await H.Import.UndoAsync())!;

        Assert.Equal((4, 2), (undo.PutBack, undo.Removed));   // action, command, timer group and counter; the second command and its action
        Assert.Equal(("Hello there", false), (H.Action("Hello").SubActions[0].Parameters["message"], H.Action("Hello").Enabled));
        Assert.Equal(["!hello"], H.Command("Hello").Commands);
        Assert.Equal(7L, H.Globals.GetValue("wins"));
        Assert.DoesNotContain(H.Profile.Snapshot.Actions, a => a.Name == "Second");
    }

    [Fact]
    public async Task Undo_names_a_chat_game_that_uses_an_action_that_goes()
    {
        await _w.ImportAsync();
        var game = Cuebot.Core.ChatGames.ChatGame.Template(Cuebot.Core.ChatGames.ChatGameKind.Spin);
        game.Outcomes[0].Reply.ActionId = H.Action("Tip").Id;
        H.Edit(p => p.ChatGames = [game]);
        Assert.Contains(new ImportKeptItem("chat games", game.Name), H.Import.PreviewUndo()!.StillUsing);
    }

    [Fact]
    public async Task Undo_keeps_what_the_streamer_changed_and_says_so()
    {
        await _w.ImportAsync();
        H.Edit(p => p.Actions.Single(a => a.Name == "Hello").SubActions[0].Parameters["message"] = "Mine");
        H.Globals.SetValue("wins", 8L, persist: true);
        H.Edit(p => p.Actions.Single(a => a.Name == "Mine").SubActions.Add(new() { Type = "core.runAction", Parameters = { ["action"] = "Tip" } }));

        var undo = H.Import.PreviewUndo()!;
        Assert.Equal([new("actions", "Hello"), new("global variables", "wins")], undo.Kept.OrderBy(k => k.Kind, StringComparer.Ordinal));
        Assert.Contains(new ImportKeptItem("actions", "Mine"), undo.StillUsing);
        await H.Import.UndoAsync();

        Assert.Equal("Mine", H.Action("Hello").SubActions[0].Parameters["message"]);
        Assert.Equal(["!hello"], H.Command("Hello").Commands);   // the parts of one item stay together
        Assert.Contains(H.Profile.Snapshot.Queues, q => q.Name == H.Action("Hello").Queue);
        Assert.Equal(8L, H.Globals.GetValue("wins"));
        Assert.DoesNotContain(H.Profile.Snapshot.Actions, a => a.Name == "Tip");
        // It is still known where they came from.
        var plan = H.Import.Planner.Plan(await _w.ReadAsync());
        Assert.Equal(ProfileImportStatus.YouChanged, plan.Items.Single(i => i.Name == "Hello").Status);
    }

    [Fact]
    public async Task A_plan_from_before_a_change_is_not_carried_out()
    {
        var source = await _w.ReadAsync();
        var plan = H.Import.Planner.Plan(source);
        H.Commands.Save(new() { Name = "Hello", Commands = ["!other"] });
        var before = H.State();
        await Assert.ThrowsAsync<ImportStaleException>(() => H.Import.ApplyAsync(plan));
        Assert.Equal(before, H.State());

        // Also when it changes while the backup is made.
        plan = H.Import.Planner.Plan(source);
        H.Import.Backup = () =>
        {
            H.Globals.Set("wins", "1", persist: true);
            return "x";
        };
        await Assert.ThrowsAsync<ImportStaleException>(() => H.Import.ApplyAsync(plan));
        Assert.DoesNotContain(H.Profile.Snapshot.Actions, a => a.Name == "Hello");
        Assert.Equal("1", H.Globals.Get("wins"));
    }

    [Fact]
    public async Task There_is_a_backup_of_the_latest_edits_first_and_without_one_nothing_happens()
    {
        var before = H.State();
        H.Import.Backup = () => throw new UnauthorizedAccessException("no access");
        await Assert.ThrowsAsync<ImportBackupException>(() => _w.ImportAsync());
        Assert.Equal(before, H.State());

        H.Edit(p => p.Actions.Add(new() { Name = "Just now" }));
        var saved = "";
        H.Import.Backup = () =>
        {
            saved = File.ReadAllText(PathOf("actions.json"));
            return "backup.zip";
        };
        Assert.Equal("backup.zip", (await _w.ImportAsync()).Backup);
        Assert.Contains("Just now", saved);
        Assert.DoesNotContain("Drink water", saved);

        H.Import.Backup = () => throw new UnauthorizedAccessException("no access");
        Assert.Null((await _w.ImportAsync()).Backup);   // nothing to import: no backup needed
        NewerSource();
        Assert.Null((await _w.ImportAsync(new() { ContinueWithoutBackup = true })).Backup);
    }

    [Fact]
    public async Task Another_profile_does_not_get_the_import()
    {
        var plan = H.Import.Planner.Plan(await _w.ReadAsync());
        H.Import.ActiveProfile = () => ("main", true);
        await Assert.ThrowsAsync<ImportProfileChangedException>(() => H.Import.ApplyAsync(plan));
        var id = "main";
        H.Import.ActiveProfile = () => (id, false);
        H.Import.Backup = () => id = "other";
        await Assert.ThrowsAsync<ImportProfileChangedException>(() => H.Import.ApplyAsync(plan));
        Assert.DoesNotContain(H.Profile.Snapshot.Actions, a => a.Name == "Hello");
    }

    [Fact]
    public async Task Damaged_undo_data_is_set_aside_and_changes_nothing()
    {
        await _w.ImportAsync();
        var before = H.State();
        File.WriteAllText(PathOf(ImportJournal.UndoName), "{ \"Items\": [");
        File.WriteAllText(PathOf(ImportJournal.RunningName), "");
        Assert.Null(H.Import.Recover());
        Assert.Null(H.Import.PreviewUndo());
        Assert.Equal(before, H.State());
        Assert.True(File.Exists(PathOf(ImportJournal.UndoName + ".damaged")) && File.Exists(PathOf(ImportJournal.RunningName + ".damaged")));
    }

    [Fact]
    public async Task Nothing_fires_while_importing_updating_or_taking_back()
    {
        var engine = H.Get<ActionEngine>();
        H.Edit(p => p.Actions.Add(new() { Name = "Watcher", Triggers = [new() { Type = Core.Variables.VariableEvents.GlobalUpdated }, new() { Type = Core.Variables.VariableEvents.GlobalCreated }] }));
        var events = new List<BotEvent>();
        H.Bus.Subscribe(events.Add);
        engine.Start();

        await _w.ImportAsync();
        NewerSource();
        await _w.ImportAsync();
        await H.Import.UndoAsync();
        Assert.Empty(events);

        H.Globals.SetValue("wins", 1L, persist: true);   // the streamer's own change still does
        Assert.NotEmpty(events);
    }
}
