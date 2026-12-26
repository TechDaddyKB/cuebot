using Cuebot.App.Platform;
using Cuebot.App.Updates;

namespace Cuebot.UiTests.Platform;

public sealed class LinuxDesktopEntryTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("cuebot-desktop-entry").FullName;
    private readonly Dictionary<string, string?> _env = [];

    public LinuxDesktopEntryTests()
    {
        Directory.CreateDirectory(BaseDirectory);
        File.Copy(PackagedEntry, Path.Combine(AppDir, "io.github.cuebot.Cuebot.desktop"));
        File.WriteAllBytes(Path.Combine(AppDir, "io.github.cuebot.Cuebot.png"), [1, 2, 3]);
        _env["APPDIR"] = AppDir;
        _env["XDG_DATA_HOME"] = Path.Combine(_root, "data");
        _env["APPIMAGE"] = NewAppImage("Cuebot-x86_64.AppImage");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private string AppDir => Path.Combine(_root, "mount");
    private string BaseDirectory => Path.Combine(AppDir, "usr", "lib", "cuebot");
    private string Applications => Path.Combine(_root, "data", "applications");
    private string Entry => Path.Combine(Applications, "io.github.cuebot.Cuebot.AppImage.desktop");
    private string Icon => Path.Combine(_root, "data", "icons", "hicolor", "256x256", "apps", "io.github.cuebot.Cuebot.AppImage.png");

    private static string PackagedEntry
    {
        get
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Cuebot.slnx"))) dir = dir.Parent;
            return Path.Combine(dir!.FullName, "packaging", "linux", "io.github.cuebot.Cuebot.desktop");
        }
    }

    private string NewAppImage(string name)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllText(path, "");
        return path;
    }

    private string? Refresh(PackageKind package = PackageKind.AppImage, string? baseDirectory = null) =>
        LinuxDesktopEntry.Refresh(package, _env.GetValueOrDefault, baseDirectory ?? BaseDirectory);

    [Fact]
    public void Packages_name_their_window_after_their_desktop_file()
    {
        Assert.Equal(Path.GetFileNameWithoutExtension(PackagedEntry), LinuxDesktopEntry.AppIdFor(PackageKind.Flatpak));
        Assert.Equal(LinuxDesktopEntry.PackageId, LinuxDesktopEntry.AppIdFor(PackageKind.SystemPackage));
        Assert.Contains($"StartupWMClass={LinuxDesktopEntry.PackageId}", File.ReadAllLines(PackagedEntry));
        Assert.Equal(Path.GetFileNameWithoutExtension(Entry), LinuxDesktopEntry.AppIdFor(PackageKind.AppImage));
    }

    [Fact]
    public void An_appimage_adds_its_desktop_file_and_icon()
    {
        Assert.SkipWhen(OperatingSystem.IsWindows(), "Linux paths");
        Assert.Null(Refresh());

        var lines = File.ReadAllLines(Entry);
        Assert.Equal("[Desktop Entry]", lines[0]);
        Assert.Contains("Name=Cuebot", lines);
        Assert.Contains($"Exec=\"{_env["APPIMAGE"]}\"", lines);
        Assert.Contains($"TryExec={_env["APPIMAGE"]}", lines);
        Assert.Contains("Icon=io.github.cuebot.Cuebot.AppImage", lines);
        Assert.Contains("StartupWMClass=io.github.cuebot.Cuebot.AppImage", lines);
        Assert.DoesNotContain("NoDisplay=true", lines);
        Assert.Single(lines, l => l.StartsWith("Exec=", StringComparison.Ordinal));
        Assert.Equal([1, 2, 3], File.ReadAllBytes(Icon));
        Assert.Single(Directory.GetFiles(Applications));   // no temporary file left
    }

    [Fact]
    public void It_follows_the_appimage_and_a_new_icon_but_is_otherwise_not_rewritten()
    {
        Refresh();
        var before = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(Entry, before);
        Refresh();
        Assert.Equal(before, File.GetLastWriteTimeUtc(Entry));

        _env["APPIMAGE"] = NewAppImage("moved.AppImage");
        File.WriteAllBytes(Path.Combine(AppDir, "io.github.cuebot.Cuebot.png"), [4]);
        Assert.Null(Refresh());
        Assert.Contains("moved.AppImage", File.ReadAllText(Entry));
        Assert.DoesNotContain("Cuebot-x86_64.AppImage", File.ReadAllText(Entry));
        Assert.Equal([4], File.ReadAllBytes(Icon));
    }

    [Fact]
    public void A_percent_sign_in_the_path_starts_through_env()
    {
        _env["APPIMAGE"] = NewAppImage("100%.AppImage");
        Refresh();
        Assert.Contains(File.ReadAllLines(Entry), l => l.StartsWith("Exec=env \"", StringComparison.Ordinal) && l.EndsWith("100%%.AppImage\"", StringComparison.Ordinal));
    }

    [Fact]
    public void Files_it_did_not_write_are_left_alone()
    {
        Directory.CreateDirectory(Applications);
        File.WriteAllText(Entry, "[Desktop Entry]\nName=Mine\n");
        Assert.Null(Refresh());
        Assert.Equal("[Desktop Entry]\nName=Mine\n", File.ReadAllText(Entry));
        Assert.False(File.Exists(Icon));

        File.Delete(Entry);
        Directory.CreateDirectory(Path.GetDirectoryName(Icon)!);
        File.WriteAllBytes(Icon, [9]);
        Assert.Null(Refresh());
        Assert.True(File.Exists(Entry));
        Assert.Equal([9], File.ReadAllBytes(Icon));
    }

    [Fact]
    public void It_stays_out_of_the_menu_when_a_tool_already_added_the_appimage()
    {
        Directory.CreateDirectory(Applications);
        File.WriteAllText(Path.Combine(Applications, "cuebot.desktop"), $"[Desktop Entry]\nExec=env A=b {_env["APPIMAGE"]} %U\n");
        Assert.Null(Refresh());
        Assert.Contains("NoDisplay=true", File.ReadAllLines(Entry));
    }

    [Fact]
    public void Nothing_is_written_for_other_packages_or_another_programs_appimage()
    {
        Assert.Null(Refresh(PackageKind.Flatpak));
        Assert.Null(Refresh(baseDirectory: Path.Combine(_root, "elsewhere")));   // APPIMAGE inherited from another AppImage
        _env["APPIMAGE"] = Path.Combine(_root, "gone.AppImage");
        Assert.Null(Refresh());
        Assert.False(Directory.Exists(Path.Combine(_root, "data")));
    }

    [Fact]
    public void Without_a_usable_data_home_it_uses_the_home_folder()
    {
        _env["XDG_DATA_HOME"] = "relative";
        _env["HOME"] = Path.Combine(_root, "home");
        Assert.Null(Refresh());
        Assert.True(File.Exists(Path.Combine(_root, "home", ".local", "share", "applications", Path.GetFileName(Entry))));
    }

    [Fact]
    public void A_failure_is_reported_and_never_thrown()
    {
        File.WriteAllText(Path.Combine(_root, "data"), "a file where the folder should be");
        Assert.NotNull(Refresh());
    }

    [Theory]
    [InlineData("/home/me/My Apps/Cuebot.AppImage", "\"/home/me/My Apps/Cuebot.AppImage\"")]
    [InlineData("/a/100%/$x`\"", "\"/a/100%%/\\\\$x\\\\`\\\\\"\"")]
    [InlineData("/a\\b", "\"/a\\\\\\\\b\"")]
    public void Exec_paths_are_quoted(string path, string expected) => Assert.Equal(expected, LinuxDesktopEntry.QuoteExec(path));
}
