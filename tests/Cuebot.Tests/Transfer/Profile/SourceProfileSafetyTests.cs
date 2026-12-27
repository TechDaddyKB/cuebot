using System.IO.Compression;
using System.Text;
using System.Text.Json.Nodes;
using Cuebot.Core;
using Cuebot.Core.Transfer.Profile;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile;

public sealed class SourceProfileSafetyTests : IDisposable
{
    private readonly SourceFixture _f = new();

    public void Dispose() => _f.Dispose();

    private async Task<SourceProfileException> FailsAsync(SourceProfileFailure failure, string path, SourceProfileLimits? limits = null, SourceProfileReader? reader = null)
    {
        var ex = await Assert.ThrowsAsync<SourceProfileException>(() => (reader ?? _f.Reader(limits)).ReadAsync(path));
        Assert.Equal(failure, ex.Failure);
        Assert.Null(ex.InnerException);
        Assert.DoesNotContain(_f.Folder, ex.ToString(), StringComparison.Ordinal);
        _f.AssertNothingLeft();
        return ex;
    }

    [Theory]
    [InlineData("../evil.txt")]
    [InlineData("..\\evil.txt")]
    [InlineData("/etc/evil")]
    [InlineData("C:evil")]
    [InlineData("sub/file.txt")]
    [InlineData("a\u0001b")]
    [InlineData("evil.")]
    public async Task Refuses_archives_with_paths(string name)
    {
        _f.Write();
        await FailsAsync(SourceProfileFailure.Unsafe, _f.Backup(z => z.CreateEntry(name)));
    }

    [Fact]
    public async Task Refuses_repeated_names_and_links()
    {
        _f.Write();
        await FailsAsync(SourceProfileFailure.Unsafe, _f.Backup(z => z.CreateEntry(Path.GetFileName(_f.DatabasePath).ToUpperInvariant())));
        await FailsAsync(SourceProfileFailure.Unsafe, _f.Backup(z => z.CreateEntry("link").ExternalAttributes = unchecked((int)0xA1FF0000)));
    }

    [Fact]
    public async Task Refuses_too_many_entries_and_too_large_files()
    {
        _f.Write();
        var many = _f.Backup(z => { for (var i = 0; i < 70; i++) z.CreateEntry("f" + i); });
        await FailsAsync(SourceProfileFailure.TooLarge, many);
        var normal = _f.Backup();
        await FailsAsync(SourceProfileFailure.TooLarge, normal, new() { SettingsBytes = 100 });
        await FailsAsync(SourceProfileFailure.TooLarge, normal, new() { DatabaseBytes = 5000 });
        await FailsAsync(SourceProfileFailure.TooLarge, normal, new() { TotalBytes = 5000 });
        await FailsAsync(SourceProfileFailure.TooLarge, _f.SettingsPath, new() { DatabaseBytes = 5000 });
    }

    [Fact]
    public async Task Refuses_a_file_that_unpacks_to_far_more_than_it_is()
    {
        _f.Json["Name"] = new string('a', 400_000);
        _f.Write();
        await FailsAsync(SourceProfileFailure.TooLarge, _f.Backup(), new() { RatioFromBytes = 100_000 });
    }

    [Fact]
    public async Task Ignores_harmless_extra_files()
    {
        _f.Write();
        using var p = await _f.Reader().ReadAsync(_f.Backup(z => z.CreateEntry("readme.txt")));
        Assert.Equal(8, p.Info.SettingsVersion);
    }

    [Fact]
    public async Task Says_what_is_wrong_with_other_and_damaged_files()
    {
        _f.Write();
        var file = Path.Combine(_f.Folder, "x.dat");
        await FailsAsync(SourceProfileFailure.NotFound, file);
        File.WriteAllText(file, "hello");
        await FailsAsync(SourceProfileFailure.NotAProfile, file);
        File.WriteAllText(file, "{\"meta\":{},\"data\":{}}");
        await FailsAsync(SourceProfileFailure.NotAProfile, file);
        await FailsAsync(SourceProfileFailure.NotAProfile, _f.Backup(z => z.CreateEntry("photo.png"), files: false));
        Assert.Contains("package", (await FailsAsync(SourceProfileFailure.NotAProfile, _f.Backup(z => z.CreateEntry("manifest.json"), files: false))).Message, StringComparison.Ordinal);
        await FailsAsync(SourceProfileFailure.Incomplete, _f.Backup(z => z.CreateEntryFromFile(_f.SettingsPath, ProfileId + ".miu3"), files: false));

        var bytes = File.ReadAllBytes(_f.Backup());
        File.WriteAllBytes(file, bytes[..(bytes.Length / 2)]);
        await FailsAsync(SourceProfileFailure.Damaged, file);
        bytes[120] ^= 0x55;
        bytes[121] ^= 0x55;
        File.WriteAllBytes(file, bytes);
        await FailsAsync(SourceProfileFailure.Damaged, file);
    }

    [Fact]
    public async Task Says_when_settings_or_database_are_damaged()
    {
        _f.AddViewer("1", "anna");
        _f.Write();
        var database = File.ReadAllBytes(_f.DatabasePath);
        File.WriteAllBytes(_f.DatabasePath, database[..5000]);
        await FailsAsync(SourceProfileFailure.Damaged, _f.SettingsPath);
        File.WriteAllText(_f.DatabasePath, "not a database, but long enough to look at");
        await FailsAsync(SourceProfileFailure.Damaged, _f.SettingsPath);
        File.WriteAllBytes(_f.DatabasePath, database);
        File.WriteAllText(_f.SettingsPath, File.ReadAllText(_f.SettingsPath)[..^5]);
        await FailsAsync(SourceProfileFailure.Damaged, _f.SettingsPath);
    }

    [Theory]
    [InlineData(6, SourceProfileFailure.TooOld)]
    [InlineData(9, SourceProfileFailure.TooNew)]
    [InlineData(0, SourceProfileFailure.Damaged)]
    public async Task Refuses_versions_it_cannot_read_faithfully(int version, SourceProfileFailure failure)
    {
        _f.Json["Version"] = version;
        _f.Write();
        await FailsAsync(failure, _f.SettingsPath);
    }

    [Theory]
    [InlineData(7)]
    [InlineData(8)]
    public async Task Reads_the_versions_it_knows(int version)
    {
        _f.Json["Version"] = version;
        using var p = await _f.ReadAsync();
        Assert.Equal(version, p.Info.SettingsVersion);
    }

    [Fact]
    public async Task Asks_which_profile_when_there_are_several()
    {
        _f.Write();
        File.Copy(_f.SettingsPath, Path.Combine(_f.Folder, "second.miu3"));
        await FailsAsync(SourceProfileFailure.SeveralProfiles, _f.Folder);
        Assert.Equal(2, _f.Reader().Find(_f.Folder).Count);
        await FailsAsync(SourceProfileFailure.Incomplete, Path.Combine(_f.Folder, "second.miu3"));
    }

    [Fact]
    public async Task Stops_when_the_other_bot_has_not_finished_a_repair()
    {
        _f.Write();
        File.WriteAllText(_f.DatabasePath + ".rollback", "");
        await FailsAsync(SourceProfileFailure.UnfinishedRepair, _f.SettingsPath);
    }

    [Fact]
    public async Task Says_when_the_files_are_open_or_keep_changing()
    {
        _f.Write();
        using (new FileStream(_f.DatabasePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) await FailsAsync(SourceProfileFailure.InUse, _f.SettingsPath);

        var waits = 0;
        // Windows denies writes to the file currently being copied. Change the settings during the database copy.
        var changing = new Tell(s => { if (s.Stage == SourceReadStage.Copying && s.Done > new FileInfo(_f.SettingsPath).Length) File.AppendAllText(_f.SettingsPath, " "); });
        var reader = _f.Reader(wait: (_, _) => { waits++; return Task.CompletedTask; });
        var ex = await Assert.ThrowsAsync<SourceProfileException>(() => reader.ReadAsync(_f.SettingsPath, changing));
        Assert.Equal((SourceProfileFailure.InUse, 2), (ex.Failure, waits));
        _f.AssertNothingLeft();
    }

    [Fact]
    public async Task Copies_again_when_a_file_changed_once()
    {
        _f.Write();
        var changed = false;
        var once = new Tell(s => { if (!changed && s.Stage == SourceReadStage.Copying && s.Done > new FileInfo(_f.SettingsPath).Length) { changed = true; File.AppendAllText(_f.SettingsPath, " "); } });
        using var p = await _f.Reader().ReadAsync(_f.SettingsPath, once);
        Assert.True(changed);
        Assert.Equal(8, p.Info.SettingsVersion);
    }

    [Fact]
    public async Task Warns_when_the_other_bot_runs()
    {
        _f.Write();
        using var p = await _f.Reader(running: path => path == _f.SettingsPath).ReadAsync(_f.SettingsPath);
        Assert.Equal([SourceWarning.ProgramRunning], p.Report.Warnings);
    }

    [Fact]
    public async Task Reads_changes_that_are_still_in_the_log_and_leaves_the_source_alone()
    {
        _f.Write();
        using var db = _f.Connect();
        Run(db, "PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0; INSERT INTO Quotes VALUES (7, 'late', NULL, NULL);");
        var before = Print();
        // Read from a copy: the open connection holds locks that not every system lets others read past.
        var backup = _f.Backup(z =>
        {
            Add(z, _f.SettingsPath);
            foreach (var end in new[] { "", "-wal", "-shm" }) Add(z, _f.DatabasePath + end);
        }, files: false);
        using var p = await _f.Reader().ReadAsync(backup);
        Assert.Equal("late", Assert.Single(p.Quotes).Text);
        Assert.Contains(SourceWarning.JournalApplied, p.Report.Warnings);
        Assert.Equal(before, Print());

        static void Add(ZipArchive zip, string path)
        {
            using var from = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var to = zip.CreateEntry(Path.GetFileName(path)).Open();
            from.CopyTo(to);
        }

        string Print() => string.Join(";", Directory.GetFiles(_f.Folder).Order().Select(f => $"{Path.GetFileName(f)} {new FileInfo(f).Length} {File.GetLastWriteTimeUtc(f).Ticks}"));
    }

    [Fact]
    public async Task Refuses_a_journal_that_names_another_file()
    {
        _f.Write();
        var victim = Path.Combine(_f.Folder, "victim.txt");
        File.WriteAllText(victim, "keep");
        File.WriteAllBytes(_f.DatabasePath + "-journal", [.. new byte[600], 0xd9, 0xd5, 0x05, 0xf9, 0x20, 0xa1, 0x63, 0xd7]);
        await FailsAsync(SourceProfileFailure.Damaged, _f.SettingsPath);
        Assert.True(File.Exists(victim));
    }

    [Fact]
    public async Task Deletes_its_copy_when_cancelled_at_any_stage()
    {
        _f.AddViewer("1", "anna");
        _f.AddCommand("ChatCommandModel", 1);
        _f.Quotes.Add((1, "q", null, null));
        _f.Write();
        foreach (var stage in Enum.GetValues<SourceReadStage>().Where(s => s != SourceReadStage.PendingViewers))
        {
            using var cancel = new CancellationTokenSource();
            var progress = new Tell(s => { if (s.Stage == stage) cancel.Cancel(); });
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _f.Reader().ReadAsync(_f.SettingsPath, progress, cancel.Token));
            _f.AssertNothingLeft();
        }
    }

    [Fact]
    public async Task The_private_copy_is_only_for_this_user_and_goes_away()
    {
        _f.AddViewer("1", "anna");
        _f.Write();
        Directory.CreateDirectory(_f.WorkRoot);
        if (!OperatingSystem.IsWindows())
            File.SetUnixFileMode(_f.WorkRoot, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.OtherRead);
        var checkedMode = false;
        var progress = new Tell(s =>
        {
            if (s.Stage != SourceReadStage.Settings || checkedMode || OperatingSystem.IsWindows()) return;
            checkedMode = true;
            const UnixFileMode others = ~(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            foreach (var folder in Directory.GetDirectories(_f.WorkRoot).Append(_f.WorkRoot)) Assert.Equal((UnixFileMode)0, File.GetUnixFileMode(folder) & others);
            foreach (var file in Directory.GetFiles(_f.WorkRoot, "*", SearchOption.AllDirectories))
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        });
        var p = await _f.Reader().ReadAsync(_f.SettingsPath, progress);
        Assert.True(checkedMode || OperatingSystem.IsWindows());
        Assert.Equal(["pending.bin", "viewers.bin"], Directory.EnumerateFiles(Directory.GetDirectories(_f.WorkRoot).Single()).Select(Path.GetFileName).Order());
        if (!OperatingSystem.IsWindows())
            foreach (var file in Directory.GetFiles(_f.WorkRoot, "*", SearchOption.AllDirectories))
                Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(file));
        Assert.Single(p.Viewers);
        Assert.Single(p.Viewers);   // more than once
        p.Dispose();
        _f.AssertNothingLeft();
        Assert.Throws<ObjectDisposedException>(() => p.Viewers.Count());
    }

    [Fact]
    public async Task Pairs_names_the_file_system_treats_as_equivalent()
    {
        _f.Write();
        var settings = Path.Combine(_f.Folder, "caf\u00e9.miu3");
        var database = Path.Combine(_f.Folder, "cafe\u0301.db3");
        File.Move(_f.SettingsPath, settings);
        File.Move(_f.DatabasePath, database);
        if (!File.Exists(Path.ChangeExtension(settings, ".db3"))) return;
        using var profile = await _f.Reader().ReadAsync(settings);
        Assert.Equal("Test streamer", profile.Info.Name);
    }

    [Fact]
    public async Task Reports_when_a_chosen_folder_cannot_be_listed()
    {
        if (OperatingSystem.IsWindows()) return;
        _f.Write();
        var mode = File.GetUnixFileMode(_f.Folder);
        try
        {
            File.SetUnixFileMode(_f.Folder, UnixFileMode.None);
            if (File.Exists(_f.SettingsPath)) return;
            var failure = await FailsAsync(SourceProfileFailure.NotFound, _f.Folder);
            Assert.Contains("may not open", failure.Message, StringComparison.Ordinal);
        }
        finally
        {
            File.SetUnixFileMode(_f.Folder, mode);
        }
    }

    [Fact]
    public async Task Cleans_up_after_a_crash_but_not_what_is_in_use()
    {
        using var open = await _f.ReadAsync();
        var left = Path.Combine(_f.WorkRoot, "left");
        Directory.CreateDirectory(left);
        File.WriteAllText(Path.Combine(left, "settings.json"), "x");
        Assert.Equal(1, _f.Reader().CleanUp());
        Assert.False(Directory.Exists(left));
        Assert.Empty(open.Viewers);
        Assert.Single(Directory.GetDirectories(_f.WorkRoot));
    }

    [Fact]
    public async Task Reads_with_a_long_working_path()
    {
        _f.Write();
        var path = Path.Combine(_f.Paths.Root, new string('a', 120), new string('b', 120));
        using var p = await new SourceProfileReader(new AppPaths(path)).ReadAsync(_f.SettingsPath);
        Assert.Equal(8, p.Info.SettingsVersion);
    }

    [Fact]
    public async Task Retries_when_the_raw_copy_is_briefly_held_open()
    {
        if (!OperatingSystem.IsWindows()) return;
        _f.Write();
        FileStream? held = null;
        var progress = new Tell(s =>
        {
            if (s is { Stage: SourceReadStage.Settings, Done: 0 })
                held = File.OpenRead(Path.Combine(Directory.GetDirectories(_f.WorkRoot).Single(), SourceFiles.Settings));
        });
        try
        {
            var reader = _f.Reader(wait: (_, _) => { held!.Dispose(); return Task.CompletedTask; });
            using var p = await reader.ReadAsync(_f.SettingsPath, progress);
            Assert.False(File.Exists(Path.Combine(Directory.GetDirectories(_f.WorkRoot).Single(), SourceFiles.Settings)));
        }
        finally { held?.Dispose(); }
    }

    [Fact]
    public async Task Steps_nested_too_deep_make_the_command_incomplete()
    {
        var step = Step("ChatActionModel", 1);
        for (var i = 0; i < 70; i++) step = Step("GroupActionModel", 39, new() { ["Actions"] = new JsonArray(step) });
        _f.AddCommand("ChatCommandModel", 1, steps: [step]);
        using var p = await _f.ReadAsync();
        Assert.Equal(SourceProfileLimits.DefaultStepDepth + 1, p.Commands[0].AllSteps().Count());
        Assert.True(p.Commands[0].HasUnknownParts);
        Assert.Contains(p.Report.Problems, x => x.Code == SourceProblemCode.TooDeep);
    }

    [Fact]
    public async Task Broken_text_and_repeated_fields_do_not_stop_the_reading()
    {
        var id = Guid.NewGuid().ToString();
        _f.Commands.Add((id, 1, Encoding.UTF8.GetBytes($$"""{"$type":"Other.ChatCommandModel, Other","ID":"{{id}}","Name":"first","Name":"second","GroupName":"\ud800","Actions":null}""")));
        using var p = await _f.ReadAsync();
        Assert.Equal(("second", null), (p.Commands[0].Name, p.Commands[0].Group));
        Assert.Contains(p.Report.Problems, x => x.Code == SourceProblemCode.DuplicateField);
        Assert.Contains(p.Report.Problems, x => x.Code == SourceProblemCode.BadText);
    }

    private sealed class Tell(Action<SourceReadProgress> tell) : IProgress<SourceReadProgress>
    {
        public void Report(SourceReadProgress value) => tell(value);
    }
}
