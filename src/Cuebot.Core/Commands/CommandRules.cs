using System.Text.Json.Serialization;

namespace Cuebot.Core.Commands;

public sealed class CommandRules
{
    /// <summary>Only commands with this option compete for one place per message.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CommandRouting? Routing { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<CommandRequirement>? Requirements { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RefundOnFailure { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public CommandFeedback? Feedback { get; set; }
}

public sealed class CommandRouting
{
    /// <summary>Null means public. A personal command must have both parts of its owner's identity.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OwnerPlatform { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? OwnerId { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool AutoPrefix { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool ShortestFirst { get; set; }
}

public enum CommandErrorScope { Rule, Command, Kind, Global, Silent }

public sealed class CommandFeedback
{
    public CommandErrorScope Scope { get; set; }
    public int Seconds { get; set; } = 10;
    public bool MentionViewer { get; set; }
    public string? DefaultReply { get; set; }
}

public enum RequirementKind { Unsupported, Roles, Cost, Balance, Rank, Viewers, Argument, Cooldown }
public enum CommandCost { Fixed, Minimum, Range }
public enum RankComparison { AtLeast, Equal, AtMost }
public enum CommandInput { Text, WholeNumber, Decimal, Viewer }
public enum CommandCooldown { Command, Person, Group, PersonInGroup }

/// <summary>One ordered check. Name holds an argument, rank, cooldown group or unsupported feature name.</summary>
public sealed class CommandRequirement
{
    public RequirementKind Kind { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Name { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? FailureReply { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public List<string>? Groups { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Currency { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public CommandCost Cost { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long Amount { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public long Maximum { get; set; }
    /// <summary>One-based word for a variable cost. Zero tries the first two words.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Word { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public RankComparison Comparison { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int Seconds { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool RunForEachViewer { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public CommandInput Input { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Optional { get; set; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public CommandCooldown Cooldown { get; set; }
}
