using Cuebot.App;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Giveaways;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Events;
using Cuebot.Core.Points;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;
using Cuebot.Speech;

namespace Cuebot.UiTests.Chat;

/// <summary>Auto-moderation in the real app: what a blocked message must not reach, and what is saved.</summary>
public sealed class AutoModPipelineTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-automod-").FullName;
    private readonly AppHost _host;
    private readonly List<string> _seen = [];
    private int _id;

    public AutoModPipelineTests()
    {
        _host = AppHost.Create(new AppPaths(_dataDir));
        // What the app starts before any platform connects; it brings the services that run now and then with it.
        _host.Get<TimerService>();
        _host.Get<EventBus>().Subscribe(e =>
        {
            lock (_seen) _seen.Add(e.Type);
        });
    }

    private static readonly string[] Platforms = ["twitch", "youtube", "kick", "rumble"];

    private void Say(string platform, string userId, string text, string type = "chatMessage") =>
        _host.Get<EventBus>().Publish(new BotEvent($"{platform}.{type}", new Dictionary<string, object?>
        {
            ["isBroadcaster"] = false, ["isModerator"] = false, ["isVip"] = false,
            ["userId"] = userId, ["user"] = "Viewer" + userId, ["userName"] = "viewer" + userId, ["message"] = text, ["messageId"] = $"m{++_id}",
            ["amount"] = type == "rant" ? 5.0 : null,
        }));

    [Fact]
    public void A_blocked_message_reaches_nothing_in_the_app()
    {
        var points = _host.Get<PointsService>();
        points.UpdateSettings(s => (s.OnlyWhileLive, s.MessageAmount, s.MessageCooldownSeconds) = (false, 5, 0));
        var giveaways = _host.Get<Giveaways>();
        giveaways.Open(new GiveawayOptions { Title = "Mug", Command = "!join" });
        _host.Get<CommandStore>().Save(new CommandDefinition { Name = "Join", Commands = ["!join"] });
        _host.Get<CommandService>();
        _host.Get<OverlayEventBridge>();
        var overlay = new List<string>();
        using var feed = _host.Get<OverlayFeed>().Subscribe(m =>
        {
            lock (overlay) overlay.Add(m.Json);
        });
        var hub = _host.Get<ChatHub>();
        var mod = _host.Get<AutoModService>();
        mod.UpdateSettings(s => (s.Words.Enabled, s.Words.Words) = (true, ["badword"]));
        mod.SetMode(AutoModMode.WatchOnly);
        mod.SetMode(AutoModMode.On);

        foreach (var platform in Platforms) Say(platform, "7", "!join badword");

        lock (_seen) Assert.DoesNotContain(_seen, t => t.EndsWith(".chatMessage", StringComparison.Ordinal) || t == ChatHub.MessageEvent || t.StartsWith("command", StringComparison.Ordinal));
        Assert.Empty(hub.RecentMessages());
        Assert.Empty(giveaways.Entrants);
        Assert.Empty(overlay);
        Assert.All(Platforms, p => Assert.Equal(0, points.Get(p, "7")));
        Assert.Empty(_host.Get<UserRegistry>().All());
        Assert.Equal(4, mod.Log().Count);

        // The same without the word does all of it, so the checks above mean something.
        Say("twitch", "8", "!join");
        lock (_seen) Assert.Contains(_seen, t => t.StartsWith("command", StringComparison.Ordinal));
        Assert.Single(hub.RecentMessages());
        Assert.Single(giveaways.Entrants);
        Assert.NotEmpty(overlay);
        Assert.Equal(5, points.Get("twitch", "8"));
        Assert.Single(_host.Get<UserRegistry>().All());
    }

    [Fact]
    public async Task A_blocked_message_is_not_read_out()
    {
        _host.Get<ChatHub>();
        using var settings = new JsonFile<SpeechSettings>(Path.Combine(_dataDir, "test-speech.json"), _host.Get<AppLog>());
        settings.Value.SpeakChat.Enabled = true;
        await using var speech = new SpeechService(settings, [], new Speech.FakePlayer(), _host.Get<EventBus>(), _host.Get<AppLog>());
        var queued = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        speech.StateChanged += () =>
        {
            if (speech.QueueLength > 0) queued.TrySetResult();
        };
        speech.Paused = true;
        await speech.StartAsync(TestContext.Current.CancellationToken);
        var mod = _host.Get<AutoModService>();
        mod.UpdateSettings(s => (s.Words.Enabled, s.Words.Words) = (true, ["badword"]));
        mod.SetMode(AutoModMode.WatchOnly);
        mod.SetMode(AutoModMode.On);

        Say("twitch", "7", "read this badword");
        Say("twitch", "8", "read this please");

        await queued.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.Contains("please", Assert.Single(speech.Queue).Text);
    }

    [Fact]
    public async Task A_strike_runs_the_action_of_its_level()
    {
        var action = new ActionDefinition
        {
            Name = "Tell the mods",
            SubActions = [new SubActionDefinition { Type = "core.setGlobal", Parameters = { ["name"] = "struck", ["value"] = "%userName% %strikes% %reason% %message%", ["persisted"] = "false" } }],
        };
        _host.Get<ProfileService>().Profile.Actions.Add(action);
        _host.Get<ProfileService>().NotifyChanged();
        var globals = _host.Get<GlobalVariables>();
        var ran = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _host.Get<ActionHistory>().Changed += (_, _) =>
        {
            if (globals.Get("struck") is not null) ran.TrySetResult();
        };
        var mod = _host.Get<AutoModService>();
        mod.UpdateSettings(s =>
        {
            (s.Words.Enabled, s.Words.Words) = (true, ["badword"]);
            s.Strikes[1].ActionId = action.Id;
        });
        mod.SetMode(AutoModMode.WatchOnly);
        mod.SetMode(AutoModMode.On);

        Say("rumble", "7", "badword");
        await mod.WhenIdle();
        Assert.Null(globals.Get("struck"));   // that was only the first
        Say("rumble", "7", "badword %userName% %strikes%");
        await ran.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Assert.Equal("viewer7 2 a blocked word badword %userName% %strikes%", globals.Get("struck"));
    }

    [Fact]
    public async Task A_locked_action_does_not_run_for_a_strike_and_the_log_says_so()
    {
        var action = new ActionDefinition
        {
            Name = "From somebody else", Review = new ActionReview(),
            SubActions = [new SubActionDefinition { Type = "core.setGlobal", Parameters = { ["name"] = "struck", ["value"] = "yes", ["persisted"] = "false" } }],
        };
        _host.Get<ProfileService>().Profile.Actions.Add(action);
        _host.Get<ProfileService>().NotifyChanged();
        Assert.NotNull(_host.Get<ActionEngine>().WhyBlocked(action));
        var mod = _host.Get<AutoModService>();
        mod.UpdateSettings(s =>
        {
            (s.Words.Enabled, s.Words.Words) = (true, ["badword"]);
            s.Strikes[0].ActionId = action.Id;
        });
        mod.SetMode(AutoModMode.WatchOnly);
        mod.SetMode(AutoModMode.On);

        Say("rumble", "7", "badword");
        await mod.WhenIdle();

        Assert.Null(_host.Get<GlobalVariables>().Get("struck"));
        Assert.Empty(_host.Get<ActionHistory>().Entries);
        Assert.Contains("locked", Assert.Single(mod.Log()).Note);
    }

    [Fact]
    public void A_paid_message_goes_out_whatever_it_says()
    {
        var mod = _host.Get<AutoModService>();
        mod.UpdateSettings(s => (s.Words.Enabled, s.Words.Words) = (true, ["badword"]));
        mod.SetMode(AutoModMode.WatchOnly);
        mod.SetMode(AutoModMode.On);
        Say("rumble", "7", "badword", "rant");
        lock (_seen) Assert.Contains("rumble.rant", _seen);
        Assert.Empty(mod.Log());
    }

    [Fact]
    public void Nothing_is_written_until_it_is_used()
    {
        Say("twitch", "7", "HELLO EVERYBODY IN THE CHAT TODAY");
        _host.Get<AutoModService>().Flush();
        Assert.Empty(Directory.GetFiles(_dataDir, "auto-moderation*"));
        lock (_seen) Assert.Contains("twitch.chatMessage", _seen);
    }

    [Fact]
    public void Restoring_a_backup_brings_back_the_correct_strikes()
    {
        var folder = Directory.CreateTempSubdirectory("cuebot-restore-");
        try
        {
            var paths = new AppPaths(folder.FullName);
            var backups = new Cuebot.App.Shell.BackupService(paths, () => 5);
            using var log = new AppLog();
            var bus = new EventBus(log);
            using (var original = new AutoModService(paths, bus, log))
            {
                original.SetStrikes([new() { Platform = "Twitch", UserId = "9", Count = 2 }]);
                var zip = backups.Create("manual").Path;
                original.ResetAllStrikes();
                backups.ScheduleRestore(zip);
            }
            new Cuebot.App.Shell.BackupService(paths, () => 5).ApplyPendingRestore();
            using var restored = new AutoModService(paths, bus, log);
            Assert.Equal(2, restored.GetStrikes("Twitch", "9"));
            Assert.Equal(0, restored.GetStrikes("Kick", "9"));
        }
        finally { folder.Delete(true); }
    }

    [Fact]
    public void A_backup_holds_the_settings_the_strikes_and_the_log()
    {
        var mod = _host.Get<AutoModService>();
        mod.UpdateSettings(s => (s.Words.Enabled, s.Words.Words) = (true, ["badword"]));
        mod.SetMode(AutoModMode.WatchOnly);
        mod.SetMode(AutoModMode.On);
        Say("twitch", "7", "badword");
        mod.Flush();
        var backups = new Cuebot.App.Shell.BackupService(new AppPaths(_dataDir), () => 5);
        var zip = backups.Create("manual").Path;
        using var archive = System.IO.Compression.ZipFile.OpenRead(zip);
        Assert.Contains(archive.Entries, e => e.FullName == AutoModService.SettingsFile);
        Assert.Contains(archive.Entries, e => e.FullName == AutoModService.DataFile);
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        Directory.Delete(_dataDir, true);
    }
}
