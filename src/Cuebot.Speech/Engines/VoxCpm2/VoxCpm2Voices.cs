using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Logging;

namespace Cuebot.Speech;

/// <summary>A voice VoxCPM2 can copy: a name, a short recording (one per style if there are more) and maybe an adapter.</summary>
public sealed record VoxCpm2Voice(string Id, string Name, string Folder)
{
    /// <summary>How it speaks when nobody asks for a style.</summary>
    public string DefaultStyle { get; init; } = VoxCpm2Styles.Neutral;

    /// <summary>Styles that have a recording of their own.</summary>
    public IReadOnlyList<string> Recordings { get; init; } = [];

    /// <summary>The folder of the fine-tuned adapter, or null.</summary>
    public string? Adapter { get; init; }

    /// <summary>The style's own recording, or the neutral one.</summary>
    public string ReferenceFor(string style) =>
        Path.Combine(Folder, (Recordings.Contains(style, StringComparer.OrdinalIgnoreCase) ? style : VoxCpm2Styles.Neutral) + ".wav");
}

/// <summary>
/// The user's VoxCPM2 voices, a folder each in "voxcpm-voices" of the data folder: voice.json, neutral.wav, other
/// recordings named after their style and maybe "adapter". Everything in it is a copy, so the originals can move away.
/// The folder name is the voice's id and never changes, so voice aliases survive a new name. It is apart from the
/// engine's own folder, so removing the engine keeps the voices and backups have them.
/// </summary>
public sealed class VoxCpm2Voices(string directory, AppLog log)
{
    public const string FolderName = "voxcpm-voices";
    private const string InfoFile = "voice.json";
    internal const string AdapterFolder = "adapter";
    internal const string AdapterConfig = "lora_config.json";
    internal const string AdapterWeights = "lora_weights.safetensors";
    private const long LargestAdapter = 2_000_000_000;

    private readonly Lock _gate = new();
    private IReadOnlyList<VoxCpm2Voice>? _voices;

    private sealed record Info(string Name, string Style);

    public string Directory { get; } = directory;

    /// <summary>Raised (maybe on a background thread) after a voice was added, changed or deleted.</summary>
    public event Action? Changed;

    public IReadOnlyList<VoxCpm2Voice> All()
    {
        lock (_gate) return _voices ??= Read();
    }

    public VoxCpm2Voice? Find(string id) => All().FirstOrDefault(v => string.Equals(v.Id, id, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Adds a voice. <paramref name="record"/> writes its recordings into the folder it is given (neutral.wav at least);
    /// when it fails nothing is left behind.
    /// </summary>
    public async Task<VoxCpm2Voice> AddAsync(string name, Func<string, Task> record)
    {
        name = name.Trim();
        if (name.Length == 0) throw new InvalidOperationException("Give the voice a name first.");
        if (name.Length > 60) name = name[..60];
        if (All().Any(v => string.Equals(v.Name, name, StringComparison.CurrentCultureIgnoreCase)))
            throw new InvalidOperationException($"You already have a voice called {name}.");
        var staging = Path.Combine(Directory, ".new-" + Guid.NewGuid().ToString("N")[..8]);
        System.IO.Directory.CreateDirectory(staging);
        try
        {
            await record(staging).ConfigureAwait(false);
            if (!File.Exists(Path.Combine(staging, VoxCpm2Styles.Neutral + ".wav"))) throw new InvalidOperationException("The voice has no recording.");
            WriteInfo(staging, new Info(name, VoxCpm2Styles.Neutral));
            var id = FreeId(name);
            System.IO.Directory.Move(staging, Path.Combine(Directory, id));
            Refresh();
            return Find(id) ?? throw new InvalidOperationException("The voice could not be read back.");
        }
        finally
        {
            if (System.IO.Directory.Exists(staging)) System.IO.Directory.Delete(staging, recursive: true);
        }
    }

    public void SetDefaultStyle(VoxCpm2Voice voice, string style)
    {
        WriteInfo(voice.Folder, new Info(voice.Name, VoxCpm2Styles.Pick(style, null)));
        Refresh();
    }

    /// <summary>
    /// Copies an adapter (lora_config.json and lora_weights.safetensors) into the voice once <paramref name="check"/>
    /// has loaded the copy. The voice keeps the adapter it had when anything is wrong.
    /// </summary>
    public async Task AttachAdapterAsync(VoxCpm2Voice voice, IReadOnlyList<string> files, Func<string, Task> check)
    {
        string Picked(string name) => files.FirstOrDefault(f => string.Equals(Path.GetFileName(f), name, StringComparison.OrdinalIgnoreCase))
            ?? files.Select(f => Path.Combine(Path.GetDirectoryName(f) ?? "", name)).FirstOrDefault(File.Exists)
            ?? throw new InvalidOperationException($"An adapter is two files, and {name} is missing. Pick {AdapterConfig} and {AdapterWeights}.");
        var (config, weights) = (Picked(AdapterConfig), Picked(AdapterWeights));
        if (new FileInfo(config).Length > 100_000 || new FileInfo(weights).Length > LargestAdapter)
            throw new InvalidOperationException("This adapter is too big to be one for VoxCPM2.");
        var staging = Path.Combine(voice.Folder, ".adapter-" + Guid.NewGuid().ToString("N")[..8]);
        System.IO.Directory.CreateDirectory(staging);
        try
        {
            await File.WriteAllTextAsync(Path.Combine(staging, AdapterConfig), CleanAdapterConfig(await File.ReadAllTextAsync(config).ConfigureAwait(false))).ConfigureAwait(false);
            await Task.Run(() => File.Copy(weights, Path.Combine(staging, AdapterWeights))).ConfigureAwait(false);
            await check(staging).ConfigureAwait(false);
            var target = Path.Combine(voice.Folder, AdapterFolder);
            if (System.IO.Directory.Exists(target)) System.IO.Directory.Delete(target, recursive: true);
            System.IO.Directory.Move(staging, target);
        }
        finally
        {
            if (System.IO.Directory.Exists(staging)) System.IO.Directory.Delete(staging, recursive: true);
        }
        Refresh();
    }

    public void RemoveAdapter(VoxCpm2Voice voice)
    {
        if (voice.Adapter is { } adapter) System.IO.Directory.Delete(adapter, recursive: true);
        Refresh();
    }

    public void Delete(VoxCpm2Voice voice)
    {
        System.IO.Directory.Delete(voice.Folder, recursive: true);
        Refresh();
    }

    public void Refresh()
    {
        lock (_gate) _voices = null;
        Changed?.Invoke();
    }

    /// <summary>Only the settings VoxCPM2 knows, each checked. The rest, such as the folder of whoever trained it, is dropped.</summary>
    internal static string CleanAdapterConfig(string json)
    {
        try
        {
            var from = JsonNode.Parse(json)?["lora_config"] as JsonObject ?? throw new JsonException();
            JsonArray Names(string key, params string[] known)
            {
                var names = (from[key] as JsonArray ?? throw new JsonException()).Select(n => n!.GetValue<string>()).ToArray();
                if (names.Except(known).Any()) throw new JsonException();
                return new JsonArray([.. names.Select(n => (JsonNode)n)]);
            }
            var rank = from["r"]!.GetValue<int>();
            var alpha = from["alpha"]!.GetValue<double>();
            if (rank is < 1 or > 512 || !double.IsFinite(alpha) || alpha is <= 0 or > 4096) throw new JsonException();
            string[] attention = ["q_proj", "v_proj", "k_proj", "o_proj"];
            return new JsonObject
            {
                ["lora_config"] = new JsonObject
                {
                    ["enable_lm"] = from["enable_lm"]!.GetValue<bool>(),
                    ["enable_dit"] = from["enable_dit"]!.GetValue<bool>(),
                    ["enable_proj"] = from["enable_proj"]?.GetValue<bool>() ?? false,
                    ["r"] = rank,
                    ["alpha"] = alpha,
                    ["dropout"] = 0.0, // only training uses it
                    ["target_modules_lm"] = Names("target_modules_lm", attention),
                    ["target_modules_dit"] = Names("target_modules_dit", attention),
                    ["target_proj_modules"] = from["target_proj_modules"] is null ? new JsonArray()
                        : Names("target_proj_modules", "enc_to_lm_proj", "lm_to_dit_proj", "res_to_dit_proj", "fusion_concat_proj"),
                },
            }.ToJsonString();
        }
        catch (Exception ex) when (ex is JsonException or NullReferenceException or InvalidOperationException or FormatException)
        {
            throw new InvalidOperationException($"{AdapterConfig} is not the settings file of a VoxCPM2 adapter.", ex);
        }
    }

    private string FreeId(string name)
    {
        var slug = new string([.. name.ToLowerInvariant().Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-')]).Trim('-');
        while (slug.Contains("--", StringComparison.Ordinal)) slug = slug.Replace("--", "-", StringComparison.Ordinal);
        slug = "my-" + (slug.Length == 0 ? "voice" : slug); // "my-": never a name Windows keeps for itself, such as "con"
        var id = slug;
        var number = 2;
        while (System.IO.Directory.Exists(Path.Combine(Directory, id))) id = $"{slug}-{number++}";
        return id;
    }

    private static void WriteInfo(string folder, Info info) =>
        File.WriteAllText(Path.Combine(folder, InfoFile), JsonSerializer.Serialize(info, JsonSerializerOptions.Web));

    private IReadOnlyList<VoxCpm2Voice> Read()
    {
        if (!System.IO.Directory.Exists(Directory)) return [];
        var voices = new List<VoxCpm2Voice>();
        foreach (var folder in System.IO.Directory.EnumerateDirectories(Directory).Where(d => !Path.GetFileName(d).StartsWith('.')))
        {
            var id = Path.GetFileName(folder);
            try
            {
                if (!File.Exists(Path.Combine(folder, VoxCpm2Styles.Neutral + ".wav"))) continue;
                var info = JsonSerializer.Deserialize<Info>(File.ReadAllText(Path.Combine(folder, InfoFile)), JsonSerializerOptions.Web);
                var adapter = Path.Combine(folder, AdapterFolder);
                voices.Add(new VoxCpm2Voice(id, string.IsNullOrWhiteSpace(info?.Name) ? id : info.Name, folder)
                {
                    DefaultStyle = VoxCpm2Styles.Pick(info?.Style, null),
                    Recordings = [.. VoxCpm2Styles.All.Where(s => File.Exists(Path.Combine(folder, s + ".wav")))],
                    Adapter = File.Exists(Path.Combine(adapter, AdapterWeights)) ? adapter : null,
                });
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                log.Warn("Speech", $"The VoxCPM2 voice \"{id}\" could not be read: {ex.Message}");
            }
        }
        return [.. voices.OrderBy(v => v.Name, StringComparer.CurrentCultureIgnoreCase)];
    }
}
