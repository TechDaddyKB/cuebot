using Cuebot.App.Updates;
using Cuebot.Update.Release;

namespace Cuebot.Update.EndToEnd.Tests;

/// <summary>
/// The app's real updater code (feed, checks, download, unpacking, hand-over, start counting, health) with the real published
/// helper, against small stand-ins for Cuebot's versions in a scratch folder. Nothing outside that folder is touched.
/// </summary>
public sealed class UpdateEndToEndTests(PublishedHelper helper) : IClassFixture<PublishedHelper>
{
    private Install New(Shape shape = Shape.Folder) => new(helper.File, shape);

    [Fact]
    public void A_healthy_update_then_going_back_with_the_data()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        Assert.Equal((0, ""), i.Update());
        i.Wait(UpdatePhase.Healthy);
        Assert.Equal(("1.2.0", "1.1.0", "none"), (i.VersionAt(i.Target), i.VersionAt(i.Previous), i.VersionAt(i.Staged)));
        // Kept arguments, the helper's own one added once, the update's old one gone.
        Assert.Equal(["1.2.0 start --kept a b --after-update 1.1.0", "1.2.0 updated from 1.1.0"], i.Started);
        Assert.Equal(0, i.State.Starts);
        i.WaitClosed();   // it clears up after it said it is healthy
        Assert.Single(i.PinnedBackups);
        Assert.False(Directory.Exists(Path.Combine(i.Data, "updates", "staging")));
        Assert.Contains("Finished with code 0", i.HelperLog);

        File.WriteAllText(Path.Combine(i.Data, "actions.json"), "changed since");
        Assert.Equal((0, ""), i.GoBack(restore: true));
        i.Wait(UpdatePhase.RolledBack);
        Assert.Equal(["1.1.0 start --kept a b --rolled-back-from 1.2.0", "1.1.0 rolled back from 1.2.0, by request True, restored True"], i.WaitStarted(4)[2..]);
        Assert.Equal(("1.1.0", "1.2.0"), (i.VersionAt(i.Target), i.VersionAt(i.Failed)));
        WaitFor(() => i.Actions == "mine");
        Assert.Null(i.State.Request);
        Assert.Equal("1.2.0", new UpdaterMemoryStore(i.Data).Value.SkippedVersion);
    }

    [Fact]
    public void Going_back_and_keeping_the_data()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        Assert.Equal((0, ""), i.Update());
        i.Wait(UpdatePhase.Healthy);
        File.WriteAllText(Path.Combine(i.Data, "actions.json"), "changed since");
        Assert.Equal((0, ""), i.GoBack(restore: false));
        i.Wait(UpdatePhase.RolledBack);
        Assert.Equal("1.1.0 rolled back from 1.2.0, by request True, restored False", i.WaitStarted(4)[3]);
        Assert.Equal("changed since", i.Actions);
    }

    [Fact]
    public void Two_crashes_bring_the_old_version_and_its_data_back()
    {
        using var i = New();
        i.Release("1.2.0", "crash");
        Assert.Equal((0, ""), i.Update());
        i.Wait(UpdatePhase.RolledBack);
        var started = i.WaitStarted(6);
        Assert.Equal(["1.2.0 start --kept a b --after-update 1.1.0", "1.2.0 updated from 1.1.0", "1.2.0 start --kept a b --after-update 1.1.0", "1.2.0 updated from 1.1.0",
            "1.1.0 start --kept a b --rolled-back-from 1.2.0", "1.1.0 rolled back from 1.2.0, by request False, restored True"], started);
        Assert.Equal(("1.1.0", "1.2.0", "none"), (i.VersionAt(i.Target), i.VersionAt(i.Failed), i.VersionAt(i.Previous)));
        WaitFor(() => i.Actions == "mine");   // the crashing version had ruined it
        Assert.Null(i.State.Request);
        // The next start is an ordinary one.
        i.WaitClosed();
        Assert.Equal(0, i.Open(i.Target));
        Assert.Equal("1.1.0 start", i.Started[^1]);
        Assert.Equal("mine", i.Actions);
    }

    [Fact]
    public void Crashing_before_it_can_count_is_rolled_back_too()
    {
        using var i = New();
        i.Release("1.2.0", "crash-at-once");
        Assert.Equal((0, ""), i.Update());
        i.Wait(UpdatePhase.RolledBack);
        Assert.Equal(2, i.WaitStarted(4).Count(l => l.StartsWith("1.2.0 start", StringComparison.Ordinal)));
        Assert.Equal("1.1.0", i.VersionAt(i.Target));
    }

    [Fact]
    public void Closing_the_new_version_normally_is_no_failure()
    {
        using var i = New();
        i.Release("1.2.0", "quit");
        Assert.Equal((0, ""), i.Update());
        i.Wait(UpdatePhase.Healthy);
        Assert.Equal(["1.2.0 start --kept a b --after-update 1.1.0", "1.2.0 updated from 1.1.0"], i.Started);
        Assert.Equal("1.2.0", i.VersionAt(i.Target));
    }

    [Fact]
    public void Closing_the_new_version_while_it_starts_is_no_failure_and_opens_nothing_again()
    {
        using var i = New();
        i.Release("1.2.0", "close");
        Assert.Equal((0, ""), i.Update());
        i.Wait(UpdatePhase.Starting);
        Assert.Equal(["1.2.0 start --kept a b --after-update 1.1.0", "1.2.0 updated from 1.1.0"], i.Started);
        Assert.Equal((0, "1.2.0"), (i.State.Starts, i.VersionAt(i.Target)));
    }

    [Fact]
    public void Another_Cuebot_in_the_same_folder_with_other_data_stops_the_update()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        using (ProgramLock.Shared(i.Target))
        {
            var (code, output) = i.Update();
            Assert.Equal(1, code);
            Assert.Contains("Another Cuebot runs from the same program folder", output);
        }
        Assert.Equal([Path.GetFileName(i.Target)], i.Siblings);
        Assert.Equal((0, ""), i.Update());
        i.Wait(UpdatePhase.Healthy);
    }

    [Fact]
    public void Somebodys_file_in_the_program_folder_survives_the_update()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        File.WriteAllText(Path.Combine(i.Lib, "MyPlugin.dll"), "mine");
        Assert.Equal((0, ""), i.Update());
        i.Wait(UpdatePhase.Healthy);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(i.Lib, "MyPlugin.dll")));
    }

    [Fact]
    public void No_login_entry_is_left_after_an_update_or_a_rollback()
    {
        using var i = New();
        i.Release("1.2.0", "crash");
        Assert.Equal((0, ""), i.Update());
        i.Wait(UpdatePhase.RolledBack);
        if (OperatingSystem.IsWindows())
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunOnce);
            Assert.DoesNotContain(LoginResumeName(i), key?.GetValueNames() ?? []);
            return;
        }
        Assert.True(Directory.Exists(i.Autostart));   // it was written,
        Assert.Empty(Directory.GetFiles(i.Autostart));   // and is gone
    }

    [Theory]
    [InlineData("before:away", false)]   // nothing moved yet: the old version is opened where it always was
    [InlineData("after:away", true)]     // no program folder: opened from the previous one
    [InlineData("before:in", true)]
    [InlineData("after:in", false)]      // the new version is in place, the journal does not know
    public void A_swap_that_was_killed_is_finished_when_Cuebot_is_opened(string point, bool fromPrevious)
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        Prepare(i);
        Assert.NotEqual(0, i.KilledHelper(point));
        Assert.Equal(UpdatePhase.Swapping, i.State.State);
        Assert.Equal(0, i.Open(fromPrevious ? i.Previous : i.Target));
        i.Wait(UpdatePhase.Healthy);
        Assert.Equal("handed over", i.Started[1].Split(' ', 2)[1]);
        Assert.Equal(("1.2.0", "1.1.0", "none"), (i.VersionAt(i.Target), i.VersionAt(i.Previous), i.VersionAt(i.Staged)));
        Assert.Contains("resume", i.HelperLog);
    }

    /// <summary>Stages everything for real, with a helper that does not start its work: the test's own does.</summary>
    private static void Prepare(Install i)
    {
        var helper = Path.Combine(i.Lib, UpdatePaths.HelperFileName);
        i.Extra["E2E_HELPER"] = "none";
        Assert.Equal((0, ""), i.Update());
        i.Extra.Clear();
        Assert.True(File.Exists(helper));
        Assert.Equal(UpdatePhase.Staged, i.State.State);
    }

    [Theory]
    [InlineData("index")]
    [InlineData("manifest")]
    [InlineData("package")]
    [InlineData("signature")]
    public void Anything_tampered_with_never_reaches_the_helper(string what)
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        var url = what switch
        {
            "index" => UpdateFeed.BaseUrl + "stable.json",
            "signature" => UpdateFeed.BaseUrl + "stable.json.sig",
            "manifest" => $"{UpdateFeed.BaseUrl}v1.2.0/{ReleaseManifest.FileName}",
            _ => UpdateFeed.AssetUri(SemVersion.Parse("1.2.0"), OperatingSystem.IsWindows() ? "Cuebot-win-x64.zip" : "Cuebot-1.2.0-linux-x64.tar.gz").AbsoluteUri,
        };
        var content = i.Files[Install.Local(url)] = (byte[])i.Files[Install.Local(url)].Clone();
        content[content.Length / 2] = (byte)(content[content.Length / 2] == (byte)'A' ? 'B' : 'A');
        var (code, output) = i.Update();
        Assert.Equal(1, code);
        Assert.StartsWith("UpdateTrustException", output);
        Assert.False(File.Exists(i.Store.Path));
        Assert.Equal("", i.HelperLog);
        Assert.Equal([Path.GetFileName(i.Target)], i.Siblings);
        Assert.Empty(i.PinnedBackups);
    }

    [Fact]
    public void Going_live_after_the_backup_never_reaches_the_helper()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        Assert.Equal((1, "live"), i.Update("live"));
        Assert.False(File.Exists(i.Store.Path));
        Assert.Equal("", i.HelperLog);
    }

    /// <summary>
    /// It works while Cuebot is closed. A system without an OpenSSL that .NET knows would end it there, with no Cuebot running.
    /// </summary>
    [LinuxFact]
    public void The_helper_works_without_OpenSSL()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        // The system's loader writes down what every program loads, one file per process.
        i.Extra["LD_DEBUG"] = "files";
        i.Extra["LD_DEBUG_OUTPUT"] = Path.Combine(i.Root, "loaded");
        Assert.Equal((0, ""), i.Update());
        i.Wait(UpdatePhase.Healthy);
        i.WaitClosed();
        var helpers = Directory.GetFiles(i.Root, "loaded.*").Select(File.ReadAllText)
            .Where(t => t.Split('\n').Any(l => l.Contains("initialize program:", StringComparison.Ordinal) && l.Contains("cuebot-update", StringComparison.Ordinal))).ToArray();
        Assert.NotEmpty(helpers);
        Assert.All(helpers, t => Assert.DoesNotContain("libssl", t));
    }

    [LinuxTheory]
    [InlineData("healthy")]
    [InlineData("crash")]
    public void An_AppImage_is_replaced_or_put_back(string behaviour)
    {
        using var i = New(Shape.AppImage);
        i.Release("1.2.0", behaviour);
        Assert.Equal((0, ""), i.Update());
        i.Wait(behaviour == "healthy" ? UpdatePhase.Healthy : UpdatePhase.RolledBack);
        i.WaitStarted(behaviour == "healthy" ? 2 : 6);
        Assert.Equal(behaviour == "healthy" ? "1.2.0" : "1.1.0", i.VersionAt(i.Target));
        if (behaviour == "crash") WaitFor(() => i.Actions == "mine");
        Assert.DoesNotContain(i.Started, l => l.Contains("already running"));
    }

    private const string RunOnce = @"Software\Microsoft\Windows\CurrentVersion\RunOnce";

    /// <summary>As LoginResume.NameFor makes it: FNV-1a of the state file's path.</summary>
    private static string LoginResumeName(Install i) =>
        $"cuebot-update-resume-{System.Text.Encoding.UTF8.GetBytes(i.Store.Path).Aggregate(14695981039346656037UL, (hash, b) => unchecked((hash ^ b) * 1099511628211UL)):x16}";

    /// <summary>The power goes between the two renames; the next login runs what was registered, once.</summary>
    [LoginFact]
    public void The_next_login_finishes_a_swap_that_was_cut_off()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        Prepare(i);
        try
        {
            Assert.NotEqual(0, i.KilledHelper("after:away", login: true));
            Assert.Equal("none", i.VersionAt(i.Target));
            var (program, args) = TakeLoginEntry(i);
            // The helper that was killed is the test's own build of it, which needs files beside it: the published one instead.
            File.Delete(program);
            File.Copy(helper.File, program);
            i.Run(program, args);
            i.Wait(UpdatePhase.Healthy);
            Assert.Equal(("1.2.0", "1.1.0"), (i.VersionAt(i.Target), i.VersionAt(i.Previous)));
            Assert.False(HasLoginEntry(i));
        }
        finally
        {
            if (OperatingSystem.IsWindows())
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunOnce, writable: true);
                key?.DeleteValue(LoginResumeName(i), throwOnMissingValue: false);
            }
        }
    }

    private static bool HasLoginEntry(Install i)
    {
        if (!OperatingSystem.IsWindows()) return Directory.Exists(i.Autostart) && Directory.GetFiles(i.Autostart).Length > 0;
        using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunOnce);
        return key?.GetValue(LoginResumeName(i)) is not null;
    }

    /// <summary>What the system would run at login. Windows takes the RunOnce value away first; the others leave the file.</summary>
    private static (string Program, string[] Args) TakeLoginEntry(Install i)
    {
        if (OperatingSystem.IsWindows())
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunOnce, writable: true)!;
            var command = Assert.IsType<string>(key.GetValue(LoginResumeName(i)));
            key.DeleteValue(LoginResumeName(i));
            var parts = command.Split('"', StringSplitOptions.RemoveEmptyEntries);   // "helper" resume "state"
            Assert.Equal(" resume ", parts[1]);
            return (parts[0], ["resume", parts[2]]);
        }
        var file = Assert.Single(Directory.GetFiles(i.Autostart));
        if (OperatingSystem.IsMacOS())
        {
            Assert.Equal(0, i.Run("/usr/bin/plutil", ["-lint", file]).Code);
            var values = System.Xml.Linq.XDocument.Parse(File.ReadAllText(file)).Descendants("array").Single().Elements("string").Select(e => e.Value).ToArray();
            return (values[0], values[1..]);
        }
        var exec = File.ReadAllLines(file).Single(l => l.StartsWith("Exec=", StringComparison.Ordinal))["Exec=".Length..].Split('"', StringSplitOptions.RemoveEmptyEntries);
        return (exec[0], [exec[1].Trim(), exec[2]]);
    }

    [WindowsFact]
    public void A_file_another_program_holds_open_stops_the_swap_and_loses_nothing()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        using (new FileStream(Path.Combine(i.Target, "version.txt"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal((0, ""), i.Update());
            i.Wait(UpdatePhase.Failed);   // after its retries
        }
        Assert.Equal(("1.1.0", "none"), (i.VersionAt(i.Target), i.VersionAt(i.Previous)));
        Assert.StartsWith("1.1.0 start", i.WaitStarted(1)[0]);   // the old one is open again
        i.WaitClosed();
        Assert.Equal((0, ""), i.Update());   // and it works once the file is free
        i.Wait(UpdatePhase.Healthy);
    }

    [WindowsFact]
    public void A_file_held_open_for_a_moment_is_waited_for()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        var held = new FileStream(Path.Combine(i.Target, "version.txt"), FileMode.Open, FileAccess.Read, FileShare.Read);
        Assert.Equal((0, ""), i.Update());
        Thread.Sleep(TimeSpan.FromSeconds(4));   // a virus scanner, an Explorer window
        held.Dispose();
        i.Wait(UpdatePhase.Healthy);
        Assert.Equal("1.2.0", i.VersionAt(i.Target));
    }

    /// <summary>
    /// No system keeps the folder of a running program from being renamed, not even Windows: the helper has to look. Here it
    /// is a copy of the helper that waits for a process that does not end, on a state of its own.
    /// </summary>
    [Fact]
    public void A_program_that_still_runs_from_the_folder_stops_the_swap()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        var name = "createdump" + Path.GetExtension(helper.File);
        File.Copy(helper.File, Path.Combine(i.Lib, name));
        File.AppendAllLines(Path.Combine(i.Lib, ProgramFiles.ListName), [name]);
        using var other = New();
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        other.Store.Write(new UpdateState
        {
            State = UpdatePhase.Healthy, Kind = UpdateKind.Folder, From = "1.0.0", To = "1.1.0", Target = other.Target, Staged = other.Staged, Previous = other.Previous,
            Failed = UpdatePaths.FailedFor(other.Target, UpdateKind.Folder, "1.1.0"), Launch = new UpdateLaunch { File = Path.Combine(other.Lib, "Cuebot" + Path.GetExtension(helper.File)) },
            WaitPid = self.Id, WaitPidStart = UpdateProcess.StartTimeOf(self),
        });
        var start = new System.Diagnostics.ProcessStartInfo(Path.Combine(i.Lib, name)) { CreateNoWindow = true, WorkingDirectory = i.Root };
        start.ArgumentList.Add("rollback");
        start.ArgumentList.Add(other.Store.Path);
        using var process = System.Diagnostics.Process.Start(start)!;
        try
        {
            WaitFor(() => RunningPrograms.In(i.Target).Any(p => p.Pid == process.Id));
            Assert.Equal((0, ""), i.Update());
            i.Wait(UpdatePhase.Failed);
            Assert.False(process.HasExited);
            // The old version says it once and takes it out of the state.
            Assert.Contains($"(process {process.Id}) still runs from Cuebot's program folder", i.WaitStarted(2)[1]);
            Assert.Equal(("1.1.0", "none"), (i.VersionAt(i.Target), i.VersionAt(i.Previous)));
            Assert.StartsWith("1.1.0 start", i.WaitStarted(1)[0]);   // the old one is open again
        }
        finally
        {
            process.Kill();
            process.WaitForExit();
        }
        i.WaitClosed();
        Assert.Equal((0, ""), i.Update());   // and it works once that program is closed
        i.Wait(UpdatePhase.Healthy);
    }

    [Fact]
    public void A_folder_that_cannot_be_written_gets_the_download_and_is_left_alone()
    {
        if (!OperatingSystem.IsWindows() && Environment.UserName == "root") return;
        using var i = New();
        i.Release("1.2.0", "healthy");
        if (OperatingSystem.IsWindows()) Assert.Equal(0, i.Run("icacls", [i.Apps, "/deny", $"{Environment.UserName}:(WD,AD)"]).Code);
        else File.SetUnixFileMode(i.Apps, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try
        {
            var (code, output) = i.Update();
            Assert.Equal(1, code);
            Assert.StartsWith("manual: ", output);
            Assert.Contains("may not change", output);
            Assert.Contains("folder of your own", output);
        }
        finally
        {
            if (OperatingSystem.IsWindows()) i.Run("icacls", [i.Apps, "/remove:d", Environment.UserName]);
            else File.SetUnixFileMode(i.Apps, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
        Assert.Equal([Path.GetFileName(i.Target)], i.Siblings);
        Assert.Single(Directory.GetFiles(Path.Combine(i.Data, "updates", "staging", "v1.2.0")));   // downloaded and checked
        Assert.False(File.Exists(i.Store.Path));
    }

    [MacFact]
    public void A_bundle_without_a_developer_team_is_refused_by_the_app()
    {
        using var i = New(Shape.MacApp);
        i.Release("1.2.0", "healthy");
        i.Extra["E2E_REAL_PUBLISHER"] = "1";
        var (code, output) = i.Update();
        Assert.Equal(1, code);
        Assert.Contains("not signed by a developer team", output);
        Assert.Equal(["Cuebot.app"], i.Siblings);
    }

    [MacFact]
    public void And_by_the_helper_also_when_the_app_let_it_through()
    {
        using var i = New(Shape.MacApp);
        i.Release("1.2.0", "healthy");
        Assert.Equal((0, ""), i.Update());   // the disk image was opened, the bundle copied and staged for real
        i.Wait(UpdatePhase.Failed);
        Assert.Contains("not signed by a developer team", i.WaitStarted(2)[1]);
        Assert.Equal(("1.1.0", "none"), (i.VersionAt(i.Target), i.VersionAt(i.Previous)));
        Assert.StartsWith("1.1.0 start", i.Started[0]);
    }

    [MacTheory]
    [InlineData("healthy")]
    [InlineData("crash")]
    public void A_bundle_is_replaced_or_put_back(string behaviour)
    {
        using var i = New(Shape.MacApp);
        i.Release("1.2.0", behaviour);
        i.Extra["E2E_HELPER"] = "any-bundle";
        Assert.Equal((0, ""), i.Update());
        i.Wait(behaviour == "healthy" ? UpdatePhase.Healthy : UpdatePhase.RolledBack);
        i.WaitStarted(behaviour == "healthy" ? 2 : 6);
        Assert.Equal(behaviour == "healthy" ? ("1.2.0", "1.1.0") : ("1.1.0", "none"), (i.VersionAt(i.Target), i.VersionAt(i.Previous)));
        if (behaviour == "crash")
        {
            WaitFor(() => i.Actions == "mine");
            return;
        }
        Assert.Equal((0, ""), i.GoBack(restore: true));
        i.Wait(UpdatePhase.RolledBack);
        Assert.Equal("1.1.0", i.VersionAt(i.Target));
    }

    /// <summary>The disk image, or the read-only place macOS runs a new download from: Cuebot opens there, it only does not update.</summary>
    [MacFact]
    public void A_Cuebot_on_a_read_only_disk_opens()
    {
        using var i = New(Shape.MacApp);
        var image = Path.Combine(i.Root, "Cuebot.dmg");
        File.WriteAllBytes(image, i.Package("1.1.0", "quit"));
        var mount = Directory.CreateDirectory(Path.Combine(i.Root, "Image")).FullName;
        Assert.Equal(0, i.Run("/usr/bin/hdiutil", ["attach", "-readonly", "-nobrowse", "-noautoopen", "-mountpoint", mount, image]).Code);
        try
        {
            Assert.True(ProgramShare.TryTake(Path.Combine(mount, "Cuebot.app"), TimeSpan.Zero, out var share));
            Assert.Null(share);
            Assert.Equal(0, i.Open(Path.Combine(mount, "Cuebot.app")));
        }
        finally
        {
            i.Run("/usr/bin/hdiutil", ["detach", "-force", mount]);
        }
        Assert.Equal(["1.1.0 start"], i.Started);
    }

    /// <summary>An app from the web keeps its mark; its helper's copy must not be a downloaded program on its own.</summary>
    [MacFact]
    public void The_copy_of_the_helper_has_no_quarantine_mark()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        Assert.Equal(0, i.Run("/usr/bin/xattr", ["-w", "com.apple.quarantine", "0083;65000000;Safari;", Path.Combine(i.Lib, UpdatePaths.HelperFileName)]).Code);
        Assert.Equal((0, ""), i.Update());
        i.Wait(UpdatePhase.Healthy);
        var copy = Path.Combine(new UpdaterMemoryStore(i.Data).Value.HelperFolder!, UpdatePaths.HelperFileName);
        Assert.True(File.Exists(copy));
        Assert.NotEqual(0, i.Run("/usr/bin/xattr", ["-p", "com.apple.quarantine", copy]).Code);
    }

    private static void WaitFor(Func<bool> condition)
    {
        for (var n = 0; n < 600 && !condition(); n++) Thread.Sleep(50);
        Assert.True(condition());
    }
}
