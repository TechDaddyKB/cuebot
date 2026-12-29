using System.Net;
using System.Runtime.InteropServices;
using Cuebot.App.Diagnostics;
using Cuebot.App.Shell;
using Cuebot.App.Updates;
using Cuebot.Core;
using Cuebot.Update.Release;

namespace Cuebot.Update.EndToEnd;

/// <summary>Where a fake install is and how its versions behave; passed on the command line as one value per argument.</summary>
public static class Program
{
    public static int Main(string[] args) => args switch
    {
        ["app", var folder, var version, var behaviour, var data, .. var rest] => App(folder, version, behaviour, data, rest),
        ["update", var baseDir, var process, var appImage, var version, var data, var server, var keys, .. var rest] =>
            UpdateAsync(baseDir, process, appImage, version, data, server, keys, rest).GetAwaiter().GetResult(),
        ["go-back", var baseDir, var process, var version, var data, var restore] => GoBack(baseDir, process, version, data, restore == "restore"),
        _ => 99,
    };

    // ---- A version of Cuebot ----

    private static int App(string folder, string version, string behaviour, string data, string[] args)
    {
        void Say(string what)
        {
            // One writer at a time, or lines get lost. Another version may be writing right now.
            for (var tries = 0; ; tries++)
            {
                try
                {
                    using var file = new FileStream(Path.Combine(data, "..", "started.txt"), FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete);
                    file.Write(System.Text.Encoding.UTF8.GetBytes($"{version} {what}\n"));
                    return;
                }
                catch (IOException) when (tries < 100) { Thread.Sleep(20); }
            }
        }
        // A test that fails because this program crashed then says why.
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Say("crashed: " + e.ExceptionObject.ToString()!.ReplaceLineEndings(" "));
        Say(string.Join(' ', args.Prepend("start")));
        if (behaviour == "crash-at-once") return 3;   // before it could count

        using var instance = SingleInstance.TryAcquire(data);
        if (instance is null) { Say("already running"); return 1; }
        var env = new InstallEnvironment(KindOf(folder, Environment.GetEnvironmentVariable("APPIMAGE") ?? ""), folder, null, Environment.GetEnvironmentVariable("APPIMAGE"), data);
        ProgramShare? share = null;
        if (InstallTarget.ProgramOf(env) is { } program && !ProgramShare.TryTake(program, TimeSpan.FromSeconds(10), out share)) { Say("being updated"); return 1; }
        using var held = share;
        if (UpdateStartup.Begin(data, SemVersion.Parse(version), folder, StartupOptions.Parse(args), false, UpdateHelper.Probe, UpdateHelper.Start, DateTimeOffset.UtcNow))
        {
            Say("handed over");
            return 0;
        }
        var backups = new BackupService(new AppPaths(data), () => 10);
        UpdateStartup.RestoreFinished(backups.ApplyPendingRestore() is not null, null);
        if (UpdateStartup.Notice is { } n)
            Say(n.RolledBackFrom is not null ? $"rolled back from {n.RolledBackFrom}, by request {n.ByRequest}, restored {n.DataRestored}" : n.Error ?? n.GoBackError ?? $"updated from {n.UpdatedFrom}");
        var health = new UpdateHealth(data, SemVersion.Parse(version), folder);
        switch (behaviour)
        {
            case "crash":
                File.WriteAllText(Path.Combine(data, "actions.json"), "ruined by " + version);
                return 3;
            case "close":   // closed while still starting
                health.CleanExit();
                return 0;
            case "open":   // works for the streamer, but never gets healthy
                health.MarkUiUp();
                Thread.Sleep(TimeSpan.FromSeconds(8));
                return 0;
            case "quit":   // opened, everything running, closed by the streamer right away
                health.MarkReady();
                health.CleanExit();
                return 0;
            default:
                Thread.Sleep(500);
                health.MarkHealthy(backups);
                return 0;
        }
    }

    private static PackageKind KindOf(string folder, string appImage) => appImage.Length > 0 ? PackageKind.AppImage
        : folder.Replace('\\', '/').Contains(".app/Contents/", StringComparison.Ordinal) ? PackageKind.MacApp
        : OperatingSystem.IsWindows() ? PackageKind.WindowsZip : PackageKind.LinuxTarball;

    // ---- The Cuebot that updates ----

    private static UpdateInstallerOptions Options(string baseDir, string process, string appImage, string version, string data) => new()
    {
        DataRoot = data,
        Install = new InstallEnvironment(KindOf(baseDir, appImage), baseDir, process, appImage.Length > 0 ? appImage : null, data),
        CurrentVersion = SemVersion.Parse(version),
        // What tests make on a Mac has no developer team, which the real check refuses (there is a test for that). This
        // replacement only exists in this test program: Cuebot itself has nothing that selects it.
        Publisher = OperatingSystem.IsMacOS() && Environment.GetEnvironmentVariable("E2E_REAL_PUBLISHER") != "1" ? new AnyPublisher() : PublisherCheck.ForThisSystem(new ProcessRunner()),
        Processes = new ProcessRunner(),
        CreateBackup = () => new BackupService(new AppPaths(data), () => 10).Create(BackupService.BeforeUpdateReason).Path,
        StartHelper = Environment.GetEnvironmentVariable("E2E_HELPER") switch
        {
            "none" => (_, _) => true,   // the test runs its own
            // The helper's code in the test's own program, which takes any bundle for a signed one. The real helper cannot.
            "any-bundle" => (_, args) => UpdateHelper.Start(Path.Combine(AppContext.BaseDirectory, "fakecuebot"), ["host-any-bundle", "-", .. args]),
            _ => UpdateHelper.Start,
        },
        Arguments = Environment.GetEnvironmentVariable("E2E_ARGS")?.Split('\n') ?? ["--kept", "a b", "--after-update", "0.9"],
    };

    private static async Task<int> UpdateAsync(string baseDir, string process, string appImage, string version, string data, string server, string keys, string[] rest)
    {
        var options = Options(baseDir, process, appImage, version, data);
        using var http = UpdateHttp.CreateClient(new LocalServerHandler(new Uri(server)));
        var memory = new UpdaterMemoryStore(data);
        var feed = new UpdateFeed(http, UpdateKeys.Parse(keys.Split(',')), memory);
        try
        {
            var index = await feed.GetIndexAsync(UpdateChannel.Stable, default);
            var manifest = await UpdatePlanner.ResolveAsync(index, options.CurrentVersion, memory.Value.InstallId, true, v => feed.GetManifestAsync(v, default));
            if (manifest is null) return Fail("nothing to update to");
            var offer = new UpdateOffer(manifest, manifest.Find(PackagingDetector.AssetName(options.Install.Package, manifest.Version.ToString(), Architecture.X64)));
            var installer = new UpdateInstaller(new UpdateDownloader(http), options);
            var prepared = await installer.PrepareAsync(offer, null, default);
            if (!prepared.IsStaged) return Fail("manual: " + prepared.ManualReason);
            return installer.Begin(prepared, () => rest is not ["live"]) ? 0 : Fail("live");
        }
        catch (Exception ex) when (ex is UpdateTrustException or UpdateInstallException or UpdateDownloadException or HttpRequestException)
        {
            return Fail($"{ex.GetType().Name}: {ex.Message}");
        }
    }

    private static int GoBack(string baseDir, string process, string version, string data, bool restore)
    {
        var installer = new UpdateInstaller(new UpdateDownloader(new HttpClient()), Options(baseDir, process, "", version, data));
        new UpdaterMemoryStore(data).Update(m => m.WentBackFrom = version);
        try
        {
            installer.BeginGoBack(restore);
            return 0;
        }
        catch (UpdateInstallException ex)
        {
            return Fail(ex.Message);
        }
    }

    private sealed class AnyPublisher : IPublisherCheck
    {
        public Task CheckAsync(string stagedPath, InstallTarget target, CancellationToken ct) => Task.CompletedTask;
    }

    private static int Fail(string message)
    {
        Console.Out.WriteLine(message);
        return 1;
    }

    /// <summary>
    /// Sends the updater's HTTPS requests to a server on this computer, by host: <c>https://github.com/x</c> becomes
    /// <c>http://127.0.0.1:port/github.com/x</c>. The updater's own rules still see the real addresses.
    /// </summary>
    private sealed class LocalServerHandler(Uri server) : DelegatingHandler(new SocketsHttpHandler { AllowAutoRedirect = false })
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var original = request.RequestUri!;
            request.RequestUri = new Uri(server, $"/{original.Host}{original.PathAndQuery}");
            var response = await base.SendAsync(request, cancellationToken);
            request.RequestUri = original;
            response.RequestMessage = request;
            return response;
        }
    }
}
