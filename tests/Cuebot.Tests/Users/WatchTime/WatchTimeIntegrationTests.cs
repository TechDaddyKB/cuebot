using Cuebot.Core.Scripting;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Tests.Users.YouTube;

namespace Cuebot.Tests.Users.WatchTime;

public sealed class WatchTimeIntegrationTests
{
    [Fact]
    public void Moving_the_wall_clock_a_minute_and_a_half_does_not_award_a_minute()
    {
        using var h = new WatchTimeHarness();
        h.Chat("1");
        h.Clock.Shift(TimeSpan.FromSeconds(90));
        h.Watch.Tick();
        Assert.Equal(0, h.Of("1"));
        h.Minutes(1);
        Assert.Equal(1, h.Of("1"));
    }

    [Fact]
    public void Twelve_hours_across_a_daylight_saving_change_and_an_offline_restart()
    {
        using var h = new WatchTimeHarness(onDisk: true);
        h.Clock.Run(new DateTimeOffset(2026, 3, 8, 0, 0, 0, TimeSpan.Zero) - h.Clock.Now);
        h.Watch.Tick();
        h.Watch.UpdateSettings(s => s.RegularHours = 2);
        h.Links.Link(new("twitch", "1", "one"), new("kick", "9", "one"));
        h.Twitch.Interval = TimeSpan.FromMinutes(5);
        for (var i = 0; i < 720; i++)
        {
            if (i % 5 == 0) h.List("1");
            if (i % 15 == 0) h.Chat("9", platform: "Kick");
            h.Clock.Run(TimeSpan.FromMinutes(1));
            h.Watch.Tick();
        }
        Assert.Equal(720, h.Of("9", "kick"));
        h.Watch.Dispose();
        h.Clock.Run(TimeSpan.FromHours(1));
        h.Twitch.IsLive = h.Kick.IsLive = h.YouTube.IsLive = false;
        h.Restart();
        h.Minutes(5, () => h.Chat("1"));
        h.Links.Unlink("kick", "9");
        Assert.Equal((720L, 0L), (h.Of("1"), h.Of("9", "kick")));
        h.Twitch.IsLive = true;
        h.Minutes(1);
        Assert.Equal(721, h.Of("1"));
        Assert.Single(h.Regulars.Events);
    }

    [Fact]
    public async Task The_keeper_refreshes_watch_time_alone_then_moves_it_after_twelve_months()
    {
        using var h = new KeeperHarness(onDisk: false);
        using var watch = new WatchTimeService(null, h.Bus, h.Log, h.Users, h.Links, time: h.Clock);
        h.More.Add(watch);
        h.Rebuild();
        var id = KeeperHarness.Id(2);
        h.YouTube.Titles[id] = "New";
        watch.SetMany([new("youtube", id, "Old", 33, 4)]);
        await h.Run();
        await h.Days(29);
        Assert.Equal("New", watch.SavedFor("youtube", id)!.UserName);
        h.Links.Link(new("youtube", id, "New"), new("kick", "5", "Bird"));
        await h.Days(335);
        Assert.NotNull(watch.SavedFor("youtube", id));
        await h.Days(1);
        Assert.Null(watch.SavedFor("youtube", id));
        var moved = watch.SavedFor("kick", "5")!;
        Assert.Equal((33L, 4L), (moved.Minutes, moved.OfflineMinutes));
    }

    [Fact]
    public async Task A_link_or_import_changes_membership_quietly_and_a_new_crossing_runs_once()
    {
        using var h = new WatchTimeHarness(onDisk: true);
        h.Watch.UpdateSettings(s => s.RegularHours = 1);
        h.Watch.SetMany([new("twitch", "1", "one", 35), new("kick", "9", "one", 25)]);
        h.Links.Link(new("twitch", "1", "one"), new("kick", "9", "one"));
        var api = new ScriptApi([new GroupScriptFunctions(h.Groups, h.Watch)]);
        Task<object?> Check(string id) => api.CallAsync(null!, "groups.contains",
            new { group = "@Regulars", platform = "twitch", userId = id, user = "one" }, default);
        Assert.Equal(true, await Check("1"));
        Assert.Equal(false, await Check("2"));
        h.Links.Unlink("kick", "9");
        Assert.Equal(false, await Check("1"));
        h.Watch.SetMany([new("twitch", "1", "one", 65)]);
        Assert.Empty(h.Regulars.Events);
        h.Watch.ResetAll();
        h.Watch.Set("twitch", "1", "one", 60);
        h.Restart();
        h.Watch.Add("twitch", "1", "one", 5);
        Assert.Single(h.Regulars.Events);
        h.Watch.Add("twitch", "1", "one", -6);
        h.Watch.Add("twitch", "1", "one", 1);
        Assert.Equal(2, h.Regulars.Events.Count);
    }
}
