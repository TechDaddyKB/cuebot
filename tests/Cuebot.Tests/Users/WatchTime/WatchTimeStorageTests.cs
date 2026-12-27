using System.Diagnostics;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;

namespace Cuebot.Tests.Users.WatchTime;

public sealed class WatchTimeStorageTests : IDisposable
{
    private readonly WatchTimeHarness _h = new(onDisk: true);
    public void Dispose() => _h.Dispose();

    private string Journal => _h.PathOf(WatchTimeStore.JournalName);
    private string File_ => _h.PathOf(WatchTimeStore.FileName);
    private IViewerDataStore Store => _h.Watch;

    [Fact]
    public void A_forgotten_regular_leaves_no_name_in_watch_time_or_the_log()
    {
        _h.Watch.UpdateSettings(s => s.RegularHours = 1);
        _h.Watch.Set("twitch", "17", "quietviewer", 60);
        _h.Twitch.Interval = TimeSpan.FromMinutes(5);
        _h.List("17");
        using var data = new ViewerData([_h.Users, _h.Watch], _h.Users, _h.Log);
        Assert.False(data.Forget("twitch", "17", "quietviewer").Incomplete);
        _h.Minutes(2);
        _h.Restart();
        Assert.Empty(_h.Watch.Leaderboard(1));
        Assert.DoesNotContain(_h.Log.Recent(), e => e.Message.Contains("quietviewer", StringComparison.Ordinal));
    }

    [Fact]
    public void Minutes_survive_a_restart_and_a_crash()
    {
        _h.Minutes(3, () => _h.Chat("1", "Åsa \"tab\t\""));
        _h.Watch.Flush();
        Assert.False(File.Exists(File_));   // only the journal so far
        using (var crashed = _h.AfterCrash()) Assert.Equal((3, "Åsa \"tab\t\""), (crashed.Get("twitch", "1").Minutes, crashed.Get("twitch", "1").UserName));
        _h.Restart();
        Assert.Equal(3, _h.Of("1"));
        Assert.False(File.Exists(Journal));   // folded into the file
    }

    [Fact]
    public void Entries_are_exchanged_all_or_none_and_saved_at_once()
    {
        _h.Watch.Set("twitch", "1", "ann", 60);
        var ann = _h.Watch.ExactMinutes().Single().Value;
        var bo = new WatchTimeEntry("twitch", "2", "bo", 30, _h.Clock.GetUtcNow());
        Assert.False(_h.Watch.Exchange([(bo.Key, null, bo), (ann.Key, ann with { Minutes = 61 }, ann with { Minutes = 90 })]));
        Assert.Equal((60, 0), (_h.Of("1"), _h.Of("2")));
        Assert.True(_h.Watch.Exchange([(bo.Key, null, bo), (ann.Key, ann, ann with { Minutes = 90 })]));
        using (var crashed = _h.AfterCrash()) Assert.Equal((90, 30), (crashed.Get("twitch", "1").Minutes, crashed.Get("twitch", "2").Minutes));
        Assert.True(_h.Watch.Exchange([(bo.Key, bo, null), (ann.Key, ann with { Minutes = 90 }, ann)]));
        Assert.Equal((60, 0), (_h.Of("1"), _h.Of("2")));
        Assert.Empty(_h.Regulars.Events);
    }

    [Fact]
    public void A_line_cut_off_by_a_crash_costs_that_minute_only()
    {
        _h.Minutes(1, () => _h.Chat("1"));
        _h.Watch.Flush();
        _h.Minutes(1, () => _h.Chat("1"));
        _h.Watch.Flush();
        var text = File.ReadAllText(Journal);
        File.WriteAllText(Journal, text[..^10]);
        using (var crashed = _h.AfterCrash()) Assert.Equal(1, crashed.Get("twitch", "1").Minutes);
        File.WriteAllText(Journal, "not a journal");
        using (var crashed = _h.AfterCrash()) Assert.Equal(0, crashed.Get("twitch", "1").Minutes);
    }

    [Fact]
    public void A_journal_of_another_file_is_not_read()
    {
        _h.Watch.SetMany([new("twitch", "1", "one", 50)]);
        _h.Minutes(1, () => _h.Chat("1"));
        _h.Watch.Flush();
        var old = File.ReadAllText(Journal);
        _h.Watch.ResetAll();
        File.WriteAllText(Journal, old);   // as if deleting it had failed
        using var crashed = _h.AfterCrash();
        Assert.Equal(0, crashed.Get("twitch", "1").Minutes);
    }

    [Fact]
    public void Counting_goes_on_after_the_disk_failed()
    {
        Directory.CreateDirectory(Journal);   // the journal cannot be written
        _h.Minutes(1, () => _h.Chat("1"));
        _h.Watch.Flush();
        using (var crashed = _h.AfterCrash()) Assert.Equal(1, crashed.Get("twitch", "1").Minutes);   // so the file was
        Directory.Delete(Journal);
        _h.Minutes(1, () => _h.Chat("1"));
        _h.Watch.Flush();
        using (var crashed = _h.AfterCrash()) Assert.Equal(2, crashed.Get("twitch", "1").Minutes);
    }

    [Fact]
    public void An_import_sets_or_adds_in_one_save_without_triggers()
    {
        _h.Watch.UpdateSettings(s => s.RegularHours = 1);
        Assert.Equal(1, _h.Watch.Set("twitch", "1", "one", 30).Minutes / 30);
        Assert.Equal(2, _h.Watch.SetMany([new("Twitch", "1", "one", 100, 7), new("youtube", "UCaB", "Two", 40), new("kick", "", "nobody", 5)]));
        using (var crashed = _h.AfterCrash())
            Assert.Equal((100, 7, 40), (crashed.Get("twitch", "1").Minutes, crashed.Get("twitch", "1").OfflineMinutes, crashed.Get("youtube", "UCaB").Minutes));
        Assert.Equal(1, _h.Watch.SetMany([new("twitch", "1", "one", 20)], addToSaved: true));
        Assert.Equal((120, 7), (_h.Watch.SavedFor("twitch", "1")!.Minutes, _h.Watch.SavedFor("twitch", "1")!.OfflineMinutes));
        Assert.Equal(0, _h.Watch.SetMany([new("twitch", "1", "one", 120)]));
        Assert.Empty(_h.Regulars.Events);
    }

    [Fact]
    public void An_import_that_cannot_be_saved_changes_nothing()
    {
        _h.Watch.SetMany([new("twitch", "1", "one", 10)]);
        Directory.CreateDirectory(File_ + ".tmp");   // the file cannot be written
        Assert.Throws<IOException>(() => _h.Watch.SetMany([new("twitch", "1", "one", 10), new("twitch", "2", "two", 10)], addToSaved: true));
        Assert.Equal((10, 0), (_h.Of("1"), _h.Of("2")));
        Directory.Delete(File_ + ".tmp");
        _h.Restart();
        Assert.Equal((10, 0), (_h.Of("1"), _h.Of("2")));
    }

    [Fact]
    public void Forgetting_reaches_the_disk_at_once_and_the_people_who_watch_now()
    {
        _h.Minutes(2, () => { _h.Chat("1"); _h.Chat("2"); });
        Assert.Equal(1, Store.Forget(v => v.UserId == "1"));
        Assert.Equal(0, Store.Forget(v => v.UserId == "1"));
        using (var crashed = _h.AfterCrash()) Assert.Equal((0, 2), (crashed.Get("twitch", "1").Minutes, crashed.Get("twitch", "2").Minutes));
        _h.Minutes(2);
        Assert.Equal((0, 4), (_h.Of("1"), _h.Of("2")));
        Assert.DoesNotContain("user1", File.ReadAllText(File_));
    }

    [Fact]
    public void Minutes_make_a_youtube_viewer_worth_keeping()
    {
        _h.Watch.SetMany([new("youtube", "UCaB", "Two", 40), new("twitch", "1", "one", 1)]);
        var held = Assert.Single(Store.Holdings("YouTube"));
        Assert.Equal(("UCaB", "Two", true, _h.Clock.Now), (held.UserId, held.UserName, held.WorthKeeping, held.Written));
    }

    [Fact]
    public void An_erased_youtube_account_leaves_its_minutes_to_the_linked_one()
    {
        _h.Links.Link(new("twitch", "1", "one"), new("youtube", "UCaB", "one"));
        _h.Watch.SetMany([new("twitch", "1", "one", 10, 1), new("youtube", "UCaB", "one", 25, 2)]);
        ViewerMove[] moves = [new(new("youtube", "UCaB", "one"), new("twitch", "1", "one"))];
        Store.MoveTo(moves);
        Store.MoveTo(moves);   // tried again after another store failed
        _h.Links.Unlink("youtube", "UCaB");
        var time = _h.Watch.Get("twitch", "1");
        Assert.Equal((35, 3, 0), (time.Minutes, time.OfflineMinutes, _h.Of("UCaB", "youtube")));
        using var crashed = _h.AfterCrash();
        Assert.Equal(35, crashed.Get("twitch", "1").Minutes);
    }

    [Fact]
    public void Renames_and_exports_a_viewer()
    {
        _h.Watch.SetMany([new("youtube", "UCaB", "Old name", 40)]);
        Store.Rename("youtube", new Dictionary<string, ViewerName> { ["UCaB"] = new("New name", "") });
        Assert.Equal("New name", _h.Watch.SavedFor("youtube", "UCaB")!.UserName);
        using var viewers = new ViewerData([_h.Users, _h.Watch], _h.Users, _h.Log);
        var row = Assert.Single(viewers.Export("youtube", "UCaB", "New name")["watch time"]!.AsArray());
        Assert.Equal((40L, "New name"), ((long)row!["minutes"]!, (string)row["userName"]!));
        Assert.Null(viewers.Export("youtube", "UCother", "x")["watch time"]);
    }

    [Fact]
    public void Old_settings_without_new_fields_are_read()
    {
        _h.Watch.Dispose();
        File.WriteAllText(_h.PathOf("watch-time.json"), """{"enabled":true,"ignoredUsers":null}""");
        using var watch = _h.Create();
        Assert.Equal((true, 15, false, 0, true), (watch.Settings.Enabled, watch.Settings.ChatMinutes, watch.Settings.CountOffline, watch.Settings.RegularHours, watch.Settings.IgnoreBots));
        Assert.Empty(watch.Settings.IgnoredUsers);
    }

    [Fact]
    public void A_minute_is_quick_and_small_with_a_hundred_thousand_viewers()
    {
        _h.Watch.SetMany(Enumerable.Range(0, 100_000).Select(i => new WatchTimeValue("twitch", WatchTimeHarness.Id(i), "user" + i, i)).ToArray());
        _h.Twitch.Interval = TimeSpan.FromMinutes(20);
        _h.List(Enumerable.Range(0, 5_000).Select(WatchTimeHarness.Id).ToArray());
        for (var i = 0; i < 200; i++)
            _h.Links.Link(new("twitch", WatchTimeHarness.Id(i), "u"), new("kick", "k" + i, "u"));
        var written = File.GetLastWriteTimeUtc(File_);
        var best = TimeSpan.MaxValue;
        for (var i = 0; i < 6; i++)
        {
            _h.Clock.Run(TimeSpan.FromMinutes(1));
            var watch = Stopwatch.StartNew();
            _h.Watch.Tick();
            if (watch.Elapsed < best) best = watch.Elapsed;
            _h.Watch.Flush();
        }
        Assert.Equal((6 + 4_999, 99_999), (_h.Of("4999"), _h.Of("99999")));
        Assert.True(best < TimeSpan.FromMilliseconds(50), $"{best.TotalMilliseconds} ms");
        Assert.Equal(written, File.GetLastWriteTimeUtc(File_));
        Assert.True(new FileInfo(Journal).Length < 3_000_000);
        using var crashed = _h.AfterCrash();
        Assert.Equal(6 + 4_999, crashed.Get("twitch", "4999").Minutes);
    }
}
