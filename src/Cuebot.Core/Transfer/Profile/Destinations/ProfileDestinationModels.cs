using System.Text.Json.Serialization;

namespace Cuebot.Core.Transfer.Profile.Destinations;

/// <summary>Which part of a source profile an entry describes.</summary>
public enum DestinationArea
{
    Action,
    DatabaseTable,
    Event,
    Field,
    OverlayWidget,
    RecordType,
    Requirement,
    Setting,
}

/// <summary>Where a source item ends up when a profile is moved into Cuebot.</summary>
public enum DestinationStatus
{
    /// <summary>Cuebot has the same behaviour today.</summary>
    Works,

    /// <summary>Cuebot has a destination today, with a behaviour difference explained by the reason.</summary>
    Differs,

    /// <summary>The streamer must act (sign in, pick a file, enter a key, recreate a reward, or review code).</summary>
    NeedsYou,

    /// <summary>Delivered by a later stage of the transfer plan (see <see cref="ProfileDestinationEntry.PlanStage"/>).</summary>
    Planned,

    /// <summary>Stored safely for later use without turning on or losing data.</summary>
    Kept,

    /// <summary>Not imported, with a plain-language reason.</summary>
    LeftOut,

    /// <summary>Login, password, key, or snapshot containing credentials; never read into an imported profile.</summary>
    Secret,

    /// <summary>Not present in the destination catalog; never guessed or dropped silently.</summary>
    Unknown,
}

/// <summary>Kind of Cuebot destination named by a <see cref="DestinationTarget"/>.</summary>
public enum DestinationKind
{
    Trigger,
    SubAction,
    Widget,
    Setting,
    Store,
    Feature,
    SpeechEngine,
}

/// <summary>One concrete Cuebot destination verified against the app's registries or types.</summary>
public sealed record DestinationTarget(
    DestinationKind Kind,
    string Id);

/// <summary>Destination rule for one setting, field, record type, action mode, event, requirement, widget, or table.</summary>
public sealed record ProfileDestinationEntry
{
    public required DestinationArea Area { get; init; }
    public required string Key { get; init; }
    public required DestinationStatus Status { get; init; }
    public IReadOnlyList<DestinationTarget> Targets { get; init; } = [];
    public required string Reason { get; init; }
    public string? ReasonArg { get; init; }
    public required string PlanStage { get; init; }
    public bool Sensitive { get; init; }

    /// <summary>Primary Cuebot destination, or null when the item has no direct target.</summary>
    [JsonIgnore]
    public DestinationTarget? Destination => Targets.Count > 0 ? Targets[0] : null;

    /// <summary>False when returned for a key that does not appear in the catalog.</summary>
    [JsonIgnore]
    public bool IsKnown => Status != DestinationStatus.Unknown;
}
