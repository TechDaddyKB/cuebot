using System.Diagnostics;
using System.IO.Compression;
using System.Security.AccessControl;
using System.Security.Principal;
using Cuebot.Core.Transfer.Profile;
using static Cuebot.Tests.Transfer.Profile.ProfileIntegrationTests;

namespace Cuebot.Tests.Transfer.Profile;

public sealed class ProfileBoundaryTests
{
    [Theory]
    [InlineData("truncated", SourceProfileFailure.Damaged)]
    [InlineData("duplicate", SourceProfileFailure.Unsafe)]
    [InlineData("path", SourceProfileFailure.Unsafe)]
    [InlineData("padding", SourceProfileFailure.TooLarge)]
    [InlineData("future", SourceProfileFailure.TooNew)]
    [InlineData("legacy", SourceProfileFailure.TooOld)]
    public async Task Rejected_variants_leave_nothing(string variant, SourceProfileFailure failure)
    {
        using var f = new SourceFixture();
        var source = ProfileMaker.Write(f.Folder, new(Truncated: variant == "truncated", Duplicate: variant == "duplicate",
            Traversal: variant == "path", HighCompression: variant == "padding", Version: variant switch { "future" => 9, "legacy" => 6, _ => 8 }));
        var error = await Assert.ThrowsAsync<SourceProfileException>(() => f.Reader().ReadAsync(source.BackupPath));
        Assert.Equal(failure, error.Failure);
        var visible = error + string.Join('\n', f.Log.Recent());
        Assert.DoesNotContain(source.Secrets.Values.Concat(source.PrivateMarkers), s => visible.Contains(s, StringComparison.Ordinal));
        f.AssertNothingLeft();
    }

    [Fact]
    public async Task Extra_entries_count_toward_the_total_and_nested_archives_are_never_opened()
    {
        using var f = new SourceFixture();
        f.Write();
        var bytes = new FileInfo(f.SettingsPath).Length + new FileInfo(f.DatabasePath).Length;
        var path = f.Backup(z =>
        {
            using var nested = new ZipArchive(z.CreateEntry("more.zip").Open(), ZipArchiveMode.Create);
            using var writer = nested.CreateEntry("inside").Open();
            writer.Write(new byte[65536]);
        });
        var error = await Assert.ThrowsAsync<SourceProfileException>(() => f.Reader(new() { TotalBytes = bytes }).ReadAsync(path));
        Assert.Equal(SourceProfileFailure.TooLarge, error.Failure);
        f.AssertNothingLeft();
        using var p = await f.Reader(new() { TotalBytes = bytes + 1024 }).ReadAsync(path);
        Assert.Equal(8, p.Info.SettingsVersion);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Header_sizes_must_agree(bool central)
    {
        using var f = new SourceFixture();
        f.Write();
        var path = f.Backup();
        var bytes = File.ReadAllBytes(path);
        var offset = central ? bytes.AsSpan().IndexOf("PK\u0001\u0002"u8) + 24 : 22;
        bytes[offset] ^= 1;
        File.WriteAllBytes(path, bytes);
        await Assert.ThrowsAsync<SourceProfileException>(() => f.Reader().ReadAsync(path));
        f.AssertNothingLeft();
    }

    [Fact]
    public async Task Huge_and_invalid_rows_do_not_hide_the_good_ones()
    {
        using var f = new SourceFixture();
        f.AddViewer("10", "valid");
        f.Viewers.Add((Guid.NewGuid().ToString(), null, new string('x', 2_000_000)));
        f.Viewers.Add((Guid.NewGuid().ToString(), null, new string('[', 300) + new string(']', 300)));
        f.Quotes.Add((1, new byte[] { 0xff, 0xfe }, null, null));
        f.Quotes.Add((2, "ok", null, null));
        f.Write();
        using var p = await f.Reader(new() { RowBytes = 4096 }).ReadAsync(f.Folder);
        Assert.Single(p.Viewers);
        Assert.Single(p.Quotes);
        Assert.Equal(2, p.Report[SourceSection.Viewers].Skipped);
        Assert.Equal(1, p.Report[SourceSection.Quotes].Skipped);
    }

    [Fact]
    public async Task Quote_budget_includes_optional_text_and_utf8_bytes()
    {
        using var f = new SourceFixture();
        f.Quotes.Add((1, "🌱", "Garden", null));
        var error = await Assert.ThrowsAsync<SourceProfileException>(() => f.ReadAsync(new() { QuoteBytes = 9 }));
        Assert.Equal(SourceProfileFailure.TooLarge, error.Failure);
        f.AssertNothingLeft();
    }

    [Fact]
    public async Task Declared_database_size_is_not_an_allocation_request()
    {
        using var f = new SourceFixture();
        f.Write();
        var bytes = File.ReadAllBytes(f.DatabasePath);
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(bytes.AsSpan(28), int.MaxValue);
        File.WriteAllBytes(f.DatabasePath, bytes);
        var error = await Assert.ThrowsAsync<SourceProfileException>(() => f.Reader().ReadAsync(f.Folder));
        Assert.Equal(SourceProfileFailure.Damaged, error.Failure);
        f.AssertNothingLeft();
    }

    [Fact]
    public async Task Cancellation_after_the_last_row_still_discards_the_copy()
    {
        using var f = new SourceFixture();
        var source = ProfileMaker.Write(f.Folder);
        using var stop = new CancellationTokenSource();
        var progress = new ProgressSink(p => { if (p.Stage == SourceReadStage.PendingViewers && p.Done == 1) stop.Cancel(); });
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => f.Reader().ReadAsync(source.BackupPath, progress, stop.Token));
        f.AssertNothingLeft();
    }

    [Fact]
    public async Task Full_disk_has_a_safe_error()
    {
        if (!OperatingSystem.IsLinux() || !File.Exists("/dev/full")) return;
        await using var full = new FileStream("/dev/full", FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 1);
        var error = await Assert.ThrowsAsync<SourceProfileException>(() => SourceFiles.WriteAsync(full, new byte[256], default).AsTask());
        Assert.Equal(SourceProfileFailure.NoWorkingCopy, error.Failure);
        Assert.Contains("free space", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Buffered_viewer_write_reports_a_full_disk_even_at_dispose()
    {
        if (!OperatingSystem.IsLinux() || !File.Exists("/dev/full")) return;
        using var full = new FileStream("/dev/full", FileMode.Open, FileAccess.Write, FileShare.ReadWrite, 1);
        var error = Assert.Throws<SourceProfileException>(() => SourceViewerFile.WriteTo(full, writer => writer.Write("sample")));
        Assert.Equal(SourceProfileFailure.NoWorkingCopy, error.Failure);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Windows_limits_access_to_the_reader_and_system(bool existingRoot)
    {
        if (!OperatingSystem.IsWindows()) return;
        using var f = new SourceFixture();
        if (existingRoot) Directory.CreateDirectory(f.WorkRoot);
        using var profile = await f.ReadAsync();
        using var identity = WindowsIdentity.GetCurrent();
        var system = new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null);
        foreach (var directory in Directory.GetDirectories(f.WorkRoot).Append(f.WorkRoot))
        {
            var acl = new DirectoryInfo(directory).GetAccessControl(AccessControlSections.Access);
            Assert.True(acl.AreAccessRulesProtected);
            var ownerAllowed = false;
            foreach (FileSystemAccessRule rule in acl.GetAccessRules(true, true, typeof(SecurityIdentifier)))
            {
                if (rule.AccessControlType != AccessControlType.Allow) continue;
                if (rule.IdentityReference.Equals(identity.User)) ownerAllowed = true;
                else Assert.Equal(system, rule.IdentityReference);
            }
            Assert.True(ownerAllowed);
        }
    }

    [Fact]
    public async Task A_killed_copy_owner_releases_its_lock_for_startup_cleanup()
    {
        if (!OperatingSystem.IsLinux() || !File.Exists("/usr/bin/flock")) return;
        using var f = new SourceFixture();
        var source = ProfileMaker.Write(f.Folder);
        var path = Directory.CreateDirectory(Path.Combine(f.WorkRoot, Guid.NewGuid().ToString("N"))).FullName;
        File.Copy(source.SettingsPath, Path.Combine(path, SourceFiles.Settings));
        File.Copy(source.DatabasePath, Path.Combine(path, SourceFiles.Database));
        using var child = Process.Start(new ProcessStartInfo("/usr/bin/flock")
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            ArgumentList = { "--no-fork", path + ".lock", "/bin/sh", "-c", "echo ready; read answer" },
        })!;
        try
        {
            Assert.Equal("ready", await child.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal(0, f.Reader().CleanUp());
        }
        finally
        {
            if (!child.HasExited) child.Kill();
            await child.WaitForExitAsync();
        }
        Assert.Equal(1, f.Reader().CleanUp());
        f.AssertNothingLeft();
    }
}
