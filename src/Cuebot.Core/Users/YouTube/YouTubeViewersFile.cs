using System.Text.Json.Serialization;

namespace Cuebot.Core.Users.YouTube;

/// <summary>The dates that decide how long a YouTube viewer is kept, apart from "last seen" in the viewer list.</summary>
public sealed class YouTubeViewerDates
{
    /// <summary>When YouTube last confirmed the channel and its name.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Checked { get; set; }

    /// <summary>When the viewer was last active: seen in chat, or the date an import brought along.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Active { get; set; }

    /// <summary>When Cuebot first noticed a viewer nobody has any date for.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Noticed { get; set; }

    /// <summary>The end of the extra days for a viewer whose time ran out while Cuebot was closed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? GraceUntil { get; set; }
}

/// <summary>youtube-viewers.json.</summary>
public sealed class YouTubeViewersFile
{
    public int Version { get; set; } = 1;

    /// <summary>Keep viewers who stay away, by checking them with YouTube every month. Off: they go after 30 days.</summary>
    public bool KeepInactive { get; set; } = true;

    /// <summary>For how many months after they were last active (1 to 12).</summary>
    public int Months { get; set; } = YouTubeViewerKeeper.MaxMonths;

    public DateTimeOffset? LastRun { get; set; }

    /// <summary>Set while the computer's clock is earlier than the last run.</summary>
    public DateTimeOffset? ClockBackSince { get; set; }

    /// <summary>Quota units the refresh spent in the quota day that ends at <see cref="UnitsDayEnds"/>.</summary>
    public int Units { get; set; }
    public DateTimeOffset? UnitsDayEnds { get; set; }

    /// <summary>The part of <see cref="Units"/> an import spent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ImportUnits { get; set; }

    public int ErasedInactive { get; set; }
    public int ErasedGone { get; set; }
    public int ErasedNotChecked { get; set; }
    public DateTimeOffset? LastErased { get; set; }

    /// <summary>By channel id (or by name, for a viewer known by name only).</summary>
    public Dictionary<string, YouTubeViewerDates> Viewers { get; set; } = [];
}

/// <summary>What the Users page shows about kept YouTube viewers.</summary>
public sealed record YouTubeKeepStatus
{
    /// <summary>YouTube viewers with something worth keeping.</summary>
    public int Kept { get; init; }

    /// <summary>When the next one is due to be checked with YouTube.</summary>
    public DateTimeOffset? NextRefresh { get; init; }

    /// <summary>Viewers due for a check now.</summary>
    public int Waiting { get; init; }

    /// <summary>When the first waiting viewer is erased unless YouTube can be asked before.</summary>
    public DateTimeOffset? ErasedFrom { get; init; }

    /// <summary>Why YouTube cannot be asked now; null when it can.</summary>
    public string? Problem { get; init; }

    public int ErasedInactive { get; init; }
    public int ErasedGone { get; init; }
    public int ErasedNotChecked { get; init; }
    public int Erased => ErasedInactive + ErasedGone + ErasedNotChecked;
    public DateTimeOffset? LastErased { get; init; }

    /// <summary>False until the first run after start.</summary>
    public bool Known { get; init; }
}
