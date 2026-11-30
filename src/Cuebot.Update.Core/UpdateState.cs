using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cuebot.Update.Core;

/// <summary>The values of <see cref="UpdateState.State"/>.</summary>
public static class UpdateStates
{
    public const string Staged = "staged";
    public const string Swapping = "swapping";
    public const string Swapped = "swapped";
    public const string Starting = "starting";
    public const string Healthy = "healthy";
    public const string RolledBack = "rolledBack";
    public const string Failed = "failed";
}

/// <summary>The values of <see cref="UpdateState.Kind"/>.</summary>
public static class UpdateKinds
{
    public const string Folder = "folder";
    public const string AppImage = "appImage";
    public const string MacApp = "macApp";
}

/// <summary>How to start Cuebot after a swap.</summary>
public sealed class UpdateLaunch
{
    public string File { get; set; } = "";
    public string[] Args { get; set; } = [];
}

/// <summary>
/// The update journal, <c>&lt;data&gt;/updates/update-state.json</c>: written by Cuebot when an update is ready, then by
/// the helper during the swap, then by the new Cuebot once it runs well.
/// </summary>
public sealed class UpdateState
{
    public const int CurrentSchema = 1;
    public const string FolderName = "updates";
    public const string FileName = "update-state.json";

    public int Schema { get; set; } = CurrentSchema;
    public string State { get; set; } = "";
    public string Kind { get; set; } = "";
    public string From { get; set; } = "";
    public string To { get; set; } = "";

    /// <summary>The program folder, AppImage file or app bundle that is replaced.</summary>
    public string Target { get; set; } = "";
    public string Staged { get; set; } = "";
    public string Previous { get; set; } = "";
    public string Failed { get; set; } = "";
    public UpdateLaunch Launch { get; set; } = new();

    /// <summary>The Cuebot the helper waits for, and when that process started (process ids are reused).</summary>
    public int WaitPid { get; set; }
    public DateTimeOffset? WaitPidStart { get; set; }

    /// <summary>Starts of the new version that have not become healthy.</summary>
    public int Starts { get; set; }

    /// <summary>The pinned backup a rollback restores; null restores nothing.</summary>
    public string? Backup { get; set; }
    public string? Error { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public static string PathIn(string dataRoot) => Path.Combine(dataRoot, FolderName, FileName);

    /// <summary>The journal at <paramref name="path"/>, or null when there is none or it cannot be read.</summary>
    public static UpdateState? Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var state = JsonSerializer.Deserialize(File.ReadAllText(path), UpdateStateJson.Default.UpdateState);
            return state is { Schema: CurrentSchema } ? state : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>Writes the journal in one step, so a reader never sees half of it.</summary>
    public void Save(string path, DateTimeOffset now)
    {
        UpdatedAt = now;
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(this, UpdateStateJson.Default.UpdateState));
        File.Move(temp, path, overwrite: true);
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = true)]
[JsonSerializable(typeof(UpdateState))]
internal sealed partial class UpdateStateJson : JsonSerializerContext;
