using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using Cuebot.App.Shell;
using Cuebot.App.Updates;
using Cuebot.Core;
using Cuebot.Update.Proof;
using Cuebot.Update.Release;

namespace Cuebot.Update.EndToEnd.Tests;

public sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute() => Skip = OperatingSystem.IsLinux() ? null : "Linux only";
}

public sealed class LinuxTheoryAttribute : TheoryAttribute
{
    public LinuxTheoryAttribute() => Skip = OperatingSystem.IsLinux() ? null : "Linux only";
}

public sealed class MacFactAttribute : FactAttribute
{
    public MacFactAttribute() => Skip = OperatingSystem.IsMacOS() ? null : "macOS only";
}

public sealed class MacTheoryAttribute : TheoryAttribute
{
    public MacTheoryAttribute() => Skip = OperatingSystem.IsMacOS() ? null : "macOS only";
}

public sealed class WindowsFactAttribute : FactAttribute
{
    public WindowsFactAttribute() => Skip = OperatingSystem.IsWindows() ? null : "Windows only";
}

/// <summary>On Windows this writes into the user's own RunOnce: only on a runner, or where somebody says so.</summary>
public sealed class LoginFactAttribute : FactAttribute
{
    public LoginFactAttribute() => Skip = !OperatingSystem.IsWindows() || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") == "true"
        || Environment.GetEnvironmentVariable("CUEBOT_TEST_RUNONCE") == "1" ? null : "Writes RunOnce; set CUEBOT_TEST_RUNONCE=1 to allow it";
}

/// <summary>The real helper, published once for all tests as the packages have it.</summary>
public sealed class PublishedHelper
{
    public PublishedHelper()
    {
        if (Environment.GetEnvironmentVariable("CUEBOT_TEST_HELPER") is { Length: > 0 } ready)
        {
            File = ready;
            return;
        }
        var root = AppContext.BaseDirectory;
        while (!System.IO.File.Exists(Path.Combine(root, "Cuebot.slnx"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("Not in the repository");
        var folder = Directory.CreateTempSubdirectory("cuebot-e2e-helper-").FullName;
        var arm = RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "arm64" : "x64";
        if (OperatingSystem.IsWindows())
        {
            // As tools/publish.ps1 does: Native AOT where the C++ tools are, else a trimmed single file.
            string[] common = ["publish", Path.Combine(root, "src", "Cuebot.Update", "Cuebot.Update.csproj"), "-c", "Release", "-r", "win-" + arm, "-p:DebugType=none", "-o", folder];
            var (code, output) = Run("dotnet", [.. common, "-p:CuebotHelperAot=true"]);
            if (code != 0) (code, output) = Run("dotnet", [.. common, "-p:CuebotHelperAot=false"]);
            if (code != 0) throw new InvalidOperationException("Publishing the helper failed:\n" + output);
        }
        else
        {
            var (code, output) = Run(Path.Combine(root, "tools", "publish-helper.sh"), [$"{(OperatingSystem.IsMacOS() ? "osx" : "linux")}-{arm}", folder]);
            if (code != 0) throw new InvalidOperationException("publish-helper.sh failed:\n" + output);
        }
        File = Path.Combine(folder, UpdatePaths.HelperFileName);
    }

    public string File { get; } = "";

    private static (int Code, string Output) Run(string file, string[] args)
    {
        var info = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in args) info.ArgumentList.Add(a);
        // The test runner's own MSBuild settings must not leak into the publish.
        foreach (var name in info.Environment.Keys.Where(k => k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToArray()) info.Environment.Remove(name);
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + error.Result);
    }
}

public enum Shape { Folder, AppImage, MacApp }

/// <summary>
/// A scratch computer: a program folder with fake versions, a data folder, and a server with signed releases. Its folders
/// have spaces and letters outside ASCII, as people's do.
/// </summary>
public sealed class Install : IDisposable
{
    private static readonly byte[] Key = UpdateSignature.NewPrivateKey();   // thrown away with the test run
    private static readonly string Exe = OperatingSystem.IsWindows() ? ".exe" : "";
    private readonly string _helper;
    private readonly LocalServer _server = new();
    public Dictionary<string, byte[]> Files { get; } = [];

    public Install(string helper, Shape shape = Shape.Folder)
    {
        _helper = helper;
        Shape = shape;
        Root = Path.Combine(Path.GetTempPath(), $"cbe Übung {Guid.NewGuid().ToString("N")[..6]}");
        Directory.CreateDirectory(Path.Combine(Root, "home"));
        Data = Directory.CreateDirectory(Path.Combine(Root, "Daten ñ")).FullName;
        Apps = Directory.CreateDirectory(Path.Combine(Root, "Programme ü")).FullName;
        File.WriteAllText(Path.Combine(Data, "actions.json"), "mine");
        Target = Path.Combine(Apps, shape switch
        {
            Shape.AppImage => "Cuebot.AppImage",
            Shape.MacApp => "Cuebot.app",
            _ => OperatingSystem.IsWindows() ? "Cuebot" : "Cuebot-1.1.0-linux-x64",
        });
        if (shape == Shape.AppImage) WriteAppImage(Target, "1.1.0", "healthy");
        else WriteFolder(Target, "1.1.0", "healthy");
    }

    public Shape Shape { get; }
    public string Root { get; }
    public string Apps { get; }
    public string Data { get; }
    public string Target { get; }
    private string ProgramIn(string root) => Shape == Shape.MacApp ? Path.Combine(root, "Contents", "MacOS") : OperatingSystem.IsWindows() ? root : Path.Combine(root, "lib");
    public string Lib => ProgramIn(Target);
    private UpdateKind Kind => Shape switch { Shape.AppImage => UpdateKind.AppImage, Shape.MacApp => UpdateKind.MacApp, _ => UpdateKind.Folder };
    public string Previous => UpdatePaths.PreviousFor(Target, Kind);
    public string Staged => UpdatePaths.StagedFor(Target, Kind);
    public string Failed => UpdatePaths.FailedFor(Target, Kind, "1.2.0");
    public UpdateStateStore Store => UpdateStateStore.ForData(Data);
    public UpdateState State => Store.Read() ?? throw new InvalidOperationException("no state");

    /// <summary>Empty while a restore swaps the file in, which is when a waiting test may look.</summary>
    public string Actions
    {
        get
        {
            try { return File.ReadAllText(Path.Combine(Data, "actions.json")); }
            catch (Exception ex) when (ex is FileNotFoundException or UnauthorizedAccessException or IOException) { return ""; }
        }
    }

    public string[] Siblings => [.. Directory.EnumerateFileSystemEntries(Apps).Select(p => Path.GetFileName(p)).Where(n => !n.EndsWith(".update-lock", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    /// <summary>The helper holds its log while it works: waits for it.</summary>
    public string HelperLog
    {
        get
        {
            for (var n = 0; ; n++)
            {
                try { return File.Exists(UpdatePaths.LogFile(Data)) ? File.ReadAllText(UpdatePaths.LogFile(Data)) : ""; }
                catch (IOException) when (n < 1800) { Thread.Sleep(50); }
            }
        }
    }

    /// <summary>No Cuebot runs on the data folder any more.</summary>
    public void WaitClosed()
    {
        for (var n = 0; n < 600; n++)
        {
            using var free = SingleInstance.TryAcquire(Data);
            if (free is not null) return;
            Thread.Sleep(50);
        }
        Assert.Fail("Cuebot did not close");
    }

    private static string Programs => Path.Combine(AppContext.BaseDirectory, "e2ecuebot" + Exe);
    private static string Launcher => Path.Combine(AppContext.BaseDirectory, "launcher");

    // ---- versions ----

    private string Script(string version, string behaviour) =>
        // exec keeps the process id, so the helper watches the very process it started. A real AppImage sets APPIMAGE too.
        $"#!/bin/sh\n# {version}\n" + (Shape == Shape.AppImage ? "export APPIMAGE=\"$0\"\n" : "") +
        $"exec '{Programs}' app \"$(dirname \"$0\")\" {version} {behaviour} '{Data}' \"$@\"\n";

    private static string RuntimeFile => OperatingSystem.IsWindows() ? "coreclr.dll" : OperatingSystem.IsMacOS() ? "libcoreclr.dylib" : "libcoreclr.so";

    private IEnumerable<(string Name, byte[] Content, bool Executable)> ProgramFilesOf(string version, string behaviour)
    {
        var files = new List<(string Name, byte[] Content, bool Executable)>
        {
            ("cuebot-update" + Exe, File.ReadAllBytes(_helper), true),
            (RuntimeFile, [1], false),
            ("version.txt", Encoding.UTF8.GetBytes(version), false),
        };
        if (OperatingSystem.IsWindows())
        {
            foreach (var file in Directory.GetFiles(Launcher)) files.Add((Path.GetFileName(file), File.ReadAllBytes(file), true));
            files.Add(("launch.txt", Encoding.UTF8.GetBytes(string.Join('\n', Programs, version, behaviour, Data)), false));
        }
        else
        {
            files.Add(("Cuebot", Encoding.UTF8.GetBytes(Script(version, behaviour)), true));
            files.Add(("Cuebot.dll", "x"u8.ToArray(), false));
        }
        var list = files.Select(f => f.Name).Append(ProgramFiles.ListName).Append("../share/LICENSE");
        files.Add((ProgramFiles.ListName, Encoding.UTF8.GetBytes(string.Join('\n', list) + "\n"), false));
        return files;
    }

    private IEnumerable<(string Name, byte[] Content, bool Executable)> FolderFiles(string version, string behaviour)
    {
        var program = ProgramFilesOf(version, behaviour);
        if (Shape == Shape.MacApp)
            return program.Select(f => ("Contents/MacOS/" + f.Name, f.Content, f.Executable)).Append(("Contents/Info.plist", Encoding.UTF8.GetBytes(
                "<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<plist version=\"1.0\"><dict><key>CFBundleIdentifier</key><string>test.cuebot.e2e</string>" +
                $"<key>CFBundleExecutable</key><string>Cuebot</string><key>CFBundlePackageType</key><string>APPL</string><key>CFBundleShortVersionString</key><string>{version}</string></dict></plist>\n"), false));
        if (OperatingSystem.IsWindows()) return program;
        return program.Select(f => ("lib/" + f.Name, f.Content, f.Executable)).Append(("share/LICENSE", "MIT"u8.ToArray(), false));
    }

    private const UnixFileMode Executable = (UnixFileMode)0b111_101_101;

    private void WriteFolder(string folder, string version, string behaviour)
    {
        foreach (var (name, content, executable) in FolderFiles(version, behaviour))
        {
            var path = Path.Combine(folder, name.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, content);
            if (executable && !OperatingSystem.IsWindows()) File.SetUnixFileMode(path, Executable);
        }
        if (Shape == Shape.MacApp) Process.Start("/usr/bin/codesign", ["--force", "--deep", "--sign", "-", folder]).WaitForExit();
    }

    private void WriteAppImage(string file, string version, string behaviour)
    {
        File.WriteAllText(file, Script(version, behaviour));
        if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(file, Executable);
    }

    /// <summary>Where an AppImage's own files (and the helper) are while it runs.</summary>
    private string Mount
    {
        get
        {
            var mount = Directory.CreateDirectory(Path.Combine(Root, "mount")).FullName;
            File.Copy(_helper, Path.Combine(mount, UpdatePaths.HelperFileName), overwrite: true);
            return mount;
        }
    }

    private string AssetName(string version) => Shape switch
    {
        Shape.AppImage => "Cuebot-x86_64.AppImage",
        Shape.MacApp => "Cuebot-macos-x64.dmg",
        _ => OperatingSystem.IsWindows() ? "Cuebot-win-x64.zip" : $"Cuebot-{version}-linux-x64.tar.gz",
    };

    public byte[] Package(string version, string behaviour)
    {
        if (Shape == Shape.AppImage) return Encoding.UTF8.GetBytes(Script(version, behaviour));
        var stream = new MemoryStream();
        if (Shape == Shape.MacApp)
        {
            var folder = Directory.CreateDirectory(Path.Combine(Root, "image " + version)).FullName;
            WriteFolder(Path.Combine(folder, "Cuebot.app"), version, behaviour);
            var dmg = Path.Combine(Root, $"image {version}.dmg");
            using var make = Process.Start("/usr/bin/hdiutil", ["create", "-quiet", "-volname", "Cuebot " + version, "-srcfolder", folder, "-fs", "HFS+", "-format", "UDZO", "-ov", dmg]);
            make.WaitForExit();
            Assert.Equal(0, make.ExitCode);
            return File.ReadAllBytes(dmg);
        }
        if (OperatingSystem.IsWindows())
        {
            using var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
            foreach (var (name, content, _) in FolderFiles(version, behaviour))
            {
                using var entry = zip.CreateEntry(name).Open();
                entry.Write(content);
            }
            zip.Dispose();
            return stream.ToArray();
        }
        using (var gzip = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gzip))
            foreach (var (name, content, executable) in FolderFiles(version, behaviour))
                tar.WriteEntry(new PaxTarEntry(TarEntryType.RegularFile, $"Cuebot-{version}-linux-x64/{name}")
                {
                    DataStream = new MemoryStream(content),
                    Mode = executable ? Executable : (UnixFileMode)0b110_100_100,
                });
        return stream.ToArray();
    }

    /// <summary>Publishes a signed release as the newest one.</summary>
    public void Release(string version, string behaviour)
    {
        var dir = Directory.CreateTempSubdirectory("cuebot-e2e-release-").FullName;
        var name = AssetName(version);
        File.WriteAllBytes(Path.Combine(dir, name), Package(version, behaviour));
        var v = SemVersion.Parse(version);
        var manifest = ReleaseBuilder.Manifest(v, DateTimeOffset.UtcNow, null, Directory.GetFiles(dir));
        Put($"{UpdateFeed.BaseUrl}v{version}/{ReleaseManifest.FileName}", manifest, UpdateSignature.ReleaseContext("stable", version));
        Files[Local(UpdateFeed.AssetUri(v, name).AbsoluteUri)] = File.ReadAllBytes(Path.Combine(dir, name));
        Directory.Delete(dir, recursive: true);
        Put(UpdateFeed.BaseUrl + "stable.json", ReleaseBuilder.Index(new ChannelIndex(1, DateTimeOffset.UtcNow, "stable", v, 100, null, [])), UpdateSignature.IndexContext("stable"));
    }

    private void Put(string url, byte[] content, string context)
    {
        Files[Local(url)] = content;
        Files[Local(url + ".sig")] = Encoding.ASCII.GetBytes(UpdateSignature.Sign(Key, context, content));
    }

    public static string Local(string url) => url["https:/".Length..];

    // ---- running ----

    /// <summary>Where the helper would write its login entry: never the real desktop's folder (but RunOnce on Windows).</summary>
    public string Autostart => OperatingSystem.IsMacOS() ? Path.Combine(Root, "home", "Library", "LaunchAgents") : Path.Combine(Root, "home", ".config", "autostart");

    public Dictionary<string, string> Extra { get; } = [];

    public (int Code, string Output) Run(string file, IEnumerable<string> args)
    {
        var info = new ProcessStartInfo(file) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
        info.Environment["HOME"] = Path.Combine(Root, "home");
        info.Environment["XDG_CONFIG_HOME"] = Path.Combine(Root, "home", ".config");
        info.Environment["XDG_DATA_HOME"] = Path.Combine(Root, "home", ".local", "share");
        foreach (var (name, value) in Extra) info.Environment[name] = value;
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        Assert.True(process.WaitForExit(120_000), "it did not end");
        return (process.ExitCode, process.ExitCode == 0 ? "" : output.Result.Trim());   // the helper inherits the pipe: read it only on failure
    }

    /// <summary>The installed Cuebot finds, checks, downloads and stages the update and hands over; returns when it has quit.</summary>
    public (int Code, string Output) Update(params string[] how)
    {
        foreach (var (path, content) in Files) _server.Files[path] = () => content;
        var appImage = Shape == Shape.AppImage;
        return Run(Programs, ["update", appImage ? Mount : Lib, appImage ? Target : Path.Combine(Lib, "Cuebot" + Exe), appImage ? Target : "", "1.1.0", Data, _server.Url,
            Convert.ToBase64String(UpdateSignature.PublicKeyOf(Key)), .. how]);
    }

    public (int Code, string Output) GoBack(bool restore) => Run(Programs, ["go-back", Lib, Path.Combine(Lib, "Cuebot" + Exe), "1.2.0", Data, restore ? "restore" : "keep"]);

    /// <summary>The streamer opens Cuebot from a program folder.</summary>
    public int Open(string folder) => Run(Path.Combine(ProgramIn(folder), "Cuebot" + Exe), []).Code;

    /// <summary>The helper's own code, killed at a point as by a power cut.</summary>
    public int KilledHelper(string point, bool login = false) =>
        Run(Path.Combine(AppContext.BaseDirectory, "fakecuebot" + Exe), [login ? "host-login" : "host", point, "apply", Store.Path]).Code;

    /// <summary>Waits until the helper is done and the state is this.</summary>
    public void Wait(UpdatePhase phase, int seconds = 120)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        var ended = DateTime.MaxValue;   // since when it is over, with another result
        while (DateTime.UtcNow < until && DateTime.UtcNow - ended < TimeSpan.FromSeconds(15))
        {
            var over = Store.TryRead(out var state) && HelperLog.Contains("Finished with code", StringComparison.Ordinal) && !UpdateHelper.IsBusy(Data);
            if (over && state?.State == phase) return;
            if (!over || state?.State is not (UpdatePhase.Healthy or UpdatePhase.Failed or UpdatePhase.RolledBack)) ended = DateTime.MaxValue;
            else if (ended == DateTime.MaxValue) ended = DateTime.UtcNow;
            Thread.Sleep(50);
        }
        Assert.Fail($"{(Store.TryRead(out var now) ? $"The state is {now.State} ({now.Error})" : "There is no state")}\n{HelperLog}\n{string.Join('\n', Started)}");
    }

    public string[] Started
    {
        get
        {
            try
            {
                // Lets the versions write meanwhile: on Windows a plain read would make their write fail, and end them.
                using var file = new FileStream(Path.Combine(Root, "started.txt"), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = new StreamReader(file);
                return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries);
            }
            catch (IOException) { return []; }   // not there yet
        }
    }

    public string[] WaitStarted(int count)
    {
        for (var i = 0; i < 1200 && Started.Length < count; i++) Thread.Sleep(50);
        return Started;
    }

    public string VersionAt(string path) => !UpdatePaths.Exists(path) ? "none"
        : Shape == Shape.AppImage ? File.ReadAllLines(path)[1].TrimStart('#', ' ') : File.ReadAllText(Path.Combine(ProgramIn(path), "version.txt"));

    public string[] PinnedBackups => [.. new BackupService(new AppPaths(Data), () => 10).List().Where(b => b.IsPinned).Select(b => b.Name)];

    public void Dispose()
    {
        _server.Dispose();
        WaitClosed();
        for (var i = 0; i < 100; i++)
        {
            try
            {
                Directory.Delete(Root, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Thread.Sleep(100); }
        }
    }
}
