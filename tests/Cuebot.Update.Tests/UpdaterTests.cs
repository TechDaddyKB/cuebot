using System.Diagnostics;

namespace Cuebot.Update.Tests;

public class UpdaterTests
{
    private const string NewStart = "1.1.0 --kept a b --after-update 1.0.0";
    private const string OldStart = "1.0.0 --kept a b --rolled-back-from 1.1.0";

    [Fact]
    public void Healthy_update()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        Assert.Equal(ExitCode.Done, box.Run("apply"));
        Assert.Equal(UpdatePhase.Healthy, box.State.State);
        Assert.Equal("1.1.0", box.VersionAt(box.Target));
        Assert.Equal("1.0.0", box.VersionAt(box.Previous));
        Assert.Equal(["Cuebot", "Cuebot.previous"], box.Siblings);
        Assert.Equal([NewStart], box.Started(1));
    }

    [Fact]
    public void Earlier_previous_version_is_kept_until_the_update_is_healthy()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        box.Version(box.Previous, "0.9.0", "healthy");
        Assert.Equal(ExitCode.Done, box.Run("apply"));
        Assert.Equal("1.0.0", box.VersionAt(box.Previous));
        Assert.Equal(["Cuebot", "Cuebot.previous"], box.Siblings);
    }

    [Theory]
    [InlineData("crash")]          // after Cuebot counted the start
    [InlineData("crash-silent")]   // before it could
    [InlineData("before-main")]
    public void Two_failed_starts_bring_the_old_version_back(string behaviour)
    {
        using var box = new Sandbox();
        box.Stage(behaviour);
        box.Version(box.Previous, "0.9.0", "healthy");
        Assert.Equal(ExitCode.RolledBack, box.Run("apply"));
        var state = box.State;
        Assert.Equal(UpdatePhase.RolledBack, state.State);
        Assert.Equal(UpdateState.RestoreBackup, state.Request);
        Assert.Equal("cuebot-before-update-v1.1.0.zip", state.Backup);
        Assert.NotNull(state.Error);
        Assert.Equal(2, state.Starts);
        Assert.Null(state.Step);
        Assert.Equal("1.0.0", box.VersionAt(box.Target));
        Assert.Equal("1.1.0", box.VersionAt(box.Failed));
        Assert.Equal("0.9.0", box.VersionAt(box.Previous));   // as before the update
        Assert.Equal(["Cuebot", "Cuebot.failed-v1.1.0", "Cuebot.previous"], box.Siblings);
        var expected = behaviour == "before-main" ? new[] { OldStart } : [NewStart, NewStart, OldStart];
        Assert.Equal(expected, box.Started(expected.Length));
    }

    [Fact]
    public void A_version_that_never_becomes_healthy_is_stopped_and_rolled_back()
    {
        using var box = new Sandbox();
        box.Stage("hang");
        Assert.Equal(ExitCode.RolledBack, box.Run("apply", Sandbox.Options with { Healthy = TimeSpan.FromSeconds(3), Stop = TimeSpan.FromMilliseconds(500) }));
        Assert.Equal("1.0.0", box.VersionAt(box.Target));
        Assert.Equal([NewStart, NewStart, OldStart], box.Started(3));
        Assert.False(UpdateProcess.IsRunning(box.State.WaitPid, box.State.WaitPidStart));
    }

    [Fact]
    public void A_version_whose_window_is_up_is_never_ended()
    {
        using var box = new Sandbox();
        box.Stage("open");
        Assert.Equal(ExitCode.Done, box.Run("apply", Sandbox.Options with { Healthy = TimeSpan.FromSeconds(2), Stop = TimeSpan.FromMilliseconds(200) }));
        var state = box.State;
        Assert.Equal((UpdatePhase.Starting, "1.1.0"), (state.State, box.VersionAt(box.Target)));
        Assert.True(UpdateProcess.IsRunning(state.WaitPid, state.WaitPidStart));
        Assert.Equal([NewStart], box.Started(1));
        Process.GetProcessById(state.WaitPid).Kill();   // the test's own
    }

    [Fact]
    public void Closing_the_new_version_early_is_no_failure_and_ends_the_watch()
    {
        using var box = new Sandbox();
        box.Stage("closed");
        Assert.Equal(ExitCode.Done, box.Run("apply"));
        Assert.Equal((UpdatePhase.Starting, 0, "1.1.0"), (box.State.State, box.State.Starts, box.VersionAt(box.Target)));
        Assert.Equal([NewStart], box.Started(1));   // not opened again behind the streamer's back
    }

    [Fact]
    public void Time_the_computer_sleeps_does_not_count()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        Assert.Equal(ExitCode.Done, box.Run("apply", Sandbox.Options with
        {
            Wait = time =>
            {
                Thread.Sleep(time);
                return TimeSpan.FromHours(8);
            },
        }));
        Assert.Equal((UpdatePhase.Healthy, 1), (box.State.State, box.Started(1).Length));
    }

    [Fact]
    public void Another_Cuebot_in_the_same_folder_stops_the_swap()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        using (ProgramLock.Shared(box.Target))
            Assert.Equal(ExitCode.NotApplied, box.Run("apply"));
        Assert.Equal((UpdatePhase.Failed, "1.0.0", "1.1.0"), (box.State.State, box.VersionAt(box.Target), box.VersionAt(box.Staged)));
        Assert.Contains("Another Cuebot", box.State.Error);
    }

    [Fact]
    public void Another_Cuebot_in_the_same_folder_stops_going_back()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        Assert.Equal(ExitCode.Done, box.Run("apply"));
        using (ProgramLock.Shared(box.Target))
            Assert.Equal(ExitCode.NotApplied, box.Run("rollback"));
        Assert.Equal((UpdatePhase.Healthy, "1.1.0"), (box.State.State, box.VersionAt(box.Target)));
    }

    [Fact]
    public void A_program_that_runs_from_the_folder_stops_the_swap_and_going_back()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        using (var stays = box.Hang(box.Target))
        {
            Assert.Equal(ExitCode.NotApplied, box.Run("apply", Sandbox.Options with { Others = TimeSpan.FromSeconds(0.2) }));
            Assert.Contains($"(process {stays.Id}) still runs from Cuebot's program folder", box.State.Error);
            Assert.Equal((UpdatePhase.Failed, "1.0.0", "1.1.0"), (box.State.State, box.VersionAt(box.Target), box.VersionAt(box.Staged)));
            stays.Kill();
            stays.WaitForExit();
        }
        box.Store.Write(box.State with { State = UpdatePhase.Staged });
        Assert.Equal(ExitCode.Done, box.Run("apply"));

        using (var stays = box.Hang(box.Target))
        {
            Assert.Equal(ExitCode.Incomplete, box.Run("rollback", Sandbox.Options with { Others = TimeSpan.FromSeconds(0.2) }));
            Assert.Equal((UpdatePhase.Healthy, "1.1.0"), (box.State.State, box.VersionAt(box.Target)));
            Assert.Contains("still runs", box.State.Error);
            stays.Kill();
            stays.WaitForExit();
        }
        Assert.Equal(ExitCode.RolledBack, box.Run("rollback"));
    }

    [Fact]
    public void A_program_a_failed_version_left_running_is_ended_and_the_old_version_put_back()
    {
        using var box = new Sandbox();
        box.Stage("crash");
        Process? stays = null;
        try
        {
            Assert.Equal(ExitCode.RolledBack, box.Run("apply", Sandbox.Options with
            {
                RenameRetry = TimeSpan.FromSeconds(10),
                At = at => { if (at == "after:in") stays = box.Hang(box.Target); },
            }));
            Assert.True(stays!.WaitForExit(10_000));
            Assert.Equal(("1.0.0", "1.1.0"), (box.VersionAt(box.Target), box.VersionAt(box.Failed)));
        }
        finally
        {
            End(stays);
        }
    }

    /// <summary>Not part of the release, started before the new version was there, or something in another version's folder: never ended.</summary>
    [Theory]
    [InlineData("not listed")]
    [InlineData("older")]
    [InlineData("previous")]
    public void Other_programs_are_never_ended(string which)
    {
        using var box = new Sandbox();
        box.Stage("crash");
        if (which == "not listed") File.Delete(Path.Combine(box.Staged, UpdatePaths.FileListName));
        Process? stays = null;
        try
        {
            var code = box.Run("apply", Sandbox.Options with
            {
                RenameRetry = TimeSpan.FromSeconds(1),
                At = at =>
                {
                    if (at != "after:in") return;
                    stays = box.Hang(which == "previous" ? box.Previous : box.Target);
                    if (which == "older") box.Store.Write(box.State with { Placed = DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeMilliseconds() });
                },
            });
            Assert.False(stays!.HasExited);
            // Windows may not move a folder with a program in it.
            if (!OperatingSystem.IsWindows()) Assert.Equal(ExitCode.RolledBack, code);
            else Assert.Contains(code, (int[])[ExitCode.RolledBack, ExitCode.Incomplete]);
        }
        finally
        {
            End(stays);
        }
    }

    /// <summary>A child of the version that crashed with the program folder as its working directory: Windows holds the folder.</summary>
    [Fact]
    public void A_folder_that_is_somebodys_working_directory_is_finished_after_a_restart()
    {
        using var box = new Sandbox();
        box.Stage("crash");
        Process? stays = null;
        var log = new List<string>();
        var told = new List<string>();
        try
        {
            var options = Sandbox.Options with { RenameRetry = TimeSpan.FromSeconds(1), Login = new RecordingLogin(log), Tell = told.Add };
            var code = box.Run("apply", options with { At = at => { if (at == "after:in") stays = box.Hang(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar), box.Target); } });
            Assert.False(stays!.HasExited);
            if (!OperatingSystem.IsWindows())
            {
                Assert.Equal((ExitCode.RolledBack, "remove"), (code, log[^1]));
                return;
            }
            Assert.Equal((ExitCode.Incomplete, UpdatePhase.Starting, "1.1.0", "1.0.0"), (code, box.State.State, box.VersionAt(box.Target), box.VersionAt(box.Previous)));
            Assert.Equal("register", log[^1]);
            Assert.Contains("Restart your computer", Assert.Single(told));
            End(stays);   // the restart
            Assert.Equal(ExitCode.RolledBack, box.Run("resume", options with { RenameRetry = TimeSpan.FromSeconds(10) }));
            Assert.Equal(("1.0.0", "remove"), (box.VersionAt(box.Target), log[^1]));
            Assert.Single(told);
        }
        finally
        {
            End(stays);
        }
    }

    [Fact]
    public void The_new_version_does_not_start_in_its_own_folder()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        Assert.Equal(ExitCode.Done, box.Run("apply"));
        var folder = File.ReadAllText(Path.Combine(box.Root, "cwd-1.1.0.txt"));
        Assert.Equal(UpdatePaths.Real(Path.GetDirectoryName(box.Target)!), UpdatePaths.Real(folder));
    }

    [Fact]
    public void Running_programs_are_found_with_their_start_and_user()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        var before = DateTimeOffset.UtcNow.AddSeconds(-3).ToUnixTimeMilliseconds();
        using var stays = box.Hang(box.Target);
        try
        {
            var program = Assert.Single(RunningPrograms.In(box.Target));
            Assert.Equal((stays.Id, true), (program.Pid, program.IsMine));
            Assert.InRange(program.Start, before, DateTimeOffset.UtcNow.AddSeconds(3).ToUnixTimeMilliseconds());
            Assert.Empty(RunningPrograms.In(box.Staged));
            RunningPrograms.End(program with { Start = program.Start - 60_000 }, TimeSpan.FromSeconds(1));   // its number was reused
            Assert.False(stays.HasExited);
            RunningPrograms.End(program, TimeSpan.FromSeconds(5));
            Assert.True(stays.WaitForExit(10_000));
        }
        finally
        {
            End(stays);
        }
    }

    /// <summary>Windows still lists a program that ended while somebody holds a handle to it; it is no longer running.</summary>
    [Fact]
    public void A_program_that_ended_is_not_found_while_a_handle_to_it_is_open()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        using var ended = box.Hang(box.Target);
        ended.Kill();
        Assert.True(ended.WaitForExit(10_000));
        Assert.Empty(RunningPrograms.In(box.Target));   // the handle is still open here
    }

    private static void End(Process? process)
    {
        if (process is null) return;
        if (!process.HasExited) process.Kill();
        process.WaitForExit();
    }

    [Fact]
    public void Only_a_held_lock_means_that_a_Cuebot_runs()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        using (ProgramLock.Exclusive(box.Target)) Assert.Null(ProgramLock.Shared(box.Target));
        using (var share = ProgramLock.Shared(box.Target)) Assert.NotNull(share);
        // A disk image: 30 is EROFS, 19 ERROR_WRITE_PROTECT. A full disk is neither held nor read-only.
        var readOnly = new IOException("", OperatingSystem.IsWindows() ? unchecked((int)0x80070013) : 30);
        var full = new IOException("", OperatingSystem.IsWindows() ? unchecked((int)0x80070070) : 28);
        Assert.Equal((false, true, false, false), (ProgramLock.IsHeld(readOnly), ProgramLock.IsReadOnly(readOnly), ProgramLock.IsHeld(full), ProgramLock.IsReadOnly(full)));
        if (OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("CUEBOT_TEST_READ_ONLY") is { Length: > 0 } folder)
            Assert.Throws<UnauthorizedAccessException>(() => ProgramLock.Shared(Path.Combine(folder, "Cuebot")));
    }

    [Fact]
    public void The_lock_is_held_for_the_renames_and_free_for_the_new_version()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        var free = new Dictionary<string, bool>();
        Assert.Equal(ExitCode.Done, box.Run("apply", Sandbox.Options with
        {
            At = at =>
            {
                using var mine = ProgramLock.Shared(box.Target);
                free[at] = mine is not null;
            },
        }));
        Assert.False(free["before:away"]);
        Assert.False(free["after:in"]);
        Assert.True(free["started"]);
    }

    [Fact]
    public void A_leftover_that_cannot_be_deleted_does_not_block_updates()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;   // Unix permissions
        using var box = new Sandbox();
        box.Stage("healthy");
        box.Version(box.Previous, "0.9.0", "healthy");
        var stuck = Path.Combine(UpdatePaths.DefaultParkedFor(box.State), "stuck");
        Directory.CreateDirectory(stuck);
        File.WriteAllText(Path.Combine(stuck, "file"), "");
        File.SetUnixFileMode(stuck, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Assert.Equal(ExitCode.Done, box.Run("apply"));
            Assert.Equal((UpdatePhase.Healthy, "1.1.0", "1.0.0"), (box.State.State, box.VersionAt(box.Target), box.VersionAt(box.Previous)));
            Assert.Equal(["Cuebot", "Cuebot.previous", "Cuebot.previous.old"], box.Siblings);   // the numbered one is gone again
        }
        finally
        {
            File.SetUnixFileMode(stuck, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    private sealed class RecordingLogin(List<string> log) : ILoginResume
    {
        public void Register(string statePath, Action<string> write) => log.Add("register");
        public void Remove(string statePath) => log.Add("remove");
    }

    [Fact]
    public void The_login_entry_exists_only_around_the_renames()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        var log = new List<string>();
        Assert.Equal(ExitCode.Done, box.Run("apply", Sandbox.Options with { Login = new RecordingLogin(log), At = log.Add }));
        Assert.Equal("remove", log[0]);
        Assert.True(log.IndexOf("register") is > 0 and var at && at < log.IndexOf("before:away"));
        Assert.True(log.LastIndexOf("after:in") < log.FindIndex(log.IndexOf("register"), l => l == "remove"));
        Assert.True(log.FindIndex(log.IndexOf("register"), l => l == "remove") < log.IndexOf("started"));
        Assert.Single(log, "register");
    }

    [Fact]
    public void A_resume_never_registers_itself_again()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        Assert.NotEqual(0, box.RunProcess("apply", "after:away"));
        var log = new List<string>();
        Assert.Equal(ExitCode.Done, box.Run("resume", Sandbox.Options with { Login = new RecordingLogin(log) }));
        Assert.Equal("remove", log[0]);
        Assert.DoesNotContain("register", log);
    }

    [Fact]
    public void The_login_entry_names_a_private_copy_and_is_not_written_for_odd_paths()
    {
        if (!OperatingSystem.IsLinux()) return;
        using var box = new Sandbox();
        box.Stage("healthy");
        File.SetUnixFileMode(Path.Combine(box.Root), UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        var login = new LoginResume(box.Root, Path.Combine(box.Root, "config"));
        var said = new List<string>();
        login.Register(box.Store.Path, said.Add);
        Assert.Empty(said);
        var copy = Path.Combine(box.Root, "data", "updates", "resume", UpdatePaths.HelperFileName);
        Assert.Contains($"Exec=\"{copy}\" resume \"{box.Store.Path}\"", File.ReadAllText(login.EntryFile(box.Store.Path)));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(Path.GetDirectoryName(copy)!));
        login.Remove(box.Store.Path);
        Assert.False(File.Exists(login.EntryFile(box.Store.Path)));
        login.Remove(box.Store.Path);

        // A folder others can write to could be given another program.
        var shared = Directory.CreateDirectory(Path.Combine(box.Root, "shared")).FullName;
        File.SetUnixFileMode(shared, (UnixFileMode)0b111_111_111);
        login.Register(Path.Combine(shared, "updates", UpdatePaths.StateFileName), said.Add);
        Assert.Contains("Others can change", Assert.Single(said));
        Assert.False(Directory.Exists(Path.Combine(box.Root, "config", "autostart")) && Directory.EnumerateFiles(Path.Combine(box.Root, "config", "autostart")).Any());

        foreach (var odd in new[] { "/a\"b/x", "/a$HOME/x", "/a`id`/x", "/a%f/x", "/a\nExec=x", "relative", "/a;b", "/a\\b" }) Assert.False(LoginResume.IsPlain(odd), odd);
        Assert.True(LoginResume.IsPlain("/home/a b/Cuebot/updates"));
        Assert.Contains("<string>/a&amp;b</string>", LoginResume.LaunchAgent("/a&b", "/c"));
    }

    [Fact]
    public void Without_a_backup_nothing_is_asked_to_be_restored()
    {
        using var box = new Sandbox();
        box.Stage("crash-silent", s => s with { Backup = null });
        Assert.Equal(ExitCode.RolledBack, box.Run("apply"));
        Assert.Null(box.State.Request);
    }

    [Fact]
    public void Going_back_from_a_healthy_version()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        Assert.Equal(ExitCode.Done, box.Run("apply"));
        // A leftover of the same version makes way.
        box.Version(box.Failed, "1.1.0", "crash");
        Assert.Equal(ExitCode.RolledBack, box.Run("rollback"));
        Assert.Equal("1.0.0", box.VersionAt(box.Target));
        Assert.Null(box.State.Error);
        Assert.Equal([NewStart, OldStart], box.Started(2));
        // A second request finds it done and starts nothing.
        Assert.Equal(ExitCode.Done, box.Run("rollback"));
        Assert.Equal(2, box.Started(2).Length);
    }

    [Fact]
    public void Going_back_without_a_previous_version_keeps_the_current_one()
    {
        using var box = new Sandbox();
        box.Stage("healthy", s => s with { State = UpdatePhase.Starting, Starts = 2 });
        Assert.Equal(ExitCode.NotApplied, box.Run("rollback"));
        Assert.Equal(UpdatePhase.Failed, box.State.State);
        Assert.Equal("1.0.0", box.VersionAt(box.Target));
        box.Started(1);
    }

    /// <summary>The helper's process is really killed, at every point around every rename.</summary>
    [Theory]
    [InlineData("before:park")]
    [InlineData("after:park")]
    [InlineData("before:away")]
    [InlineData("after:away")]
    [InlineData("before:in")]
    [InlineData("after:in")]
    [InlineData("started")]
    public void Killed_while_swapping_then_resumed(string point)
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        box.Version(box.Previous, "0.9.0", "healthy");
        Assert.NotEqual(0, box.RunProcess("apply", point));
        if (point == "started") Assert.Contains(box.State.State, new[] { UpdatePhase.Starting, UpdatePhase.Healthy });
        else Assert.Equal(UpdatePhase.Swapping, box.State.State);
        Assert.Equal(ExitCode.Done, box.Run("resume"));
        Assert.Equal(UpdatePhase.Healthy, box.State.State);
        Assert.Equal("1.1.0", box.VersionAt(box.Target));
        Assert.Equal("1.0.0", box.VersionAt(box.Previous));
        if (point != "started") Assert.Equal(["Cuebot", "Cuebot.previous"], box.Siblings);
        Assert.Equal([NewStart], box.Started(1));   // never twice
        Assert.Equal(ExitCode.Done, box.Run("resume"));   // nothing left to do
    }

    [Theory]
    [InlineData("before:back-out")]
    [InlineData("after:back-out")]
    [InlineData("before:back-in")]
    [InlineData("after:back-in")]
    [InlineData("before:back-park")]
    [InlineData("after:back-park")]
    public void Killed_while_rolling_back_then_resumed(string point)
    {
        using var box = new Sandbox();
        box.Stage("crash-silent");
        box.Version(box.Previous, "0.9.0", "healthy");
        Assert.NotEqual(0, box.RunProcess("apply", point));
        Assert.Equal(UpdatePhase.Swapping, box.State.State);
        Assert.Equal(ExitCode.RolledBack, box.Run("resume"));
        Assert.Equal(UpdatePhase.RolledBack, box.State.State);
        Assert.Equal(UpdateState.RestoreBackup, box.State.Request);
        Assert.Equal("1.0.0", box.VersionAt(box.Target));
        Assert.Equal("0.9.0", box.VersionAt(box.Previous));
        Assert.Equal(["Cuebot", "Cuebot.failed-v1.1.0", "Cuebot.previous"], box.Siblings);
        Assert.Equal([NewStart, NewStart, OldStart], box.Started(3));
    }

    [Fact]
    public void Killed_while_waiting_for_Cuebot_then_resumed()
    {
        using var box = new Sandbox();
        using var self = Process.GetCurrentProcess();
        box.Stage("healthy", s => s with { WaitPid = Environment.ProcessId, WaitPidStart = UpdateProcess.StartTimeOf(self) });
        using (var helper = box.StartHost("apply"))
        {
            Assert.False(helper.WaitForExit(500));   // still waiting for Cuebot after half a second
            helper.Kill();
            helper.WaitForExit();
        }
        Assert.Equal(UpdatePhase.Staged, box.State.State);
        box.Store.Write(box.State with { WaitPid = 0 });
        Assert.Equal(ExitCode.Done, box.Run("resume"));
        Assert.Equal("1.1.0", box.VersionAt(box.Target));
    }

    [Theory]
    [InlineData("park")]
    [InlineData("away")]
    [InlineData("in")]
    public void A_rename_that_keeps_failing_is_undone(string step)
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        box.Version(box.Previous, "0.9.0", "healthy");
        var tries = 0;
        var code = box.Run("apply", Sandbox.Options with { At = at => { if (at == "try:" + step) { tries++; throw new IOException("locked"); } } });
        Assert.Equal(ExitCode.NotApplied, code);
        Assert.True(tries > 1);
        Assert.Equal(UpdatePhase.Failed, box.State.State);
        Assert.Equal("locked", box.State.Error);
        AssertIntact(box);
        Assert.Equal("0.9.0", box.VersionAt(box.Previous));
        Assert.Equal(["1.0.0 --kept a b"], box.Started(1));
    }

    [Fact]
    public void A_rename_that_fails_for_a_moment_is_retried()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        var tries = 0;
        Assert.Equal(ExitCode.Done, box.Run("apply", Sandbox.Options with { At = at => { if (at == "try:in" && ++tries < 3) throw new UnauthorizedAccessException("scanner"); } }));
        Assert.Equal(3, tries);
    }

    [Fact]
    public void An_undo_that_fails_too_is_finished_by_resume()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        var code = box.Run("apply", Sandbox.Options with { At = at => { if (at is "try:in" or "try:undo-away") throw new IOException("locked"); } });
        Assert.Equal(ExitCode.Incomplete, code);
        Assert.Equal("none", box.VersionAt(box.Target));
        Assert.Equal(ExitCode.NotApplied, box.Run("resume"));
        Assert.Equal("locked", box.State.Error);
        AssertIntact(box);
    }

    [Fact]
    public void A_rollback_that_cannot_rename_keeps_the_new_version_and_can_be_repeated()
    {
        using var box = new Sandbox();
        box.Stage("crash-silent");
        var log = new List<string>();
        var told = new List<string>();
        var options = Sandbox.Options with { Login = new RecordingLogin(log), Tell = told.Add };
        var code = box.Run("apply", options with { At = at => { if (at == "try:back-in") throw new IOException("locked"); } });
        Assert.Equal(ExitCode.Incomplete, code);
        Assert.Equal("register", log[^1]);   // the next login tries again
        Assert.Contains("(locked)", Assert.Single(told));
        Assert.Equal(ExitCode.Incomplete, box.Run("resume", options with { At = at => { if (at == "try:back-out") throw new IOException("still locked"); } }));
        Assert.Equal(("register", 2), (log[^1], told.Count));
        Assert.Equal(UpdatePhase.Starting, box.State.State);
        Assert.Equal("1.1.0", box.VersionAt(box.Target));
        Assert.Equal("1.0.0", box.VersionAt(box.Previous));
        Assert.Equal(ExitCode.RolledBack, box.Run("rollback", options));
        Assert.Equal(("1.0.0", "remove", 2), (box.VersionAt(box.Target), log[^1], told.Count));
    }

    [Fact]
    public void A_folder_Windows_has_locked_is_left_intact()
    {
        if (!OperatingSystem.IsWindows()) return;
        using var box = new Sandbox();
        box.Stage("healthy");
        using (new FileStream(Path.Combine(box.Target, "version.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(ExitCode.NotApplied, box.Run("apply"));
            Assert.Equal(UpdatePhase.Failed, box.State.State);
            AssertIntact(box);
        }
        // The staged version can still be applied once nothing holds the folder.
        box.Started(1);
        box.Store.Write(box.State with { State = UpdatePhase.Staged });
        Assert.Equal(ExitCode.Done, box.Run("apply", Sandbox.Options with { RenameRetry = TimeSpan.FromSeconds(10) }));
    }

    [Fact]
    public void A_folder_that_cannot_be_written_is_left_intact()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;
        using var box = new Sandbox();
        box.Stage("healthy");
        var apps = Path.GetDirectoryName(box.Target)!;
        File.SetUnixFileMode(apps, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            Assert.Equal(ExitCode.NotApplied, box.Run("apply"));
            AssertIntact(box);
        }
        finally
        {
            File.SetUnixFileMode(apps, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    [Fact]
    public void Cuebot_that_does_not_close_stops_the_update()
    {
        using var box = new Sandbox();
        using var self = Process.GetCurrentProcess();
        box.Stage("healthy", s => s with { WaitPid = Environment.ProcessId, WaitPidStart = UpdateProcess.StartTimeOf(self) });
        Assert.Equal(ExitCode.NotApplied, box.Run("apply", Sandbox.Options with { WaitForExit = TimeSpan.FromMilliseconds(300) }));
        Assert.Equal(UpdatePhase.Failed, box.State.State);
        AssertIntact(box);
    }

    [Fact]
    public void A_reused_process_number_is_not_waited_for()
    {
        using var box = new Sandbox();
        using var self = Process.GetCurrentProcess();
        box.Stage("healthy", s => s with { WaitPid = Environment.ProcessId, WaitPidStart = UpdateProcess.StartTimeOf(self) - 60_000 });
        Assert.Equal(ExitCode.Done, box.Run("apply"));
    }

    [Fact]
    public void A_second_helper_stays_out()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        using (UpdateLog.Open(UpdatePaths.LogFile(Path.Combine(box.Root, "data")), TimeSpan.Zero))
            Assert.Equal(ExitCode.Busy, box.Run("apply"));
        AssertIntact(box);
        Assert.Equal(UpdatePhase.Staged, box.State.State);
    }

    [Fact]
    public void A_staged_folder_without_the_program_is_not_applied()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        File.Delete(Path.Combine(box.Staged, Path.GetFileName(box.Program)));
        Assert.Equal(ExitCode.NotApplied, box.Run("apply"));
        AssertIntact(box);
    }

    [Fact]
    public void Paths_that_are_not_allowed_are_refused()
    {
        using var box = new Sandbox();
        box.Stage("healthy", s => s with { Staged = Path.Combine(box.Root, "elsewhere") });
        Assert.Equal(ExitCode.Refused, box.Run("apply"));
        Assert.Equal(UpdatePhase.Staged, box.State.State);
        Assert.Equal(["Cuebot", "Cuebot.new"], box.Siblings);
    }

    [Fact]
    public void Corrupt_state_is_refused_and_kept()
    {
        using var box = new Sandbox();
        box.Stage("healthy");
        File.WriteAllText(box.Store.Path, "{ \"schema\": 1, \"state\": ");
        Assert.Equal(ExitCode.Refused, box.Run("apply"));
        Assert.True(File.Exists(box.Store.CorruptPath));
        Assert.Equal(["Cuebot", "Cuebot.new"], box.Siblings);
        Assert.Equal(ExitCode.Refused, box.Run("resume"));   // none at all now
    }

    [Fact]
    public void AppImage_swap()
    {
        if (OperatingSystem.IsWindows()) return;
        using var box = new Sandbox(UpdateKind.AppImage);
        box.Stage("healthy");
        Assert.Equal(ExitCode.Done, box.Run("apply"));
        Assert.Equal("1.1.0", box.VersionAt(box.Target));
        Assert.Equal("1.0.0", box.VersionAt(box.Previous));
        Assert.True(File.GetUnixFileMode(box.Target).HasFlag(UnixFileMode.UserExecute));
        Assert.Equal([NewStart], box.Started(1));
        Assert.Equal(ExitCode.RolledBack, box.Run("rollback"));
        Assert.Equal("1.0.0", box.VersionAt(box.Target));
        Assert.Equal([NewStart, OldStart], box.Started(2));
    }

    [Fact]
    public void AppImage_that_crashes_is_rolled_back()
    {
        if (OperatingSystem.IsWindows()) return;
        using var box = new Sandbox(UpdateKind.AppImage);
        box.Stage("crash-silent");
        Assert.Equal(ExitCode.RolledBack, box.Run("apply"));
        Assert.Equal("1.0.0", box.VersionAt(box.Target));
        Assert.Equal("1.1.0", box.VersionAt(box.Failed));
    }

    [Fact]
    public void Mac_bundle_swap()
    {
        using var box = new Sandbox(UpdateKind.MacApp);
        box.Stage("healthy");
        Assert.Equal(ExitCode.Done, box.Run("apply", Sandbox.Options with { Bundles = new FakeVerifier(null) }));
        Assert.Equal(["Cuebot.app", "Cuebot.previous.app"], box.Siblings);
        Assert.Equal("1.1.0", box.VersionAt(box.Target));
    }

    [Fact]
    public void Mac_bundle_with_a_wrong_signature_is_not_applied()
    {
        using var box = new Sandbox(UpdateKind.MacApp);
        box.Stage("healthy");
        Assert.Equal(ExitCode.NotApplied, box.Run("apply", Sandbox.Options with { Bundles = new FakeVerifier("different team") }));
        Assert.Equal("different team", box.State.Error);
        AssertIntact(box);
    }

    [Fact]
    public void Real_codesign_refuses_an_unsigned_bundle()
    {
        if (!OperatingSystem.IsMacOS()) return;
        using var box = new Sandbox(UpdateKind.MacApp);
        box.Stage("healthy");
        Assert.Equal(ExitCode.NotApplied, box.Run("apply"));
        Assert.Contains("signature", box.State.Error);
        AssertIntact(box);
    }

    [Theory]
    [InlineData("Executable=/x\nIdentifier=io.github.cuebot.Cuebot\nTeamIdentifier=AB12CD34EF\n", "AB12CD34EF")]
    [InlineData("Signature=adhoc\nTeamIdentifier=not set\n", null)]
    [InlineData("Identifier=x\n", null)]
    public void Team_is_read_from_codesign(string output, string? team) => Assert.Equal(team, CodeSignVerifier.ParseTeam(output));

    [Fact]
    public void Translocated_bundle_is_refused() =>
        Assert.NotNull(new CodeSignVerifier().Check("/private/var/folders/x/AppTranslocation/y/d/Cuebot.app", "/private/var/folders/x/AppTranslocation/y/d/Cuebot.new.app"));

    [Fact]
    public void Arguments_of_an_earlier_update_are_dropped() =>
        Assert.Equal(["--data", "x"], RunningApp.KeptArgs(["--after-update", "1.0.0", "--data", "x", "--rolled-back-from", "1.1.0"]));

    [Fact]
    public void The_program_itself()
    {
        var exe = Path.Combine(AppContext.BaseDirectory, UpdatePaths.HelperFileName);
        Assert.Equal(0, Start(exe, "--version", out var version));
        Assert.Matches(@"^\d+\.\d+\.\d+", version);
        Assert.Equal(ExitCode.Usage, Start(exe, "install", out _));
        using var box = new Sandbox();
        box.Stage("healthy");
        File.Move(box.Store.Path, box.Store.Path + ".json");
        Assert.Equal(ExitCode.Refused, Start(exe, "apply", out _, box.Store.Path + ".json"));
    }

    private static int Start(string exe, string command, out string output, string? state = null)
    {
        var info = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true };
        info.ArgumentList.Add(command);
        if (state is not null) info.ArgumentList.Add(state);
        using var process = Process.Start(info)!;
        output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode;
    }

    private static void AssertIntact(Sandbox box)
    {
        Assert.Equal("1.0.0", box.VersionAt(box.Target));
        Assert.Equal("1.1.0", box.VersionAt(box.Staged));
        Assert.False(UpdatePaths.Exists(UpdatePaths.ParkedFor(box.State)));
        Assert.False(UpdatePaths.Exists(box.Failed));
    }

    private sealed class FakeVerifier(string? problem) : IBundleVerifier
    {
        public string? Check(string current, string staged) => problem;
    }
}
