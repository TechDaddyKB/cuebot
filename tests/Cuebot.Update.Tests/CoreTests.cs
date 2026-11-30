namespace Cuebot.Update.Tests;

public class CoreTests
{
    [Fact]
    public void State_round_trips_with_the_agreed_names_and_keeps_unknown_fields()
    {
        using var box = new Sandbox();
        box.Stage("healthy", s => s with { State = UpdatePhase.RolledBack, Kind = UpdateKind.AppImage, WaitPid = 7, WaitPidStart = 8, Error = "x" });
        var json = File.ReadAllText(box.Store.Path);
        foreach (var name in new[] { "schema", "state", "kind", "from", "to", "target", "staged", "previous", "failed", "launch", "file", "args", "waitPid", "waitPidStart", "starts", "backup", "error", "updatedAt" })
            Assert.Contains($"\"{name}\":", json);
        Assert.Contains("\"state\": \"rolledBack\"", json);
        Assert.Contains("\"kind\": \"appImage\"", json);

        File.WriteAllText(box.Store.Path, json.Replace("\"schema\": 1,", "\"schema\": 1, \"skipped\": [1, 2],"));
        box.Store.Write(box.State);
        Assert.Contains("\"skipped\":", File.ReadAllText(box.Store.Path));
        Assert.Equal(["update-state.json"], Directory.GetFiles(Path.GetDirectoryName(box.Store.Path)!).Select(Path.GetFileName));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"schema\":1,\"state\":\"nonsense\"}")]
    [InlineData("{\"schema\":1,\"state\":3}")]
    public void Corrupt_state_is_null_and_kept_aside(string content)
    {
        using var box = new Sandbox();
        File.WriteAllText(box.Store.Path, content);
        Assert.Null(box.Store.Read());
        Assert.False(box.Store.TryRead(out _));
        Assert.False(File.Exists(box.Store.Path));
        Assert.Equal(content, File.ReadAllText(box.Store.CorruptPath));
    }

    [Fact]
    public void Newer_schema_is_left_alone()
    {
        using var box = new Sandbox();
        File.WriteAllText(box.Store.Path, "{\"schema\":2,\"state\":\"something new\"}");
        Assert.Null(box.Store.Read());
        Assert.True(File.Exists(box.Store.Path));
    }

    [Fact]
    public void Missing_state_is_null()
    {
        using var box = new Sandbox();
        Assert.Null(box.Store.Read());
        Assert.Null(UpdateStateStore.ForData(Path.Combine(box.Root, "nowhere")).Read());
    }

    [Fact]
    public void Suggested_paths_pass_the_check()
    {
        foreach (var kind in Enum.GetValues<UpdateKind>())
        {
            using var box = new Sandbox(kind);
            Assert.Null(UpdatePaths.Check(Valid(box), box.Store.Path));
        }
        Assert.EndsWith("Cuebot.previous.app", UpdatePaths.PreviousFor("/Applications/Cuebot.app", UpdateKind.MacApp));
        Assert.EndsWith("Cuebot.failed-v1.2.0", UpdatePaths.FailedFor("/opt/Cuebot", UpdateKind.Folder, "1.2.0"));
    }

    [Fact]
    public void Unsafe_paths_are_refused()
    {
        using var box = new Sandbox();
        var apps = Path.GetDirectoryName(box.Target)!;
        var sep = Path.DirectorySeparatorChar;
        var bad = new Func<UpdateState, UpdateState>[]
        {
            s => s with { Staged = Path.Combine(box.Root, "Cuebot.new") },
            s => s with { Previous = Path.Combine(apps, "sub", "Cuebot.previous") },
            s => s with { Failed = Path.Combine(box.Target, "failed") },
            s => s with { Failed = s.Previous },
            // Plain siblings, but not the update's own: a changed state file must not get them renamed or deleted.
            s => s with { Staged = Path.Combine(apps, "Photos") },
            s => s with { Previous = Path.Combine(apps, "Photos") },
            s => s with { Failed = Path.Combine(apps, "Photos") },
            s => s with { Failed = s.Failed + "-1" },
            s => s with { Failed = s.Failed + "-100" },
            s => s with { Failed = UpdatePaths.FailedFor(s.Target, s.Kind, "9.9.9") },
            s => s with { Parked = Path.Combine(apps, "Photos") },
            s => s with { Parked = Path.Combine(box.Root, "Cuebot.previous.old") },
            s => s with { Failed = s.Previous + ".old" },
            s => s with { Staged = s.Target },
            s => s with { Staged = s.Target.ToUpperInvariant() },
            s => s with { Staged = $"{apps}{sep}x{sep}..{sep}Cuebot.new" },
            s => s with { Staged = s.Staged + sep },
            s => s with { Staged = "Cuebot.new" },
            s => s with { Staged = "" },
            s => s with { Staged = null! },
            s => s with { Target = Path.GetPathRoot(apps)! },
            s => s with { Launch = new UpdateLaunch { File = Path.Combine(apps, "other") } },
            s => s with { Launch = new UpdateLaunch { File = s.Target } },
            s => s with { Launch = null! },
            s => s with { To = "1.1.0/../x" },
            s => s with { From = "" },
            s => s with { From = "--x" },
        };
        for (var i = 0; i < bad.Length; i++)
            Assert.True(UpdatePaths.Check(bad[i](Valid(box)), box.Store.Path) is not null, $"case {i} was accepted");
        Assert.NotNull(UpdatePaths.Check(Valid(box), Path.Combine(box.Root, "other.json")));
    }

    [Fact]
    public void Data_folder_in_the_program_folder_is_refused()
    {
        using var box = new Sandbox();
        Assert.NotNull(UpdatePaths.Check(Valid(box), UpdatePaths.StateFile(Path.Combine(box.Target, "data"))));
        if (OperatingSystem.IsWindows()) return;   // Links need rights there.
        Directory.CreateDirectory(Path.Combine(box.Target, "data", "updates"));
        var link = Path.Combine(box.Root, "link");
        Directory.CreateSymbolicLink(link, Path.Combine(box.Target, "data"));
        Assert.NotNull(UpdatePaths.Check(Valid(box), UpdatePaths.StateFile(link)));
    }

    [Theory]
    [InlineData("target")]
    [InlineData("staged")]
    [InlineData("previous")]
    [InlineData("failed")]
    [InlineData("parked")]
    public void Links_are_refused(string which)
    {
        if (OperatingSystem.IsWindows()) return;   // Links need rights there.
        using var box = new Sandbox();
        var state = Valid(box);
        Directory.CreateDirectory(Path.Combine(box.Root, "real"));
        var path = which switch { "target" => box.Target, "staged" => box.Staged, "previous" => box.Previous, "failed" => state.Failed, _ => UpdatePaths.ParkedFor(state) };
        Directory.CreateSymbolicLink(path, Path.Combine(box.Root, which == "failed" ? "missing" : "real"));   // one leads nowhere
        Assert.NotNull(UpdatePaths.Check(state, box.Store.Path));
    }

    [Fact]
    public void Process_is_recognised_by_number_and_start()
    {
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        var start = UpdateProcess.StartTimeOf(self);
        Assert.True(start > 0);
        Assert.True(UpdateProcess.IsRunning(self.Id, start));
        Assert.True(UpdateProcess.IsRunning(self.Id, 0));
        Assert.False(UpdateProcess.IsRunning(self.Id, start - 10_000));
        Assert.False(UpdateProcess.IsRunning(0, 0));
    }

    private static UpdateState Valid(Sandbox box) => new()
    {
        Kind = box.Kind,
        From = "1.0.0",
        To = "1.1.0-rc.1",
        Target = box.Target,
        Staged = box.Staged,
        Previous = box.Previous,
        Failed = UpdatePaths.FailedFor(box.Target, box.Kind, "1.1.0-rc.1"),
        Launch = new UpdateLaunch { File = box.Program },
    };
}
