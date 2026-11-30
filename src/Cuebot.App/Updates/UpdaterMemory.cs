using System.Text.Json;
using Cuebot.Core.Storage;
using Cuebot.Update;

namespace Cuebot.App.Updates;

/// <summary>
/// What the updater must never forget, in <c>&lt;data&gt;/updates/updater.json</c>. That folder is not in backups, so
/// restoring one cannot make Cuebot accept an old channel index again or offer a version that was just rolled back.
/// </summary>
public sealed class UpdaterMemory
{
    /// <summary>Picks this install's place in a staged rollout. Random, and it never leaves this computer.</summary>
    public string InstallId { get; set; } = "";

    /// <summary>The serial of the newest index accepted, per channel.</summary>
    public Dictionary<string, long> Serials { get; set; } = [];

    /// <summary>A version the streamer does not want, or one that was rolled back. A newer one asks again.</summary>
    public string? SkippedVersion { get; set; }

    /// <summary>The prompt was closed: do not ask about this version before <see cref="AskAgainAfter"/>.</summary>
    public string? PostponedVersion { get; set; }
    public DateTimeOffset? AskAgainAfter { get; set; }

    /// <summary>The streamer chose "After my stream" for this version; it survives a restart.</summary>
    public string? AfterStreamVersion { get; set; }

    /// <summary>The streamer asked to go back from this version (not an automatic rollback).</summary>
    public string? WentBackFrom { get; set; }

    /// <summary>
    /// Starts that handed over to the helper in a row. A helper that cannot do its work must not keep Cuebot from opening
    /// for ever (<see cref="UpdateStartup.MaxHelperTries"/>).
    /// </summary>
    public int HelperTries { get; set; }

    /// <summary>The withdrawal banner was closed for this version.</summary>
    public string? DismissedWithdrawal { get; set; }
}

public sealed class UpdaterMemoryStore
{
    public const string FileName = "updater.json";
    private readonly object _gate = new();
    private readonly string _path;

    public UpdaterMemoryStore(string dataRoot)
    {
        _path = Path.Combine(UpdatePaths.UpdatesFolder(dataRoot), FileName);
        try
        {
            if (File.Exists(_path)) Value = JsonSerializer.Deserialize<UpdaterMemory>(File.ReadAllText(_path), Json.Options) ?? new();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException) { }
        if (Value.InstallId.Length == 0) Value.InstallId = Guid.NewGuid().ToString("N");
    }

    public UpdaterMemory Value { get; } = new();

    /// <summary>Changes and saves. A failed save is ignored: the change then lasts until Cuebot closes.</summary>
    public void Update(Action<UpdaterMemory> change)
    {
        lock (_gate)
        {
            change(Value);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                var temp = _path + ".tmp";
                File.WriteAllText(temp, JsonSerializer.Serialize(Value, Json.Options));
                File.Move(temp, _path, overwrite: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
