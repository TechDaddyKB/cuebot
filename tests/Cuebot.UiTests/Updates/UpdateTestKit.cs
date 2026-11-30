using System.Formats.Tar;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Cuebot.App.Diagnostics;
using Cuebot.App.Updates;
using Cuebot.Update;

namespace Cuebot.UiTests.Updates;

/// <summary>A pretend Cuebot site and GitHub: signed files, release assets with ranges, redirects. No network.</summary>
internal sealed class FakeUpdateServer : HttpMessageHandler
{
    public static readonly byte[] PrivateKey = SHA256.HashData("test key"u8);
    public static readonly byte[] NextPrivateKey = SHA256.HashData("next test key"u8);
    public static readonly byte[] OtherPrivateKey = SHA256.HashData("somebody else"u8);
    public static IReadOnlyList<byte[]> Keys { get; } = [UpdateSignature.PublicKeyOf(PrivateKey), UpdateSignature.PublicKeyOf(NextPrivateKey)];

    public Dictionary<string, byte[]> Files { get; } = [];
    public Dictionary<string, string> Redirects { get; } = [];
    public List<HttpRequestMessage> Requests { get; } = [];
    public bool SupportsRange { get; set; } = true;
    public Func<HttpRequestMessage, HttpResponseMessage?>? Intercept { get; set; }

    /// <summary>Called with every asset request, e.g. to go live during a download.</summary>
    public Action? OnAsset { get; set; }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        await Task.Yield();
        Requests.Add(request);
        var url = request.RequestUri!.AbsoluteUri;
        if (Intercept?.Invoke(request) is { } special) return special;
        if (Redirects.TryGetValue(url, out var to))
        {
            var r = new HttpResponseMessage(HttpStatusCode.Found);
            r.Headers.Location = new Uri(to);
            return r;
        }
        if (!Files.TryGetValue(url, out var content)) return new HttpResponseMessage(HttpStatusCode.NotFound);
        if (url.Contains("/releases/download/", StringComparison.Ordinal)) OnAsset?.Invoke();
        if (SupportsRange && request.Headers.Range?.Ranges.Single().From is { } from)
        {
            var partial = new HttpResponseMessage(HttpStatusCode.PartialContent) { Content = new ByteArrayContent(content[(int)from..]) };
            partial.Content.Headers.ContentRange = new ContentRangeHeaderValue(from, content.Length - 1, content.Length);
            return partial;
        }
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(content) };
    }

    public void PutIndex(ChannelIndex index, byte[]? key = null, string? contextChannel = null, string? asChannel = null)
    {
        var content = ReleaseBuilder.Index(index);
        var url = UpdateFeed.BaseUrl + (asChannel ?? index.Channel) + ".json";
        Files[url] = content;
        Files[url + ".sig"] = Encoding.ASCII.GetBytes(UpdateSignature.Sign(key ?? PrivateKey, UpdateSignature.IndexContext(contextChannel ?? index.Channel), content));
    }

    /// <summary>Publishes a release with these files (name, content); returns its manifest bytes.</summary>
    public byte[] PutRelease(string version, IEnumerable<(string Name, byte[] Content)> assets, string? minUpdateFrom = null, byte[]? key = null)
    {
        var dir = Directory.CreateTempSubdirectory("cuebot-release-").FullName;
        try
        {
            var v = SemVersion.Parse(version);
            foreach (var (name, content) in assets)
            {
                File.WriteAllBytes(Path.Combine(dir, name), content);
                Files[UpdateFeed.AssetUri(v, name).AbsoluteUri] = content;
            }
            var manifest = ReleaseBuilder.Manifest(v, DateTimeOffset.UnixEpoch, minUpdateFrom is null ? null : SemVersion.Parse(minUpdateFrom), Directory.GetFiles(dir));
            PutManifest(v, manifest, key);
            return manifest;
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    public void PutManifest(SemVersion v, byte[] manifest, byte[]? key = null)
    {
        var url = ManifestUrl(v);
        Files[url] = manifest;
        Files[url + ".sig"] = Encoding.ASCII.GetBytes(UpdateSignature.Sign(key ?? PrivateKey, UpdateSignature.ReleaseContext(UpdateChannelNames.Of(v), v.ToString()), manifest));
    }

    public static string ManifestUrl(SemVersion v) => $"{UpdateFeed.BaseUrl}v{v}/{ReleaseManifest.FileName}";
}

internal static class Kit
{
    public static SemVersion V(string text) => SemVersion.Parse(text);

    public static ChannelIndex Index(string latest, long serial = 5, int rollout = 100, string? previous = null, string channel = "stable", params WithdrawnRelease[] withdrawn) =>
        new(serial, DateTimeOffset.UnixEpoch, channel, V(latest), rollout, previous is null ? null : V(previous), withdrawn);

    public static byte[] Zip(params (string Name, string Content)[] entries)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
            foreach (var (name, content) in entries)
            {
                using var w = new StreamWriter(zip.CreateEntry(name).Open());
                w.Write(content);
            }
        return stream.ToArray();
    }

    public static byte[] TarGz(params TarEntry[] entries)
    {
        var stream = new MemoryStream();
        using (var gzip = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true))
        using (var tar = new TarWriter(gzip))
            foreach (var e in entries) tar.WriteEntry(e);
        return stream.ToArray();
    }

    public static PaxTarEntry TarFile(string name, string content = "x", UnixFileMode mode = (UnixFileMode)0b110_100_100) =>
        new(TarEntryType.RegularFile, name) { DataStream = new MemoryStream(Encoding.UTF8.GetBytes(content)), Mode = mode };

    /// <summary>A complete Linux package, as build-tarball.sh makes it.</summary>
    public static byte[] Tarball(string version) => TarGz(
        TarFile($"Cuebot-{version}-linux-x64/lib/Cuebot", "program " + version, (UnixFileMode)0b111_101_101),
        TarFile($"Cuebot-{version}-linux-x64/lib/{InstallTarget.HelperName}", "helper " + version, (UnixFileMode)0b111_101_101),
        TarFile($"Cuebot-{version}-linux-x64/lib/Cuebot.dll", "code " + version),
        TarFile($"Cuebot-{version}-linux-x64/share/LICENSE", "MIT"));

    public static string RuntimeFile => OperatingSystem.IsWindows() ? "coreclr.dll" : OperatingSystem.IsMacOS() ? "libcoreclr.dylib" : "libcoreclr.so";

    /// <summary>An installed program folder: what the updater expects to find around the running Cuebot.</summary>
    public static string InstallProgram(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var name in (string[])["Cuebot", InstallTarget.HelperName, RuntimeFile, "Cuebot.dll", "Cuebot.deps.json", "Cuebot.runtimeconfig.json", "LICENSE"])
            File.WriteAllText(Path.Combine(folder, name), "old");
        File.WriteAllLines(Path.Combine(folder, ProgramFiles.ListName),
            ["Cuebot", InstallTarget.HelperName, RuntimeFile, "Cuebot.dll", "Cuebot.deps.json", "Cuebot.runtimeconfig.json", "LICENSE", ProgramFiles.ListName, "de/X.resources.dll", "../share/LICENSE", "../share/icons/cuebot.png"]);
        return Path.Combine(folder, "Cuebot");
    }
}

internal sealed class FakePublisher : IPublisherCheck
{
    public string? Refuse { get; set; }
    public string? ReasonNot { get; set; }

    public Task<string?> ReasonNotAsync(InstallTarget target, CancellationToken ct) => Task.FromResult(ReasonNot);

    public List<string> Checked { get; } = [];

    public Task CheckAsync(string stagedPath, InstallTarget target, CancellationToken ct)
    {
        Checked.Add(stagedPath);
        return Refuse is { } message ? throw new UpdateTrustException(message) : Task.CompletedTask;
    }
}

internal sealed class NoProcesses : IProcessRunner
{
    public Task<ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken ct = default) =>
        throw new InvalidOperationException("No process runs in this test.");
}

/// <summary>An installed Linux tarball with everything around it, in a temporary folder.</summary>
internal sealed class FakeInstall : IDisposable
{
    public string Root { get; } = Directory.CreateTempSubdirectory("cuebot-install-").FullName;
    public string Data { get; }
    public string Target { get; }
    public string Lib { get; }
    public FakePublisher Publisher { get; } = new();
    public List<(string File, string[] Args)> HelperRuns { get; } = [];
    public bool HelperStarts { get; set; } = true;
    public long? Free { get; set; }
    public Func<string>? Backup { get; set; }
    public DateTimeOffset Now { get; set; } = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    public FakeInstall()
    {
        Data = Directory.CreateDirectory(Path.Combine(Root, "data")).FullName;
        Target = Path.Combine(Root, "apps", "Cuebot-1.1.0-linux-x64");
        Lib = Path.Combine(Target, "lib");
        Kit.InstallProgram(Lib);
        Directory.CreateDirectory(Path.Combine(Target, "share", "icons"));
        File.WriteAllText(Path.Combine(Target, "share", "icons", "cuebot.png"), "");
        File.WriteAllText(Path.Combine(Target, "share", "LICENSE"), "MIT");
    }

    public UpdateStateStore Store => UpdateStateStore.ForData(Data);
    public string StatePath => Store.Path;
    public UpdateState? State => Store.Read();
    public Func<string, IDisposable?>? Exclusive { get; set; }
    public string? DataFromEnvironment { get; set; }
    public bool ProbeWorks { get; set; } = true;

    public InstallEnvironment Environment => new(PackageKind.LinuxTarball, Lib + Path.DirectorySeparatorChar, Path.Combine(Lib, "Cuebot"), null, Data);

    public UpdateInstallerOptions Options(string current = "1.1.0", InstallEnvironment? environment = null, IProcessRunner? processes = null) => new()
    {
        DataRoot = Data,
        Install = environment ?? Environment,
        CurrentVersion = SemVersion.Parse(current),
        Publisher = Publisher,
        Processes = processes ?? new NoProcesses(),
        CreateBackup = () => Backup?.Invoke() ?? MakeBackup(),
        Arguments = ["--profile", "Night Owl", "--after-update", "1.0.9", "--minimized"],
        StartHelper = (file, args) =>
        {
            HelperRuns.Add((file, [.. args]));
            return HelperStarts;
        },
        ProbeHelper = _ => ProbeWorks,
        FreeBytes = _ => Free,
        Exclusive = Exclusive ?? (target => ProgramLock.Exclusive(target)),
        DataFromEnvironment = DataFromEnvironment,
    };

    public string MakeBackup()
    {
        var path = Path.Combine(Directory.CreateDirectory(Path.Combine(Data, "backups")).FullName, "cuebot-20261201-120000-before-update-v1.1.0.zip");
        File.WriteAllBytes(path, Kit.Zip(("actions.json", "{}")));
        return path;
    }

    public UpdateState Write(UpdatePhase state, string from = "1.1.0", string to = "1.2.0", int starts = 0, string? backup = null, string? request = null, string? error = null, string? step = null)
    {
        var s = new UpdateState
        {
            State = state, Kind = UpdateKind.Folder, From = from, To = to, Target = Target, Staged = Target + ".new", Previous = Target + ".previous",
            Failed = $"{Target}.failed-v{to}", Starts = starts, Backup = backup is null ? null : Path.GetFileName(backup), Request = request, Error = error, Step = step,
            Launch = new UpdateLaunch { File = Path.Combine(Lib, "Cuebot") },
        };
        Store.Write(s);
        return s;
    }

    public void Dispose()
    {
        try { Directory.Delete(Root, recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }
}
