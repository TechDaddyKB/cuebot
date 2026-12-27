using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Users;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>"Finish": the imported things stay, and what is private of the other bot goes for good.</summary>
public sealed class ImportFinishTests : IAsyncDisposable
{
    private static readonly string Waits = ViewerWorld.Channel(1);
    private readonly ViewerWorld _w = new();
    private string _viewer = "";
    private ImportHost H => _w.Host;

    public ValueTask DisposeAsync() => _w.DisposeAsync();

    private async Task ImportAsync()
    {
        _w.World.AddChat("Hello", "hello", [Say("Welcome")]);
        _viewer = _w.Add("Twitch:1", 100, 10, note: "nice");
        _w.Add("YouTube:" + Waits, 50, 5, note: ViewerWorld.Marker, name: ViewerWorld.MarkerName);
        await _w.ImportAsync();
        Assert.Equal(1, _w.Viewers.WaitingCount);
    }

    /// <summary>Everything the import made, but nothing about how to go back.</summary>
    private string Kept(ImportHost host) => host.State() + "\n" + _w.State(host);

    private static string[] Private(ImportHost host) => [.. Directory.GetFiles(host.Folder).Select(f => Path.GetFileName(f)!)
        .Where(f => f.StartsWith("import-", StringComparison.Ordinal) && f is not (ImportLedger.FileName or ImportToDoList.FileName or ViewerImportFiles.StateName or "import-lock.tmp"))];

    private static void AssertNoViewer(ImportHost host)
    {
        foreach (var file in Directory.GetFiles(host.Folder, "import-*"))
            foreach (var text in new[] { ViewerWorld.Marker, ViewerWorld.MarkerName, Waits })
                Assert.DoesNotContain(text, File.ReadAllText(file), StringComparison.Ordinal);
    }

    [Fact]
    public async Task It_deletes_the_way_back_and_the_waiting_viewers_and_keeps_the_rest()
    {
        await ImportAsync();
        var before = Kept(H);
        // Copies that were set aside or left by a crash hold viewers too.
        foreach (var name in new[] { "import-undo.json.damaged", "import-viewers.json.damaged", "import-viewers-undo-old.json", "import-running.json.damaged" })
            File.WriteAllText(Path.Combine(H.Folder, name), ViewerWorld.Marker);
        var work = Directory.CreateDirectory(Path.Combine(SourceWorkFolder.RootOf(new Cuebot.Core.AppPaths(H.Folder)), "00000000000000000000000000000001")).FullName;
        File.WriteAllText(Path.Combine(work, "copy.db3"), ViewerWorld.Marker);

        var preview = H.Import.PreviewFinish()!;
        Assert.Equal((1, true, true), (preview.WaitingViewers, preview.Switches, preview.ImportedAt is not null));
        Assert.NotNull(await H.Import.FinishAsync());

        Assert.Equal(before, Kept(H));
        Assert.Empty(Private(H));
        AssertNoViewer(H);
        Assert.False(Directory.Exists(work));
        Assert.Null(H.Import.PreviewUndo());
        Assert.Null(await H.Import.UndoAsync());
        Assert.Null(H.Import.PreviewFinish());
        Assert.Null(await H.Import.FinishAsync());
        Assert.Null(await H.Import.CheckUndoLimitAsync());
        Assert.Equal((0, true, true), (_w.Viewers.WaitingCount, _w.Viewers.Switched is not null, _w.Viewers.Finished is not null));
        await _w.World.RestartAsync();
        Assert.Null(H.Import.Recover());
        Assert.Equal(before, Kept(H));
    }

    [Fact]
    public async Task Numbers_never_come_in_again_afterwards_and_it_cannot_be_taken_back()
    {
        await ImportAsync();
        await H.Import.FinishAsync();
        Assert.Throws<InvalidOperationException>(() => _w.Viewers.SetSwitched(false));
        _w.Viewers.SetSwitched(true);
        _w.Earn("twitch", "1", 7);
        _w.Change(_viewer, 500);
        _w.World.AddChat("Second", "second", [Say("New")]);
        await _w.ImportAsync();
        Assert.Equal((107, 0), (_w.Own("twitch", "1"), _w.Viewers.WaitingCount));
        Assert.NotNull(H.Action("Second"));   // the rest still comes over
        AssertNoViewer(H);
        // That later import can be undone and finished in its turn.
        Assert.False(H.Import.PreviewFinish()!.Switches);
        await H.Import.UndoAsync();
        Assert.Equal(107, _w.Own("twitch", "1"));
        Assert.DoesNotContain(H.Profile.Snapshot.Actions, a => a.Name == "Second");
        Assert.NotNull(H.Action("Hello"));
        Assert.NotNull(_w.Viewers.Finished);
    }

    [Fact]
    public async Task A_crash_at_any_step_is_completed_at_the_next_start()
    {
        await ImportAsync();
        var before = Kept(H);
        var folders = new List<(string Step, string Folder)>();
        H.Import.FinishStep = step => folders.Add((step, _w.World.Copy("crash-" + step)));
        _w.Viewers.Files.Writing = step => folders.Add(("viewers " + step, _w.World.Copy("crash-viewers-" + folders.Count)));
        await H.Import.FinishAsync();
        Assert.Equal(["mark", "viewers", "undo", "done"], folders.Select(f => f.Step).Where(s => s is "mark" or "viewers" or "undo" or "done"));
        Assert.Contains(folders, f => f.Step == "viewers " + ViewerImportFiles.StateName);
        Assert.Contains(folders, f => f.Step == "viewers delete record");
        foreach (var (step, folder) in folders)
        {
            var host = _w.World.Open(folder);
            host.Import.Recover();
            Assert.True(before == Kept(host), step);
            Assert.Empty(Private(host));
            AssertNoViewer(host);
            Assert.Null(host.Import.PreviewUndo());
            Assert.NotNull(host.Get<ImportedViewers>().Finished);
        }
    }

    [Fact]
    public async Task When_a_file_cannot_be_deleted_it_says_so_offers_no_undo_and_ends_it_later()
    {
        await ImportAsync();
        _w.Viewers.Files.Writing = step => { if (step.StartsWith("delete", StringComparison.Ordinal)) throw new IOException("in use"); };
        var error = await Assert.ThrowsAsync<ImportFailedException>(() => H.Import.FinishAsync());
        Assert.Equal((false, "Cuebot could not delete everything yet. It tries again when it starts. What you imported stays."), (error.RolledBack, error.Message));
        Assert.Null(H.Import.PreviewUndo());
        Assert.Null(H.Import.PreviewFinish());
        // Nothing is imported over half of it.
        await Assert.ThrowsAsync<ImportFailedException>(() => _w.ImportAsync());
        _w.Viewers.Files.Writing = null;
        await _w.World.RestartAsync();
        H.Import.Recover();
        Assert.Empty(Private(H));
        AssertNoViewer(H);
        Assert.Equal(100, _w.Own("twitch", "1"));
    }

    [Fact]
    public async Task Somebody_who_was_forgotten_stays_forgotten()
    {
        await ImportAsync();
        H.Get<ViewerData>().Forget("twitch", "1", "viewer");
        await H.Import.FinishAsync();
        await _w.World.RestartAsync();
        await _w.ImportAsync();
        Assert.Equal((0, 0), (_w.Own("twitch", "1"), _w.Minutes("twitch", "1")));
        Assert.Null(_w.Notes.Get("twitch", "1"));
    }

    [Fact]
    public async Task Without_viewers_it_says_nothing_about_switching()
    {
        _w.World.AddChat("Hello", "hello", [Say("Welcome")]);
        Assert.Null(H.Import.PreviewFinish());
        await _w.ImportAsync();
        Assert.Equal((0, false), (H.Import.PreviewFinish()!.WaitingViewers, H.Import.PreviewFinish()!.Switches));
        await H.Import.FinishAsync();
        Assert.Null(_w.Viewers.Switched);
        _w.Add("Twitch:1", 100);
        await _w.ImportAsync();
        Assert.Equal(100, _w.Own("twitch", "1"));
    }

    [Fact]
    public async Task Another_open_profile_stops_it_before_anything_is_deleted()
    {
        await ImportAsync();
        H.Import.ActiveProfile = () => ("other", true);
        await Assert.ThrowsAsync<ImportProfileChangedException>(() => H.Import.FinishAsync());
        H.Import.ActiveProfile = null;
        Assert.NotNull(H.Import.PreviewUndo());
    }

    // ---- 60 days ----

    private sealed class ClockWithJump : TimeProvider
    {
        public DateTimeOffset Now { get; set; }
        public TimeSpan Jump { get; set; }
        public override DateTimeOffset GetUtcNow() => Now + Jump;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Now.UtcTicks;
    }

    private readonly ClockWithJump _clock = new();

    private void Clock(ImportHost host) => host.Import.Time = _clock;

    private async Task ImportAtNoonAsync()
    {
        _clock.Now = DateTimeOffset.UtcNow;
        Clock(H);
        await ImportAsync();
    }

    [Fact]
    public async Task Undo_data_goes_after_sixty_days_with_a_notice_a_week_before()
    {
        await ImportAtNoonAsync();
        var at = _clock.Now;
        var limit = (await H.Import.CheckUndoLimitAsync())!;
        Assert.Equal((at, at.AddDays(60), false), (limit.ImportedAt, limit.Ends, limit.EndsSoon));
        _clock.Now = at.AddDays(53);
        limit = (await H.Import.CheckUndoLimitAsync())!;
        Assert.Equal((at.AddDays(60), true), (limit.Ends, limit.EndsSoon));
        Assert.Contains(H.Log.Recent(), e => e.Message.Contains("can be undone for 7 more days", StringComparison.Ordinal));
        _clock.Now = at.AddDays(60).AddMinutes(-1);
        Assert.NotNull(await H.Import.CheckUndoLimitAsync());
        Assert.NotNull(H.Import.PreviewUndo());

        var before = Kept(H);
        _clock.Now = at.AddDays(60);
        Assert.Null(await H.Import.CheckUndoLimitAsync());
        Assert.Null(H.Import.PreviewUndo());
        Assert.Empty(Private(H));
        Assert.Equal(before, Kept(H));
        // The waiting viewers stay, and so does what a new backup needs.
        Assert.Equal((1, null), (_w.Viewers.WaitingCount, _w.Viewers.Switched));
        _w.Change(_viewer, 500);
        await _w.ImportAsync();
        Assert.Equal(500, _w.Own("twitch", "1"));
    }

    [Fact]
    public async Task Whoever_comes_back_after_months_still_has_a_week()
    {
        await ImportAtNoonAsync();
        _clock.Now = _clock.Now.AddDays(200);
        var later = _clock.Now;
        Clock(H);
        H.Import.Recover();   // a log at startup is not a notice on the page
        _clock.Now = later = later.AddDays(20);
        Assert.Equal(later.AddDays(7), (await H.Import.CheckUndoLimitAsync())!.Ends);
        _clock.Now = later.AddDays(6);
        Assert.Equal(later.AddDays(7), (await H.Import.CheckUndoLimitAsync())!.Ends);
        // A clock that was in the future does not count.
        _clock.Now = later.AddDays(-3);
        Assert.Equal(later.AddDays(4), (await H.Import.CheckUndoLimitAsync())!.Ends);
        _clock.Now = later.AddDays(4);
        H.Import.Recover();
        Assert.Null(H.Import.PreviewUndo());
    }

    [Fact]
    public async Task A_crash_while_old_undo_data_goes_is_completed()
    {
        await ImportAtNoonAsync();
        _clock.Now = _clock.Now.AddDays(55);
        await H.Import.CheckUndoLimitAsync();
        _clock.Now = _clock.Now.AddDays(10);
        var folder = "";
        H.Import.FinishStep = step => folder = _w.World.Copy("crash-" + step);
        await H.Import.CheckUndoLimitAsync();
        var host = _w.World.Open(folder);
        Assert.NotEmpty(Private(host));
        Clock(host);
        host.Import.Recover();
        Assert.Empty(Private(host));
        Assert.Equal(1, host.Get<ImportedViewers>().WaitingCount);
    }

    [Fact]
    public async Task Jumping_far_forward_after_the_notice_cannot_erase_an_import()
    {
        await ImportAtNoonAsync();
        _clock.Now = _clock.Now.AddDays(54);
        Assert.True((await H.Import.CheckUndoLimitAsync())!.EndsSoon);
        _clock.Jump = TimeSpan.FromDays(500);
        Assert.NotNull(await H.Import.CheckUndoLimitAsync());
        _clock.Jump = TimeSpan.Zero;
        Assert.NotNull(await H.Import.CheckUndoLimitAsync());
        _clock.Now = _clock.Now.AddDays(6);
        Assert.NotNull(await H.Import.CheckUndoLimitAsync());
        _clock.Now = _clock.Now.AddDays(1);
        Assert.Null(await H.Import.CheckUndoLimitAsync());
    }

    [Fact]
    public async Task A_clock_far_in_the_future_at_startup_needs_a_new_notice()
    {
        await ImportAtNoonAsync();
        _clock.Now = _clock.Now.AddDays(54);
        await H.Import.CheckUndoLimitAsync();
        await _w.World.RestartAsync();
        Clock(H);
        _clock.Jump = TimeSpan.FromDays(500);
        H.Import.Recover();
        Assert.NotNull(H.Import.PreviewUndo());
        Assert.Equal(_clock.GetUtcNow().AddDays(7), (await H.Import.CheckUndoLimitAsync())!.Ends);
    }

    [Fact]
    public async Task Finish_does_not_claim_to_have_deleted_a_locked_working_copy()
    {
        await ImportAsync();
        var root = SourceWorkFolder.RootOf(new Cuebot.Core.AppPaths(H.Folder));
        using (var work = SourceWorkFolder.Create(root))
        {
            File.WriteAllText(work.File("data.db"), ViewerWorld.Marker);
            var failure = await Assert.ThrowsAsync<ImportFailedException>(() => H.Import.FinishAsync());
            Assert.False(failure.RolledBack);
            Assert.True(File.Exists(Path.Combine(H.Folder, ImportJournal.FinishingName)));
        }
        H.Import.Recover();
        Assert.Empty(Directory.GetDirectories(root));
        Assert.Empty(Private(H));
        Assert.DoesNotContain(H.Log.Recent(), entry => entry.Message.Contains(ViewerWorld.Marker, StringComparison.Ordinal));
    }
}
