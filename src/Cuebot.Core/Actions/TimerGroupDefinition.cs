using System.Text.Json.Serialization;

namespace Cuebot.Core.Actions;

/// <summary>A shared schedule that takes one turn through its members each time it fires.</summary>
public sealed class TimerGroupDefinition
{
    public const string DefaultName = "Default";

    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = DefaultName;
    public int IntervalSeconds { get; set; } = 300;
    public bool Enabled { get; set; } = true;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int MinChatLines { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Shuffle { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OnlyWhileLive { get; set; }

    /// <summary>Chat destinations and the platforms that count as live. Null or empty means any.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Platforms { get; set; }

    public List<TimerGroupMember> Members { get; set; } = [];

    internal static TimerGroupDefinition? Find(IEnumerable<TimerGroupDefinition> groups, string idOrName) =>
        (Guid.TryParse(idOrName, out var id) ? groups.FirstOrDefault(g => g.Id == id) : null)
        ?? groups.FirstOrDefault(g => string.Equals(g.Name.Trim(), idOrName, StringComparison.OrdinalIgnoreCase));
}

/// <summary>Either an action (by stable id) or a plain chat message.</summary>
public sealed class TimerGroupMember
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public bool Enabled { get; set; } = true;

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? ActionId { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Message { get; set; }

    /// <summary>This member's own chat destinations. Null or empty uses the group's; the live check always uses the group's.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Platforms { get; set; }
}
