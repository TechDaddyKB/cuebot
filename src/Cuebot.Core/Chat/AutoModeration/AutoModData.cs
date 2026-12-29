using Cuebot.Core.Users;

namespace Cuebot.Core.Chat.AutoModeration;

/// <summary>The strikes of one account.</summary>
public sealed class AutoModStrikes
{
    public string Platform { get; set; } = "";
    public string UserId { get; set; } = "";
    public string UserName { get; set; } = "";
    public int Count { get; set; }
    public DateTimeOffset Last { get; set; }

    internal ViewerRef Who => new(Platform, UserId, UserName);
}

/// <summary>One message a rule applied to, and what came of it.</summary>
public sealed record AutoModLogRow
{
    public string Id { get; init; } = Guid.NewGuid().ToString("N");
    public DateTimeOffset Time { get; init; }
    public string Platform { get; init; } = "";
    public string UserId { get; init; } = "";
    public string UserName { get; init; } = "";
    public string Text { get; init; } = "";

    /// <summary>One of <see cref="AutoModRuleIds"/>; empty for a strike a step gave.</summary>
    public string Rule { get; init; } = "";

    /// <summary>In words a viewer may read.</summary>
    public string Reason { get; init; } = "";

    /// <summary>What it was found by: a word of the list, a site, a number.</summary>
    public string Matched { get; init; } = "";

    /// <summary>Written down only; nothing was done.</summary>
    public bool WatchOnly { get; init; }

    /// <summary>What was to be done on the platform.</summary>
    public AutoModAction Action { get; init; }

    public int TimeoutSeconds { get; init; }

    /// <summary>The person's strikes with this one; 0 when it gave none.</summary>
    public int Strikes { get; init; }

    /// <summary>How it went, in a sentence: why something was left out or failed. Empty when all went as it should.</summary>
    public string Note { get; init; } = "";

    /// <summary>The row of the mod log that a timeout or ban can be lifted by.</summary>
    public string ModLogId { get; init; } = "";

    /// <summary>This strike was already taken away, expired or replaced. Undo must leave newer strikes alone.</summary>
    public bool StrikeRemoved { get; init; }

    public bool Undone { get; init; }

    internal ViewerRef Who => new(Platform, UserId, UserName);
}

/// <summary>What a platform with a daily limit was used for today.</summary>
public sealed class AutoModUnits
{
    public int Used { get; set; }
    public DateTimeOffset ResetsAt { get; set; }
}

/// <summary>auto-moderation-data.json: strikes, the log, and what was used of the daily limit.</summary>
public sealed class AutoModData
{
    public List<AutoModStrikes> Strikes { get; set; } = [];

    /// <summary>Oldest first.</summary>
    public List<AutoModLogRow> Log { get; set; } = [];

    public Dictionary<string, AutoModUnits> Units { get; set; } = [];
}
