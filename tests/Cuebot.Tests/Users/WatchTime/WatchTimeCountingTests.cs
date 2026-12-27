using Cuebot.Core.Chat;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;

namespace Cuebot.Tests.Users.WatchTime;

public sealed class WatchTimeCountingTests : IDisposable
{
    private readonly WatchTimeHarness _h = new();
    public void Dispose() => _h.Dispose();

    private void Set(Action<WatchTimeSettings> change) => _h.Watch.UpdateSettings(change);

    [Fact]
    public void Off_by_default_nothing_is_counted_and_nothing_is_written()
    {
        using var h = new WatchTimeHarness(onDisk: true, settings: _ => { });
        h.Chat("1");
        h.List("1", "2");
        h.Minutes(5);
        h.Watch.Flush();
        Assert.False(new WatchTimeSettings().Enabled);
        Assert.Equal(0, h.Of("1"));
        Assert.Empty(Directory.GetFiles(h.Folder.Path, "watch-time-*"));
    }

    [Fact]
    public void Without_a_list_a_chatter_counts_for_fifteen_minutes_after_their_message()
    {
        _h.Chat("1");
        _h.Minutes(10);
        Assert.Equal(10, _h.Of("1"));
        _h.Minutes(20);
        Assert.Equal(15, _h.Of("1"));
    }

    [Fact]
    public void The_chat_time_is_a_setting()
    {
        Set(s => s.ChatMinutes = 3);
        _h.Chat("1");
        _h.Minutes(10);
        Assert.Equal(3, _h.Of("1"));
    }

    [Fact]
    public void People_who_chatted_just_before_it_was_turned_on_count()
    {
        using var h = new WatchTimeHarness(settings: _ => { });
        h.Chat("1");
        h.Minutes(4);
        h.Watch.UpdateSettings(s => s.Enabled = true);
        h.Watch.Tick();
        h.Minutes(30);
        Assert.Equal(11, h.Of("1"));   // the rest of their 15 minutes
    }

    [Fact]
    public void Nobody_earns_while_the_stream_is_offline()
    {
        _h.Twitch.IsLive = false;
        _h.Kick.IsLive = _h.YouTube.IsLive = null;
        _h.Minutes(5, () => _h.Chat("1"));
        Assert.Equal(0, _h.Of("1"));
        Assert.Equal(0, _h.Watch.Get("twitch", "1").OfflineMinutes);
    }

    [Fact]
    public void Only_the_platform_that_is_live_counts()
    {
        _h.Kick.IsLive = false;
        _h.Minutes(5, () => { _h.Chat("1"); _h.Chat("1", platform: "Kick"); });
        Assert.Equal(5, _h.Of("1"));
        Assert.Equal(0, _h.Of("1", "kick"));
    }

    [Fact]
    public void Offline_minutes_are_kept_apart_and_make_nobody_a_regular()
    {
        Set(s => (s.CountOffline, s.RegularHours) = (true, 1));
        _h.Twitch.IsLive = _h.Kick.IsLive = _h.YouTube.IsLive = false;
        _h.Minutes(70, () => _h.Chat("1"));
        var time = _h.Watch.Get("twitch", "1");
        Assert.Equal((0, 70, false, 60), (time.Minutes, time.OfflineMinutes, time.IsRegular, time.MinutesToRegular));
        Assert.Empty(_h.Watch.Leaderboard(5));
    }

    [Fact]
    public void Somebody_watching_a_live_platform_gets_no_offline_minutes_elsewhere()
    {
        Set(s => s.CountOffline = true);
        _h.Links.Link(new("twitch", "1", "one"), new("kick", "9", "one"));
        _h.Twitch.IsLive = false;
        _h.Minutes(5, () => { _h.Chat("1"); _h.Chat("9", platform: "Kick"); });
        var time = _h.Watch.Get("twitch", "1");
        Assert.Equal((5, 0), (time.Minutes, time.OfflineMinutes));
    }

    // ---- lists of viewers ----

    [Fact]
    public void With_a_list_people_who_only_watch_count_and_people_who_left_do_not()
    {
        _h.Twitch.Interval = TimeSpan.FromMinutes(5);
        _h.Chat("gone");
        _h.Minutes(0.5);
        _h.List("1", "2");
        _h.Minutes(2);
        _h.Chat("new");
        _h.Minutes(2);
        Assert.Equal((4, 4, 2, 0), (_h.Of("1"), _h.Of("2"), _h.Of("new"), _h.Of("gone")));
    }

    [Fact]
    public void An_empty_list_is_ignored_so_nobody_loses_and_nobody_gets_extra()
    {
        _h.Twitch.Interval = TimeSpan.FromMinutes(5);
        _h.List("1", "2");
        _h.Minutes(5);
        _h.List();
        _h.Minutes(5);
        _h.List("1");
        _h.Minutes(5);
        Assert.Equal((15, 10), (_h.Of("1"), _h.Of("2")));
    }

    [Fact]
    public void A_list_that_stops_coming_is_trusted_for_two_more_rounds_only()
    {
        _h.Twitch.Interval = TimeSpan.FromMinutes(5);
        _h.List("1");
        Assert.True(_h.Watch.HasViewerList("Twitch"));
        _h.Minutes(40);
        Assert.Equal(11, _h.Of("1"));
        Assert.False(_h.Watch.HasViewerList("Twitch"));
        _h.Minutes(5, () => _h.Chat("2"));
        Assert.Equal(5, _h.Of("2"));   // back to who chats
    }

    [Fact]
    public void A_list_that_was_cut_off_does_not_drop_people_who_chat()
    {
        (_h.Twitch.Interval, _h.Twitch.Limit) = (TimeSpan.FromMinutes(5), 2);
        _h.Chat("3");
        _h.Minutes(0.5);
        _h.List("1", "2");
        _h.Minutes(4);
        Assert.Equal((4, 4), (_h.Of("1"), _h.Of("3")));
    }

    [Fact]
    public void Test_events_other_platforms_lists_and_a_list_that_is_off_count_for_nothing()
    {
        _h.Kick.Interval = TimeSpan.FromMinutes(5);
        _h.List("kick", true, "1");
        _h.List("users", false, "1");
        _h.List("1");   // Twitch has no interval: the list is turned off
        _h.Minutes(3);
        Assert.Equal((0, 0), (_h.Of("1"), _h.Of("1", "kick")));
    }

    // ---- one count per person ----

    [Fact]
    public void Linked_accounts_on_two_live_platforms_get_one_minute_together()
    {
        _h.Links.Link(new("twitch", "1", "one"), new("youtube", "UCabcDEF", "one"));
        _h.Minutes(10, () => { _h.Chat("1"); _h.Chat("UCabcDEF", platform: "YouTube"); });
        Assert.Equal((10, 10), (_h.Of("1"), _h.Of("UCabcDEF", "YouTube")));
        Assert.Single(_h.Watch.Leaderboard(10));
        Assert.Null(_h.Watch.SavedFor("youtube", "UCabcDEF"));
    }

    [Fact]
    public void Linking_adds_the_minutes_up_and_unlinking_gives_them_back()
    {
        _h.Minutes(5, () => { _h.Chat("1"); _h.Chat("9", platform: "Kick"); });
        _h.Links.Link(new("twitch", "1", "one"), new("kick", "9", "one"));
        Assert.Equal(10, _h.Of("1"));
        _h.Minutes(5, () => _h.Chat("9", platform: "Kick"));
        Assert.Equal(15, _h.Of("1"));
        _h.Links.Unlink("kick", "9");
        Assert.Equal((10, 5), (_h.Of("1"), _h.Of("9", "kick")));   // they still counted on Twitch, so it got the minutes
    }

    // ---- left out ----

    [Fact]
    public void The_streamer_bots_names_and_groups_are_left_out()
    {
        Set(s => (s.IgnoredUsers, s.IgnoredGroups) = (["@UserNamed"], ["Helpers"]));
        _h.Groups.AddUser("Helpers", "twitch", "helper", "", createGroup: true);
        _h.Groups.AddUser("Helpers", "twitch", "", "byname", createGroup: true);
        _h.Twitch.Interval = TimeSpan.FromMinutes(5);
        _h.Twitch.OwnUserIds = ["me"];
        _h.Chat("owner", roles: ChatRoles.Broadcaster, platform: "Kick");
        _h.Chat("cue", bot: true);
        _h.Chat("7", "Nightbot");
        _h.Chat("8", "ByName");
        _h.List("me", "named", "helper", "fine");
        _h.Minutes(3);
        Assert.Equal(["fine"], _h.Watch.Leaderboard(10).Select(r => r.UserId));
        Assert.All(new[] { "me", "cue", "7", "8", "named", "helper" }, id => Assert.Equal(0, _h.Of(id)));
        Assert.Equal(0, _h.Of("owner", "kick"));
    }

    [Fact]
    public void A_person_is_left_out_with_all_their_accounts()
    {
        Set(s => s.IgnoredUsers = ["useralt"]);
        _h.Links.Link(new("twitch", "1", "one"), new("kick", "alt", "useralt"));
        _h.Minutes(3, () => _h.Chat("1"));
        Assert.Equal(0, _h.Of("1"));
    }

    [Fact]
    public void Bots_can_be_counted()
    {
        Set(s => s.IgnoreBots = false);
        _h.Minutes(3, () => _h.Chat("7", "Nightbot"));
        Assert.Equal(3, _h.Of("7"));
    }

    // ---- sleep, clocks, reconnects ----

    [Fact]
    public void Sleeping_gives_nothing_and_costs_at_most_a_minute()
    {
        _h.Chat("1");
        _h.Minutes(5);
        _h.Clock.Run(TimeSpan.FromHours(8));   // a steady clock that runs on (Windows)
        _h.Watch.Tick();
        Assert.Equal(5, _h.Of("1"));
        _h.Minutes(5, () => _h.Chat("1"));
        Assert.Equal(10, _h.Of("1"));
    }

    [Fact]
    public void Sleeping_gives_nothing_when_the_steady_clock_stood_still()
    {
        _h.Chat("1");
        _h.Minutes(5);
        _h.Clock.Shift(TimeSpan.FromHours(8));
        _h.Watch.Tick();
        _h.Minutes(5);   // they chatted 8 hours ago
        Assert.Equal(5, _h.Of("1"));
    }

    [Theory]
    [InlineData(-3)]
    [InlineData(3)]
    public void Setting_the_clock_makes_no_jump(double hours)
    {
        _h.Minutes(5, () => _h.Chat("1"));
        _h.Clock.Shift(TimeSpan.FromHours(hours));
        _h.Minutes(5, () => _h.Chat("1"));
        Assert.InRange(_h.Of("1"), 9, 10);
    }

    [Fact]
    public void Putting_the_clock_back_drops_nobody()
    {
        _h.Chat("1");
        _h.Minutes(5);
        _h.Clock.Shift(TimeSpan.FromHours(-3));
        _h.Minutes(5);
        Assert.Equal(10, _h.Of("1"));
    }

    [Fact]
    public void A_short_reconnect_costs_nobody_their_minute()
    {
        for (var i = 0; i < 10; i++)
        {
            _h.Twitch.IsLive = true;
            _h.Minutes(0.5, () => _h.Chat("1"));
            _h.Twitch.IsLive = null;
            _h.Kick.IsLive = _h.YouTube.IsLive = null;
            _h.Minutes(0.1);
        }
        Assert.Equal(5, _h.Of("1"));
    }

    [Fact]
    public void A_tick_that_comes_late_gives_one_minute_at_most()
    {
        _h.Chat("1");
        _h.Minutes(1);
        _h.Clock.Run(TimeSpan.FromSeconds(119));
        _h.Watch.Tick();
        Assert.Equal(2, _h.Of("1"));
    }

    [Fact]
    public void Turning_it_off_keeps_the_minutes_and_the_regulars()
    {
        Set(s => s.RegularHours = 1);
        _h.Watch.Set("twitch", "1", "one", 60);
        Set(s => s.Enabled = false);
        _h.Minutes(5, () => _h.Chat("1"));
        Assert.Equal(60, _h.Of("1"));
        Assert.True(_h.Watch.IsRegular("Twitch", "1"));
    }

    // ---- regulars ----

    [Fact]
    public void Becomes_a_regular_once_when_the_hours_are_full()
    {
        Set(s => s.RegularHours = 1);
        _h.Chat("1", "Ann");
        _h.Watch.Set("twitch", "1", "Ann", 58);
        _h.Minutes(1);
        Assert.False(_h.Watch.IsRegular("twitch", "1"));
        Assert.Equal(1, _h.Watch.Get("twitch", "1").MinutesToRegular);
        _h.Minutes(5);
        Assert.True(_h.Watch.IsRegular("twitch", "1"));
        var e = Assert.Single(_h.Regulars.Events);
        Assert.Equal(("Twitch", "Ann", "1", 60L, 1L, "1 hour", true),
            (e.Args["platform"], e.Args["user"], e.Args["userId"], e.Args["watchMinutes"], e.Args["watchHours"], e.Args["watchTime"], e.Args["isRegular"]));
    }

    [Fact]
    public void Nobody_is_a_regular_while_no_hours_are_set_and_raising_the_hours_takes_it_away()
    {
        _h.Watch.Set("twitch", "1", "one", 600);
        Assert.False(_h.Watch.IsRegular("twitch", "1"));
        Set(s => s.RegularHours = 10);
        Assert.True(_h.Watch.IsRegular("twitch", "1"));
        Set(s => s.RegularHours = 11);
        Assert.False(_h.Watch.IsRegular("twitch", "1"));
        Assert.Empty(_h.Regulars.Events);
    }

    [Fact]
    public void A_changed_total_can_make_a_regular_too()
    {
        Set(s => s.RegularHours = 1);
        _h.Watch.Add("twitch", "1", "one", 60);
        _h.Watch.Add("twitch", "1", "one", 60);
        Assert.Single(_h.Regulars.Events);
    }

    [Fact]
    public void Taking_minutes_away_stops_at_nothing_and_reaches_linked_accounts()
    {
        _h.Links.Link(new("twitch", "1", "one"), new("kick", "9", "one"));
        _h.Watch.SetMany([new("twitch", "1", "one", 10), new("kick", "9", "one", 20)]);
        Assert.Equal(15, _h.Watch.Add("twitch", "1", "one", -15).Minutes);
        Assert.Equal(40, _h.Watch.Set("twitch", "1", "one", 40).Minutes);
        Assert.Equal(0, _h.Watch.Add("kick", "9", "one", -1000).Minutes);
    }

    [Fact]
    public void The_leaderboard_shares_places_and_agrees_with_a_viewers_place()
    {
        _h.Watch.SetMany([new("twitch", "1", "a", 10), new("twitch", "2", "b", 30), new("kick", "3", "c", 30), new("twitch", "4", "nightbot", 99)]);
        Assert.Equal([(1, 30L), (1, 30L), (3, 10L)], _h.Watch.Leaderboard(10).Select(r => (r.Rank, r.Minutes)));
        Assert.Equal([1, 1, 3, 0, 0], new[] { _h.Watch.Place("twitch", "2"), _h.Watch.Place("kick", "3"), _h.Watch.Place("twitch", "1"),
            _h.Watch.Place("twitch", "4"), _h.Watch.Place("twitch", "nobody") });
        Assert.Equal(["2", "1"], _h.Watch.Leaderboard(10, "Twitch").Select(r => r.UserId));
        Assert.Single(_h.Watch.Leaderboard(1));
    }

    [Fact]
    public void Regulars_are_listed_here_or_everywhere()
    {
        Set(s => s.RegularHours = 1);
        _h.Watch.SetMany([new("twitch", "1", "a", 60), new("twitch", "2", "b", 90), new("twitch", "3", "c", 5), new("twitch", "4", "nightbot", 99)]);
        _h.Chat("1");
        _h.Chat("3");
        Assert.Equal(["1"], _h.Watch.Regulars(absentToo: false).Select(r => r.UserId));
        Assert.Equal(["1", "2"], _h.Watch.Regulars(absentToo: true).Select(r => r.UserId).Order());
        Set(s => s.RegularHours = 0);
        Assert.Empty(_h.Watch.Regulars(absentToo: true));
    }

    [Theory]
    [InlineData(0, "0 minutes")]
    [InlineData(1, "1 minute")]
    [InlineData(60, "1 hour")]
    [InlineData(61, "1 hour 1 minute")]
    [InlineData(725, "12 hours 5 minutes")]
    public void Reads_well(long minutes, string text) => Assert.Equal(text, WatchTimeText.Readable(minutes));
}
