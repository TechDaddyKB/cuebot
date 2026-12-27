using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Transfer;

namespace Cuebot.Tests.Transfer;

/// <summary>An import replaces nothing by itself, starts nothing by itself, and is written completely or not at all.</summary>
public sealed class SafeImportTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("cuebot-safe-import-").FullName;
    private readonly AppPaths _paths;
    private readonly TransferTestEnv _env;

    public SafeImportTests()
    {
        _paths = new AppPaths(_folder);
        _env = new TransferTestEnv(_paths);
        _env.Edit(p =>
        {
            p.Actions.Add(new ActionDefinition { Name = "Mine", Group = "own" });
            p.Actions.Add(new ActionDefinition { Name = "Caller", SubActions = [new SubActionDefinition { Type = "core.runAction", Parameters = { ["action"] = "Mine" } }] });
            p.Timers.Add(new TimerDefinition { Name = "My timer" });
        });
        _env.Commands.Save(new CommandDefinition { Name = "Hello", Commands = ["!mine"],
            ExtraRules = new() { Requirements = [new() { Kind = RequirementKind.Cost, Amount = 9 }] } });
        _env.Globals.SetValue("count", 1L, persist: true);
        Flush();
    }

    private void Flush()
    {
        _env.Profile.Flush();
        _env.Commands.Flush();
        _env.Globals.Flush();
    }

    private static TransferBundle Bundle() => new()
    {
        Actions =
        [
            new ActionDefinition { Name = "Mine", Triggers = [new TriggerDefinition { Type = "core.timer", Settings = { ["timer"] = "Tick" } }],
                SubActions = [new SubActionDefinition { Type = "core.log" }] },
            new ActionDefinition { Name = "Script", SubActions = [new SubActionDefinition { Type = "code.csharp" }] },
            new ActionDefinition { Name = "Plain", SubActions = [new SubActionDefinition { Type = "core.log" }] },
        ],
        Queues = [new QueueDefinition { Name = "Alerts" }],
        Timers = [new TimerDefinition { Name = "Tick", IntervalSeconds = 1 }],
        Commands = [new CommandDefinition { Name = "Hello", Commands = ["!hello"] }, new CommandDefinition { Name = "Other", Commands = ["!other"] }],
        Globals = [Global("count", "99"), Global("fresh", "\"new\"")],
    };

    private static TransferGlobal Global(string name, string json) =>
        new() { Name = name, Value = System.Text.Json.JsonDocument.Parse(json).RootElement.Clone() };

    private ImportPlan Plan(ImportMode? mode = null)
    {
        var plan = _env.Service.Preview(TransferCodec.Encode(Bundle()));
        if (mode is { } m) foreach (var item in plan.Items) item.Mode = m;
        return plan;
    }

    private string State() => TransferTestEnv.Canon(new
    {
        _env.Profile.Snapshot.Actions, _env.Profile.Snapshot.Queues, _env.Profile.Snapshot.Timers, _env.Commands.Snapshot,
        Globals = _env.Globals.Snapshot().Select(g => new { g.Name, g.Text, g.Persisted }),
    });

    private string OnDisk()
    {
        using var read = new TransferTestEnv(_paths);
        return TransferTestEnv.Canon(new
        {
            read.Profile.Snapshot.Actions, read.Profile.Snapshot.Queues, read.Profile.Snapshot.Timers, read.Commands.Snapshot,
            Globals = read.Globals.Snapshot().Select(g => new { g.Name, g.Text, g.Persisted }),
        });
    }

    [Fact]
    public async Task By_default_nothing_is_replaced_and_automation_comes_in_off()
    {
        var before = _env.Profile.Snapshot.FindAction("Mine")!;
        var changes = await _env.Service.ApplyAsync(Plan());

        Assert.Equal(0, changes.Overwritten);
        Assert.Equal(TransferTestEnv.Canon(before), TransferTestEnv.Canon(_env.Profile.Snapshot.FindAction("Mine")));
        Assert.Equal("!mine", _env.Commands.Find("Hello")!.Commands[0]);
        Assert.Equal(1L, _env.Globals.GetValue("count")); // kept
        Assert.Equal("new", _env.Globals.GetValue("fresh"));
        Assert.False(_env.Profile.Snapshot.FindAction("Mine (2)")!.Enabled);
        Assert.False(_env.Profile.Snapshot.FindAction("Script")!.Enabled);
        Assert.True(_env.Profile.Snapshot.FindAction("Plain")!.Enabled); // nothing starts it by itself
        Assert.False(_env.Profile.Snapshot.Timers.Single(t => t.Name == "Tick").Enabled);
        Assert.False(_env.Commands.Find("Hello (2)")!.Enabled);
        Assert.Equal(["Hello (2)", "Other", "Tick", "Mine (2)", "Script"], changes.SwitchedOff.Select(i => i.Name));
        Assert.Equal("Script", Assert.Single(changes.SwitchedOff, i => i.NeedsReview).Name);

        Assert.Equal(2, await _env.Service.EnableAsync([.. changes.SwitchedOff.Where(i => i.Name is "Tick" or "Other")]));
        Assert.True(_env.Profile.Snapshot.Timers.Single(t => t.Name == "Tick").Enabled);
        Assert.True(_env.Commands.Find("Other")!.Enabled);
        Assert.False(_env.Profile.Snapshot.FindAction("Script")!.Enabled);
    }

    [Fact]
    public async Task An_imported_timer_and_its_script_do_not_fire()
    {
        var bundle = Bundle();
        bundle.Actions[0].SubActions.Add(new SubActionDefinition { Type = "code.csharp" });
        bundle.Timers[0].Enabled = true;
        bundle.Actions[0].Enabled = true;
        var bus = new EventBus(_env.Log);
        var clock = new ManualTime();
        using var timers = new TimerService(_env.Profile, bus, clock, log: _env.Log);
        var fired = new List<string>();
        using var subscription = bus.Subscribe(e => { if (e.Type == TimerService.EventType) fired.Add((string)e.Args["timerName"]!); });
        void Run()
        {
            for (var i = 0; i < 400; i++)
            {
                timers.Tick();
                clock.Now += TimeSpan.FromSeconds(1);
            }
        }

        var changes = await _env.Service.ApplyAsync(_env.Service.Preview(TransferCodec.Encode(bundle)));
        Run();
        Assert.Contains("My timer", fired); // the streamer's own one still does
        Assert.DoesNotContain("Tick", fired);
        await _env.Service.EnableAsync([.. changes.SwitchedOff.Where(i => i.Name == "Tick")]);
        Run();
        Assert.Contains("Tick", fired);
        var imported = _env.Profile.Snapshot.FindAction("Mine (2)")!;
        Assert.False(imported.Enabled);
        Assert.Equal("Runs script code on your computer.", Plan().Items.Single(i => i.Name == "Script").ReviewReason);
    }

    [Fact]
    public void Actions_that_run_or_switch_on_a_script_need_the_same_review()
    {
        SubActionDefinition Step(string type, string action) => new() { Type = type, Parameters = { ["action"] = action } };
        var script = new ActionDefinition { Name = "Script", SubActions = [new SubActionDefinition { Type = "code.python" }] };
        var bundle = new TransferBundle
        {
            Actions =
            [
                script,
                new ActionDefinition { Name = "A", SubActions = [Step("core.runAction", "B")] },
                new ActionDefinition { Name = "B", SubActions = [new SubActionDefinition { Type = "core.group", Branches = { ["Steps"] = [Step("core.runAction", "script")] } }] },
                new ActionDefinition { Name = "ById", SubActions = [Step("core.setActionState", script.Id.ToString())] },
                new ActionDefinition { Name = "Dynamic", SubActions = [Step("core.runAction", "%x%")] },
                new ActionDefinition { Name = "Elsewhere", SubActions = [Step("core.runAction", "Not imported")] },
                new ActionDefinition { Name = "Program", SubActions = [new SubActionDefinition { Type = "core.runProgram" }] },
                new ActionDefinition { Name = "Keys", SubActions = [new SubActionDefinition { Type = "input.keyboardPress" }] },
            ],
        };
        var plan = BundleImporter.Preview(bundle, TransferTarget.Empty);
        Assert.Equal(["Elsewhere"], plan.Items.Where(i => !i.NeedsReview).Select(i => i.Name));
        Assert.All(plan.Items.Where(i => i.NeedsReview), i => Assert.True(i.StartsOff));
    }

    private static ActionDefinition With(string name, params string[] types) =>
        new() { Name = name, SubActions = [.. types.Select(t => new SubActionDefinition { Type = t })] };

    private static string[] ToReview(params ActionDefinition[] actions) =>
        [.. BundleImporter.Preview(new TransferBundle { Actions = [.. actions] }, TransferTarget.Empty).Items.Where(i => i.NeedsReview).Select(i => i.Name)];

    [Theory]
    [InlineData("core.httpRequest")]
    [InlineData("remote.sendSignal")]
    [InlineData("remote.runAction")]
    [InlineData("obs.rawRequest")]
    [InlineData("obs.rawBatch")]
    [InlineData("obs.callVendorRequest")]
    [InlineData("OBS.RAWREQUEST")]
    [InlineData("slobs.raw")]
    [InlineData("vtubestudio.rawRequest")]
    [InlineData("fourthwall.sendThankYou")]
    public void Web_raw_and_remote_steps_need_a_review(string type)
    {
        Assert.Equal(["A"], ToReview(With("A", type)));
        Assert.Equal(["A", "B"], ToReview(With("A", type), new ActionDefinition { Name = "B",
            SubActions = [new SubActionDefinition { Type = "core.group", Branches = { ["Steps"] = [new SubActionDefinition { Type = "core.runAction", Parameters = { ["action"] = "A" } }] } }] }));
    }

    [Theory]
    [InlineData("core.readFile", "chat.send")]
    [InlineData("core.readLines", "twitch.sendMessage")]
    [InlineData("core.readRandomLine", "discord.sendMessage")]
    [InlineData("core.readSpecificLine", "websocket.clientSend")]
    [InlineData("desktop.getClipboard", "ifttt.notificationBasic")]
    [InlineData("desktop.getClipboard", "core.udpBroadcast")]
    [InlineData("obs.getStreamService", "someNewModule.post")]
    public void Reading_private_things_needs_a_review_when_the_import_can_send_them(string read, string send)
    {
        Assert.Equal(["Both"], ToReview(With("Both", "core.log", read, send)));
        Assert.Equal(["Reads"], ToReview(With("Reads", read), With("Sends", send)));   // through a variable
        Assert.Empty(ToReview(With("Reads", read, "core.log", "audio.playSound", "twitch.getChannelInfo")));
        Assert.Empty(ToReview(With("Sends", send, "obs.setText", "speech.speak")));
    }

    [Fact]
    public async Task Imported_actions_use_the_queue_that_is_there()
    {
        var mine = Guid.NewGuid();
        _env.Edit(p => p.Queues.Add(new QueueDefinition { Id = mine, Name = "Alerts", Blocking = true }));
        var bundle = new TransferBundle
        {
            Queues = [new QueueDefinition { Name = "alerts" }, new QueueDefinition { Name = "New queue" }],
            Actions =
            [
                new ActionDefinition { Name = "Queued", Queue = "alerts", SubActions = [new SubActionDefinition { Type = "core.setActionQueuePause", Parameters = { ["queue"] = "alerts" } }] },
                new ActionDefinition { Name = "Mine" },
            ],
        };
        var plan = _env.Service.Preview(TransferCodec.Encode(bundle));
        Assert.Equal([ImportMode.Skip, ImportMode.AddAsNew], plan.Of(TransferKind.Queue).Select(i => i.Mode));
        Assert.Equal(ImportMode.AddAsNew, plan.Items.Single(i => i.Name == "Mine").Mode);   // others as before

        var changes = await _env.Service.ApplyAsync(plan);
        Assert.Equal(1, changes.Skipped);
        Assert.Equal(["Mine → Mine (2)"], changes.Renamed);
        var queues = _env.Profile.Snapshot.Queues;
        Assert.Equal(["Alerts", "New queue"], queues.Select(q => q.Name).Where(n => n is not "Default").Order());
        Assert.True(queues.Single(q => q.Id == mine).Blocking);
        var queued = _env.Profile.Snapshot.FindAction("Queued")!;
        Assert.Equal("Alerts", queued.Queue);
        Assert.Equal("Alerts", queued.SubActions[0].Parameters["queue"]);
    }

    [Fact]
    public async Task A_command_store_that_fails_changes_nothing()
    {
        var (before, disk) = (State(), OnDisk());
        Action failing = () => throw new InvalidOperationException("boom");
        _env.Commands.Changed += failing;
        var error = await Assert.ThrowsAsync<ImportFailedException>(() => _env.Service.ApplyAsync(Plan(ImportMode.Overwrite)));
        _env.Commands.Changed -= failing;

        Assert.True(error.RolledBack, error.Message);
        Assert.Contains("commands", error.Message);
        Assert.Contains("boom", error.Message);
        Assert.Equal(before, State());
        Assert.Equal(disk, OnDisk());
    }

    [Theory]
    [InlineData("commands.json", "commands")]
    [InlineData("globals.json", "global variables")]
    [InlineData("actions.json", "actions, queues and timers")]
    public async Task A_store_that_cannot_be_written_puts_the_earlier_ones_back(string file, string named)
    {
        var (before, disk) = (State(), OnDisk());
        Directory.CreateDirectory(Path.Combine(_folder, file + ".tmp")); // the save writes there first

        var error = await Assert.ThrowsAsync<ImportFailedException>(() => _env.Service.ApplyAsync(Plan(ImportMode.Overwrite)));

        Assert.Contains(named, error.Message);
        Assert.Equal(before, State());
        Assert.True(error.RolledBack, error.Message);
        Assert.Contains("Nothing was imported", error.Message);
        Assert.Contains("keeps trying", error.Message);
        Assert.Equal(disk, OnDisk());

        Directory.Delete(Path.Combine(_folder, file + ".tmp"));
        Flush();
        Assert.Equal(disk, OnDisk());
        await _env.Service.ApplyAsync(Plan(ImportMode.Overwrite)); // and it works once the disk does
        Assert.Equal("!hello", _env.Commands.Find("Hello")!.Commands[0]);
    }

    [Fact]
    public async Task A_failed_backup_stops_the_import_until_the_user_says_otherwise()
    {
        var before = State();
        _env.Service.BackupBeforeReplace = () => throw new UnauthorizedAccessException("no access");
        var error = await Assert.ThrowsAsync<ImportBackupException>(() => _env.Service.ApplyAsync(Plan(ImportMode.Overwrite)));
        Assert.Contains("no access", error.Message);
        Assert.Equal(before, State());

        Assert.Null((await _env.Service.ApplyAsync(Plan(ImportMode.Overwrite), new ImportOptions { ContinueWithoutBackup = true })).Backup);
        Assert.Equal("!hello", _env.Commands.Find("Hello")!.Commands[0]);

        // Nothing replaced: no backup needed, so its failure does not matter.
        await _env.Service.ApplyAsync(Plan());
    }

    [Fact]
    public async Task The_backup_holds_the_latest_edits()
    {
        string? saved = null;
        _env.Service.BackupBeforeReplace = () =>
        {
            saved = File.ReadAllText(_paths.File("commands.json"));
            return "backup.zip";
        };
        _env.Commands.Save(new CommandDefinition { Name = "Just now", Commands = ["!now"] });
        var changes = await _env.Service.ApplyAsync(Plan(ImportMode.Overwrite));
        Assert.Equal("backup.zip", changes.Backup);
        Assert.Contains("Just now", saved);
        Assert.DoesNotContain("!hello", saved);
    }

    private sealed class ManualTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 5, 12, 0, 30, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    public void Dispose()
    {
        _env.Dispose();
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }
}
