using System.IO.Compression;
using Cuebot.App.Shell;
using Cuebot.Core;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.ViewerQueues;

namespace Cuebot.UiTests;

public sealed class BackupServiceTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cuebot-backup-").FullName;
    private readonly AppPaths _paths;
    private DateTime _now = new(2026, 10, 1, 12, 0, 0);
    private int _keep = 10;

    public BackupServiceTests()
    {
        _paths = new AppPaths(_root);
        File.WriteAllText(Path.Combine(_root, "actions.json"), "{\"v\":1}");
        File.WriteAllText(Path.Combine(_root, "globals.json"), "{}");
        Directory.CreateDirectory(Path.Combine(_root, "sounds"));
        File.WriteAllText(Path.Combine(_root, "sounds", "ding.wav"), "RIFF");
        File.WriteAllText(Path.Combine(_root, "logs", "cuebot-20261001.log"), "log line");
        Directory.CreateDirectory(Path.Combine(_root, "python", "bin"));
        File.WriteAllText(Path.Combine(_root, "python", "bin", "python3"), "binary");
        // Downloads Cuebot fetches again when needed.
        foreach (var download in (string[])["piper/voices/en_US-ryan-high.onnx", "models/whisper/base.bin", "cache/emotes/1.png"])
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(_root, download))!);
            File.WriteAllText(Path.Combine(_root, download), "big");
        }
        File.WriteAllText(Path.Combine(_root, "actions.json.tmp"), "partial");
    }

    private BackupService Service() => new(_paths, () => _keep, () => _now);

    private static string[] Entries(string zip)
    {
        using var archive = ZipFile.OpenRead(zip);
        return archive.Entries.Select(e => e.FullName).Order(StringComparer.Ordinal).ToArray();
    }

    [Fact]
    public void Restoring_widgets_keeps_only_approvals_that_match_the_saved_panes()
    {
        using var log = new AppLog();
        using (var overlays = new OverlayStore(_paths, log))
        using (var elements = new ElementStore(_paths, log))
        using (var code = new WidgetCodeStore(_paths))
        {
            var library = new WidgetLibrary(overlays, elements, code);
            var page = overlays.Create("Stage");
            foreach (var name in new[] { "Approved", "Waiting", "Edited" })
            {
                var layer = library.AddCustomWidget(page.Id, name, WidgetCode.Empty with { Html = name }, needsApproval: true)!;
                if (name != "Waiting") Assert.True(library.Review.Approve(layer, library.Review.Read(layer).Hash));
                if (name == "Edited") code.Write(layer.ElementId!.Value, WidgetCode.Empty with { Html = "New" });
            }
        }

        var backup = Service().Create("manual");
        File.Delete(_paths.File("elements.json"));
        Service().RestoreNow(backup.Path);
        using var restored = new OverlayStore(_paths, log);
        using var items = new ElementStore(_paths, log);
        using var files = new WidgetCodeStore(_paths);
        var widgets = new WidgetLibrary(restored, items, files);
        var layers = Assert.Single(restored.All()).Layers;
        Assert.Equal(["Approved", "Waiting", "New"], layers.Select(l => widgets.Review.Read(l).Code.Html));
        Assert.Equal([true, false, false], layers.Select(widgets.MayRun));
    }

    [Fact]
    public async Task The_viewer_queue_comes_back_with_a_backup()
    {
        using var log = new AppLog();
        var bus = new EventBus(log);
        string backup;
        using (var queue = new ViewerQueue(_paths, log, bus))
        {
            queue.UpdateSettings(s => s.MaxSize = 3);
            queue.SetOpen(true);
            await queue.JoinAsync(QueuedViewer.Of("twitch", "7", "Bird"), ct: TestContext.Current.CancellationToken);
            Assert.Null(queue.TrySave());
            backup = Service().Create("manual").Path;
            queue.UpdateSettings(s => s.MaxSize = 0);
            queue.SetOpen(false, clear: true);
        }
        Service().RestoreNow(backup);
        using var restored = new ViewerQueue(_paths, log, bus);
        Assert.Equal((true, 3, "7"), (restored.IsOpen, restored.Settings.MaxSize, Assert.Single(restored.Viewers).UserId));
    }

    [Fact]
    public void Watch_time_restores_the_saved_minutes_and_journal_and_loads_an_older_backup()
    {
        var service = Service();
        var old = service.Create("manual");
        _now = _now.AddMinutes(1);
        using var log = new AppLog();
        var bus = new EventBus(log);
        string backup;
        using (var watch = new WatchTimeService(_paths, bus, log))
        {
            watch.UpdateSettings(s => s.RegularHours = 2);
            watch.SetMany([new("twitch", "7", "Bird", 119, 3)]);
            watch.Add("twitch", "7", "Bird", 1);
            watch.Flush();
            backup = service.Create("manual").Path;
            Assert.Contains("watch-time-journal.jsonl", Entries(backup));
            watch.ResetAll();
        }
        service.RestoreNow(backup);
        using (var restored = new WatchTimeService(_paths, bus, log))
        {
            var viewer = restored.Get("twitch", "7");
            Assert.Equal((120L, 3L, true), (viewer.Minutes, viewer.OfflineMinutes, viewer.IsRegular));
        }
        service.RestoreNow(old.Path);
        using var original = new WatchTimeService(_paths, bus, log);
        Assert.False(original.HasData);
        Assert.Equal(0, original.Settings.RegularHours);
    }

    [Fact]
    public void A_damaged_viewer_state_cannot_leak_private_history_or_prevent_a_backup()
    {
        var service = Service();
        File.WriteAllText(Path.Combine(_root, "import-viewers.json"), "{");
        File.WriteAllText(Path.Combine(_root, "import-viewers.json.damaged"), "previous private history");
        var backup = service.Create("manual");
        Assert.Contains("actions.json", Entries(backup.Path));
        Assert.DoesNotContain(Entries(backup.Path), f => f.StartsWith("import-viewers", StringComparison.Ordinal));
    }

    [Fact]
    public void Restoring_never_replays_an_import_or_leaves_undo_from_another_snapshot()
    {
        var service = Service();
        string[] journals = ["import-undo.json", "import-running.json", "import-viewers-moving.json", "import-viewers-undo-1.json"];
        var folder = Directory.CreateDirectory(Path.Combine(_root, "profiles", "second")).FullName;
        var state = Path.Combine(folder, "import-viewers.json");
        File.WriteAllText(state, """{"waiting":[{"minutes":33}],"given":[{"note":"previous private text"}],"undo":[{}]}""");
        var backup = service.Create("manual");
        File.WriteAllText(state, "later");
        foreach (var name in journals)
        {
            var file = Path.Combine(folder, name);
            File.WriteAllText(file, "old");
            File.SetLastWriteTime(file, _now.AddDays(-10));
        }
        using (var archive = ZipFile.Open(backup.Path, ZipArchiveMode.Update))
            foreach (var name in journals) archive.CreateEntry("profiles/second/" + name);
        service.RestoreNow(backup.Path);
        Assert.Equal("""{"waiting":[{"minutes":33}]}""", File.ReadAllText(state));
        Assert.All(journals, name => Assert.False(File.Exists(Path.Combine(folder, name))));
    }

    [Fact]
    public void Restoring_a_backup_cannot_replay_spins_or_restore_their_viewers()
    {
        var service = Service();
        var profile = Directory.CreateDirectory(Path.Combine(_root, "profiles", "second")).FullName;
        foreach (var folder in new[] { _root, profile })
            File.WriteAllText(Path.Combine(folder, "wheel-spins.json"), "private");
        var backup = service.Create("manual");
        Assert.DoesNotContain(Entries(backup.Path), entry => entry.EndsWith("wheel-spins.json", StringComparison.Ordinal));
        service.RestoreNow(backup.Path);
        Assert.Empty(Directory.GetFiles(_root, "wheel-spins.json", SearchOption.AllDirectories));
    }

    [Fact]
    public void Restoring_a_backup_clears_reset_permission_for_each_profile()
    {
        var service = Service();
        var paths = new[] { _root, Directory.CreateDirectory(Path.Combine(_root, "profiles", "second")).FullName }
            .Select(folder => Path.Combine(folder, "points-reset.local")).ToArray();
        foreach (var path in paths) File.WriteAllText(path, "yes");
        var backup = service.Create("manual");
        Assert.DoesNotContain(Entries(backup.Path), entry => entry.EndsWith("points-reset.local", StringComparison.Ordinal));
        service.RestoreNow(backup.Path);
        Assert.All(paths, path => Assert.False(File.Exists(path)));
    }

    [Fact]
    public void Backup_contains_data_but_not_logs_downloads_backups_or_temp_files()
    {
        foreach (var folder in new[] { _root, Directory.CreateDirectory(Path.Combine(_root, "profiles", "second")).FullName })
            foreach (var journal in new[] { "import-undo.json", "import-undo.json.damaged", "import-running.json", "import-viewers-moving.json", "import-viewers-undo-1.json" })
                File.WriteAllText(Path.Combine(folder, journal), "private");
        var service = Service();
        service.Create("startup");
        _now = _now.AddMinutes(1);
        var second = service.Create("manual");

        Assert.Equal(["actions.json", "globals.json", "sounds/ding.wav"], Entries(second.Path));
        Assert.StartsWith("cuebot-20261001-120100-manual-v", second.Name);
        Assert.Equal("manual", second.Reason);
        Assert.Equal(_now, second.Created);
    }

    [Fact]
    public void Counter_options_travel_with_a_backup_but_local_approval_stays_on_this_computer()
    {
        var profile = Path.Combine(_root, "profiles", "demo");
        Directory.CreateDirectory(profile);
        var options = Path.Combine(profile, "counters.json");
        var local = Path.Combine(profile, Cuebot.Core.Actions.GlobalVariables.CounterApprovalsFileName);
        File.WriteAllText(options, "{}");
        File.WriteAllText(local, "{}");

        var service = Service();
        var backup = service.Create("manual");
        Assert.Contains("profiles/demo/counters.json", Entries(backup.Path));
        Assert.DoesNotContain(Entries(backup.Path), name => name.EndsWith(Path.GetFileName(local), StringComparison.Ordinal));
        File.WriteAllText(local, """{"count":"my file"}""");
        service.RestoreNow(backup.Path);
        Assert.Equal("""{"count":"my file"}""", File.ReadAllText(local));
    }

    [Fact]
    public void A_backup_before_deleting_a_file_must_contain_that_file()
    {
        var service = Service();
        Assert.Contains("globals.json", Entries(service.CreateWith("points-reset", "globals.json", _paths).Path));

        _now = _now.AddMinutes(1);
        Assert.Throws<IOException>(() => service.CreateWith("points-reset", "not-there.json", _paths));
    }

    [Fact]
    public void Imported_voices_are_backed_up_and_downloaded_ones_are_not()
    {
        void Write(string relative, string text = "model")
        {
            var path = Path.Combine(_root, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, text);
        }
        Write("voices/en_US-amy-medium/en_US-amy-medium.onnx");
        Write("voices/en_US-amy-medium/.cuebot/downloaded", "catalog");
        Write("voices/kokoro-en-v0_19/model.onnx");
        Write("voices/kokoro-en-v0_19/.cuebot/tokens.txt", "a 1");
        Write("voices/.import-123/partial.onnx");

        var service = Service();
        var backup = service.Create("manual");
        Assert.Equal(["actions.json", "globals.json", "sounds/ding.wav", "voices/kokoro-en-v0_19/.cuebot/tokens.txt", "voices/kokoro-en-v0_19/model.onnx"],
            Entries(backup.Path));

        // Restoring brings the imported voice back and leaves the downloaded one alone.
        Directory.Delete(Path.Combine(_root, "voices", "kokoro-en-v0_19"), recursive: true);
        service.RestoreNow(backup.Path);
        Assert.True(File.Exists(Path.Combine(_root, "voices", "kokoro-en-v0_19", "model.onnx")));
        Assert.True(File.Exists(Path.Combine(_root, "voices", "en_US-amy-medium", "en_US-amy-medium.onnx")));
    }

    [Fact]
    public void Keeps_only_the_newest_n_backups()
    {
        _keep = 3;
        var service = Service();
        for (var i = 0; i < 5; i++)
        {
            service.Create("startup");
            _now = _now.AddMinutes(1);
        }
        var list = service.List();
        Assert.Equal(3, list.Count);
        Assert.Equal(new DateTime(2026, 10, 1, 12, 4, 0), list[0].Created);   // newest first
        Assert.Equal(new DateTime(2026, 10, 1, 12, 2, 0), list[^1].Created);
    }

    [Fact]
    public void The_way_back_to_before_a_move_outlasts_many_starts()
    {
        _keep = 3;
        var service = Service();
        foreach (var reason in (string[])[BackupService.BeforeMoveReason, BackupService.BeforeMoveReason, BackupService.BeforeMoveReason, .. Enumerable.Repeat("startup", 5)])
        {
            service.Create(reason);
            _now = _now.AddMinutes(1);
        }
        Assert.Equal(["startup", "startup", "startup", BackupService.BeforeMoveReason, BackupService.BeforeMoveReason], service.List().Select(b => b.Reason));
    }

    [Fact]
    public void Two_backups_in_the_same_second_do_not_collide()
    {
        var service = Service();
        var a = service.Create("manual");
        var b = service.Create("manual");
        Assert.NotEqual(a.Path, b.Path);
        Assert.Equal(2, service.List().Count);
    }

    [Fact]
    public void Scheduled_restore_is_applied_at_next_start_after_a_safety_backup()
    {
        var service = Service();
        var backup = service.Create("startup");

        // Data changes after the backup.
        File.WriteAllText(Path.Combine(_root, "actions.json"), "{\"v\":2}");
        File.WriteAllText(Path.Combine(_root, "new-file.json"), "{}");
        File.Delete(Path.Combine(_root, "sounds", "ding.wav"));

        service.ScheduleRestore(backup.Path);
        Assert.Equal(backup.Path, service.PendingRestore);
        Assert.Equal("{\"v\":2}", File.ReadAllText(Path.Combine(_root, "actions.json")));   // nothing touched yet

        _now = _now.AddMinutes(5);
        var safety = Service().ApplyPendingRestore();   // "next start": a fresh service

        Assert.NotNull(safety);
        Assert.Equal("pre-restore", safety.Reason);
        Assert.Contains("new-file.json", Entries(safety.Path));
        Assert.Null(service.PendingRestore);
        Assert.Equal("{\"v\":1}", File.ReadAllText(Path.Combine(_root, "actions.json")));
        Assert.False(File.Exists(Path.Combine(_root, "new-file.json")));
        Assert.True(File.Exists(Path.Combine(_root, "sounds", "ding.wav")));
        // Excluded folders survive a restore untouched.
        Assert.True(File.Exists(Path.Combine(_root, "logs", "cuebot-20261001.log")));
        Assert.True(File.Exists(Path.Combine(_root, "python", "bin", "python3")));
        Assert.Equal(2, service.List().Count);
    }

    [Fact]
    public void A_fresh_folder_has_nothing_to_back_up()
    {
        var fresh = Directory.CreateTempSubdirectory("cuebot-backup-fresh-").FullName;
        try
        {
            Assert.False(new BackupService(new AppPaths(fresh), () => 10).HasData);   // only an empty logs folder
            Assert.True(Service().HasData);
        }
        finally
        {
            Directory.Delete(fresh, recursive: true);
        }
    }

    [Fact]
    public void The_private_copy_of_a_profile_being_read_is_in_no_backup()
    {
        var folder = Directory.CreateDirectory(Path.Combine(Cuebot.Core.Transfer.Profile.SourceWorkFolder.RootOf(_paths), "one")).FullName;
        File.WriteAllText(Path.Combine(folder, "settings.json"), "{}");
        using var archive = ZipFile.OpenRead(Service().Create("startup").Path);
        Assert.DoesNotContain(archive.Entries, e => e.FullName.Contains(Cuebot.Core.Transfer.Profile.SourceWorkFolder.FolderName, StringComparison.Ordinal));
    }

    [Fact]
    public void Nothing_pending_means_nothing_happens()
    {
        Assert.Null(Service().ApplyPendingRestore());
        Assert.Empty(Service().List());
    }

    [Fact]
    public void A_restore_can_be_cancelled()
    {
        var service = Service();
        service.ScheduleRestore(service.Create("manual").Path);
        service.CancelRestore();
        Assert.Null(service.PendingRestore);
        Assert.Null(service.ApplyPendingRestore());
    }

    [Fact]
    public void Scheduling_a_file_that_is_not_a_zip_fails_immediately()
    {
        var bogus = Path.Combine(_root, "not-a-zip.zip");
        File.WriteAllText(bogus, "nope");
        Assert.ThrowsAny<InvalidDataException>(() => Service().ScheduleRestore(bogus));
        Assert.Null(Service().PendingRestore);
    }

    [Fact]
    public void Restore_rejects_entries_outside_the_data_folder()
    {
        var evil = Path.Combine(_root, "backups", "evil.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(evil)!);
        using (var zip = ZipFile.Open(evil, ZipArchiveMode.Create))
        {
            using var w = new StreamWriter(zip.CreateEntry("../escaped.txt").Open());
            w.Write("x");
        }
        Assert.Throws<InvalidDataException>(() => Service().RestoreNow(evil));
        Assert.True(File.Exists(Path.Combine(_root, "actions.json")));   // validated before deleting anything
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Every_profile_is_backed_up_without_its_sign_ins_and_a_restore_keeps_them()
    {
        var kitsune = Path.Combine(_root, "profiles", "kitsune");
        Directory.CreateDirectory(Path.Combine(kitsune, "overlays"));
        File.WriteAllText(Path.Combine(kitsune, "twitch.json"), "{\"login\":\"kitsune\"}");
        File.WriteAllText(Path.Combine(kitsune, "overlays", "alert.png"), "png");
        File.WriteAllText(Path.Combine(kitsune, "secrets.bin"), "SECRET");
        File.WriteAllText(Path.Combine(kitsune, "secrets.key"), "KEY");
        File.WriteAllText(Path.Combine(_root, "profiles.json"), "{}");
        var service = Service();
        var backup = service.Create("manual");

        var entries = Entries(backup.Path);
        Assert.Contains("profiles/kitsune/twitch.json", entries);
        Assert.Contains("profiles/kitsune/overlays/alert.png", entries);
        Assert.Contains("profiles.json", entries);
        Assert.DoesNotContain(entries, e => e.EndsWith("secrets.bin", StringComparison.Ordinal) || e.EndsWith("secrets.key", StringComparison.Ordinal));

        File.WriteAllText(Path.Combine(kitsune, "twitch.json"), "{\"login\":\"changed\"}");
        File.WriteAllText(Path.Combine(kitsune, "overlays", "new.png"), "new");
        service.RestoreNow(backup.Path);

        Assert.Equal("{\"login\":\"kitsune\"}", File.ReadAllText(Path.Combine(kitsune, "twitch.json")));
        Assert.False(File.Exists(Path.Combine(kitsune, "overlays", "new.png")));
        Assert.Equal("SECRET", File.ReadAllText(Path.Combine(kitsune, "secrets.bin")));
        Assert.Equal("KEY", File.ReadAllText(Path.Combine(kitsune, "secrets.key")));
    }

    [Theory]
    [InlineData(1970)]
    [InlineData(1601)]
    [InlineData(2108)]
    [InlineData(2400)]
    public void A_file_with_a_time_a_zip_cannot_hold_is_still_backed_up(int year)
    {
        var file = Path.Combine(_root, "globals.json");
        File.SetLastWriteTime(file, new DateTime(year, 6, 1, 0, 0, 0, DateTimeKind.Utc));
        var zip = Service().Create("startup").Path;
        using var archive = ZipFile.OpenRead(zip);
        Assert.Equal(2, archive.GetEntry("globals.json")!.Length);
        Assert.InRange(archive.GetEntry("globals.json")!.LastWriteTime.Year, 1980, 2107);
    }

    [Fact]
    public void A_backup_that_fails_in_any_way_is_only_noted_at_start()
    {
        var broken = new BackupService(_paths, () => _keep, () => throw new ArgumentOutOfRangeException("time"));
        var (level, message) = Assert.Single(Cuebot.App.Program.TryBackup(broken, "startup", "Backup created", "Start-up backup"));
        Assert.Equal(Cuebot.Core.Logging.LogLevel.Error, level);
        Assert.StartsWith("Start-up backup failed: ", message);
        Assert.StartsWith("Backup created: cuebot-", Assert.Single(Cuebot.App.Program.TryBackup(Service(), "startup", "Backup created", "Start-up backup")).Item2);
    }

    // ---- The Google Drive sign-in --------------------------------------------------------------------------------

    private AppSettingsStore AppSettings()
    {
        Cuebot.Core.Storage.SecretStore.ResetCache(_root);
        return new AppSettingsStore(_paths);
    }

    private void SignIn(string token)
    {
        var settings = AppSettings();
        settings.Settings.Backups.GoogleDrive.RefreshToken = token;
        settings.Settings.Backups.GoogleDrive.ClientId = "client-" + token;
        settings.Save();
    }

    [Fact]
    public void A_restore_keeps_the_current_Google_Drive_sign_in()
    {
        SignIn("old");
        var service = Service();
        var backup = service.Create("manual").Path;
        var settings = AppSettings();
        settings.Settings.Backups.GoogleDrive = new GoogleDriveBackupSettings();   // signed out, and in with another account
        settings.Save();
        SignIn("new");
        settings = AppSettings();
        settings.Settings.Backups.Keep = 77;
        settings.Save();

        _now = _now.AddMinutes(1);
        service.ScheduleRestore(backup);
        Assert.NotNull(Cuebot.App.Program.RestorePending(Service(), AppSettings()));
        var restored = AppSettings();
        Assert.Equal(("new", "client-new"), (restored.Settings.Backups.GoogleDrive.RefreshToken, restored.Settings.Backups.GoogleDrive.ClientId));
        Assert.NotEqual(77, restored.Settings.Backups.Keep);   // the rest came from the backup
    }

    [Fact]
    public void A_restore_that_fails_at_the_last_step_leaves_the_stored_sign_in_alone()
    {
        // A backup from before sign-ins were kept apart: opening its app.json moves them into the store.
        File.WriteAllText(Path.Combine(_root, "app.json"), """{"backups":{"googleDrive":{"clientId":"c","clientSecret":"IN-THE-FILE","refreshToken":"OLD"}}}""");
        var service = Service();
        var backup = service.Create("manual").Path;
        SignIn("new");
        var store = File.ReadAllBytes(Path.Combine(_root, Cuebot.Core.Storage.SecretStore.FileName));
        service.ScheduleRestore(backup);

        var failing = new BackupService(_paths, () => _keep, () => _now) { RestoreStep = s => { if (s == "commit") throw new IOException("disk full"); } };
        Assert.Throws<IOException>(() => Cuebot.App.Program.RestorePending(failing, AppSettings()));
        Assert.Equal(store, File.ReadAllBytes(Path.Combine(_root, Cuebot.Core.Storage.SecretStore.FileName)));
        Assert.Equal("new", AppSettings().Settings.Backups.GoogleDrive.RefreshToken);
    }
}
