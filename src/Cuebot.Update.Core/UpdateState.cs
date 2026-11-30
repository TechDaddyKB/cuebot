using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cuebot.Update;

/// <summary>How far an update has come (the <c>state</c> field).</summary>
[JsonConverter(typeof(UpdatePhaseConverter))]
public enum UpdatePhase
{
    /// <summary>Downloaded, verified and unpacked next to the program; nothing moved yet.</summary>
    Staged,
    /// <summary>Renames are in progress (also while undoing or rolling back); <see cref="UpdateState.Step"/> says which.</summary>
    Swapping,
    /// <summary>The new version is in place and has not been started.</summary>
    Swapped,
    /// <summary>The new version is being started and watched.</summary>
    Starting,
    /// <summary>The new version says it works. Written by Cuebot.</summary>
    Healthy,
    /// <summary>The old version is back in place.</summary>
    RolledBack,
    /// <summary>The update was not applied and the old version is in place, or it cannot be undone; <see cref="UpdateState.Error"/> says why.</summary>
    Failed,
}

[JsonConverter(typeof(UpdateKindConverter))]
public enum UpdateKind
{
    /// <summary>A program folder (Windows zip, Linux tarball).</summary>
    Folder,
    /// <summary>One executable file.</summary>
    AppImage,
    /// <summary>A macOS application bundle.</summary>
    MacApp,
}

/// <summary>The program to start: the same path before and after the swap.</summary>
public sealed record UpdateLaunch
{
    /// <summary>Inside <see cref="UpdateState.Target"/>; the target itself for an AppImage.</summary>
    public string File { get; set; } = "";
    /// <summary>Arguments to keep. The helper adds <c>--after-update</c> or <c>--rolled-back-from</c>.</summary>
    public string[] Args { get; set; } = [];
}

/// <summary>
/// <c>&lt;data&gt;/updates/update-state.json</c>: the journal Cuebot and the helper share.
/// <list type="bullet">
/// <item>Cuebot writes <see cref="UpdatePhase.Staged"/>, then starts <c>cuebot-update apply</c> and quits.</item>
/// <item>The helper writes every later state except <see cref="UpdatePhase.Healthy"/>.</item>
/// <item>While the state is <see cref="UpdatePhase.Starting"/>, Cuebot adds one to <see cref="Starts"/> at each start.
/// If it already was <see cref="MaxStarts"/> before adding, it starts <c>cuebot-update rollback</c> and quits. The helper
/// counts a start only when Cuebot did not (it crashed before it could).</item>
/// <item>Whoever starts the helper puts its own process into <see cref="WaitPid"/> first
/// (<see cref="UpdateProcess.StartTimeOf"/> gives <see cref="WaitPidStart"/>).</item>
/// </list>
/// </summary>
public sealed record UpdateState
{
    public const int CurrentSchema = 1;
    /// <summary>Failed starts before rolling back.</summary>
    public const int MaxStarts = 2;
    /// <summary>The value of <see cref="Request"/> that asks Cuebot to restore <see cref="Backup"/> at its next start.</summary>
    public const string RestoreBackup = "restore-backup";

    public int Schema { get; set; } = CurrentSchema;
    public UpdatePhase State { get; set; }
    public UpdateKind Kind { get; set; }
    /// <summary>The version that was installed.</summary>
    public string From { get; set; } = "";
    /// <summary>The version to install.</summary>
    public string To { get; set; } = "";
    /// <summary>The program folder, AppImage file or Cuebot.app. Absolute, like the three paths below, which are its siblings.</summary>
    public string Target { get; set; } = "";
    public string Staged { get; set; } = "";
    public string Previous { get; set; } = "";
    public string Failed { get; set; } = "";
    public UpdateLaunch Launch { get; set; } = new();
    /// <summary>The process to wait for before renaming; once the new version runs, that process. 0: none.</summary>
    public int WaitPid { get; set; }
    /// <summary>When <see cref="WaitPid"/> started (Unix time, milliseconds), so a reused number is not mistaken for it. 0: unknown.</summary>
    public long WaitPidStart { get; set; }
    public int Starts { get; set; }
    /// <summary>File name of the pinned backup; empty or null means keep the current data when rolling back.</summary>
    public string? Backup { get; set; }
    /// <summary><see cref="RestoreBackup"/> after a rollback with a <see cref="Backup"/>. Cuebot clears it once it acted on it.</summary>
    public string? Request { get; set; }
    public string? Error { get; set; }
    /// <summary>The helper's position between renames; only the helper reads or writes it.</summary>
    public string? Step { get; set; }
    /// <summary>Where the version before the previous one is kept meanwhile, when the usual name was taken. Only the helper's.</summary>
    public string? Parked { get; set; }
    /// <summary>When the new version was put in place (Unix time, milliseconds): what runs from the target since then is its own. Only the helper's.</summary>
    public long Placed { get; set; }
    /// <summary>
    /// The new version's window (or its headless services) is up. Cuebot sets it; from then on the helper never ends the
    /// process, however long it takes to become healthy.
    /// </summary>
    public bool UiUp { get; set; }
    /// <summary>The new version was closed normally: not a failed start, and the helper is done. Cuebot sets it.</summary>
    public bool Closed { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    /// <summary>Fields this version does not know, written back unchanged.</summary>
    [JsonExtensionData]
    public Dictionary<string, JsonElement>? Other { get; set; }
}

internal sealed class UpdatePhaseConverter() : JsonStringEnumConverter<UpdatePhase>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

internal sealed class UpdateKindConverter() : JsonStringEnumConverter<UpdateKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false);

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(UpdateState))]
internal sealed partial class UpdateJson : JsonSerializerContext;
