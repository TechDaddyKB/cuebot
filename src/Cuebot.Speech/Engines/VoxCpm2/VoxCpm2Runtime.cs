using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Logging;
using Cuebot.Scripting;

namespace Cuebot.Speech;

/// <summary>Something VoxCPM2 can run on: "cuda:0" with the card's name, "mps" or "cpu".</summary>
public sealed record VoxCpm2Device(string Id, string Name);

/// <summary>
/// The VoxCPM2 program and model in the data folder's "voxcpm" folder: Python with PyTorch in an environment of its own
/// ("r-1a2b3c4d", named after what is in it) and the model ("model-7936080b"). Nothing is downloaded until the user asks.
/// installed.json is written last, after the new installation has spoken to Cuebot, and only then is an older one deleted.
/// </summary>
public sealed class VoxCpm2Runtime : IAsyncDisposable
{
    public const string FolderName = "voxcpm";
    private const string LogSource = "Speech";
    private const string HostScript = "cuebot_voxcpm_host.py";
    private static readonly TimeSpan LoadTimeout = TimeSpan.FromMinutes(10); // 5 GB from a slow disk, and a virus scanner reading along
    private static readonly TimeSpan SpeakTimeout = TimeSpan.FromMinutes(5);

    private readonly HttpClient _http;
    private readonly AppLog _log;
    private readonly VoxCpm2Pins _pins;
    private readonly SemaphoreSlim _installing = new(1, 1);
    private Installation? _installed;
    private bool _read;

    private sealed record Installation(string Runtime, string Stamp, string ModelRevision, IReadOnlyList<VoxCpm2Device> Devices);

    public VoxCpm2Runtime(string directory, HttpClient http, AppLog log, Func<VoxCpm2Settings> settings)
        : this(directory, http, log, settings, VoxCpm2Pins.Current, null)
    {
    }

    internal VoxCpm2Runtime(string directory, HttpClient http, AppLog log, Func<VoxCpm2Settings> settings, VoxCpm2Pins pins, Func<IVoxCpm2Process>? start)
    {
        Directory = directory;
        _http = http;
        _log = log;
        _pins = pins;
        Settings = settings;
        Worker = new VoxCpm2Worker(start ?? StartHost) { IdleTime = () => Settings().KeepLoaded ? null : TimeSpan.FromMinutes(10) };
        Worker.Changed += () => Changed?.Invoke();
    }

    public string Directory { get; }

    internal Func<VoxCpm2Settings> Settings { get; }

    internal VoxCpm2Worker Worker { get; }

    /// <summary>Raised (on a background thread) after VoxCPM2 was installed, removed, loaded or unloaded.</summary>
    public event Action? Changed;

    public bool IsInstalled => Current is not null;

    /// <summary>The installed runtime ("linux-x64-cuda"); null when none is.</summary>
    public string? InstalledRuntime => Current?.Runtime;

    /// <summary>The installation works, but this version of Cuebot comes with newer files for it.</summary>
    public bool HasUpdate => Current is { } i && (!_pins.Runtimes.ContainsKey(i.Runtime) || i.Stamp != _pins.StampOf(i.Runtime));

    /// <summary>What the installation found to run on, best first.</summary>
    public IReadOnlyList<VoxCpm2Device> Devices => Current?.Devices ?? [];

    /// <summary>Where the model is loaded now ("cuda:0"); null while it takes no memory.</summary>
    public string? LoadedDevice => Worker.LoadedDevice;

    /// <summary>
    /// The runtimes to offer, the best for this computer first: the NVIDIA one only leads when the NVIDIA driver is there.
    /// </summary>
    public static IReadOnlyList<string> Offered()
    {
        var all = VoxCpm2Pins.RuntimesForThisComputer();
        return HasNvidiaDriver() ? all : [.. all.OrderBy(r => r.EndsWith("-cuda", StringComparison.Ordinal))];
    }

    public static bool HasNvidiaDriver()
    {
        if (OperatingSystem.IsMacOS() || !NativeLibrary.TryLoad(OperatingSystem.IsWindows() ? "nvcuda.dll" : "libcuda.so.1", out var library)) return false;
        NativeLibrary.Free(library);
        return true;
    }

    private Installation? Current
    {
        get
        {
            if (_read) return _installed;
            try
            {
                var found = File.Exists(InstalledFile) ? JsonSerializer.Deserialize<Installation>(File.ReadAllText(InstalledFile), JsonSerializerOptions.Web) : null;
                _installed = found is not null && File.Exists(LayoutOf(found.Stamp).EnvironmentExecutable) && System.IO.Directory.Exists(ModelFolder(found.ModelRevision)) ? found : null;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                _log.Warn(LogSource, $"VoxCPM2's installation could not be read: {ex.Message}");
            }
            _read = true;
            return _installed;
        }
    }

    private string InstalledFile => Path.Combine(Directory, "installed.json");

    private string ModelFolder(string revision) => Path.Combine(Directory, "model-" + revision[..8]);

    private PythonLayout LayoutOf(string stamp) => new(Path.Combine(Directory, "r-" + stamp));

    /// <summary>
    /// Downloads and installs what is missing for <paramref name="runtime"/>, starts it, and switches to it. Files that were
    /// downloaded completely before an interruption are kept.
    /// </summary>
    public async Task InstallAsync(string runtime, IProgress<string>? progress = null, CancellationToken ct = default)
    {
        await _installing.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var stamp = _pins.StampOf(runtime);
            var layout = LayoutOf(stamp);
            var model = ModelFolder(_pins.ModelRevision);
            var downloads = Path.Combine(Directory, "downloads");
            System.IO.Directory.CreateDirectory(downloads);
            System.IO.Directory.CreateDirectory(model);
            CheckDiskSpace(runtime, downloads, model);
            _ = Current; // read before it is replaced

            // Loading and speaking stop first: Windows does not let go of files in use, and a repair replaces them.
            await Worker.StopAsync().ConfigureAwait(false);
            var wheels = _pins.Runtimes[runtime];
            await DownloadAsync([.. wheels.Select(f => (f, downloads)), .. _pins.Model.Select(f => (f, model))], progress, ct).ConfigureAwait(false);

            if (_installed?.Stamp == stamp)
            {
                // A repair replaces the installation in place, so until it is done there is none.
                _installed = null;
                File.Delete(InstalledFile);
            }
            await new PythonInstaller(_http, layout).InstallAsync(progress, ct).ConfigureAwait(false);
            progress?.Report("Installing. This takes a few minutes.");
            var pip = await Cuebot.Scripting.ProcessRunner.RunAsync(layout.EnvironmentExecutable,
                ["-m", "pip", "install", "--no-index", "--no-deps", "--no-cache-dir", "--no-warn-script-location", .. wheels.Select(f => Path.Combine(downloads, f.FileName))],
                Directory, null, ct).ConfigureAwait(false);
            if (pip.ExitCode != 0) throw new InvalidOperationException($"Installing VoxCPM2 failed: {pip.LastErrorLine}");

            progress?.Report("Starting VoxCPM2 for the first time");
            var devices = await TryOutAsync(layout, ct).ConfigureAwait(false);
            var installation = new Installation(runtime, stamp, _pins.ModelRevision, devices);
            var temp = InstalledFile + ".tmp";
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(installation, JsonSerializerOptions.Web), ct).ConfigureAwait(false);
            File.Move(temp, InstalledFile, overwrite: true);
            _installed = installation;
            _read = true;
            await Worker.StopAsync().ConfigureAwait(false); // an older one may have been started while this one was made
            CleanUp(keep: [Path.GetFileName(layout.Root), Path.GetFileName(model), Path.GetFileName(InstalledFile)]);
            _log.Info(LogSource, $"VoxCPM2 installed ({runtime}, {string.Join(", ", devices.Select(d => d.Name))})");
        }
        finally
        {
            _installing.Release();
        }
        Changed?.Invoke();
    }

    /// <summary>Removes the program and the model. The user's voices are elsewhere and stay.</summary>
    public async Task RemoveAsync()
    {
        await _installing.WaitAsync().ConfigureAwait(false);
        try
        {
            await Worker.StopAsync().ConfigureAwait(false);
            _installed = null;
            _read = true;
            File.Delete(InstalledFile);
            await Task.Run(() => CleanUp(keep: [])).ConfigureAwait(false);
        }
        finally
        {
            _installing.Release();
        }
        Changed?.Invoke();
    }

    /// <summary>Loads the model, so the next line starts at once.</summary>
    public Task LoadAsync(CancellationToken ct = default) => SendAsync([(Fields("load", null, null), LoadTimeout)], ct);

    /// <summary>Loads the model with an adapter that is about to be added, to see whether it fits.</summary>
    public Task TryAdapterAsync(string folder, CancellationToken ct = default) => SendAsync([(Fields("load", folder, null), LoadTimeout)], ct);

    public Task UnloadAsync() => Worker.StopAsync();

    /// <summary>Speaks and returns the WAV. Without a <paramref name="reference"/> the voice is made up from the instruction.</summary>
    public async Task<byte[]> SpeakAsync(string text, string instruction, string? reference, string? adapter, int seed, CancellationToken ct)
    {
        var speak = Fields("speak", adapter, null);
        speak["text"] = text;
        speak["instruction"] = instruction;
        speak["reference"] = reference;
        speak["seed"] = seed;
        var reply = await SendAsync([(Fields("load", adapter, null), LoadTimeout), (speak, SpeakTimeout)], ct).ConfigureAwait(false);
        var wav = Convert.FromBase64String(reply["wav"]?.GetValue<string>() ?? throw new InvalidOperationException("VoxCPM2 sent no sound."));
        if (!Wav.Parse(wav).Format.IsPcm16) throw new InvalidDataException("VoxCPM2 sent sound Cuebot cannot use.");
        return wav;
    }

    /// <summary>Reads any sound file and writes it as the plain WAV voices are stored as; refuses silence and wrong lengths.</summary>
    public Task ImportRecordingAsync(string source, string target, CancellationToken ct = default) =>
        SendAsync([(new JsonObject { ["op"] = "reference", ["source"] = source, ["target"] = target }, TimeSpan.FromMinutes(1))], ct);

    private Task<JsonObject> SendAsync(IReadOnlyList<(JsonObject, TimeSpan)> requests, CancellationToken ct) =>
        IsInstalled ? Worker.SendAsync(requests, ct) : throw new InvalidOperationException("VoxCPM2 is not installed.");

    private JsonObject Fields(string op, string? adapter, string? device)
    {
        var weights = adapter is null ? null : new FileInfo(Path.Combine(adapter, VoxCpm2Voices.AdapterWeights));
        return new JsonObject
        {
            ["op"] = op,
            ["model"] = ModelFolder(Current?.ModelRevision ?? _pins.ModelRevision),
            ["device"] = device ?? (Settings().Device is { Length: > 0 } chosen ? chosen : "auto"),
            ["adapter"] = adapter,
            // Another file in the same place is another adapter. A checked copy keeps its time when it moves into the voice.
            ["adapter_key"] = weights is null ? null : $"{Path.GetDirectoryName(Path.GetDirectoryName(weights.FullName))}|{weights.Length}|{weights.LastWriteTimeUtc.Ticks}",
        };
    }

    private async Task<IReadOnlyList<VoxCpm2Device>> TryOutAsync(PythonLayout layout, CancellationToken ct)
    {
        await using var worker = new VoxCpm2Worker(() => StartHost(layout));
        var hello = await worker.SendAsync([(new JsonObject { ["op"] = "hello" }, LoadTimeout)], ct).ConfigureAwait(false);
        var load = Fields("load", null, "auto");
        load["model"] = ModelFolder(_pins.ModelRevision); // the new one, not the one in use
        try
        {
            await worker.SendAsync([(load, LoadTimeout)], ct).ConfigureAwait(false);
        }
        catch (VoxCpm2Exception ex) when (ex.Code == "memory")
        {
            // A game is using the graphics card. The files are fine; say so when a line is spoken.
        }
        return hello["devices"].Deserialize<VoxCpm2Device[]>(JsonSerializerOptions.Web) is { Length: > 0 } devices ? devices
            : throw new InvalidOperationException("VoxCPM2 started, but found nothing to run on.");
    }

    private async Task DownloadAsync(IReadOnlyList<(VoxCpm2File File, string Folder)> files, IProgress<string>? progress, CancellationToken ct)
    {
        var total = files.Sum(f => f.File.Size);
        long done = 0;
        foreach (var (file, folder) in files)
        {
            var path = Path.Combine(folder, file.FileName);
            // Only a file that passed its check ever gets its real name.
            if (!File.Exists(path) || new FileInfo(path).Length != file.Size)
            {
                var before = done;
                void Report(double part) => progress?.Report($"Downloading, {Gigabytes(before + (long)(part * file.Size))} of {Gigabytes(total)}");
                Report(0);
                await CheckedDownload.GetAsync(_http, file.Url, path + ".part", file.Sha256, file.Size, new Relay(Report), ct).ConfigureAwait(false);
                File.Move(path + ".part", path, overwrite: true);
            }
            done += file.Size;
        }
    }

    /// <summary>Reports at once, in order (<see cref="Progress{T}"/> posts, which can shuffle).</summary>
    private sealed class Relay(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    public static string Gigabytes(long bytes) => $"{bytes / 1e9:0.0} GB";

    private void CheckDiskSpace(string runtime, params string[] folders)
    {
        var have = folders.SelectMany(f => new DirectoryInfo(f).EnumerateFiles()).Where(f => f.Extension != ".part").Sum(f => f.Length);
        var need = _pins.DiskSpace(runtime) - have;
        long free;
        try
        {
            free = new DriveInfo(OperatingSystem.IsWindows() ? Path.GetPathRoot(Path.GetFullPath(Directory))! : Path.GetFullPath(Directory)).AvailableFreeSpace;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return; // a drive that does not say: the download will find out
        }
        if (free < need) throw new IOException($"There is not enough room on this drive. VoxCPM2 needs {Gigabytes(need)} while it installs, and {Gigabytes(free)} is free.");
    }

    private void CleanUp(IReadOnlyList<string> keep)
    {
        if (!System.IO.Directory.Exists(Directory)) return;
        foreach (var path in System.IO.Directory.EnumerateFileSystemEntries(Directory).Where(p => !keep.Contains(Path.GetFileName(p))))
            try
            {
                if (System.IO.Directory.Exists(path)) System.IO.Directory.Delete(path, recursive: true);
                else File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Warn(LogSource, $"Could not delete VoxCPM2's old folder {Path.GetFileName(path)}: {ex.Message}");
            }
    }

    private IVoxCpm2Process StartHost() => StartHost(LayoutOf((Current ?? throw new InvalidOperationException("VoxCPM2 is not installed.")).Stamp));

    private VoxCpm2Process StartHost(PythonLayout layout)
    {
        var script = Path.Combine(layout.Root, HostScript);
        using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Cuebot.Speech." + HostScript)
            ?? throw new InvalidOperationException("The VoxCPM2 script is missing from Cuebot."))
        using (var reader = new StreamReader(stream, Encoding.UTF8))
        {
            var text = reader.ReadToEnd();
            if (!File.Exists(script) || File.ReadAllText(script) != text) File.WriteAllText(script, text, new UTF8Encoding(false));
        }
        var info = Cuebot.Scripting.ProcessRunner.CreateStartInfo(layout.EnvironmentExecutable, ["-u", "-s", script], layout.Root);
        info.Environment["PYTHONNOUSERSITE"] = "1";
        info.Environment["HF_HOME"] = Path.Combine(layout.Root, "cache"); // nothing is read from, or left in, the user's own folders
        info.Environment["NUMBA_CACHE_DIR"] = Path.Combine(layout.Root, "cache");
        info.Environment.Remove("PYTHONPATH");
        info.Environment.Remove("PYTHONHOME");
        return new VoxCpm2Process(info);
    }

    public async ValueTask DisposeAsync()
    {
        await Worker.DisposeAsync().ConfigureAwait(false);
        _installing.Dispose();
    }
}
