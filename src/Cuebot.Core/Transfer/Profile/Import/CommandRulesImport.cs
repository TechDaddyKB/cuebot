using Cuebot.Core.Commands;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>
/// The conditions of a command as Cuebot's own rules, in the same order. A rule Cuebot cannot check becomes one that lets
/// nobody through, and keeps the command off.
/// </summary>
internal sealed class CommandRulesImport(ProfileImportBuilder builder, IImportLinks links, IEnumerable<CommandDefinition> others)
{
    private static readonly (long Role, string Group)[] LowToHigh = [(300, BuiltInGroups.Followers), (400, BuiltInGroups.Regulars), (500, BuiltInGroups.Vips), (600, BuiltInGroups.Subscribers), (800, BuiltInGroups.Moderators), (900, "@Broadcasters")];
    private static readonly Dictionary<long, string> Groups = new()
    {
        [100] = "@Everyone", [300] = BuiltInGroups.Followers, [301] = BuiltInGroups.Followers, [400] = BuiltInGroups.Regulars, [500] = BuiltInGroups.Vips, [501] = BuiltInGroups.Vips,
        [600] = BuiltInGroups.Subscribers, [601] = BuiltInGroups.Subscribers, [800] = BuiltInGroups.Moderators, [900] = "@Broadcasters",
    };

    private readonly Dictionary<string, long> _groupSeconds = builder.Source.CooldownGroups.GroupBy(g => g.Name.Trim(), StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.First().Seconds, StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _taken = others.SelectMany(c => c.ExtraRules?.Requirements ?? [])
        .Where(r => r is { Kind: RequirementKind.Cooldown, Cooldown: CommandCooldown.Group or CommandCooldown.PersonInGroup })
        .Select(r => r.Name?.Trim() ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _groupNames = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The setting of the source that takes roles literally: without it, a role also means every role above it.</summary>
    internal const string ExactRoles = "ExplicitUserRoleRequirements";

    /// <summary>The groups a role of the source means; none for everybody.</summary>
    /// <param name="exactTier">Only one subscriber tier fits, not the ones above it.</param>
    /// <param name="problem">What Cuebot cannot check, and how to say that about a command.</param>
    internal static List<string> GroupsOf(SourceFields fields, bool exact, bool exactTier, out RuleProblem? problem)
    {
        problem = null;
        if (fields.Text("PatreonBenefitID") is { Length: > 0 }) return No(RuleProblem.Patreon, out problem);
        if (fields.Text("TrovoCustomRole") is { Length: > 0 }) return No(RuleProblem.TrovoRole, out problem);

        List<string> groups;
        var listed = fields.List("UserRoleList").Select(r => r.Choice?.Number ?? -1).ToList();
        if (MoveReportBuilder.TierProblem(fields, exactTier) is { } tierProblem) return No(new("its subscriber tier", tierProblem), out problem);
        if (listed.Count == 0 && fields.Choice("UserRole")?.Number is { } single)
        {
            if (single == 100) return [];
            if (!exact)
            {
                // Everybody from this role up. In the other bot a subscriber stands above a VIP.
                var from = single switch { 301 => 300, 501 => 500, 601 => 600, _ => single };
                if (LowToHigh.All(r => r.Role != from)) return No(RuleProblem.UnknownRole, out problem);
                groups = [.. LowToHigh.Where(r => r.Role >= from).Select(r => r.Group)];
            }
            else groups = [Groups.GetValueOrDefault(single, "")];
        }
        else
        {
            SourceReads.Mark(fields, "UserRole");   // from before there were lists; the list decides
            groups = [.. listed.Select(r => Groups.GetValueOrDefault(r, "")).Distinct()];
        }
        if (groups.Contains("@Everyone")) return [];
        if (groups.Count == 0 || groups.Contains("")) return No(RuleProblem.UnknownRole, out problem);

        var subscribers = groups.IndexOf(BuiltInGroups.Subscribers);
        if (subscribers >= 0)
        {
            var lowest = listed.Count == 0 && fields.Choice("UserRole")?.Number is 600 or 601 || listed.Any(r => r is 600 or 601);
            if (lowest && fields.Integer("SubscriberTier") is var tier && tier >= 2) groups[subscribers] = tier == 2 ? BuiltInGroups.SubscribersT2 : BuiltInGroups.SubscribersT3;
            // Nobody may be let in who could not use it before.
            if (lowest && fields.Text("YouTubeMembershipLevelID") is { Length: > 0 })
                return No(RuleProblem.YouTubeLevel, out problem);
        }
        return groups;

        static List<string> No(RuleProblem why, out RuleProblem? problem)
        {
            problem = why;
            return [];
        }
    }

    /// <summary>The rules, or null when everybody may run it at any time.</summary>
    /// <param name="platform">Set when only one platform may use it.</param>
    public CommandRules? Read(SourceCommand command, ProfileImportDraft item, out string? platform)
    {
        platform = null;
        var rules = new List<CommandRequirement>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rule in command.Requirements)
        {
            var fields = rule.Fields;
            switch (rule.Kind)
            {
                case "RoleRequirementModel":
                    if (RuleProblem.Platform(fields) is { } unknown) Unsupported(unknown, fields, "StreamingPlatform");
                    else if (fields.Choice("StreamingPlatform") is { } only && ViewerAccounts.Platforms.TryGetValue(only.Number, out var named)) platform = named;
                    Role(fields);
                    break;
                case "CooldownRequirementModel":
                    Cooldown(fields);
                    break;
                case "CurrencyRequirementModel":
                    Cost(fields);
                    break;
                case "RankRequirementModel":
                    Rank(fields);
                    break;
                case "InventoryRequirementModel":
                    Unsupported(RuleProblem.Inventory, fields);
                    break;
                case "ArgumentsRequirementModel":
                    foreach (var word in fields.List("Items")) Word(word.Fields);
                    break;
                case "ThresholdRequirementModel":
                    if (fields.Integer("Amount") > 1)
                    {
                        if (fields.Flag("RunForEachUser")) item.Note(MoveReportBuilder.ViewerTargetNote);
                        rules.Add(new() { Kind = RequirementKind.Viewers, Amount = fields.Integer("Amount"), Seconds = Seconds(fields.Integer("TimeSpan")), RunForEachViewer = fields.Flag("RunForEachUser") });
                    }
                    break;
                case DeleteMessageRule.Kind:
                    if (DeleteMessageRule.NoteOf(command, fields, builder.Source.Settings) is { } note) item.Note(note);
                    break;
                default:
                    Unsupported(RuleProblem.Unknown, fields);
                    break;
            }
        }
        // Two targets for the number of viewers cannot both be counted.
        if (rules.Count(r => r.Kind == RequirementKind.Viewers) > 1) Unsupported(RuleProblem.Targets, SourceFields.Empty);
        return rules.Count == 0 ? null : new CommandRules { Requirements = rules, Feedback = Feedback() };

        // What was read only to find that out does not come over.
        void Unsupported(RuleProblem problem, SourceFields fields, params ReadOnlySpan<string> names)
        {
            rules.Add(new() { Kind = RequirementKind.Unsupported, Name = problem.What });
            item.Block(problem.Why);
            SourceReads.Forget(fields, names);
        }

        void Role(SourceFields fields)
        {
            if (RuleProblem.Role(command, fields, builder.Source, out var groups) is { } problem)
            {
                var everybody = fields.Choice("UserRole")?.Number == 100;   // what a rule without a role means
                Unsupported(problem, fields, "UserRole", "UserRoleList", "SubscriberTier", "PatreonBenefitID", "TrovoCustomRole", "YouTubeMembershipLevelID");
                if (everybody) SourceReads.Same(fields, "UserRole");
                return;
            }
            var exact = builder.Source.Settings.Flag(ExactRoles);
            var eventTier = RuleProblem.HasEventTier(command);
            if (groups.Count == 0) return;
            if (fields.List("UserRoleList") is var listed && listed.Any(r => r.Choice?.Number == 400) || listed.Count == 0 && fields.Choice("UserRole")?.Number == 400)
                item.Note("Regulars are viewers with enough watch time. Set the hours on the Users & Groups page.");
            rules.Add(new()
            {
                Kind = RequirementKind.Roles, Groups = groups,
                ExactEventTier = eventTier && exact && groups.Any(g => g is BuiltInGroups.Subscribers or BuiltInGroups.SubscribersT2 or BuiltInGroups.SubscribersT3)
                    ? (int)fields.Integer("SubscriberTier", 1) : null,
            });
        }

        void Cooldown(SourceFields fields)
        {
            if (RuleProblem.Cooldown(fields) is { } problem) { Unsupported(problem, fields); return; }
            var type = fields.Choice("Type")!.Number;
            var group = type is 2 or 3 ? (fields.Text("GroupName") ?? "").Trim() : "";
            var seconds = Seconds(type is 2 or 3 ? _groupSeconds.GetValueOrDefault(group) : fields.Integer("IndividualAmount"));
            if (seconds == 0) return;
            if (type is 2 or 3)
            {
                if (!_groupNames.TryGetValue(group, out var name))
                {
                    _groupNames[group] = name = BundleImporter.UniqueName(group, _taken);
                    _taken.Add(name);
                }
                if (!group.Equals(name, StringComparison.OrdinalIgnoreCase)) item.Note($"Cuebot already has a shared wait with that name. This one is called \"{name}\".");
                group = name;
            }
            rules.Add(new()
            {
                Kind = RequirementKind.Cooldown, Seconds = seconds, Name = type is 2 or 3 ? group : null,
                Cooldown = type switch { 0 => CommandCooldown.Command, 1 => CommandCooldown.Person, 2 => CommandCooldown.Group, _ => CommandCooldown.PersonInGroup },
            });
        }

        void Cost(SourceFields fields)
        {
            if (RuleProblem.Cost(fields, builder.Source) is { } problem) { Unsupported(problem, fields); return; }
            var (currency, type) = (RuleProblem.Currency(fields, "CurrencyID", builder.Source)!, fields.Choice("RequirementType")!.Number);
            if (links.Currency(currency) is not { } name)
            {
                Unsupported(new($"the price in {MoveTexts.Line(currency.Name)}", $"Cuebot could not link the points for this price ({MoveTexts.Line(currency.Name)}), so it stays off. Check the currency first."), fields);
                return;
            }
            rules.Add(new()
            {
                Kind = RequirementKind.Cost, Currency = name.Length > 0 ? name : null, Amount = Math.Max(0, fields.Integer("MinAmount")),
                Cost = type switch { 0 => CommandCost.Fixed, 1 => CommandCost.Minimum, _ => CommandCost.Range }, Maximum = type == 2 ? fields.Integer("MaxAmount") : 0,
            });
        }

        void Rank(SourceFields fields)
        {
            if (RuleProblem.Rank(fields, builder.Source) is { } problem) { Unsupported(problem, fields); return; }
            var (system, rank, match) = (RuleProblem.Currency(fields, "RankSystemID", builder.Source)!, fields.Text("RankName") ?? "", fields.Choice("MatchType")!.Number);
            if (links.Rank(system, rank) is not { } link)
            {
                Unsupported(new("ranks", $"Cuebot could not link the rank {MoveTexts.Line(rank)}, so it stays off. Check the rank first."), fields);
                return;
            }
            rules.Add(new() { Kind = RequirementKind.Rank, Currency = link.Currency, Name = link.Rank, Comparison = match switch { 0 => RankComparison.AtLeast, 1 => RankComparison.Equal, _ => RankComparison.AtMost } });
        }

        void Word(SourceFields fields)
        {
            if (RuleProblem.Word(fields) is { } problem) { Unsupported(problem, fields); return; }
            var type = fields.Choice("Type")!.Number;
            var name = SetTextStep.NameOf(fields.Text("Name"));
            if (name.Length == 0) name = "word";
            // The same name twice would never let anybody through.
            for (var (stem, number) = (name, 2); !names.Add(name); number++) name = stem + ChatArgs.Invariant(number);
            rules.Add(new()
            {
                Kind = RequirementKind.Argument, Name = name, Optional = fields.Flag("Optional"),
                Input = type switch { 0 => CommandInput.Viewer, 1 => CommandInput.WholeNumber, 2 => CommandInput.Decimal, _ => CommandInput.Text },
            });
        }
    }

    private static int Seconds(long seconds) => (int)Math.Clamp(seconds, 0, int.MaxValue);

    /// <summary>How viewers are told that they may not use it.</summary>
    private CommandFeedback Feedback()
    {
        var settings = builder.Source.Settings;
        return new CommandFeedback
        {
            Scope = settings.Choice("RequirementErrorsCooldownType")?.Number switch
            {
                1 => CommandErrorScope.Command, 2 => CommandErrorScope.Kind, 3 => CommandErrorScope.Global, 4 => CommandErrorScope.Silent, _ => CommandErrorScope.Rule,
            },
            Seconds = Seconds(settings.Integer("RequirementErrorsCooldownAmount", 10)),
            MentionViewer = settings.Flag("IncludeUsernameWithRequirementErrors"),
        };
    }
}
