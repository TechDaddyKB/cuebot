using System.Formats.Tar;
using System.IO.Compression;
using Cuebot.App.Shell;
using Cuebot.App.Updates;
using Cuebot.Core;
using Cuebot.Update;
using static Cuebot.UiTests.Updates.Kit;

namespace Cuebot.UiTests.Updates;

public sealed class PackageUnpackerTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-unpack-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private string Out => Path.Combine(_dir, "a", "out");

    private string Save(byte[] content)
    {
        var path = Path.Combine(_dir, "package");
        File.WriteAllBytes(path, content);
        return path;
    }

    private void NothingOutside() => Assert.Equal(["a", "package"], Directory.EnumerateFileSystemEntries(_dir).Select(Path.GetFileName).Order());

    [Fact]
    public void Unpacks_a_zip_with_either_slash_and_replaces_an_old_folder()
    {
        Directory.CreateDirectory(Out);
        File.WriteAllText(Path.Combine(Out, "leftover"), "x");
        PackageUnpacker.UnpackZip(Save(Zip(("Cuebot.exe", "new"), ("de/Cuebot.resources.dll", "r"), ("fr\\Cuebot.resources.dll", "r"))), Out);
        Assert.Equal("new", File.ReadAllText(Path.Combine(Out, "Cuebot.exe")));
        Assert.True(File.Exists(Path.Combine(Out, "fr", "Cuebot.resources.dll")));
        Assert.False(File.Exists(Path.Combine(Out, "leftover")));
    }

    [Theory]
    [InlineData("../evil.dll")]
    [InlineData("..\\evil.dll")]
    [InlineData("a/../../evil.dll")]
    [InlineData("/evil.dll")]
    [InlineData("\\\\server\\evil.dll")]
    [InlineData("C:\\evil.dll")]
    [InlineData("Cuebot.exe:stream")]
    public void A_zip_entry_that_leaves_the_folder_is_refused(string name)
    {
        Assert.Throws<InvalidDataException>(() => PackageUnpacker.UnpackZip(Save(Zip((name, "evil"))), Out));
        NothingOutside();
        Assert.Throws<InvalidDataException>(() => PackageUnpacker.UnpackTarGz(Save(TarGz(TarFile("top/lib/ok"), TarFile(name))), Out, null));
        NothingOutside();
    }

    [Fact]
    public void A_tar_entry_that_leaves_the_folder_below_the_top_is_refused()
    {
        Assert.Throws<InvalidDataException>(() => PackageUnpacker.UnpackTarGz(Save(TarGz(TarFile("top/../../evil"))), Out, null));
        Assert.Throws<InvalidDataException>(() => PackageUnpacker.UnpackTarGz(Save(TarGz(TarFile("top/lib/../../../evil"))), Out, "lib"));
        Assert.Throws<InvalidDataException>(() => PackageUnpacker.UnpackTarGz(Save(TarGz(TarFile("top/lib/a"), TarFile("other/lib/b"))), Out, null));
        NothingOutside();
    }

    [Fact]
    public void Links_are_refused()
    {
        foreach (var type in (TarEntryType[])[TarEntryType.SymbolicLink, TarEntryType.HardLink])
            Assert.Throws<InvalidDataException>(() => PackageUnpacker.UnpackTarGz(
                Save(TarGz(new PaxTarEntry(type, "top/lib/link") { LinkName = type == TarEntryType.HardLink ? "top/lib/x" : "../../../../etc" }, TarFile("top/lib/link/evil"))), Out, null));
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var link = zip.CreateEntry("link");
            link.ExternalAttributes = unchecked((int)0xA1FF0000);   // a symbolic link
            using var w = new StreamWriter(link.Open());
            w.Write("/etc");
        }
        Assert.Throws<InvalidDataException>(() => PackageUnpacker.UnpackZip(Save(stream.ToArray()), Out));
    }

    [Fact]
    public void Limits_and_duplicates_stop_the_unpacking()
    {
        var zip = Save(Zip(("a", new string('x', 5000)), ("b", "y")));
        Assert.Throws<InvalidDataException>(() => PackageUnpacker.UnpackZip(zip, Out, maxBytes: 4000));
        Assert.Throws<InvalidDataException>(() => PackageUnpacker.UnpackZip(zip, Out, maxFiles: 1));
        Assert.Throws<InvalidDataException>(() => PackageUnpacker.UnpackZip(Save(Zip()), Out));
        Assert.Throws<IOException>(() => PackageUnpacker.UnpackZip(Save(Zip(("a", "1"), ("a", "2"))), Out));
        Assert.Throws<InvalidDataException>(() => PackageUnpacker.UnpackTarGz(Save(TarGz(TarFile("t/a", new string('x', 5000)))), Out, null, maxBytes: 4000));
    }

    [Fact]
    public void A_tarball_keeps_execute_bits_and_loses_dangerous_ones()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Unix modes");
            return;
        }
        PackageUnpacker.UnpackTarGz(Save(TarGz(TarFile("top/lib/Cuebot", "p", (UnixFileMode)0b100_111_111_111), TarFile("top/lib/Cuebot.dll", "d"), TarFile("top/share/LICENSE"))), Out, "lib");
        Assert.Equal((UnixFileMode)0b111_101_101, File.GetUnixFileMode(Path.Combine(Out, "Cuebot")));
        Assert.False(Directory.Exists(Path.Combine(Out, "share")));
        Assert.Equal((UnixFileMode)0, File.GetUnixFileMode(Path.Combine(Out, "Cuebot.dll")) & UnixFileMode.UserExecute);
    }
}

public sealed class InstallTargetTests : IDisposable
{
    private readonly FakeInstall _install = new();

    public void Dispose() => _install.Dispose();

    [Fact]
    public void The_whole_unpacked_tarball_is_swapped()
    {
        var (target, reason) = InstallTarget.Resolve(_install.Environment);
        Assert.Null(reason);
        Assert.Equal(_install.Target, target!.Target);
        Assert.Null(target.Inner);
        Assert.Equal((_install.Target + ".new", _install.Target + ".previous", _install.Target + ".failed-v1.2.0"), (target.Staged, target.Previous, target.FailedFor("1.2.0")));
        Assert.Empty(Directory.GetFileSystemEntries(Path.GetDirectoryName(_install.Target)!, ".cuebot*"));   // the write test cleaned up
    }

    [Fact]
    public void A_program_folder_of_its_own_is_swapped_alone()
    {
        var folder = Path.Combine(_install.Root, "cuebot");
        var process = InstallProgram(folder);
        Directory.CreateDirectory(Path.Combine(folder, "de"));
        File.WriteAllText(Path.Combine(folder, "de", "X.resources.dll"), "");
        var (target, _) = InstallTarget.Resolve(_install.Environment with { BaseDirectory = folder, ProcessPath = process });
        Assert.Equal((folder, "lib"), (target!.Target, target.Inner));
    }

    private string? Reason(InstallEnvironment env)
    {
        var (target, reason) = InstallTarget.Resolve(env);
        Assert.Null(target);
        return reason;
    }

    [Theory]
    [InlineData("holiday.jpg")]
    [InlineData("notes.txt")]
    [InlineData("OtherSetup.exe")]
    [InlineData("save.json")]
    public void A_folder_with_other_files_is_never_swapped(string name)
    {
        File.WriteAllText(Path.Combine(_install.Lib, name), "mine");
        Assert.Contains(name, Reason(_install.Environment));
    }

    [Fact]
    public void Other_folders_beside_the_program_are_never_swapped()
    {
        Directory.CreateDirectory(Path.Combine(_install.Lib, "photos"));
        Assert.Contains("photos", Reason(_install.Environment));
        Directory.Delete(Path.Combine(_install.Lib, "photos"));
        Directory.CreateDirectory(Path.Combine(_install.Lib, "de"));   // looks like a language folder
        File.WriteAllText(Path.Combine(_install.Lib, "de", "reise.txt"), "mine");
        Assert.Contains("de/reise.txt", Reason(_install.Environment));
    }

    [Fact]
    public void Without_its_list_of_files_nothing_is_swapped()
    {
        File.Delete(Path.Combine(_install.Lib, ProgramFiles.ListName));
        Assert.Contains("list of its files", Reason(_install.Environment));
    }

    [Fact]
    public void A_users_file_that_looks_like_a_program_file_is_not_counted_as_Cuebots()
    {
        File.WriteAllText(Path.Combine(_install.Lib, "MyPlugin.dll"), "mine");
        var (target, _) = InstallTarget.Resolve(_install.Environment);
        Assert.Equal(["lib/MyPlugin.dll"], target!.UnknownFiles(out var problem));
        Assert.Null(problem);
        for (var n = 0; n <= ProgramFiles.MaxCarried; n++) File.WriteAllText(Path.Combine(_install.Lib, $"x{n}.dll"), "");
        Assert.Contains("many files", Reason(_install.Environment));
    }

    [Fact]
    public void A_link_in_the_program_folder_is_not_followed()
    {
        if (OperatingSystem.IsWindows()) return;
        Directory.CreateSymbolicLink(Path.Combine(_install.Lib, "elsewhere"), _install.Data);
        Assert.Contains("elsewhere", Reason(_install.Environment));
    }

    [Fact]
    public void Merged_into_a_shared_prefix_only_the_program_folder_counts()
    {
        // ~/.local with lib and share of other programs: "share" is not Cuebot's, so the parent is never the target.
        File.WriteAllText(Path.Combine(_install.Target, "share", "other-program"), "x");
        var (target, _) = InstallTarget.Resolve(_install.Environment);
        Assert.Equal((_install.Lib, "lib"), (target!.Target, target.Inner));
        File.WriteAllText(Path.Combine(_install.Target, "share", "other-program"), "x");
        Directory.CreateDirectory(Path.Combine(_install.Lib, "python3.13"));
        File.WriteAllText(Path.Combine(_install.Lib, "python3.13", "os.py"), "");
        Assert.Contains("python3.13", Reason(_install.Environment));
    }

    [Fact]
    public void Cases_Cuebot_must_not_swap_itself()
    {
        Assert.Contains("data", Reason(_install.Environment with { DataRoot = Path.Combine(_install.Lib, "data") }));
        Assert.Contains("own program folder", Reason(_install.Environment with { ProcessPath = "/usr/bin/dotnet" }));
        foreach (var kind in (PackageKind[])[PackageKind.Flatpak, PackageKind.SystemPackage, PackageKind.Other]) Reason(_install.Environment with { Package = kind });
        Reason(_install.Environment with { Package = PackageKind.AppImage, AppImage = "/nowhere.AppImage" });
        File.Delete(Path.Combine(_install.Lib, InstallTarget.HelperName));
        Assert.Contains("helper", Reason(_install.Environment));
        File.Delete(Path.Combine(_install.Lib, RuntimeFile));
        Assert.Contains("source", Reason(_install.Environment));
    }

    [Fact]
    public void A_folder_Cuebot_may_not_write_to_is_updated_by_hand()
    {
        Assert.SkipWhen(Environment.UserName == "root", "root may write everywhere");
        if (OperatingSystem.IsWindows())
        {
            Assert.Skip("Unix permissions");
            return;
        }
        var parent = Path.GetDirectoryName(_install.Target)!;
        File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserExecute);
        try { Assert.Contains(parent, Reason(_install.Environment)); }
        finally { File.SetUnixFileMode(parent, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute); }
    }

    [Fact]
    public void AppImages_and_links_to_them()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "AppImage");
        var file = Path.Combine(_install.Root, "Cuebot.AppImage");
        File.WriteAllText(file, "old");
        var link = Path.Combine(_install.Root, "link.AppImage");
        File.CreateSymbolicLink(link, file);
        var (target, _) = InstallTarget.Resolve(_install.Environment with { Package = PackageKind.AppImage, AppImage = link });
        Assert.Equal((UpdateKind.AppImage, file, file + ".new", file), (target!.Kind, target.Target, target.Staged, target.LaunchFile));
    }

    [Theory]
    [InlineData("/Volumes/Cuebot 1.1.0/Cuebot.app/Contents/MacOS", "disk image")]
    [InlineData("/private/var/folders/x/AppTranslocation/1/d/Cuebot.app/Contents/MacOS", "temporary place")]
    public void A_Mac_app_in_a_place_that_cannot_be_updated(string baseDir, string reason)
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Mac paths");
        Assert.Contains(reason, Reason(_install.Environment with { Package = PackageKind.MacApp, BaseDirectory = baseDir }));
    }

    [Fact]
    public void A_Mac_app_is_swapped_as_a_bundle()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Mac paths");
        var app = Path.Combine(_install.Root, "Applications", "Cuebot.app");
        var process = InstallProgram(Path.Combine(app, "Contents", "MacOS"));
        var (target, reason) = InstallTarget.Resolve(_install.Environment with { Package = PackageKind.MacApp, BaseDirectory = Path.GetDirectoryName(process)!, ProcessPath = process });
        Assert.Null(reason);
        Assert.Equal((app, Path.ChangeExtension(app, null) + ".previous.app", Path.ChangeExtension(app, null) + ".new.app"), (target!.Target, target.Previous, target.Staged));
    }
}

public sealed class UpdateInstallerTests : IDisposable
{
    private readonly FakeInstall _install = new();
    private readonly FakeUpdateServer _server = new();
    private readonly HttpClient _http;
    private readonly UpdateOffer _offer;

    public UpdateInstallerTests()
    {
        _http = UpdateHttp.CreateClient(_server);
        var manifest = ReleaseManifest.Parse(_server.PutRelease("1.2.0", [("Cuebot-1.2.0-linux-x64.tar.gz", Tarball("1.2.0"))]));
        _offer = new UpdateOffer(manifest, manifest.Assets.Single());
    }

    public void Dispose()
    {
        _http.Dispose();
        _install.Dispose();
    }

    private UpdateInstaller Installer(UpdateInstallerOptions? options = null) => new(new UpdateDownloader(_http), options ?? _install.Options());

    private Task<PreparedUpdate> Prepare(UpdateInstaller? installer = null) => (installer ?? Installer()).PrepareAsync(_offer, null, TestContext.Current.CancellationToken);

    [Fact]
    public async Task Stages_next_to_the_program_and_hands_over_to_a_copy_of_the_helper()
    {
        var installer = Installer();
        var prepared = await Prepare(installer);
        Assert.True(prepared.IsStaged);
        Assert.Equal("program 1.2.0", File.ReadAllText(Path.Combine(_install.Target + ".new", "lib", "Cuebot")));
        Assert.Equal("old", File.ReadAllText(Path.Combine(_install.Lib, "Cuebot")));   // not touched
        Assert.Equal([_install.Target + ".new"], _install.Publisher.Checked);
        Assert.Equal(Path.Combine(_install.Data, "updates", "staging", "v1.2.0", "Cuebot-1.2.0-linux-x64.tar.gz"), prepared.Download);
        Assert.Null(_install.State);

        Directory.CreateDirectory(_install.Target + ".previous");   // from the update before: the helper's to park
        Assert.True(installer.Begin(prepared));
        Assert.True(Directory.Exists(_install.Target + ".previous"));
        var (file, args) = Assert.Single(_install.HelperRuns);
        Assert.Equal(["apply", _install.StatePath], args);
        Assert.False(InstallTarget.IsInside(file, _install.Root));   // a copy in the temp folder
        Assert.Equal("old", File.ReadAllText(file));
        Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);

        var state = _install.State!;
        Assert.Equal((UpdatePhase.Staged, UpdateKind.Folder, "1.1.0", "1.2.0", 0), (state.State, state.Kind, state.From, state.To, state.Starts));
        Assert.Equal(_install.Target, state.Target);
        Assert.All([state.Staged, state.Previous, state.Failed], p => Assert.Equal(Path.GetDirectoryName(state.Target), Path.GetDirectoryName(p)));
        Assert.Equal(Path.Combine(_install.Lib, "Cuebot"), state.Launch.File);
        Assert.Equal(["--profile", "Night Owl"], state.Launch.Args);   // one-shot switches are left out
        Assert.Equal(Environment.ProcessId, state.WaitPid);
        Assert.True(UpdateProcess.IsRunning(state.WaitPid, state.WaitPidStart));
        Assert.Equal("cuebot-20261201-120000-before-update-v1.1.0.zip", state.Backup);   // a name, not a path
        Assert.Null(UpdatePaths.Check(state, _install.StatePath));
    }

    [Fact]
    public async Task What_the_helper_would_refuse_is_updated_by_hand_before_anything_is_unpacked()
    {
        _install.Publisher.ReasonNot = "This Cuebot.app is not signed by a developer team, so it cannot update itself.";
        var prepared = await Prepare();
        Assert.False(prepared.IsStaged);
        Assert.Equal(_install.Publisher.ReasonNot, prepared.ManualReason);
        Assert.True(File.Exists(prepared.Download));
        Assert.False(Directory.Exists(_install.Target + ".new"));
    }

    [Fact]
    public async Task Unknown_files_are_carried_over_and_never_lost()
    {
        var installer = Installer();
        var prepared = await Prepare(installer);
        File.WriteAllText(Path.Combine(_install.Lib, "MyPlugin.dll"), "mine");   // also when it came after the unpacking
        _install.HelperStarts = false;
        Assert.Throws<UpdateInstallException>(() => { installer.Begin(prepared); });
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_install.Target + ".new", "lib", "MyPlugin.dll")));
        _install.HelperStarts = true;
        Assert.True(installer.Begin(prepared));   // again: what was carried already is fine
        Assert.Equal("mine", File.ReadAllText(Path.Combine(_install.Lib, "MyPlugin.dll")));   // copied, not moved

        File.WriteAllText(Path.Combine(_install.Lib, "holiday.jpg"), "mine");
        Assert.Contains("holiday.jpg", Assert.Throws<UpdateInstallException>(() => { installer.Begin(prepared); }).Message);
        File.Delete(Path.Combine(_install.Lib, "holiday.jpg"));
        File.WriteAllText(Path.Combine(_install.Target + ".new", "lib", "MyPlugin.dll"), "the release's own");
        Assert.Contains("MyPlugin.dll", Assert.Throws<UpdateInstallException>(() => { installer.Begin(prepared); }).Message);
    }

    [Fact]
    public async Task A_second_Cuebot_in_the_same_folder_stops_preparing_and_installing()
    {
        var installer = Installer();
        Directory.CreateDirectory(_install.Target + ".new");
        File.WriteAllText(Path.Combine(_install.Target + ".new", "the other ones"), "");
        using (ProgramLock.Shared(_install.Target))
            Assert.Equal(UpdateInstaller.OtherCuebot, (await Assert.ThrowsAsync<UpdateInstallException>(() => Prepare(installer))).Message);
        Assert.True(File.Exists(Path.Combine(_install.Target + ".new", "the other ones")));   // not touched
        var prepared = await Prepare(installer);
        using (ProgramLock.Shared(_install.Target))
            Assert.Throws<UpdateInstallException>(() => { installer.Begin(prepared); });
        Assert.Empty(_install.HelperRuns);
        Assert.Null(_install.State);
    }

    [Fact]
    public async Task Nothing_is_unpacked_while_a_helper_is_at_work()
    {
        Directory.CreateDirectory(Path.Combine(_install.Data, "updates"));
        using (new FileStream(UpdatePaths.LogFile(_install.Data), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            await Assert.ThrowsAsync<UpdateInstallException>(() => Prepare());
        Assert.False(Directory.Exists(_install.Target + ".new"));
    }

    [Fact]
    public void The_running_Cuebot_swaps_its_share_for_the_lock_and_takes_it_back()
    {
        Assert.True(ProgramShare.TryTake(_install.Target, TimeSpan.Zero, out var share));
        Assert.Null(ProgramLock.Exclusive(_install.Target));
        using (share!.TryExclusive())
        {
            Assert.Null(ProgramLock.Shared(_install.Target));
            Assert.False(ProgramShare.TryTake(_install.Target, TimeSpan.Zero, out _));   // a Cuebot opened meanwhile does not run
        }
        Assert.Null(ProgramLock.Exclusive(_install.Target));
        using (ProgramLock.Shared(_install.Target)) Assert.Null(share.TryExclusive());
        Assert.Null(ProgramLock.Exclusive(_install.Target));   // still held after the refusal
        share.Dispose();
        using var free = ProgramLock.Exclusive(_install.Target);
        Assert.NotNull(free);
    }

    [Fact]
    public async Task What_was_unpacked_reaches_the_disk_before_the_state_says_staged()
    {
        var synced = new HashSet<string>();
        DurableFiles.Synced = p => { lock (synced) synced.Add(p); };
        try
        {
            await Prepare();
        }
        finally { DurableFiles.Synced = null; }
        var staged = _install.Target + ".new";
        foreach (var path in Directory.EnumerateFileSystemEntries(staged, "*", SearchOption.AllDirectories).Append(staged).Append(Path.GetDirectoryName(staged)!))
            Assert.Contains(path, synced);
        Assert.Null(_install.State);
    }

    [Fact]
    public async Task The_next_start_finds_the_data_folder_without_the_environment()
    {
        _install.DataFromEnvironment = _install.Data;
        var installer = Installer();
        installer.Begin(await Prepare(installer));
        Assert.Equal(["--profile", "Night Owl", "--data", _install.Data], _install.State!.Launch.Args);
        Assert.Equal(["--data", "/x"], UpdateHelper.LaunchArguments(["--data", "/x"], "/y"));
    }

    [Fact]
    public async Task Every_Cuebot_program_file_must_carry_the_same_signature()
    {
        var staged = Directory.CreateDirectory(Path.Combine(_install.Root, "staged")).FullName;
        Directory.CreateDirectory(Path.Combine(staged, "ffmpeg"));
        foreach (var name in (string[])["Cuebot.exe", "cuebot-update.exe", "Cuebot.dll", "Cuebot.Core.dll", "Avalonia.dll", "createdump.exe", "ffmpeg/ffmpeg.exe"]) File.WriteAllText(Path.Combine(staged, name), "");
        var target = new InstallTarget(UpdateKind.Folder, _install.Target, "running", "");
        AuthenticodeResult running = new(0, "CN=Kris");
        var odd = new Dictionary<string, AuthenticodeResult>();
        AuthenticodeResult Read(string file) => file == "running" ? running : odd.GetValueOrDefault(Path.GetFileName(file), Path.GetFileName(file) is "Avalonia.dll" or "createdump.exe" ? new(0, "CN=Other") : new(0, "CN=Kris"));
        Task Check() => new AuthenticodeCheck(Read).CheckAsync(staged, target, TestContext.Current.CancellationToken);

        await Check();   // third-party files keep their makers' signatures
        foreach (var name in (string[])["Cuebot.exe", "cuebot-update.exe", "Cuebot.dll", "Cuebot.Core.dll", "ffmpeg.exe"])
            foreach (var bad in (AuthenticodeResult[])[new(AuthenticodeResult.NoSignature, null), new(0, "CN=Other"), new(unchecked((int)0x80096010), null)])
            {
                odd.Clear();
                odd[name] = bad;
                await Assert.ThrowsAsync<UpdateTrustException>(Check);
            }
        odd.Clear();
        running = new(AuthenticodeResult.NoSignature, null);
        odd["Cuebot.dll"] = new(AuthenticodeResult.NoSignature, null);
        await Check();   // built from source
        running = new(unchecked((int)0x800B0109), null);   // an untrusted root is no reason to skip the check
        await Assert.ThrowsAsync<UpdateTrustException>(Check);
        running = new(0, "CN=Kris");
        odd.Clear();
        File.Delete(Path.Combine(staged, "cuebot-update.exe"));
        await Assert.ThrowsAsync<UpdateTrustException>(Check);
    }

    [Fact]
    public async Task A_helper_that_does_not_run_stops_the_update()
    {
        var installer = Installer();
        var prepared = await Prepare(installer);
        _install.ProbeWorks = false;
        Assert.Throws<UpdateInstallException>(() => { installer.Begin(prepared); });
        Assert.Empty(_install.HelperRuns);
        Assert.Null(_install.State);
    }

    [Fact]
    public async Task Another_publisher_leaves_nothing_behind()
    {
        _install.Publisher.Refuse = "signed by someone else";
        await Assert.ThrowsAsync<UpdateTrustException>(() => Prepare());
        Assert.False(Directory.Exists(_install.Target + ".new"));
        Assert.Empty(_install.HelperRuns);
    }

    [Fact]
    public async Task An_incomplete_or_hostile_package_leaves_nothing_behind()
    {
        foreach (var bad in (byte[][])[TarGz(TarFile("top/lib/Cuebot")), TarGz(TarFile("top/lib/Cuebot"), TarFile("../evil")), [1, 2, 3]])
        {
            var manifest = ReleaseManifest.Parse(_server.PutRelease("1.2.1", [("x.tar.gz", bad)]));
            var offer = new UpdateOffer(manifest, manifest.Assets.Single());
            await Assert.ThrowsAsync<UpdateTrustException>(() => Installer().PrepareAsync(offer, null, TestContext.Current.CancellationToken));
            Assert.False(Directory.Exists(_install.Target + ".new"));
        }
    }

    [Fact]
    public async Task Without_write_access_the_checked_download_is_kept_for_the_streamer()
    {
        var prepared = await Prepare(Installer(_install.Options(environment: _install.Environment with { ProcessPath = "/elsewhere/Cuebot" })));
        Assert.False(prepared.IsStaged);
        Assert.NotNull(prepared.ManualReason);
        Assert.True(File.Exists(prepared.Download));
        Assert.Throws<UpdateInstallException>(() => { Installer().Begin(prepared); });
    }

    [Fact]
    public async Task Too_little_space_is_said_before_anything_is_downloaded()
    {
        _install.Free = 1000;
        var error = await Assert.ThrowsAsync<UpdateInstallException>(() => Prepare());
        Assert.Contains("space", error.Message);
        Assert.Empty(_server.Requests);
    }

    [Fact]
    public async Task A_failed_backup_stops_the_update()
    {
        var installer = Installer();
        var prepared = await Prepare(installer);
        _install.Backup = () => throw new IOException("disk full");
        Assert.Contains("disk full", Assert.Throws<UpdateInstallException>(() => { installer.Begin(prepared); }).Message);
        Assert.Null(_install.State);
        Assert.Empty(_install.HelperRuns);
    }

    [Fact]
    public async Task Going_live_during_the_backup_stops_the_update()
    {
        var installer = Installer();
        var prepared = await Prepare(installer);
        Assert.False(installer.Begin(prepared, () => false));
        Assert.Null(_install.State);
        Assert.Empty(_install.HelperRuns);
    }

    [Fact]
    public async Task A_helper_that_cannot_start_is_tried_from_the_data_folder_and_leaves_the_old_journal()
    {
        var before = _install.Write(UpdatePhase.Healthy, from: "1.0.9", to: "1.1.0");
        var installer = Installer();
        var prepared = await Prepare(installer);
        _install.HelperStarts = false;
        Assert.Throws<UpdateInstallException>(() => { installer.Begin(prepared); });
        Assert.Equal(2, _install.HelperRuns.Count);
        Assert.True(InstallTarget.IsInside(_install.HelperRuns[1].File, _install.Data));
        Assert.Equal((UpdatePhase.Healthy, before.To), (_install.State!.State, _install.State.To));
        Directory.Delete(Path.GetDirectoryName(_install.HelperRuns[0].File)!, recursive: true);
    }

    [Fact]
    public void Going_back_needs_the_previous_version_and_keeps_or_restores_the_data()
    {
        var installer = Installer(_install.Options(current: "1.2.0"));
        Assert.Null(installer.GoBackState());
        var backup = _install.MakeBackup();
        _install.Write(UpdatePhase.Healthy, backup: backup);
        Assert.Null(installer.GoBackState());   // the previous folder is gone
        Directory.CreateDirectory(_install.Target + ".previous");
        Assert.NotNull(installer.GoBackState());
        Assert.Null(Installer().GoBackState());   // another version runs

        installer.BeginGoBack(restoreData: true);
        Assert.Equal("rollback", _install.HelperRuns[^1].Args[0]);
        Assert.Equal(Path.GetFileName(backup), _install.State!.Backup);
        Assert.True(installer.HasBackup(_install.State));

        installer.BeginGoBack(restoreData: false);
        Assert.Null(_install.State!.Backup);
        Assert.Throws<UpdateInstallException>(() => installer.BeginGoBack(restoreData: true));
        foreach (var (file, _) in _install.HelperRuns.Where(r => Directory.Exists(Path.GetDirectoryName(r.File)))) Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
    }

    [Fact]
    public void Publishers_must_match()
    {
        PublisherRule.Require("CN=Kris", "CN=Kris", "program", allowUnsignedRunning: true);
        PublisherRule.Require(null, null, "program", allowUnsignedRunning: true);   // built without signing
        Assert.Throws<UpdateTrustException>(() => PublisherRule.Require("CN=Kris", "CN=Other", "program", allowUnsignedRunning: true));
        Assert.Throws<UpdateTrustException>(() => PublisherRule.Require("CN=Kris", null, "program", allowUnsignedRunning: true));
        Assert.Throws<UpdateTrustException>(() => PublisherRule.Require(null, "TEAM", "app", allowUnsignedRunning: false));
        Assert.Equal("AB12CD34EF", CodesignCheck.ParseTeamId("Identifier=x\nTeamIdentifier=AB12CD34EF\nSealed Resources=y"));
        Assert.Null(CodesignCheck.ParseTeamId("Signature=adhoc\nTeamIdentifier=not set\n"));
        Assert.Null(CodesignCheck.ParseTeamId(""));
    }
}

public sealed class PinnedBackupTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cuebot-pinned-").FullName;
    private DateTime _now = new(2026, 12, 1, 12, 0, 0);
    private readonly BackupService _service;

    public PinnedBackupTests()
    {
        File.WriteAllText(Path.Combine(_root, "actions.json"), "{}");
        _service = new BackupService(new AppPaths(_root), () => 2, () => _now);
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private BackupInfo Create(string reason)
    {
        _now = _now.AddMinutes(1);
        return _service.Create(reason);
    }

    [Fact]
    public void Prune_never_deletes_or_counts_backups_made_before_an_update()
    {
        var pinned = Create(BackupService.BeforeUpdateReason);
        Assert.Matches("^cuebot-20261201-120100-before-update-v", pinned.Name);
        Assert.True(pinned.IsPinned);
        for (var i = 0; i < 5; i++) Assert.False(Create("startup").IsPinned);
        Assert.True(File.Exists(pinned.Path));
        Assert.Equal(3, _service.List().Count);   // two plus the pinned one
    }

    [Fact]
    public void A_backup_before_an_update_fails_when_any_file_cannot_be_read()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;   // Unix permissions
        var locked = Path.Combine(_root, "globals.json");
        File.WriteAllText(locked, "{}");
        File.SetUnixFileMode(locked, UnixFileMode.None);
        try
        {
            Assert.Contains("globals.json", Assert.Throws<IOException>(() => _service.CreateComplete(BackupService.BeforeUpdateReason)).Message);
            Assert.Empty(_service.List());
            Assert.Empty(Directory.GetFiles(_service.Folder));   // no half of one
            Assert.NotNull(Create("startup"));   // an ordinary one goes on without it
        }
        finally { File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite); }
    }

    [Fact]
    public void A_restore_leaves_alone_what_the_backup_could_not_hold()
    {
        if (OperatingSystem.IsWindows() || Environment.UserName == "root") return;   // Unix permissions
        var locked = Path.Combine(_root, "globals.json");
        File.WriteAllText(locked, "before");
        File.SetUnixFileMode(locked, UnixFileMode.None);
        _now = DateTime.Now;
        var backup = _service.Create("manual");
        File.SetUnixFileMode(locked, UnixFileMode.UserRead | UnixFileMode.UserWrite);
        File.WriteAllText(locked, "changed since");                          // skipped, and newer than the backup
        File.WriteAllText(Path.Combine(_root, "new.json"), "came after");    // really new: the restore takes it away
        File.SetLastWriteTime(Path.Combine(_root, "new.json"), _now.AddMinutes(1));
        var old = Path.Combine(_root, "left-out.json");                      // there before, but not in this backup
        File.WriteAllText(old, "old");
        File.SetLastWriteTime(old, _now.AddDays(-3));
        _service.RestoreNow(backup.Path);
        Assert.Equal("changed since", File.ReadAllText(locked));
        Assert.Equal("old", File.ReadAllText(old));
        Assert.False(File.Exists(Path.Combine(_root, "new.json")));
    }

    [Fact]
    public void The_updater_keeps_three_pinned_backups()
    {
        var all = Enumerable.Range(0, 5).Select(_ => Create("before-update-v1.1.0")).ToArray();
        _service.PrunePinned(UpdateHealth.KeepPinnedBackups);
        Assert.Equal([false, false, true, true, true], all.Select(b => File.Exists(b.Path)));
        Assert.Equal(1, _service.List().Count(b => b.Path == all[4].Path));
    }

    [Fact]
    public void The_updaters_own_files_are_neither_backed_up_nor_replaced_by_a_restore()
    {
        var memory = new UpdaterMemoryStore(_root);
        memory.Update(m => m.Serials["stable"] = 4);
        var backup = Create("manual");
        using (var zip = ZipFile.OpenRead(backup.Path)) Assert.Equal(["actions.json"], zip.Entries.Select(e => e.FullName));
        memory.Update(m => m.Serials["stable"] = 9);
        _service.RestoreNow(backup.Path);
        Assert.Equal(9, new UpdaterMemoryStore(_root).Value.Serials["stable"]);
    }
}

public sealed class UpdateStartupTests : IDisposable
{
    private readonly FakeInstall _install = new();

    public UpdateStartupTests() => Directory.CreateDirectory(_install.Target + ".previous");

    public void Dispose()
    {
        UpdateStartup.Notice = null;
        foreach (var (file, _) in _install.HelperRuns)
            if (!InstallTarget.IsInside(file, _install.Root) && Directory.Exists(Path.GetDirectoryName(file))) Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        _install.Dispose();
    }

    private bool Begin(string current, string[]? args = null, bool restarted = false, string? baseDir = null, TimeSpan later = default)
    {
        var options = _install.Options();
        return UpdateStartup.Begin(_install.Data, V(current), baseDir ?? _install.Lib, StartupOptions.Parse(args ?? []), restarted, options.ProbeHelper, options.StartHelper,
            DateTimeOffset.UtcNow + later);
    }

    private UpdaterMemory Memory => new UpdaterMemoryStore(_install.Data).Value;

    private UpdateHealth Health => new(_install.Data, V("1.2.0"), _install.Lib);

    [Fact]
    public void Two_unhealthy_starts_put_the_previous_version_back()
    {
        _install.Write(UpdatePhase.Starting);
        Assert.False(Begin("1.2.0", ["--after-update", "1.1.0"]));
        Assert.Equal("1.1.0", UpdateStartup.Notice!.UpdatedFrom);
        Assert.Equal(1, _install.State!.Starts);
        Assert.False(Begin("1.2.0"));
        Assert.Equal(2, _install.State!.Starts);
        Assert.Empty(_install.HelperRuns);
        Assert.True(Begin("1.2.0"));   // the third start does not even try
        Assert.Equal(["rollback", _install.StatePath], Assert.Single(_install.HelperRuns).Args);
        Assert.Equal(Environment.ProcessId, _install.State!.WaitPid);
        Assert.Equal((UpdatePhase.Starting, 2), (_install.State.State, _install.State.Starts));   // the helper's to change
    }

    [Fact]
    public void A_healthy_mark_resets_the_count()
    {
        _install.Write(UpdatePhase.Starting);
        Begin("1.2.0");
        var health = Health;
        Directory.CreateDirectory(Path.Combine(_install.Data, "updates", "staging", "v1.2.0"));
        Directory.CreateDirectory(_install.Target + ".failed-v1.1.9");
        Directory.CreateDirectory(_install.Target + ".failed-vacation");
        new UpdaterMemoryStore(_install.Data).Update(m => m.LeftBehind.AddRange(["1.1.9", "acation", "../x"]));
        Directory.CreateDirectory(Path.Combine(_install.Root, "apps", "Other.failed-v1"));
        Assert.True(health.MarkHealthy(null));
        Assert.Equal((UpdatePhase.Healthy, 0), (_install.State!.State, _install.State.Starts));
        Assert.False(Directory.Exists(Path.Combine(_install.Data, "updates", "staging")));
        Assert.False(Directory.Exists(_install.Target + ".failed-v1.1.9"));
        Assert.True(Directory.Exists(Path.Combine(_install.Root, "apps", "Other.failed-v1")));
        Assert.True(Directory.Exists(_install.Target + ".failed-vacation"));   // not one of the helper's names
        Assert.True(Directory.Exists(_install.Target + ".previous"));   // for Go back
        for (var i = 0; i < 5; i++) Assert.False(Begin("1.2.0"));
        Assert.Empty(_install.HelperRuns);
        Assert.False(health.MarkHealthy(null));
    }

    [Fact]
    public void A_window_that_keeps_failing_is_not_healthy_and_closing_it_is_a_failed_start()
    {
        _install.Write(UpdatePhase.Starting);
        var failing = true;
        UpdateHealth Watch() => new(_install.Data, V("1.2.0"), _install.Lib, () => failing);
        Begin("1.2.0");
        var health = Watch();
        health.MarkUiUp();
        health.MarkReady();
        Assert.False(health.MarkHealthy(null));
        Assert.Equal((UpdatePhase.Starting, true), (_install.State!.State, _install.State.UiUp));   // the helper leaves it running
        health.CleanExit();
        Assert.Equal((UpdatePhase.Starting, 1, true), (_install.State!.State, _install.State.Starts, _install.State.Closed));
        Begin("1.2.0");
        Watch().CleanExit();
        Assert.Equal(2, _install.State!.Starts);
        Assert.True(Begin("1.2.0"));   // the third start goes back
        Assert.Equal("rollback", Assert.Single(_install.HelperRuns).Args[0]);
    }

    [Fact]
    public void A_window_that_works_again_becomes_healthy()
    {
        _install.Write(UpdatePhase.Starting);
        Begin("1.2.0");
        var failing = true;
        var health = new UpdateHealth(_install.Data, V("1.2.0"), _install.Lib, () => failing);
        Assert.False(health.MarkHealthy(null));
        failing = false;
        Assert.True(health.MarkHealthy(null));
        Assert.Equal((UpdatePhase.Healthy, 0), (_install.State!.State, _install.State.Starts));
    }

    [Fact]
    public void Moving_the_data_into_the_first_profile_leaves_the_journal_where_it_is()
    {
        _install.Write(UpdatePhase.Starting);
        File.WriteAllText(Path.Combine(_install.Data, "actions.json"), "{}");
        Assert.True(Cuebot.Core.Profiles.ProfileCatalog.Open(_install.Data).MovedExistingData);
        Assert.Equal(UpdatePhase.Starting, _install.State!.State);
    }

    [Fact]
    public void Restarts_of_the_same_run_other_copies_and_clean_exits_do_not_count()
    {
        _install.Write(UpdatePhase.Starting, starts: 1);
        Begin("1.2.0", restarted: true);
        Assert.Equal(1, _install.State!.Starts);
        Assert.False(Begin("1.2.0", baseDir: _install.Root));
        Assert.Equal(1, _install.State!.Starts);
        Begin("1.1.0", baseDir: _install.Root);   // the old version, started from somewhere else
        Assert.Equal(1, _install.State!.Starts);
        Health.CleanExit();
        Assert.Equal(0, _install.State!.Starts);
    }

    [Fact]
    public void Only_the_starting_state_is_counted()
    {
        _install.Write(UpdatePhase.Healthy);
        Begin("1.2.0");
        Assert.Equal(0, _install.State!.Starts);
    }

    [Fact]
    public void Without_a_helper_that_can_act_Cuebot_just_starts()
    {
        _install.Write(UpdatePhase.Starting, starts: 2);
        _install.ProbeWorks = false;
        Assert.False(Begin("1.2.0"));
        _install.ProbeWorks = true;
        File.Delete(Path.Combine(_install.Lib, InstallTarget.HelperName));
        Assert.False(Begin("1.2.0"));
        Assert.Empty(_install.HelperRuns);
    }

    [Fact]
    public void A_state_the_helper_would_refuse_does_not_close_Cuebot()
    {
        var state = _install.Write(UpdatePhase.Starting, starts: 2);
        state.Previous = Path.Combine(_install.Root, "elsewhere");
        _install.Store.Write(state);
        Assert.False(Begin("1.2.0"));
        Assert.Empty(_install.HelperRuns);
    }

    [Fact]
    public void A_helper_that_never_gets_it_done_does_not_keep_Cuebot_closed_for_ever()
    {
        _install.Write(UpdatePhase.Starting, starts: 2);
        for (var i = 0; i < UpdateStartup.MaxHelperTries; i++) Assert.True(Begin("1.2.0"));
        Assert.False(Begin("1.2.0"));
        Assert.True(Health.MarkHealthy(null));
        Assert.Equal(0, Memory.HelperTries);
    }

    [Fact]
    public void A_rolled_back_start_restores_the_pinned_backup_once_and_skips_the_version()
    {
        var backup = _install.MakeBackup();
        _install.Write(UpdatePhase.RolledBack, backup: backup, request: UpdateState.RestoreBackup);
        Assert.False(Begin("1.1.0", ["--rolled-back-from", "1.2.0"]));
        Assert.Equal(("1.2.0", false, false), (UpdateStartup.Notice!.RolledBackFrom, UpdateStartup.Notice.ByRequest, UpdateStartup.Notice.DataRestored));   // not yet
        var marker = Path.Combine(_install.Data, BackupService.PendingRestoreFile);
        Assert.Equal(backup, File.ReadAllText(marker));
        Assert.Equal("1.2.0", Memory.SkippedVersion);
        Assert.Null(_install.State!.Request);
        Assert.NotNull(_install.State.Backup);   // only the request is cleared

        // The same start applies it, and no later start does again.
        File.WriteAllText(Path.Combine(_install.Data, "actions.json"), "{\"broken\":1}");
        var safety = new BackupService(new AppPaths(_install.Data), () => 10).ApplyPendingRestore();
        UpdateStartup.RestoreFinished(safety is not null, null);
        Assert.True(UpdateStartup.Notice.DataRestored);
        Assert.Equal("undone-update", safety!.Reason);
        Assert.True(safety.IsPinned);   // what the undone version had written is kept
        Assert.Equal("{}", File.ReadAllText(Path.Combine(_install.Data, "actions.json")));
        Assert.False(Begin("1.1.0"));
        Assert.Null(UpdateStartup.Notice);
        Assert.False(File.Exists(marker));
    }

    [Theory]
    [InlineData(true, 0)]      // its window was up: there may be work in the data
    [InlineData(false, 25)]    // hours after the update
    public void Data_someone_may_have_worked_on_is_not_replaced_without_asking(bool used, int hours)
    {
        var backup = _install.MakeBackup();
        File.SetLastWriteTimeUtc(backup, DateTime.UtcNow.AddHours(-hours));
        _install.Write(UpdatePhase.Starting);
        if (used) Health.MarkUiUp();
        _install.Write(UpdatePhase.RolledBack, backup: backup, request: UpdateState.RestoreBackup);
        Begin("1.1.0", ["--rolled-back-from", "1.2.0"]);
        Assert.Equal((backup, false), (UpdateStartup.Notice!.AskRestore, UpdateStartup.Notice.DataRestored));
        Assert.False(File.Exists(Path.Combine(_install.Data, BackupService.PendingRestoreFile)));
        UpdateStartup.RestoreFinished(false, null);
        Assert.False(UpdateStartup.Notice.DataRestored);
    }

    [Fact]
    public void Going_back_with_the_data_on_request_restores_it()
    {
        var backup = _install.MakeBackup();
        new UpdaterMemoryStore(_install.Data).Update(m => (m.WentBackFrom, m.UsedVersion) = ("1.2.0", "1.2.0"));
        _install.Write(UpdatePhase.RolledBack, backup: backup, request: UpdateState.RestoreBackup);
        Begin("1.1.0", ["--rolled-back-from", "1.2.0"]);
        Assert.True(File.Exists(Path.Combine(_install.Data, BackupService.PendingRestoreFile)));
        UpdateStartup.RestoreFinished(false, "The backup is damaged");
        Assert.Equal((false, "The backup is damaged"), (UpdateStartup.Notice!.DataRestored, UpdateStartup.Notice.RestoreError));
    }

    [Fact]
    public void A_closed_or_open_window_is_recorded_for_the_helper()
    {
        _install.Write(UpdatePhase.Starting);
        Begin("1.2.0");
        Health.MarkUiUp();
        Assert.True(_install.State!.UiUp);
        Health.CleanExit();
        Assert.Equal((true, 0, UpdatePhase.Starting), (_install.State!.Closed, _install.State.Starts, _install.State.State));
        Begin("1.2.0");   // the next start begins afresh
        Assert.Equal((false, false, 1), (_install.State!.Closed, _install.State.UiUp, _install.State.Starts));
    }

    [Theory]
    [InlineData(true, true, null, true)]
    [InlineData(false, false, null, true)]
    [InlineData(false, true, "Could not listen (is port 7475 in use?): denied", true)]   // any recorded error: going back would not help
    [InlineData(false, true, null, false)]
    public void The_API_server_is_waited_for_only_until_it_has_tried(bool running, bool wanted, string? error, bool ready) =>
        Assert.Equal(ready, UpdateHealth.ApiReady(running, wanted, error));

    [Fact]
    public void The_first_start_after_an_update_makes_no_backup_while_it_is_watched()
    {
        Assert.True(Cuebot.App.Program.WantsStartupBackup(true, false, StartupOptions.Parse([])));
        Assert.False(Cuebot.App.Program.WantsStartupBackup(true, false, StartupOptions.Parse(["--after-update", "1.1.0"])));
        Assert.True(Cuebot.App.Program.WantsStartupBackup(true, false, StartupOptions.Parse(["--rolled-back-from", "1.2.0"])));
    }

    [Fact]
    public void Two_stores_of_the_updaters_memory_do_not_undo_each_other()
    {
        var a = new UpdaterMemoryStore(_install.Data);
        a.Update(_ => { });
        var b = new UpdaterMemoryStore(_install.Data);
        b.Update(m => m.HelperTries = 2);
        a.Update(m => m.SkippedVersion = "1.2.0");
        Assert.Equal((2, "1.2.0"), (Memory.HelperTries, Memory.SkippedVersion));
    }

    [Theory]
    [InlineData("../secrets.zip")]
    [InlineData("gone.zip")]
    [InlineData("")]
    public void A_backup_that_is_not_in_the_backups_folder_is_not_restored(string name)
    {
        File.WriteAllText(Path.Combine(_install.Data, "secrets.zip"), "x");
        var state = _install.Write(UpdatePhase.RolledBack, request: UpdateState.RestoreBackup);
        state.Backup = name;
        _install.Store.Write(state);
        Begin("1.1.0");
        Assert.False(UpdateStartup.Notice!.DataRestored);
        Assert.False(File.Exists(Path.Combine(_install.Data, BackupService.PendingRestoreFile)));
        Assert.Null(_install.State!.Request);
    }

    [Fact]
    public void Going_back_on_request_is_told_apart_and_can_keep_the_data()
    {
        new UpdaterMemoryStore(_install.Data).Update(m => m.WentBackFrom = "1.2.0");
        _install.Write(UpdatePhase.RolledBack);
        Begin("1.1.0", ["--rolled-back-from=1.2.0"]);
        Assert.Equal((true, false), (UpdateStartup.Notice!.ByRequest, UpdateStartup.Notice.DataRestored));
        Assert.False(File.Exists(Path.Combine(_install.Data, BackupService.PendingRestoreFile)));
        Assert.Null(Memory.WentBackFrom);
    }

    [Fact]
    public void An_update_that_never_began_is_called_off_after_a_moment()
    {
        _install.Write(UpdatePhase.Staged);
        Assert.False(Begin("1.1.0"));
        Assert.Equal(UpdatePhase.Staged, _install.State!.State);   // the helper may just be starting
        Assert.False(Begin("1.1.0", later: TimeSpan.FromMinutes(1)));
        Assert.Equal(UpdatePhase.Failed, _install.State!.State);
        Assert.NotNull(UpdateStartup.Notice!.Error);
    }

    [Fact]
    public void Opened_while_the_helper_works_Cuebot_waits_to_be_opened_by_it()
    {
        _install.Write(UpdatePhase.Staged);
        using (new FileStream(UpdatePaths.LogFile(_install.Data), FileMode.Create, FileAccess.ReadWrite, FileShare.None))
        {
            Assert.True(Begin("1.1.0"));
            Assert.Empty(_install.HelperRuns);
            Assert.False(Begin("1.1.0", ["--after-update", "1.0.0"]));   // that is the helper
        }
        Assert.False(Begin("1.1.0"));
    }

    [Theory]
    [InlineData(UpdatePhase.Swapping, "away-done", "1.1.0", true)]
    [InlineData(UpdatePhase.Swapping, "park", "1.1.0", false)]
    [InlineData(UpdatePhase.Swapped, null, "1.2.0", false)]
    [InlineData(UpdatePhase.Starting, null, "1.1.0", true)]
    public void An_interrupted_swap_is_handed_to_the_helper(UpdatePhase phase, string? step, string version, bool fromPrevious)
    {
        _install.Write(phase, step: step);
        var baseDir = _install.Lib;
        if (fromPrevious)
        {
            Directory.Delete(_install.Target + ".previous");
            Directory.Move(_install.Target, _install.Target + ".previous");
            baseDir = Path.Combine(_install.Target + ".previous", "lib");
        }
        Assert.True(Begin(version, baseDir: baseDir));
        Assert.Equal("resume", Assert.Single(_install.HelperRuns).Args[0]);
        Assert.Equal((phase, step), (_install.State!.State, _install.State.Step));   // the helper's own
        Assert.False(Begin(version, baseDir: _install.Root));   // another copy stays out of it
    }

    [Fact]
    public void The_previous_version_opened_by_hand_after_a_healthy_update_just_opens()
    {
        _install.Write(UpdatePhase.Healthy);
        Assert.False(Begin("1.1.0", baseDir: _install.Target + ".previous"));
        Assert.Empty(_install.HelperRuns);
    }

    [Fact]
    public void Failures_are_told_once_and_say_which_way_they_went()
    {
        _install.Write(UpdatePhase.Failed, error: "The folder is open in another program.");
        Begin("1.1.0");
        Assert.Contains("open in another program", UpdateStartup.Notice!.Error);
        Begin("1.1.0");
        Assert.Null(UpdateStartup.Notice);

        _install.Write(UpdatePhase.Failed, error: "The previous version is missing.");
        Begin("1.2.0");
        Assert.Equal(("The previous version is missing.", null), (UpdateStartup.Notice!.GoBackError, UpdateStartup.Notice.Error));

        _install.Write(UpdatePhase.Healthy, error: "The older version could not be put back: locked");
        Begin("1.2.0");
        Assert.Contains("locked", UpdateStartup.Notice!.GoBackError);
        Assert.Equal((UpdatePhase.Healthy, null), (_install.State!.State, _install.State.Error));
    }

    [Theory]
    [InlineData("""{"schema":1,"state":"starting","kind":"folder","to":"1.2.0","target":"","previous":null}""")]
    [InlineData("""{"schema":1,"state":"starting","kind":"folder","to":"1.2.0","target":null,"launch":null}""")]
    [InlineData("""{"schema":1,"state":"rolledBack","kind":"folder","from":"1.2.0","to":null,"request":"restore-backup","backup":"\u0000"}""")]
    [InlineData("""{"schema":2,"state":"somethingNew"}""")]
    [InlineData("[]")]
    [InlineData("{ half")]
    public void A_broken_journal_never_keeps_Cuebot_from_starting(string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_install.StatePath)!);
        File.WriteAllText(_install.StatePath, json);
        Assert.False(Begin("1.2.0", ["--rolled-back-from", "1.3.0"]));
        Assert.Empty(_install.HelperRuns);
    }

    [Fact]
    public void Switches_are_parsed_and_left_out_of_restarts()
    {
        var options = StartupOptions.Parse(["--after-update", "1.1.0", "--profile", "A"]);
        Assert.Equal(("1.1.0", "A"), (options.AfterUpdate, options.Profile));
        Assert.Equal(["--profile", "A"], UpdateHelper.LaunchArguments(["--after-update", "1.1.0", "--profile", "A", "--rolled-back-from=1.2.0", "--minimized"]));
    }
}

public sealed class AfterStreamTimerTests
{
    private DateTimeOffset _now = new(2026, 12, 1, 20, 0, 0, TimeSpan.Zero);
    private readonly AfterStreamTimer _timer;

    public AfterStreamTimerTests() => _timer = new AfterStreamTimer(() => _now);

    private AfterStreamPhase Run(TimeSpan time, LiveState live = LiveState.NotLive, bool idle = true)
    {
        for (var t = TimeSpan.Zero; t < time; t += TimeSpan.FromSeconds(1))
        {
            _now = _now.AddSeconds(1);
            _timer.Tick(live, idle);
        }
        return _timer.Phase;
    }

    [Fact]
    public void Waits_ten_quiet_minutes_then_counts_down()
    {
        _timer.Arm(skipCountdown: false);
        Assert.Equal(AfterStreamPhase.Waiting, Run(TimeSpan.FromHours(2), LiveState.Live));
        Assert.Equal(AfterStreamPhase.Waiting, Run(TimeSpan.FromSeconds(599)));
        Assert.Equal(AfterStreamPhase.Countdown, Run(TimeSpan.FromSeconds(3)));
        Assert.InRange(_timer.SecondsLeft, 58, 60);
        Assert.Equal(AfterStreamPhase.Countdown, Run(TimeSpan.FromSeconds(55)));
        Assert.Equal(AfterStreamPhase.Due, Run(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void Going_live_or_losing_every_signal_starts_over()
    {
        _timer.Arm(false);
        Run(TimeSpan.FromMinutes(9));
        Run(TimeSpan.FromSeconds(2), LiveState.Live);
        Assert.Equal(AfterStreamPhase.Waiting, Run(TimeSpan.FromMinutes(9)));
        Assert.Equal(AfterStreamPhase.Countdown, Run(TimeSpan.FromSeconds(65)));
        Assert.Equal(AfterStreamPhase.Waiting, Run(TimeSpan.FromSeconds(1), LiveState.Live));   // in the countdown too
        Assert.Equal(AfterStreamPhase.Waiting, Run(TimeSpan.FromHours(3), LiveState.Unknown));
        Assert.Equal(AfterStreamPhase.Waiting, Run(TimeSpan.FromMinutes(5)));
    }

    [Fact]
    public void A_busy_Cuebot_and_a_sleeping_computer_wait()
    {
        _timer.Arm(false);
        Assert.Equal(AfterStreamPhase.Waiting, Run(TimeSpan.FromMinutes(30), idle: false));
        Assert.Equal(AfterStreamPhase.Countdown, Run(TimeSpan.FromSeconds(2)));
        Assert.Equal(AfterStreamPhase.Countdown, Run(TimeSpan.FromSeconds(90), idle: false));   // an action began
        _now = _now.AddHours(8);   // asleep
        Assert.Equal(AfterStreamPhase.Waiting, _timer.Tick(LiveState.NotLive, true));
        Assert.Equal(AfterStreamPhase.Waiting, Run(TimeSpan.FromMinutes(9)));
    }

    [Fact]
    public void Automatic_updates_skip_the_countdown_and_cancel_stops()
    {
        _timer.Arm(skipCountdown: true);
        Assert.Equal(AfterStreamPhase.Due, Run(TimeSpan.FromSeconds(602)));
        _timer.Arm(false);
        Run(TimeSpan.FromSeconds(610));
        _timer.Cancel();
        Assert.Equal(AfterStreamPhase.Off, Run(TimeSpan.FromHours(1)));
    }

    [Fact]
    public void Live_comes_from_every_signal_and_unknown_is_not_offline()
    {
        Assert.Equal(LiveState.Unknown, LiveReading.From([], [("Twitch", null)], []).State);
        Assert.Equal(LiveState.NotLive, LiveReading.From([], [("Twitch", false), ("Kick", null)], []).State);
        Assert.Equal(LiveState.NotLive, LiveReading.From([], [], [("OBS", false)]).State);
        Assert.Equal("Twitch", LiveReading.From(["Twitch"], [("Twitch", null)], []).Where);   // still live while Twitch reconnects
        Assert.Equal("Kick, OBS", LiveReading.From([], [("Kick", true)], [("OBS", true)]).Where);
        Assert.True(LiveReading.From([], [("Twitch", false)], [("Meld Studio", true)]).IsLive);
    }
}
