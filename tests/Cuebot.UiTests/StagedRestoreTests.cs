using System.IO.Compression;
using System.Text;
using Cuebot.App.Shell;
using Cuebot.Core;

namespace Cuebot.UiTests;

/// <summary>
/// A restore that fails or is cut off anywhere leaves the data folder all old or all new, is told instead of tried for
/// ever, and never touches the sign-ins.
/// </summary>
public sealed class StagedRestoreTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cuebot-restore-").FullName;
    private DateTime _now = new(2026, 11, 29, 12, 0, 0);
    private readonly string _backup;
    private readonly string _backupState;
    private readonly string _currentState;

    /// <summary>Stands in for the process being killed: nothing may catch it.</summary>
    private sealed class Killed : Exception;

    public StagedRestoreTests()
    {
        Write("actions.json", "old actions");
        Write("app.json", "old app");
        Write("shape", "a file in the backup");
        Write("sounds/ding.wav", "RIFF");
        Write("profiles/main/commands.json", "old commands");
        Write("profiles/main/overlays/alert.png", "png");
        Write("secrets.bin", "SHARED SECRET");
        Write("profiles/main/secrets.bin", "SECRET");
        Write("profiles/main/secrets.key", "KEY");
        Write("logs/cuebot.log", "log");
        _backup = Service().Create("manual").Path;
        _backupState = State();

        Write("actions.json", "new actions");
        Write("app.json", "new app");
        Write("only-now.json", "{}");
        File.Delete(P("shape"));
        Write("shape/inner.json", "now it is a folder");   // a folder where the backup has a file
        File.Delete(P("sounds/ding.wav"));
        Directory.Delete(P("sounds"));
        Write("profiles/main/commands.json", "new commands");
        Write("profiles/other/commands.json", "new profile");
        _currentState = State();
        Assert.NotEqual(_backupState, _currentState);
    }

    private string P(string relative) => Path.Combine(_root, relative);

    private void Write(string relative, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(P(relative))!);
        File.WriteAllText(P(relative), text);
    }

    private BackupService Service(Action<string>? step = null, Func<long?>? free = null) =>
        new(new AppPaths(_root), () => 50, () => _now) { RestoreStep = step, FreeSpace = free };

    /// <summary>Every file that is data or a secret, with its content.</summary>
    private string State()
    {
        var skip = new[] { "backups", "restore.work" };
        return string.Join("\n", Directory.EnumerateFiles(_root, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(_root, f).Replace('\\', '/'))
            .Where(f => !skip.Contains(f.Split('/')[0]) && !f.StartsWith("restore.", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal).Select(f => $"{f}={File.ReadAllText(P(f))}"));
    }

    private void AssertFailed(string reason)
    {
        Assert.Equal(_currentState, State());
        Assert.Null(Service().PendingRestore);
        Assert.False(Directory.Exists(P("restore.work")));
        var failure = Service().FailedRestore;
        Assert.NotNull(failure);
        Assert.Equal(_backup, failure.Zip);
        Assert.Contains(reason, failure.Message);
        // The next start does not try again, and still tells it.
        Assert.Null(Service().ApplyPendingRestore());
        Assert.Equal(_currentState, State());
        Assert.NotNull(Service().FailedRestore);
    }

    private List<string> AllSteps()
    {
        var steps = new List<string>();
        Service().ScheduleRestore(_backup);
        Service(steps.Add).ApplyPendingRestore();
        Assert.Equal(_backupState, State());
        return steps;
    }

    private void ResetToCurrent(string copy)
    {
        Directory.Delete(_root, recursive: true);
        CopyTo(copy, _root);
    }

    private static void CopyTo(string from, string to)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(to, Path.GetRelativePath(from, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
    }

    [Fact]
    public void Restoring_replaces_the_data_and_keeps_every_sign_in()
    {
        Service().ScheduleRestore(_backup);
        var safety = Service().ApplyPendingRestore();
        Assert.Equal("pre-restore", safety!.Reason);
        Assert.Equal(_backupState, State());   // includes the secret files
        Assert.Null(Service().PendingRestore);
        Assert.Null(Service().FailedRestore);
        Assert.False(Directory.Exists(P("restore.work")));
        Assert.Empty(Directory.EnumerateFiles(_root, "restore.*"));
    }

    [Fact]
    public void Killed_at_any_step_the_data_is_all_old_or_all_new_and_the_next_start_finishes()
    {
        var copy = Directory.CreateTempSubdirectory("cuebot-restore-copy-").FullName;
        try
        {
            CopyTo(_root, copy);
            var steps = AllSteps();
            Assert.Contains(steps, s => s.StartsWith("out ", StringComparison.Ordinal));
            Assert.Contains("commit", steps);
            for (var kill = 0; kill < steps.Count; kill++)
            {
                ResetToCurrent(copy);
                Service().ScheduleRestore(_backup);
                var n = 0;
                Assert.Throws<Killed>(() => Service(_ => { if (n++ == kill) throw new Killed(); }).ApplyPendingRestore());

                var recovery = Service().RecoverInterruptedRestore();
                var committed = kill > steps.IndexOf("commit");
                Assert.True(State() == (committed ? _backupState : _currentState), $"killed at '{steps[kill]}': {State()}");
                // Between clearing the marker and the journal it is done as well.
                Assert.True(recovery != RestoreRecovery.None, steps[kill]);
                Service().ApplyPendingRestore();   // the same start goes on
                Assert.Equal(_backupState, State());
                Assert.Null(Service().PendingRestore);
                Assert.Null(Service().FailedRestore);
                Assert.False(Directory.Exists(P("restore.work")));
            }
        }
        finally
        {
            Directory.Delete(copy, recursive: true);
        }
    }

    [Fact]
    public void Recovery_can_itself_be_killed_at_any_step()
    {
        var copy = Directory.CreateTempSubdirectory("cuebot-restore-copy-").FullName;
        try
        {
            CopyTo(_root, copy);
            var steps = AllSteps();
            foreach (var killAt in new[] { steps.IndexOf("folders"), steps.IndexOf("commit") - 1, steps.IndexOf("commit"), steps.IndexOf("finish") })
            {
                for (var second = 0; ; second++)
                {
                    ResetToCurrent(copy);
                    Service().ScheduleRestore(_backup);
                    var n = 0;
                    Assert.Throws<Killed>(() => Service(_ => { if (n++ == killAt) throw new Killed(); }).ApplyPendingRestore());
                    var m = 0;
                    var killedAgain = false;
                    try
                    {
                        Service(_ => { if (m++ == second) throw new Killed(); }).RecoverInterruptedRestore();
                    }
                    catch (Killed)
                    {
                        killedAgain = true;
                    }
                    Service().RecoverInterruptedRestore();
                    Assert.Equal(killAt > steps.IndexOf("commit") ? _backupState : _currentState, State());
                    Assert.False(Directory.Exists(P("restore.work")));
                    if (!killedAgain) break;
                }
            }
        }
        finally
        {
            Directory.Delete(copy, recursive: true);
        }
    }

    [Fact]
    public void An_io_error_at_any_step_before_the_commit_keeps_the_old_data_and_is_told()
    {
        var copy = Directory.CreateTempSubdirectory("cuebot-restore-copy-").FullName;
        try
        {
            CopyTo(_root, copy);
            var steps = AllSteps();
            for (var fail = 0; fail <= steps.IndexOf("commit"); fail++)
            {
                ResetToCurrent(copy);
                Service().ScheduleRestore(_backup);
                var n = 0;
                Assert.Throws<IOException>(() => Service(_ => { if (n++ == fail) throw new IOException("No space left on device"); }).ApplyPendingRestore());
                AssertFailed("No space left on device");
            }
        }
        finally
        {
            Directory.Delete(copy, recursive: true);
        }
    }

    [Fact]
    public void An_error_while_tidying_up_still_leaves_the_restored_data()
    {
        Service().ScheduleRestore(_backup);
        Assert.NotNull(Service(s => { if (s == "finish") throw new IOException("busy"); }).ApplyPendingRestore());
        Assert.Equal(_backupState, State());
        Assert.Equal(RestoreRecovery.Finished, Service().RecoverInterruptedRestore());
        Assert.Null(Service().PendingRestore);
        Assert.Equal(_backupState, State());
    }

    [Fact]
    public void A_damaged_entry_in_the_middle_of_the_backup_changes_nothing()
    {
        // Stored, not compressed, and one byte of content flipped: only the CRC can tell.
        using (var zip = ZipFile.Open(_backup, ZipArchiveMode.Update))
        {
            using var w = new StreamWriter(zip.CreateEntry("middle.json", CompressionLevel.NoCompression).Open());
            w.Write("UNIQUE-CONTENT-TO-DAMAGE");
        }
        var bytes = File.ReadAllBytes(_backup);
        var at = bytes.AsSpan().IndexOf("UNIQUE-CONTENT"u8);
        Assert.True(at > 0);
        bytes[at + 3] ^= 0xFF;
        File.WriteAllBytes(_backup, bytes);

        Service().ScheduleRestore(_backup);
        Assert.Throws<InvalidDataException>(() => Service().ApplyPendingRestore());
        AssertFailed("damaged");
    }

    [Fact]
    public void Not_enough_room_changes_nothing()
    {
        Service().ScheduleRestore(_backup);
        Assert.Throws<IOException>(() => Service(free: () => 1024).ApplyPendingRestore());
        AssertFailed("not enough free disk space");
    }

    [Theory]
    [InlineData("../escaped.json")]
    [InlineData("profiles/../../escaped.json")]
    public void A_path_outside_the_data_folder_changes_nothing(string name)
    {
        Add(name);
        Service().ScheduleRestore(_backup);
        Assert.Throws<InvalidDataException>(() => Service().ApplyPendingRestore());
        AssertFailed("outside the data folder");
    }

    [Fact]
    public void A_file_twice_in_the_backup_changes_nothing()
    {
        Add("actions.json");
        Service().ScheduleRestore(_backup);
        Assert.Throws<InvalidDataException>(() => Service().ApplyPendingRestore());
        AssertFailed("twice");
    }

    [Fact]
    public void A_backup_cannot_replace_secrets_by_a_roundabout_path()
    {
        Add("profiles/x/../main/secrets.bin");
        Add("./secrets.bin");
        Service().RestoreNow(_backup);
        Assert.Equal(_backupState, State());
    }

    [Fact]
    public void An_empty_backup_does_not_empty_the_data_folder()
    {
        File.Delete(_backup);
        using (ZipFile.Open(_backup, ZipArchiveMode.Create)) { }
        Service().ScheduleRestore(_backup);
        Assert.Throws<InvalidDataException>(() => Service().ApplyPendingRestore());
        AssertFailed("no Cuebot data");
    }

    [Fact]
    public void A_backup_that_is_gone_is_told_once()
    {
        Service().ScheduleRestore(_backup);
        File.Delete(_backup);
        Assert.Throws<FileNotFoundException>(() => Service().ApplyPendingRestore());
        AssertFailed("no longer exists");
        Service().DismissFailedRestore();
        Assert.Null(Service().FailedRestore);
    }

    [Fact]
    public void A_restore_that_keeps_being_cut_off_is_given_up()
    {
        Service().ScheduleRestore(_backup);
        for (var i = 0; i < BackupService.MaxAttempts; i++)
            Assert.Throws<Killed>(() => Service(s => { if (s == "commit") throw new Killed(); }).ApplyPendingRestore());
        Assert.Throws<IOException>(() => Service().ApplyPendingRestore());
        AssertFailed("stopped in the middle");

        // Scheduling it again starts afresh.
        Service().ScheduleRestore(_backup);
        Assert.Null(Service().FailedRestore);
        Assert.NotNull(Service().ApplyPendingRestore());
        Assert.Equal(_backupState, State());
    }

    [Fact]
    public void What_runs_after_the_swap_is_part_of_it()
    {
        Service().ScheduleRestore(_backup);
        Assert.Throws<IOException>(() => Service().ApplyPendingRestore(() =>
        {
            Assert.Equal("old app", File.ReadAllText(P("app.json")));
            File.WriteAllText(P("app.json"), "half");
            throw new IOException("settings");
        }));
        AssertFailed("settings");
    }

    [Fact]
    public void A_damaged_journal_still_puts_the_old_files_back()
    {
        Service().ScheduleRestore(_backup);
        Assert.Throws<Killed>(() => Service(s => { if (s == "folders") throw new Killed(); }).ApplyPendingRestore());
        File.WriteAllText(P("restore.work/journal.json"), "{ dam");
        Assert.Equal(RestoreRecovery.PutBack, Service().RecoverInterruptedRestore());
        Assert.Equal(_currentState, State());
    }

    [Fact]
    public void When_the_old_data_cannot_be_put_back_it_is_kept_and_the_start_refused()
    {
        Service().ScheduleRestore(_backup);
        Assert.Throws<Killed>(() => Service(s => { if (s == "commit") throw new Killed(); }).ApplyPendingRestore());
        var error = Assert.Throws<RestoreRecoveryException>(() =>
            Service(s => { if (s.StartsWith("undo out", StringComparison.Ordinal)) throw new IOException("locked"); }).RecoverInterruptedRestore());
        Assert.Contains("restore.work", error.Message);
        Assert.Throws<RestoreRecoveryException>(() =>
            Service(s => { if (s.StartsWith("undo out", StringComparison.Ordinal)) throw new IOException("locked"); }).ApplyPendingRestore());
        Assert.Equal(RestoreRecovery.PutBack, Service().RecoverInterruptedRestore());   // once the lock is gone
        Assert.Equal(_currentState, State());
    }

    [Fact]
    public void Old_versions_still_read_the_pending_marker()
    {
        Service().ScheduleRestore(_backup);
        Assert.Throws<Killed>(() => Service(s => { if (s == "commit") throw new Killed(); }).ApplyPendingRestore());
        Assert.Equal(_backup, File.ReadAllText(P(BackupService.PendingRestoreFile)).Trim());
    }

    [Fact]
    public void Links_to_files_that_are_gone_do_not_stop_a_restore()
    {
        if (OperatingSystem.IsWindows()) return;   // needs rights there
        File.CreateSymbolicLink(P("dangling.json"), P("nowhere.json"));
        Service().RestoreNow(_backup);
        Assert.Equal(_backupState, State());
    }

    [Fact]
    public void The_work_folder_is_never_part_of_a_backup()
    {
        Write("restore.work/old/actions.json", "x");
        Write("restore.failed", "x");
        using var zip = ZipFile.OpenRead(Service().Create("manual").Path);
        Assert.DoesNotContain(zip.Entries, e => e.FullName.StartsWith("restore.", StringComparison.Ordinal));
    }

    private void Add(string name)
    {
        using var zip = ZipFile.Open(_backup, ZipArchiveMode.Update);
        using var stream = zip.CreateEntry(name).Open();
        stream.Write(Encoding.UTF8.GetBytes("evil"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }
}
