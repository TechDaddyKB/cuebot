using Cuebot.App.Updates;
using Cuebot.Update.Release;

namespace Cuebot.Update.EndToEnd.Tests;

/// <summary>
/// The app's real updater code (feed, checks, download, unpacking, hand-over, start counting, health) with the real published
/// helper, against small stand-ins for Cuebot's versions in a scratch folder. Nothing outside that folder is touched.
/// </summary>
public sealed class UpdateEndToEndTests(PublishedHelper helper) : IClassFixture<PublishedHelper>
{
    private Install New(bool appImage = false) => new(helper.File, appImage);

    [LinuxFact]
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

    [LinuxFact]
    public void Going_back_and_keeping_the_data()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        i.Update();
        i.Wait(UpdatePhase.Healthy);
        File.WriteAllText(Path.Combine(i.Data, "actions.json"), "changed since");
        Assert.Equal((0, ""), i.GoBack(restore: false));
        i.Wait(UpdatePhase.RolledBack);
        Assert.Equal("1.1.0 rolled back from 1.2.0, by request True, restored False", i.WaitStarted(4)[3]);
        Assert.Equal("changed since", i.Actions);
    }

    [LinuxFact]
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

    [LinuxFact]
    public void Crashing_before_it_can_count_is_rolled_back_too()
    {
        using var i = New();
        i.Release("1.2.0", "crash-at-once");
        i.Update();
        i.Wait(UpdatePhase.RolledBack);
        Assert.Equal(2, i.WaitStarted(4).Count(l => l.StartsWith("1.2.0 start", StringComparison.Ordinal)));
        Assert.Equal("1.1.0", i.VersionAt(i.Target));
    }

    [LinuxFact]
    public void Closing_the_new_version_normally_is_no_failure()
    {
        using var i = New();
        i.Release("1.2.0", "quit");
        i.Update();
        i.Wait(UpdatePhase.Healthy);
        Assert.Equal(["1.2.0 start --kept a b --after-update 1.1.0", "1.2.0 updated from 1.1.0"], i.Started);
        Assert.Equal("1.2.0", i.VersionAt(i.Target));
    }

    [LinuxFact]
    public void Closing_the_new_version_while_it_starts_is_no_failure_and_opens_nothing_again()
    {
        using var i = New();
        i.Release("1.2.0", "close");
        i.Update();
        i.Wait(UpdatePhase.Starting);
        Assert.Equal(["1.2.0 start --kept a b --after-update 1.1.0", "1.2.0 updated from 1.1.0"], i.Started);
        Assert.Equal((0, "1.2.0"), (i.State.Starts, i.VersionAt(i.Target)));
    }

    [LinuxFact]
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
        Assert.Equal(["Cuebot-1.1.0-linux-x64"], i.Siblings);
        Assert.Equal((0, ""), i.Update());
        i.Wait(UpdatePhase.Healthy);
    }

    [LinuxFact]
    public void Somebodys_file_in_the_program_folder_survives_the_update()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        File.WriteAllText(Path.Combine(i.Lib, "MyPlugin.dll"), "mine");
        Assert.Equal((0, ""), i.Update());
        i.Wait(UpdatePhase.Healthy);
        Assert.Equal("mine", File.ReadAllText(Path.Combine(i.Lib, "MyPlugin.dll")));
    }

    [LinuxFact]
    public void No_login_entry_is_left_after_an_update_or_a_rollback()
    {
        using var i = New();
        i.Release("1.2.0", "crash");
        i.Update();
        i.Wait(UpdatePhase.RolledBack);
        Assert.True(Directory.Exists(i.Autostart));   // it was written,
        Assert.Empty(Directory.GetFiles(i.Autostart));   // and is gone
    }

    [LinuxTheory]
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
        // The hand-over is real but its helper is stopped by the streamer's Cuebot "still running": the state stays staged.
        var helper = Path.Combine(i.Lib, "cuebot-update");
        var real = File.ReadAllBytes(helper);
        File.Delete(helper);
        File.WriteAllText(helper, "#!/bin/sh\nexit 0\n");
        File.SetUnixFileMode(helper, (UnixFileMode)0b111_101_101);
        Assert.Equal((0, ""), i.Update());
        File.Delete(helper);
        File.WriteAllBytes(helper, real);
        File.SetUnixFileMode(helper, (UnixFileMode)0b111_101_101);
        Assert.Equal(UpdatePhase.Staged, i.State.State);
    }

    [LinuxTheory]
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
            _ => UpdateFeed.AssetUri(SemVersion.Parse("1.2.0"), "Cuebot-1.2.0-linux-x64.tar.gz").AbsoluteUri,
        };
        var content = i.Files[Install.Local(url)] = (byte[])i.Files[Install.Local(url)].Clone();
        content[content.Length / 2] = (byte)(content[content.Length / 2] == (byte)'A' ? 'B' : 'A');
        var (code, output) = i.Update();
        Assert.Equal(1, code);
        Assert.StartsWith("UpdateTrustException", output);
        Assert.False(File.Exists(i.Store.Path));
        Assert.Equal("", i.HelperLog);
        Assert.Equal(["Cuebot-1.1.0-linux-x64"], i.Siblings);
        Assert.Empty(i.PinnedBackups);
    }

    [LinuxFact]
    public void Going_live_after_the_backup_never_reaches_the_helper()
    {
        using var i = New();
        i.Release("1.2.0", "healthy");
        Assert.Equal((1, "live"), i.Update("live"));
        Assert.False(File.Exists(i.Store.Path));
        Assert.Equal("", i.HelperLog);
    }

    [LinuxTheory]
    [InlineData("healthy")]
    [InlineData("crash")]
    public void An_AppImage_is_replaced_or_put_back(string behaviour)
    {
        using var i = New(appImage: true);
        i.Release("1.2.0", behaviour);
        Assert.Equal((0, ""), i.Update());
        i.Wait(behaviour == "healthy" ? UpdatePhase.Healthy : UpdatePhase.RolledBack);
        i.WaitStarted(behaviour == "healthy" ? 2 : 6);
        Assert.Equal(behaviour == "healthy" ? "1.2.0" : "1.1.0", i.VersionAt(i.Target));
        if (behaviour == "crash") WaitFor(() => i.Actions == "mine");
        Assert.DoesNotContain(i.Started, l => l.Contains("already running"));
    }

    private static void WaitFor(Func<bool> condition)
    {
        for (var n = 0; n < 200 && !condition(); n++) Thread.Sleep(50);
        Assert.True(condition());
    }
}

public sealed class LinuxTheoryAttribute : TheoryAttribute
{
    public LinuxTheoryAttribute()
    {
        if (!OperatingSystem.IsLinux()) Skip = "Linux only";
    }
}
