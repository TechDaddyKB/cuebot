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
            Thread.Sleep(500);
            Assert.False(helper.HasExited);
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
        var code = box.Run("apply", Sandbox.Options with { At = at => { if (at == "try:back-in") throw new IOException("locked"); } });
        Assert.Equal(ExitCode.Incomplete, code);
        Assert.Equal(UpdatePhase.Starting, box.State.State);
        Assert.Equal("1.1.0", box.VersionAt(box.Target));
        Assert.Equal("1.0.0", box.VersionAt(box.Previous));
        Assert.Equal(ExitCode.RolledBack, box.Run("rollback"));
        Assert.Equal("1.0.0", box.VersionAt(box.Target));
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
