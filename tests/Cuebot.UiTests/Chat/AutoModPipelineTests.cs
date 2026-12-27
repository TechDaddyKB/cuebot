using Cuebot.App;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Giveaways;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Events;
using Cuebot.Core.Points;
using Cuebot.Core.Users;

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
