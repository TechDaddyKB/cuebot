using Cuebot.Core.Users;
using Cuebot.Core.Users.YouTube;
using static Cuebot.Tests.Users.YouTube.KeeperHarness;

namespace Cuebot.Tests.Users.YouTube;

public sealed class YouTubeViewerKeeperTests : IDisposable
{
    private readonly KeeperHarness _h = new();

    public void Dispose() => _h.Dispose();

    [Fact]
    public async Task A_viewer_with_points_is_checked_every_month_and_erased_after_twelve_months()
    {
        _h.See(Id(1), "Old name");
        _h.Give(Id(1));
        _h.YouTube.Titles[Id(1)] = "New name";
        await _h.Run();

        await _h.Days(40);
        Assert.Equal(100, _h.PointsOf(Id(1)));
        Assert.Equal("New name", _h.Users.Get("youtube", Id(1))!.UserName);
        Assert.Equal(Start, _h.Users.Get("youtube", Id(1))!.LastSeen);   // checked is not seen
        Assert.NotNull(_h.Keeper.LastChecked(Id(1)));

        await _h.Days(324);
        Assert.Equal(100, _h.PointsOf(Id(1)));
        await _h.Days(2);
        Assert.Equal(0, _h.PointsOf(Id(1)));
        Assert.Null(_h.Users.Get("youtube", Id(1)));
        Assert.Equal((1, 0, 0), (_h.Keeper.Status.ErasedInactive, _h.Keeper.Status.ErasedGone, _h.Keeper.Status.ErasedNotChecked));
        Assert.InRange(_h.YouTube.Calls.Count, 12, 15);
    }

    [Fact]
    public async Task An_import_may_ask_about_3000_viewers_a_day_and_leaves_the_rest_for_the_known_ones()
    {
        var most = YouTubeViewerKeeper.ImportUnits;
        var viewers = Enumerable.Range(1, most * 50 + 50).Select(n => (Id(n), (DateTimeOffset?)Start)).ToArray();
        _h.YouTube.Gone.Add(Id(2));
        var first = await _h.Keeper.CheckNewAsync(viewers, int.MaxValue);
        Assert.Equal(most, _h.YouTube.Calls.Count);
        Assert.True(first.Exists.ContainsKey(Id(1)));
        Assert.False(first.Exists.ContainsKey(Id(2)));
        var second = await _h.Keeper.CheckNewAsync(viewers[^50..], int.MaxValue);
        Assert.Equal(most, _h.YouTube.Calls.Count);
        Assert.NotEmpty(second.Problem ?? "");
        _h.Clock.Now = Start.AddDays(1);
        Assert.Equal(50, (await _h.Keeper.CheckNewAsync(viewers[^50..], 1)).Exists.Count);
        Assert.Equal(most + 1, _h.YouTube.Calls.Count);
    }

    [Fact]
    public async Task Without_an_import_its_calls_are_not_in_the_file()
    {
        _h.See(Id(1));
        _h.Give(Id(1));
        await _h.Days(31);
        Assert.DoesNotContain("importUnits", System.Text.Json.JsonSerializer.Serialize(new YouTubeViewersFile { Units = 3 }, Cuebot.Core.Storage.Json.Options), StringComparison.OrdinalIgnoreCase);
        Assert.NotEmpty(_h.YouTube.Calls);
    }

    [Fact]
    public async Task Viewers_without_anything_worth_keeping_still_go_after_30_days_and_are_never_looked_up()
    {
        _h.See(Id(1));
        _h.Give(Id(1), 0);
        await _h.Run();
        await _h.Days(29);
        Assert.NotNull(_h.Users.Get("youtube", Id(1)));
        await _h.Days(1);
        Assert.Null(_h.Users.Get("youtube", Id(1)));
        Assert.Empty(_h.YouTube.Calls);
    }

    [Fact]
    public async Task Switched_off_it_is_30_days_for_everyone_without_asking_YouTube()
    {
        _h.Keeper.UpdateSettings(false, 12);
        _h.See(Id(1));
        _h.Give(Id(1));
        await _h.Run();
        await _h.Days(29);
        Assert.Equal(100, _h.PointsOf(Id(1)));
        await _h.Days(1);
        Assert.Equal(0, _h.PointsOf(Id(1)));
        Assert.Empty(_h.YouTube.Calls);
    }

    [Fact]
    public async Task Fewer_months_can_be_chosen()
    {
        _h.Keeper.UpdateSettings(true, 2);
        _h.See(Id(1));
        _h.Give(Id(1));
        await _h.Run();
        await _h.Days(60);
        Assert.Equal(100, _h.PointsOf(Id(1)));
        await _h.Days(2);
        Assert.Equal(0, _h.PointsOf(Id(1)));
        _h.Keeper.UpdateSettings(true, 99);
        Assert.Equal(12, _h.Keeper.Months);
    }

    [Fact]
    public async Task Twitch_and_kick_viewers_do_not_change()
    {
        foreach (var platform in new[] { "twitch", "kick" })
        {
            _h.See("7", "Tim", platform);
            _h.Give("7", 55, platform, "Tim");
        }
        await _h.Run();
        await _h.Days(400);
        foreach (var platform in new[] { "twitch", "kick" })
        {
            Assert.Equal(55, _h.PointsOf("7", platform));
            Assert.Equal((Start, "Tim"), (_h.Users.Get(platform, "7")!.LastSeen, _h.Users.Get(platform, "7")!.UserName));
        }
        Assert.Empty(_h.YouTube.Calls);
    }

    [Fact]
    public async Task Old_data_files_load_and_long_unseen_viewers_are_checked_before_anything_is_erased()
    {
        // As the version before wrote them: no dates file, one viewer 45 days old, one with a balance only and no date at all.
        File.WriteAllText(_h.PathOf("user-variables.json"), $$$"""
            {"version":1,"users":[{"platform":"youtube","userId":"{{{Id(1)}}}","userName":"A","variables":{"points":10},"lastWrite":"2025-12-01T00:00:00+00:00"},
              {"platform":"youtube","userId":"{{{Id(2)}}}","userName":"B","variables":{"points":20}}]}
            """);
        File.WriteAllText(_h.PathOf("users.json"), $$$"""
            {"version":1,"settings":{},"users":[{"platform":"youtube","userId":"{{{Id(1)}}}","userName":"A","displayName":"A","firstSeen":"2025-01-01T00:00:00+00:00","lastSeen":"2026-01-15T00:00:00+00:00","messageCount":3,"roles":"None"}]}
            """);
        _h.Restart();

        await _h.Run();
        Assert.Equal((10, 20), (_h.PointsOf(Id(1)), _h.PointsOf(Id(2))));
        Assert.Contains(Id(1), _h.YouTube.Calls.SelectMany(c => c));

        // No date never means "for ever": the count starts when Cuebot first noticed the viewer.
        await _h.Days(363);
        Assert.Equal((0, 20), (_h.PointsOf(Id(1)), _h.PointsOf(Id(2))));
        await _h.Days(4);
        Assert.Equal(0, _h.PointsOf(Id(2)));
    }

    [Fact]
    public async Task After_weeks_closed_overdue_viewers_are_checked_first_and_get_three_days()
    {
        for (var i = 1; i <= 3; i++) _h.Give(Id(i));
        await _h.Run();
        _h.YouTube.IsSignedIn = false;
        _h.Clock.Now += TimeSpan.FromDays(50);
        _h.Restart();

        await _h.Run();
        Assert.Equal(3, _h.Keeper.Status.Waiting);
        Assert.Equal(_h.Clock.Now.AddDays(3), _h.Keeper.Status.ErasedFrom);
        Assert.Contains(_h.Warnings, w => w.Contains("not signed in") && w.Contains("Shared points stay"));
        await _h.Days(2);
        Assert.Equal(100, _h.PointsOf(Id(1)));

        _h.YouTube.IsSignedIn = true;
        _h.Clock.Now += TimeSpan.FromHours(1);
        await _h.Run();
        await _h.Days(5);
        Assert.Equal(100, _h.PointsOf(Id(1)));
        Assert.Equal(0, _h.Keeper.Status.Erased);
    }

    [Fact]
    public async Task The_extra_days_are_given_once_even_when_opened_once_a_week()
    {
        _h.Give(Id(1));
        await _h.Run();
        _h.YouTube.IsSignedIn = false;
        _h.Clock.Now += TimeSpan.FromDays(50);
        await _h.Run();   // three days from here
        _h.Clock.Now += TimeSpan.FromDays(7);
        _h.Restart();   // opened once a week: no new three days
        await _h.Run();
        Assert.Equal(0, _h.PointsOf(Id(1)));
        Assert.Equal(1, _h.Keeper.Status.ErasedNotChecked);
    }

    [Fact]
    public async Task While_cuebot_runs_there_is_a_warning_days_before_and_no_extra_time()
    {
        _h.YouTube.IsSignedIn = false;
        _h.Give(Id(1));
        await _h.Run();
        await _h.Days(24);
        Assert.Empty(_h.Warnings);
        await _h.Days(1);
        Assert.Single(_h.Warnings);
        await _h.Days(4);
        Assert.Equal(100, _h.PointsOf(Id(1)));
        await _h.Days(1);
        Assert.Equal(0, _h.PointsOf(Id(1)));
    }

    [Fact]
    public async Task A_hidden_channel_can_come_back_before_expiry()
    {
        for (var i = 1; i <= 3; i++) _h.Give(Id(i));
        await _h.Run();
        _h.YouTube.Gone.Add(Id(2));
        await _h.Days(25);

        Assert.Equal((100, 100, 100), (_h.PointsOf(Id(1)), _h.PointsOf(Id(2)), _h.PointsOf(Id(3))));
        Assert.Null(_h.Keeper.LastChecked(Id(2)));
        Assert.Contains("did not return", _h.Keeper.Status.Problem);
        _h.YouTube.Gone.Clear();
        await _h.Days(6);
        Assert.Equal(100, _h.PointsOf(Id(2)));
        Assert.NotNull(_h.Keeper.LastChecked(Id(2)));
    }

    public static TheoryData<string> BadAnswers => ["error", "empty", "partial", "strange", "liar"];

    [Theory]
    [MemberData(nameof(BadAnswers))]
    public async Task A_bad_answer_never_means_gone_and_is_asked_again(string kind)
    {
        for (var i = 1; i <= 3; i++) _h.Give(Id(i));
        await _h.Run();
        _h.YouTube.Answer = (ids, right) => kind switch
        {
            "error" => YouTubeChannelAnswer.Failed("YouTube could not be asked."),
            "empty" => new YouTubeChannelAnswer(new Dictionary<string, ViewerName>(), false),
            "partial" => new YouTubeChannelAnswer(right.Found.Take(1).ToDictionary(), false),
            "strange" => new YouTubeChannelAnswer(new Dictionary<string, ViewerName> { [Id(99)] = new("X", "") }, true),
            _ => new YouTubeChannelAnswer(new Dictionary<string, ViewerName>(), true),   // valid but empty, also without the own channel
        };
        await _h.Days(28);
        Assert.All(new[] { 1, 2, 3 }, i => Assert.Equal(100, _h.PointsOf(Id(i))));
        Assert.Equal(0, _h.Keeper.Status.ErasedGone);

        _h.YouTube.Answer = null;
        await _h.Days(5);
        Assert.All(new[] { 1, 2, 3 }, i => Assert.Equal(100, _h.PointsOf(Id(i))));
        Assert.Equal(0, _h.Keeper.Status.Erased);
    }

    [Fact]
    public async Task Somebody_else_signing_in_during_a_check_makes_nobody_gone()
    {
        for (var i = 1; i <= 3; i++) _h.Give(Id(i));
        await _h.Run();
        _h.YouTube.Gone.Add(Id(1));
        _h.YouTube.OnCall = n => _h.YouTube.AccountId = Id(1000 + n);
        await _h.Days(26);
        Assert.Equal(100, _h.PointsOf(Id(1)));

        _h.YouTube.OnCall = null;   // the other person stays signed in: channels are public, so the checks go on
        await _h.Days(4);
        Assert.Equal((0, 100), (_h.PointsOf(Id(1)), _h.PointsOf(Id(2))));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Quota_or_sign_in_lost_halfway_keeps_what_was_checked_and_goes_on_later(bool signOut)
    {
        const int viewers = 1000;
        for (var i = 1; i <= viewers; i++) _h.Give(Id(i));
        await _h.Run();
        _h.Clock.Now += TimeSpan.FromDays(40);
        _h.YouTube.QuotaLeft = signOut ? int.MaxValue : 7;
        if (signOut) _h.YouTube.OnCall = n => _h.YouTube.IsSignedIn = n < 7;
        await _h.Run();

        Assert.Equal(7, _h.YouTube.Calls.Count);
        Assert.InRange(_h.Keeper.Status.Waiting, viewers - 350, viewers - 300);
        Assert.NotNull(_h.Keeper.Status.Problem);
        Assert.Equal(0, _h.Keeper.Status.Erased);

        _h.YouTube.OnCall = null;
        (_h.YouTube.IsSignedIn, _h.YouTube.QuotaLeft) = (true, int.MaxValue);
        await _h.Days(1);
        await _h.Days(4);
        Assert.Equal((viewers, 0, 0), (_h.Keeper.Status.Kept, _h.Keeper.Status.Waiting, _h.Keeper.Status.Erased));
        Assert.InRange(_h.YouTube.Calls.Count, 20, 21);   // nobody was asked about twice
    }

    [Fact]
    public async Task A_crash_during_a_check_only_repeats_the_unsaved_calls()
    {
        for (var i = 1; i <= 1000; i++) _h.Give(Id(i));
        await _h.Run();
        _h.Clock.Now += TimeSpan.FromDays(40);
        _h.YouTube.OnCall = n => { if (n == 13) throw new OperationCanceledException(); };
        await Assert.ThrowsAsync<OperationCanceledException>(_h.Run);
        _h.YouTube.OnCall = null;
        // What a crash leaves behind: everything but the dates of the calls since the last save.
        _h.Restart();
        await _h.Run();
        await _h.Days(4);
        Assert.Equal((1000, 0), (_h.Keeper.Status.Kept, _h.Keeper.Status.Erased));
        Assert.InRange(_h.YouTube.Calls.Count, 21, 24);
    }

    [Fact]
    public async Task A_crash_between_the_check_and_the_save_asks_again()
    {
        _h.Give(Id(1));
        await _h.Run();
        await _h.Days(24);
        _h.Restart();
        var before = File.ReadAllBytes(_h.PathOf("youtube-viewers.json"));
        await _h.Days(1);
        Assert.Single(_h.YouTube.Calls);
        _h.Restart();
        File.WriteAllBytes(_h.PathOf("youtube-viewers.json"), before);
        _h.RestartFromDisk();
        await _h.Run();
        Assert.Equal(2, _h.YouTube.Calls.Count);
        Assert.Equal(100, _h.PointsOf(Id(1)));
    }

    [Fact]
    public async Task A_clock_that_goes_back_and_returns_changes_nothing()
    {
        _h.Give(Id(1));
        _h.See(Id(1));
        await _h.Run();
        await _h.Days(26);
        var calls = _h.YouTube.Calls.Count;
        var right = _h.Clock.Now;

        _h.Clock.Now = right.AddYears(-3);
        await _h.Run();
        await _h.Days(2);
        _h.Clock.Now = right.AddDays(1);
        await _h.Run();
        Assert.Equal(calls, _h.YouTube.Calls.Count);
        Assert.Equal((100, 0), (_h.PointsOf(Id(1)), _h.Keeper.Status.Erased));
        Assert.Equal(right.AddDays(0).Date, _h.Keeper.LastChecked(Id(1))!.Value.AddDays(1).Date);
    }

    [Fact]
    public async Task A_clock_that_was_ahead_and_was_put_right_keeps_nobody_for_ever()
    {
        _h.Clock.Now = Start.AddYears(5);
        _h.See(Id(1));
        _h.Give(Id(1));
        await _h.Run();
        _h.Clock.Now = Start;
        await _h.Run();
        await _h.Days(200);
        Assert.Equal(100, _h.PointsOf(Id(1)));
        Assert.NotEmpty(_h.YouTube.Calls);
        await _h.Days(175);
        Assert.Equal(0, _h.PointsOf(Id(1)));
    }

    [Fact]
    public async Task A_clock_that_jumps_ahead_for_a_day_erases_nobody_worth_keeping()
    {
        _h.See(Id(1));
        _h.Give(Id(1));
        await _h.Run();
        _h.Clock.Now = Start.AddYears(4);
        await _h.Run();
        await _h.Days(1);
        Assert.Equal(100, _h.PointsOf(Id(1)));
        _h.Clock.Now = Start.AddDays(2);
        await _h.Run();
        await _h.Days(10);
        Assert.Equal(100, _h.PointsOf(Id(1)));
    }

    [Fact]
    public async Task The_nearest_to_expiry_go_first_when_the_day_is_too_short()
    {
        for (var i = 1; i <= 300; i++) _h.Keeper.Record([(Id(i), Start, Start.AddHours(-i))]);
        for (var i = 1; i <= 300; i++) _h.Give(Id(i));
        _h.YouTube.QuotaLeft = 2;
        _h.Clock.Now += TimeSpan.FromDays(35);
        await _h.Run();
        Assert.Equal(Enumerable.Range(201, 100).Select(Id).Order(), _h.YouTube.Calls.SelectMany(c => c).Order());
    }

    /// <summary>The numbers in the guides: about 24 units a month per 1,000 viewers.</summary>
    [Theory]
    [InlineData(1_000, 300, 20, 26)]   // checked in one go every few weeks, so it takes many weeks to see the average
    [InlineData(10_000, 100, 200, 260)]
    public async Task Units_per_month(int viewers, int days, int atLeast, int atMost)
    {
        using var h = new KeeperHarness(onDisk: false);
        GiveAll(h, viewers);
        await h.Run();
        await h.Days(30);
        var before = h.YouTube.Calls.Count;
        var most = 0;
        for (var i = 0; i < days; i++)
        {
            var at = h.YouTube.Calls.Count;
            await h.Days(1);
            most = Math.Max(most, h.YouTube.Calls.Count - at);
        }
        var perMonth = (h.YouTube.Calls.Count - before) / (days / 30d);
        Assert.Equal((viewers, 0), (h.Keeper.Status.Kept, h.Keeper.Status.Erased));
        Assert.True(perMonth >= atLeast && perMonth <= atMost, $"{viewers}: {perMonth} a month, at most {most} a day");
        Assert.True(most <= YouTubeViewerKeeper.DailyUnits);
    }

    [Fact]
    public async Task A_hundred_thousand_overdue_viewers_are_all_checked_within_the_extra_days()
    {
        using var h = new KeeperHarness(onDisk: false);
        GiveAll(h, 100_000);
        await h.Run();
        h.Clock.Now += TimeSpan.FromDays(45);
        await h.Run();
        Assert.Equal(YouTubeViewerKeeper.CatchUpUnits, h.YouTube.Calls.Count);
        await h.Days(2);
        Assert.Equal((100_000, 0, 2_000), (h.Keeper.Status.Kept, h.Keeper.Status.Erased, h.YouTube.Calls.Count));
    }

    [Fact]
    public async Task A_hundred_thousand_viewers_fit_in_the_daily_limit_while_cuebot_runs()
    {
        using var h = new KeeperHarness(onDisk: false);
        GiveAll(h, 100_000);
        await h.Run();
        for (var i = 0; i < 31; i++)
        {
            var at = h.YouTube.Calls.Count;
            await h.Days(1);
            Assert.InRange(h.YouTube.Calls.Count - at, 0, YouTubeViewerKeeper.DailyUnits);
        }
        Assert.Equal((100_000, 0), (h.Keeper.Status.Kept, h.Keeper.Status.Erased));
    }

    private static void GiveAll(KeeperHarness h, int viewers) =>
        h.Variables.SetMany("points", Enumerable.Range(1, viewers).Select(i => ("youtube", Id(i), (string?)"V", (object?)5L)).ToArray(), true);

    [Fact]
    public async Task Somebody_known_by_name_only_is_kept_with_the_viewer_of_that_name()
    {
        _h.See(Id(1), "Anna");
        _h.Groups.AddUser("regulars", "youtube", "", "Anna", createGroup: true);
        _h.Groups.AddUser("regulars", "youtube", "", "Nobody", createGroup: true);
        await _h.Run();
        Assert.Equal(2, _h.Groups.UsersIn("regulars").Count);
        await _h.Days(40);
        Assert.NotNull(_h.Users.Get("youtube", Id(1)));
        Assert.Equal("Anna", Assert.Single(_h.Groups.UsersIn("regulars")).UserName);
    }

    [Fact]
    public async Task The_status_line_says_what_is_kept_when_the_next_check_is_and_what_was_erased()
    {
        Assert.Contains("a minute after", YouTubeKeepText.Line(_h.Keeper.Status, true));
        _h.Give(Id(1));
        _h.Give(Id(2));
        await _h.Run();
        Assert.Equal(Start.AddDays(25), _h.Keeper.Status.NextRefresh);
        var line = YouTubeKeepText.Line(_h.Keeper.Status, true);
        Assert.StartsWith("2 YouTube viewers kept. Next check with YouTube: ", line);
        Assert.EndsWith("Nobody erased so far.", line);
        _h.YouTube.Gone.Add(Id(1));
        await _h.Days(30);
        Assert.Contains("Erased so far: 1 (1 not checked in time)", YouTubeKeepText.Line(_h.Keeper.Status, true));
        _h.Restart();
        await _h.Run();
        Assert.Equal(1, _h.Keeper.Status.ErasedNotChecked);
    }
}
