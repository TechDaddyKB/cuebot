using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cuebot.Scripting;

namespace Cuebot.Speech;

/// <summary>A file VoxCPM2 needs, with the SHA-256 and size it must have.</summary>
public sealed record VoxCpm2File(string Url, string Sha256, long Size)
{
    [JsonIgnore]
    public string FileName => Uri.UnescapeDataString(Url[(Url.LastIndexOf('/') + 1)..]);
}

/// <summary>
/// Everything the VoxCPM2 engine downloads: the model, and the Python packages for each kind of computer. The list is
/// voxcpm-pins.json, written by tools/update-voxcpm-pins.py.
/// </summary>
public sealed record VoxCpm2Pins(string Python, string ModelRevision, IReadOnlyList<VoxCpm2File> Model,
    IReadOnlyDictionary<string, IReadOnlyList<VoxCpm2File>> Runtimes)
{
    private static readonly Lazy<VoxCpm2Pins> Loaded = new(() =>
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Cuebot.Speech.voxcpm-pins.json")
            ?? throw new InvalidOperationException("The list of VoxCPM2 files is missing from Cuebot.");
        return JsonSerializer.Deserialize<VoxCpm2Pins>(stream, JsonSerializerOptions.Web)!;
    });

    public static VoxCpm2Pins Current => Loaded.Value;

    /// <summary>The runtimes that work on this computer, best first; empty when VoxCPM2 cannot run here.</summary>
    public static IReadOnlyList<string> RuntimesForThisComputer() => PinnedPython.ForThisComputer() is null ? [] :
        (RuntimeInformation.OSArchitecture, OperatingSystem.IsWindows(), OperatingSystem.IsMacOS(), OperatingSystem.IsLinux()) switch
        {
            (Architecture.X64, true, _, _) => ["win-x64-cuda", "win-x64-cpu"],
            (Architecture.Arm64, _, true, _) => ["osx-arm64"],
            (Architecture.X64, _, _, true) => ["linux-x64-cuda", "linux-x64-cpu"],
            _ => [],
        };

    /// <summary>Changes whenever a runtime's files do, so an update of Cuebot can tell an old installation.</summary>
    public string StampOf(string runtime) => Convert.ToHexStringLower(SHA256.HashData(
        System.Text.Encoding.UTF8.GetBytes(string.Join('\n', [runtime, PinnedPython.Version, ModelRevision, .. Runtimes[runtime].Select(f => f.Sha256)]))))[..8];

    /// <summary>Bytes to download for a runtime with the model and Python.</summary>
    public long DownloadSize(string runtime) =>
        Model.Sum(f => f.Size) + Runtimes[runtime].Sum(f => f.Size) + (PinnedPython.ForThisComputer()?.Size ?? 0);

    /// <summary>Disk space an installation needs while it runs: the downloads, plus the packages unpacked (measured: under twice their size).</summary>
    public long DiskSpace(string runtime) => DownloadSize(runtime) + 2 * Runtimes[runtime].Sum(f => f.Size) + 500_000_000;
}
