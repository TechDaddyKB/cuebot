using System.Text.Json.Nodes;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Strikes, points and minutes of viewers who were saved more than once: every number has a place, and they add up.</summary>
public sealed class ViewerSumTests : IAsyncDisposable
{
    private readonly ViewerWorld _w = new();
    public ValueTask DisposeAsync() => _w.DisposeAsync();

    private AutoModService Mod => _w.Host.Get<AutoModService>();
    private void Row(string id, long strikes, long coins = 0, long minutes = 0) =>
        _w.Source.AddViewer(id, "alex", coins, new() { ["ModerationStrikes"] = strikes, ["OnlineViewingMinutes"] = minutes });

    private static decimal Left(ViewerImportSum sum, string why) => sum.LeftOut.Where(l => l.Why == why).Sum(l => l.Sum);

    private static void AssertAddsUp(ViewerImportPreview preview) => Assert.All(preview.Points.Append(preview.Minutes).Append(preview.Strikes),
        s => Assert.Equal(s.Source, s.Written + s.Waiting + s.LeftOut.Sum(l => l.Sum)));

    [Fact]
    public async Task Strikes_of_a_viewer_who_was_saved_twice_count_once_and_the_rest_is_named()
    {
        Row("11", 3, 10, 60);
        Row("11", 3, 5, 30);
        var plan = await _w.PlanAsync();
        var strikes = plan.Viewers!.Strikes;
        Assert.Equal((6, 3, 0), (strikes.Source, strikes.Written, strikes.Waiting));
        Assert.Equal(new ViewerImportLeftOut(ViewerPeople.RepeatedStrikes, 1, 3), Assert.Single(strikes.LeftOut));
        // Points and watch time of both entries were earned, so they are added.
        Assert.Equal((15, 15), (plan.Viewers.Points.Single(p => p.Name == "Coins").Source, plan.Viewers.Points.Single(p => p.Name == "Coins").Written));
        Assert.Equal((90, 90), (plan.Viewers.Minutes.Source, plan.Viewers.Minutes.Written));
        AssertAddsUp(plan.Viewers);
        Assert.Contains("Strikes in the backup: 6. 3 come over and 0 wait.", plan.Report.Notes);
        Assert.Contains("Strikes that do not count: 3. " + ViewerPeople.RepeatedStrikes, plan.Report.Notes);

        await _w.Host.Import.ApplyAsync(plan);
        Assert.Equal((3, 15, 90), (Mod.GetStrikes("Twitch", "11"), _w.Own("twitch", "11"), _w.Minutes("twitch", "11")));

        var again = await _w.PlanAsync();
        Assert.False(again.HasChanges);
        Assert.Equal((strikes.Source, strikes.Written, Left(strikes, ViewerPeople.RepeatedStrikes)),
            (again.Viewers!.Strikes.Source, again.Viewers.Strikes.Written, Left(again.Viewers.Strikes, ViewerPeople.RepeatedStrikes)));
        await _w.Host.Import.UndoAsync();
        Assert.Equal(0, Mod.GetStrikes("Twitch", "11"));
        Assert.Equal(strikes.LeftOut, (await _w.PlanAsync()).Viewers!.Strikes.LeftOut);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(3, 0)]
    public async Task A_saved_zero_disagrees_with_a_positive_strike_count(int first, int second)
    {
        Row("11", first);
        Row("11", second);
        var plan = (await _w.ImportAsync()).Plan;
        Assert.Equal(3, Left(plan.Viewers!.Strikes, ViewerPeople.UnclearStrikes));
        AssertAddsUp(plan.Viewers);
        Assert.Equal(0, Mod.GetStrikes("Twitch", "11"));
    }

    [Fact]
    public async Task Every_strike_of_the_backup_has_one_place()
    {
        Row("11", 3); Row("11", 3); Row("11", 3);   // 3 come in, 6 are the same again
        Row("12", 2); Row("12", 5);                 // nobody knows which
        Row("13", -4);
        Row("14", 2); Row("14", 2_000_000);
        Row("", 7);                                 // waits
        Row("15", 4);                               // has other strikes in Cuebot
        Row("16", 1); _w.Source.AddViewer("16", "alex");  // no second snapshot
        Mod.SetStrikes([new() { Platform = "Twitch", UserId = "15", Count = 1 }]);

        var strikes = (await _w.PlanAsync()).Viewers!.Strikes;
        Assert.Equal(9 + 7 - 4 + 2_000_002 + 7 + 4 + 1, strikes.Source);
        Assert.Equal((4, 7), (strikes.Written, strikes.Waiting));
        Assert.Equal(6, Left(strikes, ViewerPeople.RepeatedStrikes));
        Assert.Equal(7 + 2, Left(strikes, ViewerPeople.UnclearStrikes));
        Assert.Equal(-4 + 2_000_000, Left(strikes, ViewerPeople.NoStrikes));
        Assert.Equal(4, strikes.LeftOut.Where(l => l.Why.Contains("changed these strikes in Cuebot", StringComparison.Ordinal)).Sum(l => l.Sum));
        AssertAddsUp((await _w.PlanAsync()).Viewers!);

        await _w.ImportAsync();
        Assert.Equal([3, 0, 0, 0, 1, 1], new[] { "11", "12", "13", "14", "15", "16" }.Select(id => Mod.GetStrikes("Twitch", id)));
    }

    /// <summary>The streamer said that a waiting entry belongs to somebody who has an entry of their own.</summary>
    [Fact]
    public async Task Two_entries_the_streamer_gave_one_account_count_their_strikes_once()
    {
        Row("11", 3, 1);
        Row("", 5, 2);
        await _w.ImportAsync();
        var waiting = Assert.Single(_w.Viewers.Waiting());
        Assert.True(await _w.Viewers.GiveAsync(waiting.Id, new("twitch", "11", "alex")));
        var strikes = (await _w.PlanAsync()).Viewers!.Strikes;
        Assert.Equal((8, 3, 0), (strikes.Source, strikes.Written, strikes.Waiting));
        Assert.Equal(5, Left(strikes, ViewerPeople.RepeatedStrikes));
        Assert.Equal(3, Mod.GetStrikes("Twitch", "11"));
    }

    [Fact]
    public async Task A_linked_viewers_new_numbers_stay_out_after_switching()
    {
        _w.Add("Twitch:11 Kick:22", 10, 60);
        Row("11", 3, 5, 20);
        Row("", 1, 2, 7);
        var first = (await _w.ImportAsync()).Plan.Viewers!;
        AssertAddsUp(first);
        Assert.Equal((15, 80, 3), (_w.Wallet("kick", "22"), _w.Minutes("twitch", "11"), Mod.GetStrikes("Twitch", "11")));
        _w.Viewers.SetSwitched(true);
        Row("11", 3, 20, 30);
        var plan = await _w.PlanAsync();
        var skipped = plan.Viewers!;
        AssertAddsUp(skipped);
        Assert.Equal((37, 117, 7), (skipped.Points.Single(p => p.Name == "Coins").Source, skipped.Minutes.Source, skipped.Strikes.Source));
        Assert.All(skipped.Points.Append(skipped.Minutes).Append(skipped.Strikes), s =>
        {
            Assert.Equal((0, 0), (s.Written, s.Waiting));
            if (s.Source != 0) Assert.Contains(s.LeftOut, l => l.Why.Contains("switched", StringComparison.Ordinal));
        });
        Assert.Equal(2, skipped.Strikes.LeftOut.Single(l => l.Why.Contains("switched", StringComparison.Ordinal)).Count);
        Assert.DoesNotContain(plan.Tasks, t => t.Text.Contains("Accounts to update", StringComparison.Ordinal));
        Assert.Contains(plan.Report.Notes, line => line.Contains("switched", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Report.Notes, line => line.Contains("of them count", StringComparison.Ordinal));
        Assert.False(plan.HasChanges);
        await _w.Host.Import.UndoAsync();
        Assert.Equal(0, Mod.GetStrikes("Twitch", "11"));
        Assert.Empty(_w.Watch.ExactMinutes());
        Assert.Empty(_w.Viewers.Waiting());
        AssertAddsUp((await _w.PlanAsync()).Viewers!);
    }

    [Fact]
    public async Task Old_roles_dates_and_personal_command_lists_are_explained_without_viewer_details()
    {
        const string date = "2022-07-01T10:00:00+00:00";
        var account = new JsonObject
        {
            ["Platform"] = 2, ["ID"] = "44", ["Username"] = ViewerWorld.MarkerName, ["DisplayName"] = ViewerWorld.Marker,
            ["FollowDate"] = date, ["SubscribeDate"] = date, ["AccountDate"] = date, ["SubscriberTier"] = 2,
            ["Roles"] = new JsonArray(100, 800), ["TotalBitsCheered"] = 23, [ViewerWorld.Marker] = 0,
        };
        _w.Source.AddViewer("44", ViewerWorld.MarkerName, 17, new()
        {
            ["PlatformData"] = new JsonObject { ["Twitch"] = account }, ["LastUpdated"] = date,
            ["CustomCommandIDs"] = new JsonArray(SourceFixture.Apple), [ViewerWorld.Marker] = "",
        });
        var report = (await _w.PlanAsync()).Report;
        Assert.Contains(report.Notes, n => n.Contains("roles and subscription tiers", StringComparison.Ordinal));
        Assert.Contains(report.Notes, n => n.Contains("account, follow and subscription dates", StringComparison.Ordinal));
        Assert.Contains(report.Notes, n => n.Contains("last update", StringComparison.Ordinal));
        Assert.Contains(report.Notes, n => n.Contains("personal command lists", StringComparison.Ordinal));
        Assert.Contains(report.Notes, n => n.Contains("old statistics", StringComparison.Ordinal));
        Assert.Equal(2, report.UnknownCount);
        foreach (var text in new[] { MoveReportText.Text(report), MoveReportText.Html(report), MoveReportText.Anonymous(report) })
            foreach (var marker in new[] { date, ViewerWorld.MarkerName, ViewerWorld.Marker, SourceFixture.Apple })
                Assert.DoesNotContain(marker, text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Points_and_minutes_below_zero_or_too_large_say_why_they_stay_out()
    {
        Row("11", 0, 10, -5);
        Row("11", 0, -3, 20);
        Row("12", 0, 0, ViewerPeople.MostMinutes);
        Row("12", 0, 0, 1);
        var viewers = (await _w.PlanAsync()).Viewers!;
        AssertAddsUp(viewers);
        Assert.Equal((10, -3), (viewers.Points.Single(p => p.Name == "Coins").Written, Left(viewers.Points.Single(p => p.Name == "Coins"), ViewerPeople.Negative)));
        Assert.Equal((20, -5, ViewerPeople.MostMinutes + 1), (viewers.Minutes.Written, Left(viewers.Minutes, ViewerPeople.Negative), Left(viewers.Minutes, ViewerPeople.TooLarge)));
        Assert.Equal((0, 0), (viewers.Strikes.Source, viewers.Strikes.LeftOut.Count));
    }
}
