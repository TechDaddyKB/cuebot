using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>What Cuebot cannot check about a rule. Its command lets nobody through and has to stay off.</summary>
/// <param name="What">Said to a viewer: "Cuebot cannot check …".</param>
/// <param name="Why">Said to the streamer.</param>
internal sealed record RuleProblem(string What, string Why)
{
    public static readonly RuleProblem Patreon = new("Patreon benefits", "Only some Patreon members may use it. Cuebot cannot check that, so it stays off.");
    public static readonly RuleProblem TrovoRole = new("a role it does not have", "Only viewers with a custom Trovo role may use it. Cuebot cannot check that, so it stays off.");
    public static readonly RuleProblem YouTubeLevel = new("one YouTube membership level", "Only one YouTube membership level may use it. Cuebot cannot check that, so it stays off.");
    public static readonly RuleProblem UnknownRole = new("a role it does not have", "Who may use it is not clear. Cuebot has no group for that role, so it stays off.");
    public static readonly RuleProblem Targets = new("two viewer targets", "It waits for two different numbers of viewers. Cuebot can count only one, so it stays off.");

    /// <summary>All of a rule. The report and the import ask the same question. Links to currencies are the import's business.</summary>
    public static IEnumerable<RuleProblem> Of(SourceCommand command, SourceRequirement rule, SourceProfile source)
    {
        var fields = rule.Fields;
        return new[]
        {
            rule.Kind switch
            {
                "RoleRequirementModel" => Platform(fields),
                "CooldownRequirementModel" => Cooldown(fields),
                "CurrencyRequirementModel" => Cost(fields, source),
                "RankRequirementModel" => Rank(fields, source),
                "InventoryRequirementModel" => Inventory,
                "ArgumentsRequirementModel" => fields.List("Items").Select(i => Word(i.Fields)).FirstOrDefault(p => p is not null),
                "ThresholdRequirementModel" => null,
                DeleteMessageRule.Kind => null,
                _ => Unknown,
            },
            rule.Kind == "RoleRequirementModel" ? Role(command, fields, source) : null,
        }.OfType<RuleProblem>();
    }

    /// <summary>The other bot saves these with every command. Like this they do nothing.</summary>
    public static bool IsUnset(SourceRequirement rule) => rule.Kind switch
    {
        "ArgumentsRequirementModel" => rule.Fields.List("Items").Count == 0,
        "ThresholdRequirementModel" => rule.Fields.Integer("Amount") <= 1,
        "CooldownRequirementModel" => rule.Fields.Choice("Type")?.Number is 0 or 1 && rule.Fields.Integer("IndividualAmount") <= 0,
        DeleteMessageRule.Kind => !rule.Fields.Flag("DeleteChatMessageWhenRun") && !rule.Fields.Flag("DontDeleteChatMessageWhenRun") && !rule.Fields.Flag("ShowOnChatContextMenu"),
        _ => false,
    };

    public static readonly RuleProblem Inventory = new("inventory items", "It takes items from an inventory. Cuebot has no inventories, so it stays off.");
    public static readonly RuleProblem Unknown = new("a rule it does not know", "It has a rule Cuebot does not know, so it stays off.");

    public static RuleProblem? Platform(SourceFields fields) =>
        fields.Choice("StreamingPlatform") is { } only && only.Number is not (0 or ViewerAccounts.EveryPlatform) && !ViewerAccounts.Platforms.ContainsKey(only.Number)
            ? new("a platform it does not have", "Only viewers of a platform Cuebot does not have may use it, so it stays off.") : null;

    /// <summary>With the groups that may use it, or none for everybody.</summary>
    public static RuleProblem? Role(SourceCommand command, SourceFields fields, SourceProfile source) => Role(command, fields, source, out _);

    public static RuleProblem? Role(SourceCommand command, SourceFields fields, SourceProfile source, out List<string> groups)
    {
        var exact = source.Settings.Flag(CommandRulesImport.ExactRoles);
        groups = CommandRulesImport.GroupsOf(fields, exact, exact && !HasEventTier(command), out var problem);
        return problem;
    }

    /// <summary>An event that says itself which tier it is about.</summary>
    public static bool HasEventTier(SourceCommand command) => command.EventType?.Number is 220 or 221;

    public static RuleProblem? Cooldown(SourceFields fields) => fields.Choice("Type")?.Number switch
    {
        0 or 1 => null,
        2 or 3 => string.IsNullOrWhiteSpace(fields.Text("GroupName")) ? new("its cooldown", "Its shared cooldown has no name, so it stays off.") : null,
        _ => new("its cooldown", "Its cooldown could not be read, so it stays off."),
    };

    public static SourceCurrency? Currency(SourceFields fields, string name, SourceProfile source) =>
        fields.Id(name) is { } id ? source.Currencies.FirstOrDefault(c => c.OwnId == id) : null;

    public static RuleProblem? Cost(SourceFields fields, SourceProfile source) =>
        Currency(fields, "CurrencyID", source) is null ? new("its price", "It costs points that no longer exist, so it stays off.")
            : fields.Choice("RequirementType")?.Number is not (>= 0 and <= 2) || MoveReportBuilder.BadCost(fields) ? new("its price", "Its price could not be read, so it stays off.") : null;

    public static RuleProblem? Rank(SourceFields fields, SourceProfile source) =>
        Currency(fields, "RankSystemID", source) is not { } system || system.Ranks.All(r => r.Name != (fields.Text("RankName") ?? "")) ? new("its rank", "It needs a rank that no longer exists, so it stays off.")
            : fields.Choice("MatchType")?.Number is not (>= 0 and <= 2) ? new("its rank", "The rank it needs could not be read, so it stays off.") : null;

    public static RuleProblem? Word(SourceFields fields) =>
        fields.Choice("Type")?.Number is not (>= 0 and <= 3) ? new("its words", "Which words it needs could not be read, so it stays off.") : null;
}
