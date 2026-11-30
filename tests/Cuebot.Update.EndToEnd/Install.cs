using System.Diagnostics;
using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Text;
using Cuebot.App.Shell;
using Cuebot.App.Updates;
using Cuebot.Core;
using Cuebot.Update.Release;

namespace Cuebot.Update.EndToEnd.Tests;

/// <summary>Only where the real helper can be published and the fake versions (scripts) run.</summary>
public sealed class LinuxFactAttribute : FactAttribute
{
    public LinuxFactAttribute()
    {
        if (!OperatingSystem.IsLinux()) Skip = "Linux only";
    }
}

/// <summary>The real helper, published once for all tests as the packages have it.</summary>
public sealed class PublishedHelper
{
    public PublishedHelper()
    {
        if (!OperatingSystem.IsLinux()) return;
        if (Environment.GetEnvironmentVariable("CUEBOT_TEST_HELPER") is { Length: > 0 } ready)
        {
            File = ready;
            return;
        }
        var root = AppContext.BaseDirectory;
        while (!System.IO.File.Exists(Path.Combine(root, "Cuebot.slnx"))) root = Path.GetDirectoryName(root) ?? throw new InvalidOperationException("Not in the repository");
        var folder = Directory.CreateTempSubdirectory("cuebot-e2e-helper-").FullName;
        var rid = System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture == System.Runtime.InteropServices.Architecture.Arm64 ? "linux-arm64" : "linux-x64";
        var info = new ProcessStartInfo(Path.Combine(root, "tools", "publish-helper.sh")) { RedirectStandardOutput = true, RedirectStandardError = true };
        foreach (var a in new[] { rid, folder }) info.ArgumentList.Add(a);
        // The test runner's own MSBuild settings must not leak into the publish.
        foreach (var name in info.Environment.Keys.Where(k => k.StartsWith("MSBUILD", StringComparison.OrdinalIgnoreCase)).ToArray()) info.Environment.Remove(name);
        using var process = Process.Start(info)!;
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException($"publish-helper.sh failed:\n{output}\n{error.Result}");
        File = Path.Combine(folder, "cuebot-update");
    }

    public string File { get; } = "";
}

/// <summary>A scratch computer: a program folder with fake versions, a data folder, and a server with signed releases.</summary>
public sealed class Install : IDisposable
{
    private static readonly byte[] Key = UpdateSignature.NewPrivateKey();   // thrown away with the test run
    private readonly string _helper;
    private readonly HttpListener _server = new();
    private readonly string _url;
    public Dictionary<string, byte[]> Files { get; } = [];

    public Install(string helper, bool appImage = false)
    {
        _helper = helper;
        AppImage = appImage;
        Root = Directory.CreateTempSubdirectory("cuebot-e2e-").FullName;
        Directory.CreateDirectory(Path.Combine(Root, "home"));
        Data = Directory.CreateDirectory(Path.Combine(Root, "data")).FullName;
        Directory.CreateDirectory(Path.Combine(Root, "apps"));
        File.WriteAllText(Path.Combine(Data, "actions.json"), "mine");
        Target = Path.Combine(Root, "apps", appImage ? "Cuebot.AppImage" : "Cuebot-1.1.0-linux-x64");
        for (var port = 20000 + Environment.ProcessId % 20000; ; port++)
        {
            try
            {
                _url = $"http://127.0.0.1:{port}/";
                _server.Prefixes.Clear();
                _server.Prefixes.Add(_url);
                _server.Start();
                break;
            }
            catch (HttpListenerException) { }
        }
        _ = Task.Run(ServeAsync);
        if (appImage) WriteAppImage(Target, "1.1.0", "healthy");
        else WriteFolder(Target, "1.1.0", "healthy");
    }

    public bool AppImage { get; }
    public string Root { get; }
    public string Data { get; }
    public string Target { get; }
    public string Lib => Path.Combine(Target, "lib");
    private UpdateKind Kind => AppImage ? UpdateKind.AppImage : UpdateKind.Folder;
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
            catch (FileNotFoundException) { return ""; }
        }
    }
    public string[] Siblings => [.. Directory.EnumerateFileSystemEntries(Path.Combine(Root, "apps")).Select(p => Path.GetFileName(p)).Where(n => !n.EndsWith(".update-lock", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];
    /// <summary>The helper holds its log while it works: waits for it.</summary>
    public string HelperLog
    {
        get
        {
            for (var n = 0; ; n++)
            {
                try { return File.Exists(UpdatePaths.LogFile(Data)) ? File.ReadAllText(UpdatePaths.LogFile(Data)) : ""; }
                catch (IOException) when (n < 1200) { Thread.Sleep(50); }
            }
        }
    }

    /// <summary>No Cuebot runs on the data folder any more.</summary>
    public void WaitClosed()
    {
        for (var n = 0; n < 400; n++)
        {
            using var free = SingleInstance.TryAcquire(Data);
            if (free is not null) return;
            Thread.Sleep(50);
        }
        Assert.Fail("Cuebot did not close");
    }
    private static string Programs => Path.Combine(AppContext.BaseDirectory, "e2ecuebot");

    // ---- versions ----

    private string Script(string version, string behaviour, bool appImage) =>
        // exec keeps the process id, so the helper watches the very process it started. A real AppImage sets APPIMAGE too.
        $"#!/bin/sh\n# {version}\n" + (appImage ? "export APPIMAGE=\"$0\"\n" : "") +
        $"exec '{Programs}' app \"$(dirname \"$0\")\" {version} {behaviour} '{Data}' \"$@\"\n";

    private IEnumerable<(string Name, byte[] Content, bool Executable)> FolderFiles(string version, string behaviour) =>
    [
        ("lib/Cuebot", Encoding.UTF8.GetBytes(Script(version, behaviour, false)), true),
        ("lib/cuebot-update", File.ReadAllBytes(_helper), true),
        ("lib/libcoreclr.so", [1], false),
        ("lib/Cuebot.dll", Encoding.UTF8.GetBytes(version), false),
        ("lib/cuebot-files.txt", "Cuebot\ncuebot-update\nlibcoreclr.so\nCuebot.dll\ncuebot-files.txt\n../share/LICENSE\n"u8.ToArray(), false),
        ("share/LICENSE", "MIT"u8.ToArray(), false),
    ];

    private const UnixFileMode Executable = (UnixFileMode)0b111_101_101;

    private void WriteFolder(string folder, string version, string behaviour)
    {
        foreach (var (name, content, executable) in FolderFiles(version, behaviour))
        {
            var path = Path.Combine(folder, name);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllBytes(path, content);
            if (executable) File.SetUnixFileMode(path, Executable);
        }
    }

    private void WriteAppImage(string file, string version, string behaviour)
    {
        File.WriteAllText(file, Script(version, behaviour, true));
        File.SetUnixFileMode(file, Executable);
    }

    /// <summary>Where an AppImage's own files (and the helper) are while it runs.</summary>
    private string Mount
    {
        get
        {
            var mount = Directory.CreateDirectory(Path.Combine(Root, "mount")).FullName;
            File.Copy(_helper, Path.Combine(mount, "cuebot-update"), overwrite: true);
            return mount;
        }
    }

    public byte[] Package(string version, string behaviour)
    {
        if (AppImage) return Encoding.UTF8.GetBytes(Script(version, behaviour, true));
        var stream = new MemoryStream();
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
        var name = AppImage ? "Cuebot-x86_64.AppImage" : $"Cuebot-{version}-linux-x64.tar.gz";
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

    private async Task ServeAsync()
    {
        while (_server.IsListening)
        {
            HttpListenerContext context;
            try { context = await _server.GetContextAsync(); }
            catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException) { return; }
            if (Files.TryGetValue(context.Request.Url!.AbsolutePath, out var content))
            {
                context.Response.ContentLength64 = content.Length;
                await context.Response.OutputStream.WriteAsync(content);
            }
            else context.Response.StatusCode = 404;
            context.Response.Close();
        }
    }

    // ---- running ----

    /// <summary>Where the helper would write its login entry: never the real desktop's folder.</summary>
    public string Autostart => Path.Combine(Root, "home", ".config", "autostart");

    private (int Code, string Output) Run(string file, IEnumerable<string> args)
    {
        var info = new ProcessStartInfo(file) { RedirectStandardOutput = true, UseShellExecute = false };
        info.Environment["HOME"] = Path.Combine(Root, "home");
        info.Environment["XDG_CONFIG_HOME"] = Path.Combine(Root, "home", ".config");
        info.Environment["XDG_DATA_HOME"] = Path.Combine(Root, "home", ".local", "share");
        foreach (var a in args) info.ArgumentList.Add(a);
        using var process = Process.Start(info)!;
        var output = process.StandardOutput.ReadToEndAsync();
        Assert.True(process.WaitForExit(60_000), "it did not end");
        return (process.ExitCode, process.ExitCode == 0 ? "" : output.Result.Trim());   // the helper inherits the pipe: read it only on failure
    }

    /// <summary>The installed Cuebot finds, checks, downloads and stages the update and hands over; returns when it has quit.</summary>
    public (int Code, string Output) Update(params string[] how) => Run(Programs,
        ["update", AppImage ? Mount : Lib, AppImage ? Target : Path.Combine(Lib, "Cuebot"), AppImage ? Target : "", "1.1.0", Data, _url, Convert.ToBase64String(UpdateSignature.PublicKeyOf(Key)), .. how]);

    public (int Code, string Output) GoBack(bool restore) => Run(Programs, ["go-back", Lib, Path.Combine(Lib, "Cuebot"), "1.2.0", Data, restore ? "restore" : "keep"]);

    /// <summary>The streamer opens Cuebot from a program folder.</summary>
    public int Open(string folder) => Run(Path.Combine(folder, "lib", "Cuebot"), []).Code;

    /// <summary>The helper's own code, killed at a point as by a power cut.</summary>
    public int KilledHelper(string point) => Run(Path.Combine(AppContext.BaseDirectory, "fakecuebot"), ["host", point, "apply", Store.Path]).Code;

    /// <summary>Waits until the helper is done and the state is this.</summary>
    public void Wait(UpdatePhase phase, int seconds = 60)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < until)
        {
            if (Store.TryRead(out var state) && state.State == phase && HelperLog.Contains("Finished with code", StringComparison.Ordinal) && !UpdateHelper.IsBusy(Data)) return;
            Thread.Sleep(50);
        }
        Assert.Fail($"The state is {State.State} ({State.Error})\n{HelperLog}\n{string.Join('\n', Started)}");
    }

    public string[] Started => File.Exists(Path.Combine(Root, "started.txt")) ? File.ReadAllLines(Path.Combine(Root, "started.txt")) : [];

    public string[] WaitStarted(int count)
    {
        for (var i = 0; i < 400 && Started.Length < count; i++) Thread.Sleep(50);
        return Started;
    }

    public string VersionAt(string path) => !UpdatePaths.Exists(path) ? "none"
        : AppImage ? File.ReadAllLines(path)[1].TrimStart('#', ' ') : File.ReadAllText(Path.Combine(path, "lib", "Cuebot.dll"));

    public string[] PinnedBackups => [.. new BackupService(new AppPaths(Data), () => 10).List().Where(b => b.IsPinned).Select(b => b.Name)];

    public void Dispose()
    {
        _server.Close();
        WaitClosed();
        for (var i = 0; i < 50; i++)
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
