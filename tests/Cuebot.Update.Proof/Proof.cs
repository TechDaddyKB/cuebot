using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace Cuebot.Update.Proof;

public sealed class ProofFailure(string message) : Exception(message);

/// <summary>How the packages of this system are put in place.</summary>
public enum Packaging { WindowsZip, MacDmg, LinuxTarball, LinuxAppImage }

/// <summary>
/// One installed Cuebot (a real one, built for the proof), its data, and the pretend release site. Everything is in one
/// folder; the app's window is real.
/// </summary>
public sealed class Proof : IDisposable
{
    public const string Old = "1.1.0", New = "1.1.1", Broken = "1.1.2";

    private readonly LocalServer _server = new();
    private readonly byte[] _key;
    private long _serial;
    private int _command;
    private readonly List<Process> _started = [];

    public Proof(Packaging packaging, string work, byte[] key)
    {
        Packaging = packaging;
        _key = key;
        // Spaces and letters outside ASCII, as people's folders have them.
        Work = Path.Combine(Path.GetFullPath(work), "Übung mit Leerzeichen");
        Apps = Directory.CreateDirectory(Path.Combine(Work, "Programme ñ")).FullName;
        Data = Directory.CreateDirectory(Path.Combine(Work, "Daten ü")).FullName;
        Target = Path.Combine(Apps, packaging switch { Packaging.MacDmg => "Cuebot.app", Packaging.LinuxAppImage => "Cuebot.AppImage", _ => "Cuebot" });
    }

    public Packaging Packaging { get; }
    public string Work { get; }
    public string Apps { get; }
    public string Data { get; set; }
    public string Target { get; set; }
    public string ProgramFolder => ProgramFolderOf(Target);
    public string Exe => ExeOf(Target);
    private string ExeOf(string root) => Packaging == Packaging.LinuxAppImage ? root : Path.Combine(ProgramFolderOf(root), OperatingSystem.IsWindows() ? "Cuebot.exe" : "Cuebot");
    private UpdateKind Kind => Packaging switch { Packaging.MacDmg => UpdateKind.MacApp, Packaging.LinuxAppImage => UpdateKind.AppImage, _ => UpdateKind.Folder };
    /// <summary>Whether people can put files of their own into the program folder.</summary>
    public bool IsFolder => Kind == UpdateKind.Folder;
    /// <summary>What runs from it is in the way; an AppImage's programs run from a mount of the old file.</summary>
    public bool IsReplacedAsAWhole => Kind != UpdateKind.AppImage;
    public string Previous => UpdatePaths.PreviousFor(Target, Kind);
    public string Staged => UpdatePaths.StagedFor(Target, Kind);
    public string FailedFor(string version) => UpdatePaths.FailedFor(Target, Kind, version);
    public UpdateStateStore Store => UpdateStateStore.ForData(Data);
    public Process? Started => _started.LastOrDefault();

    private string ProgramFolderOf(string root) => Packaging switch
    {
        Packaging.MacDmg => Path.Combine(root, "Contents", "MacOS"),
        Packaging.LinuxTarball => Path.Combine(root, "lib"),
        _ => root,
    };

    public string AssetName(string version) => Packaging switch
    {
        Packaging.WindowsZip => "Cuebot-win-x64.zip",
        Packaging.MacDmg => RuntimeInformation.ProcessArchitecture == Architecture.Arm64 ? "Cuebot-macos-arm64.dmg" : "Cuebot-macos-x64.dmg",
        Packaging.LinuxAppImage => "Cuebot-x86_64.AppImage",
        _ => $"Cuebot-{version}-linux-x64.tar.gz",
    };

    // ---- installing by hand, as a streamer does ----

    public void InstallByHand(string package, string? to = null)
    {
        to ??= Target;
        switch (Packaging)
        {
            case Packaging.WindowsZip:
                System.IO.Compression.ZipFile.ExtractToDirectory(package, to);
                break;
            case Packaging.LinuxTarball:
            {
                var unpacked = Directory.CreateDirectory(Path.Combine(Work, "unpacked")).FullName;
                Run("tar", "-xzf", package, "-C", unpacked);
                Directory.Move(Directory.GetDirectories(unpacked).Single(), to);
                break;
            }
            case Packaging.LinuxAppImage:
                File.Copy(package, to);
                Run("chmod", "u+x", to);
                break;
            case Packaging.MacDmg:
            {
                var mount = MountImage(package);
                try { Run("/usr/bin/ditto", Path.Combine(mount, "Cuebot.app"), to); }
                finally { Run("/usr/bin/hdiutil", "detach", "-force", mount); }
                break;
            }
        }
        Check(File.Exists(ExeOf(to)), $"{package} is installed in {to}");
    }

    /// <param name="at">Where; in /Volumes the system makes the folder itself.</param>
    public string MountImage(string image, string? at = null)
    {
        var mount = at ?? Path.Combine(Work, "mount " + Guid.NewGuid().ToString("N")[..6]);
        if (!mount.StartsWith("/Volumes/", StringComparison.Ordinal)) Directory.CreateDirectory(mount);
        Run("/usr/bin/hdiutil", "attach", "-readonly", "-nobrowse", "-noautoopen", "-mountpoint", mount, image);
        return mount;
    }

    // ---- the release site ----

    public void Publish(string version, string package)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Work, "release " + version)).FullName;
        var asset = Path.Combine(dir, AssetName(version));
        File.Copy(package, asset, overwrite: true);
        var v = SemVersion.Parse(version);
        var manifest = ReleaseBuilder.Manifest(v, DateTimeOffset.UtcNow, null, [asset]);
        Put($"/techdaddykb.github.io/cuebot/updates/v{version}/{ReleaseManifest.FileName}", manifest, UpdateSignature.ReleaseContext("stable", version));
        var read = asset;
        _server.Files[$"/github.com/TechDaddyKB/cuebot/releases/download/v{version}/{AssetName(version)}"] = () => File.ReadAllBytes(read);
        var index = ReleaseBuilder.Index(new ChannelIndex(++_serial, DateTimeOffset.UtcNow, "stable", v, 100, null, []));
        Put("/techdaddykb.github.io/cuebot/updates/stable.json", index, UpdateSignature.IndexContext("stable"));
    }

    private void Put(string path, byte[] content, string context)
    {
        var signature = System.Text.Encoding.ASCII.GetBytes(UpdateSignature.Sign(_key, context, content));
        _server.Files[path] = () => content;
        _server.Files[path + ".sig"] = () => signature;
    }

    // ---- the running app ----

    public void Start(string? exe = null, string? data = null)
    {
        var info = new ProcessStartInfo(exe ?? Exe) { UseShellExecute = false, WorkingDirectory = Work };
        info.ArgumentList.Add("--data");
        info.ArgumentList.Add(data ?? Data);
        info.Environment["CUEBOT_UPDATE_PROOF_SERVER"] = _server.Url;
        _started.Add(Process.Start(info) ?? throw new ProofFailure("Cuebot did not start"));
    }

    /// <summary>What an AI app runs: it stays while its input is open.</summary>
    public Process StartBridge()
    {
        var info = new ProcessStartInfo(Exe) { UseShellExecute = false, WorkingDirectory = Work, RedirectStandardInput = true, CreateNoWindow = true };
        foreach (var arg in new[] { "--mcp-stdio", "--data", Data }) info.ArgumentList.Add(arg);
        return Process.Start(info) ?? throw new ProofFailure("The bridge did not start");
    }

    public Dictionary<string, JsonElement>? Status(string? data = null)
    {
        try
        {
            var path = Path.Combine(data ?? Data, "updates", "proof", "status.json");
            return File.Exists(path) ? JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(File.ReadAllText(path)) : null;
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return null; }
    }

    public string Say(string key) => Status()?.GetValueOrDefault(key) is { ValueKind: not JsonValueKind.Undefined } v ? v.ToString() : "";

    /// <summary>The running app's answer is from now, and from the process that runs.</summary>
    public bool Answers(string version) => Status() is { } s && s["version"].GetString() == version
        && DateTimeOffset.UtcNow - s["time"].GetDateTimeOffset() < TimeSpan.FromSeconds(5) && UpdateProcess.IsRunning(s["pid"].GetInt32(), 0);

    public int Pid => int.Parse(Say("pid"), CultureInfo.InvariantCulture);

    public void WaitOpen(string version, bool api = true) =>
        Wait(TimeSpan.FromMinutes(3), () =>
        {
            if (Answers(version) && (!api || Say("api") == "True")) return true;
            // What an update starts is not among these; the Cuebots started here end with 0 when they close for one.
            if (_started.LastOrDefault() is { HasExited: true, ExitCode: not 0 } ended)
                throw new ProofFailure($"NOT TRUE: Cuebot {version} is open. The one started here ended with {ended.ExitCode}; what it said is above.");
            return false;
        }, $"Cuebot {version} is open" + (api ? " and its API server runs" : ""));

    public void Command(string command)
    {
        var text = $"{++_command} {command}";
        var folder = Path.Combine(Data, "updates", "proof");
        File.WriteAllText(Path.Combine(folder, "command.tmp"), text);
        File.Move(Path.Combine(folder, "command.tmp"), Path.Combine(folder, "command"), overwrite: true);
        Wait(TimeSpan.FromSeconds(60), () => Say("command") == text || !Answers(Say("version")), $"told it to {command}");
    }

    public void CheckForUpdates(string version)
    {
        Command("check");
        Wait(TimeSpan.FromSeconds(60), () => Say("step") == "Offered" && Say("status").Contains("v" + version, StringComparison.Ordinal), $"it offers v{version}");
    }

    /// <summary>Closes it as a user would who uses the command line, and waits.</summary>
    public void Close(string? exe = null, string? data = null)
    {
        var pid = Status(data) is { } s ? s["pid"].GetInt32() : 0;
        Run(exe ?? Exe, "--shutdown", "--data", data ?? Data);
        Wait(TimeSpan.FromSeconds(60), () => !UpdateProcess.IsRunning(pid, 0), "Cuebot closed");
    }

    public void WaitExit(int pid) => Wait(TimeSpan.FromMinutes(4), () => !UpdateProcess.IsRunning(pid, 0) || Say("installError").Length > 0 || Say("step") == "Manual",
        $"Cuebot (process {pid}) closed for the update");

    public UpdateState State => Store.Read() ?? throw new ProofFailure("There is no update state");

    public void WaitState(UpdatePhase phase, TimeSpan time) =>
        Wait(time, () => Store.TryRead(out var s) && s.State == phase && !HelperBusy, $"the update is {phase}");

    public bool HelperBusy
    {
        get
        {
            var log = UpdatePaths.LogFile(Data);
            if (!File.Exists(log)) return false;
            try
            {
                using var f = new FileStream(log, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                return false;
            }
            catch (IOException) { return true; }
        }
    }

    public string HelperLog
    {
        get
        {
            try
            {
                using var f = new StreamReader(new FileStream(UpdatePaths.LogFile(Data), FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
                return f.ReadToEnd();
            }
            catch (IOException ex) { return ex.Message; }
        }
    }

    // ---- what people have ----

    public string Notes
    {
        get => File.ReadAllText(Path.Combine(Data, "profiles", "main", "proof-notes.txt"));
        set => File.WriteAllText(Path.Combine(Data, "profiles", "main", "proof-notes.txt"), value);
    }

    public string PluginPath => Path.Combine(ProgramFolder, "MyPlugin.dll");

    public string[] Siblings => [.. Directory.EnumerateFileSystemEntries(Apps).Select(p => Path.GetFileName(p)!).Where(n => !n.EndsWith(".update-lock", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    public string[] Backups(string reason) => Directory.Exists(Path.Combine(Data, "backups"))
        ? [.. Directory.EnumerateFiles(Path.Combine(Data, "backups"), $"*-{reason}-v*.zip").Select(p => Path.GetFileName(p)!)] : [];

    public void NoLoginEntry()
    {
        if (OperatingSystem.IsWindows())
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\RunOnce");
            var left = key?.GetValueNames().Where(n => n.StartsWith("cuebot-update-resume-", StringComparison.Ordinal)).ToArray() ?? [];
            Check(left.Length == 0, "no RunOnce entry is left" + string.Concat(left));
            return;
        }
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var folder = OperatingSystem.IsMacOS() ? Path.Combine(home, "Library", "LaunchAgents")
            : Path.Combine(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME") ?? Path.Combine(home, ".config"), "autostart");
        var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "cuebot-update-resume-*") : [];
        Check(files.Length == 0, "no login entry is left" + string.Concat(files));
    }

    // ---- saying and checking ----

    public static void Check(bool ok, string what)
    {
        if (!ok) throw new ProofFailure("NOT TRUE: " + what);
        Console.WriteLine($"  ok  {what}");
    }

    public static void Equal<T>(T expected, T actual, string what) => Check(EqualityComparer<T>.Default.Equals(expected, actual), $"{what} ({actual}{(EqualityComparer<T>.Default.Equals(expected, actual) ? "" : $", not {expected}")})");

    public static void Wait(TimeSpan time, Func<bool> condition, string what)
    {
        var watch = Stopwatch.StartNew();
        while (!condition())
        {
            if (watch.Elapsed > time) throw new ProofFailure($"NOT TRUE after {time.TotalSeconds:0} s: {what}");
            Thread.Sleep(250);
        }
        Console.WriteLine($"  ok  {what} ({watch.Elapsed.TotalSeconds:0} s)");
    }

    public static (int Code, string Output) TryRun(string file, params string[] args)
    {
        var info = new ProcessStartInfo(file) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        foreach (var a in args) info.ArgumentList.Add(a);
        info.Environment.Remove("PSModulePath");   // PowerShell 7's, where this was started from; Windows PowerShell cannot load its modules from there
        using var process = Process.Start(info) ?? throw new ProofFailure($"{file} did not start");
        var error = process.StandardError.ReadToEndAsync();
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output + error.Result);
    }

    public static string Run(string file, params string[] args)
    {
        var (code, output) = TryRun(file, args);
        if (code != 0) throw new ProofFailure($"{file} {string.Join(' ', args)} ended with {code}:\n{output}");
        return output;
    }

    public void Dump()
    {
        foreach (var process in _started)
            Console.WriteLine(process.HasExited ? $"process {process.Id} ended with {process.ExitCode}" : $"process {process.Id} still runs");
        void Show(string title, Func<string> text)
        {
            Console.WriteLine($"---- {title}");
            try { Console.WriteLine(text()); }
            catch (Exception ex) { Console.WriteLine(ex.Message); }
        }
        Show("state", () => File.ReadAllText(Store.Path));
        Show("status", () => File.ReadAllText(Path.Combine(Data, "updates", "proof", "status.json")));
        Show("helper log", () => HelperLog);
        Show("program folder", () => string.Join('\n', Directory.EnumerateFileSystemEntries(Apps)));
        Show("updates folder", () => string.Join('\n', Directory.EnumerateFileSystemEntries(Path.Combine(Data, "updates"), "*", SearchOption.AllDirectories)));
        Show("app log", () => string.Join('\n', Directory.EnumerateFiles(Path.Combine(Data, "logs"), "*.log").SelectMany(f =>
        {
            using var r = new StreamReader(new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            return r.ReadToEnd().Split('\n').TakeLast(60).ToArray();
        })));
        Show("requests", () => string.Join('\n', _server.Requests));
        Show("crashes", () => string.Join('\n', Directory.EnumerateFiles(Path.Combine(Data, "crashes")).Select(f => File.ReadAllText(f)[..Math.Min(1500, (int)new FileInfo(f).Length)])));
    }

    public void Dispose()
    {
        // Only what the proof started, or what the app says it is.
        foreach (var pid in _started.Select(p => p.Id).Append(Status() is { } s ? s["pid"].GetInt32() : 0).Where(p => p > 0).Distinct())
        {
            try { if (UpdateProcess.IsRunning(pid, 0)) { using var p = Process.GetProcessById(pid); if (p.ProcessName.StartsWith("Cuebot", StringComparison.Ordinal)) p.Kill(); } }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        _server.Dispose();
    }
}
