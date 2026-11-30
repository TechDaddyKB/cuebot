using Cuebot.App.Shell;

namespace Cuebot.UiTests;

public class SystemProgramsTests
{
    [Fact]
    public void Finds_programs_only_in_absolute_folders_and_only_executable_ones()
    {
        if (OperatingSystem.IsWindows()) return;   // the PATH is only searched on Linux
        var root = Directory.CreateTempSubdirectory("cuebot-path-").FullName;
        try
        {
            var name = "cuebot-" + Guid.NewGuid().ToString("N");
            string Make(string folder, UnixFileMode mode)
            {
                var file = Path.Combine(Directory.CreateDirectory(Path.Combine(root, folder)).FullName, name);
                File.WriteAllText(file, "");
                File.SetUnixFileMode(file, mode);
                return file;
            }
            var relative = Path.GetRelativePath(Directory.GetCurrentDirectory(), Path.Combine(root, "good"));
            var plain = Make("plain", UnixFileMode.UserRead);
            var good = Make("good", UnixFileMode.UserRead | UnixFileMode.UserExecute);

            Assert.Null(SystemPrograms.FindOnPath(name, $":.:{relative}:{Path.GetDirectoryName(plain)}"));
            Assert.Equal(good, SystemPrograms.FindOnPath(name, $".::{relative}:{Path.GetDirectoryName(plain)}:{Path.GetDirectoryName(good)}"));
            Assert.Null(SystemPrograms.FindOnPath(name, null));
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void The_opener_is_a_full_path() => Assert.True(SystemPrograms.Opener() is not { } opener || Path.IsPathFullyQualified(opener));
}
