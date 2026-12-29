using System.Globalization;
using Cuebot.Core.Points;

namespace Cuebot.Core.Commands;

// Only admission of an imported subscription can supply this. A webhook or a string argument cannot.
internal sealed record SubscriptionTier(int Value)
{
    public const string Key = "cuebot.subscriptionTier";
}

public sealed partial class CommandRequirements
{
    /// <param name="joined">They passed before and waited for others: a follow or tier answer that has expired since still counts.</param>
    private CommandFailure? Check(CommandDefinition command, Bill bill, bool joined = false)
    {
        var (viewer, timers, charges) = (bill.Viewer, bill.Timers, bill.Charges);
        var rules = command.ExtraRules?.Requirements ?? [];
        var word = 0;
        var seenThreshold = false;
        var hasId = !string.IsNullOrWhiteSpace(viewer.Platform) && !string.IsNullOrWhiteSpace(viewer.Id);
        if (ChatArgs.RoleOf(viewer.Chat) != ChatPermission.Broadcaster)
        {
            var user = CommandStore.UserKey(viewer.Platform, viewer.Id, viewer.User);
            var global = new CommandTimer(command.Id.ToString(), null, Duration(command.GlobalCooldownSeconds));
            var personal = new CommandTimer(command.Id.ToString(), user, Duration(command.UserCooldownSeconds));
            var left = new[] { Cooldowns.Remaining(global), Cooldowns.Remaining(personal) }.Max();
            if (left > TimeSpan.Zero) return Wait(-1, left);
            timers.Add(global);
            timers.Add(personal);
        }
        for (var index = 0; index < rules.Count; index++)
        {
            var rule = rules[index];
            if (rule is null) return new("This rule isn't supported.", index);
            if (!hasId && (rule.Kind is RequirementKind.Cost or RequirementKind.Balance or RequirementKind.Rank
                or RequirementKind.Viewers || rule.Kind == RequirementKind.Cooldown &&
                rule.Cooldown is CommandCooldown.Person or CommandCooldown.PersonInGroup))
                return new("This command needs a viewer ID.", index);
            switch (rule.Kind)
            {
                case RequirementKind.Roles:
                    if (rule.Groups?.Any(g => Member(viewer, g, joined, rule.ExactEventTier)) != true)
                        return new("You need to be in one of the allowed groups.", index);
                    break;
                case RequirementKind.Argument:
                    if (!ReadInput(rule, viewer, word++))
                        return new("Use " + viewer.Match.Command + " " + string.Join(' ', rules
                            .Where(r => r.Kind == RequirementKind.Argument).Select(Usage)), index);
                    break;
                case RequirementKind.Cost:
                case RequirementKind.Balance:
                    var spend = rule.Kind == RequirementKind.Cost;
                    var amount = rule.Amount;
                    if (amount < 0 || spend && !ReadCost(rule, viewer.Match.Words, out amount))
                        return new("Choose a whole number within the allowed points range.", index);
                    if (charges is null) return new("Points aren't available.", index);
                    if (charges.Check(viewer.Platform, viewer.Id, viewer.User, rule.Currency, amount, spend) is { } error)
                        return new(error, index);
                    break;
                case RequirementKind.Rank:
                    if (!Enum.IsDefined(rule.Comparison) || string.IsNullOrWhiteSpace(rule.Name)
                        || ranks?.Meets(viewer.Platform, viewer.Id, rule.Currency ?? "", rule.Name, rule.Comparison) is not bool met)
                        return new("That rank isn't set up.", index);
                    var standing = ranks.Variables(viewer.Platform, viewer.Id, rule.Currency ?? "");
                    if (!met) return new("You don't have the required rank.", index) { Variables = standing };
                    viewer.Rank ??= standing;
                    break;
                case RequirementKind.Viewers:
                    if (seenThreshold || rule.Amount < 1 || rule.Seconds < 0)
                        return new("This command needs one valid viewer target.", index);
                    seenThreshold = true;
                    break;
                case RequirementKind.Cooldown:
                    if (!Enum.IsDefined(rule.Cooldown) || rule.Seconds < 0 ||
                        rule.Cooldown is CommandCooldown.Group or CommandCooldown.PersonInGroup && string.IsNullOrWhiteSpace(rule.Name))
                        return new("This cooldown needs a valid time and group.", index);
                    var timer = CommandTimer.For(command.Id, index, rule, Person(viewer));
                    var remaining = Cooldowns.Remaining(timer);
                    if (remaining > TimeSpan.Zero) return Wait(index, remaining);
                    timers.Add(timer);
                    break;
                default:
                    return new($"Cuebot can't check {rule.Name ?? "this rule"} yet.", index);
            }
        }
        return null;

        static TimeSpan Duration(double seconds) => TimeSpan.FromSeconds(Math.Clamp(seconds, 0, int.MaxValue));
        static CommandFailure Wait(int index, TimeSpan left) =>
            new($"Please wait {ChatArgs.Invariant((int)Math.Ceiling(left.TotalSeconds))} seconds.", index, left);
        static string Usage(CommandRequirement r)
        {
            var name = (r.Input == CommandInput.Viewer ? "@" : "") + r.Name;
            return r.Optional ? $"[{name}]" : $"<{name}>";
        }
    }

    private bool Member(CommandParticipant viewer, string group, bool joined, int? exactTier)
    {
        var chat = viewer.Chat;
        if (string.IsNullOrWhiteSpace(group)) return false;
        if (group is BuiltInGroups.Subscribers or BuiltInGroups.SubscribersT2 or BuiltInGroups.SubscribersT3)
        {
            var tier = (chat.GetValueOrDefault(SubscriptionTier.Key) as SubscriptionTier)?.Value;
            if (exactTier.HasValue) return tier == exactTier;
            if (tier.HasValue) return tier >= (group == BuiltInGroups.SubscribersT3 ? 3 : group == BuiltInGroups.SubscribersT2 ? 2 : 1);
        }
        return group.Trim().ToUpperInvariant() switch
        {
            "@EVERYONE" => true,
            "@BROADCASTERS" => chat.GetBool("isBroadcaster"),
            "@MODERATORS" => chat.GetBool("isModerator"),
            "@SUBSCRIBERS" => chat.GetBool("isSubscriber"),
            "@VIPS" => chat.GetBool("isVip"),
            "@FOLLOWERS" => Known(status?.Follower(viewer.Platform, viewer.Id)),
            "@SUBSCRIBERS T2+" => chat.GetBool("isSubscriber") && Known(status?.TierAtLeast(viewer.Platform, viewer.Id, 2)),
            "@SUBSCRIBERS T3" => chat.GetBool("isSubscriber") && Known(status?.TierAtLeast(viewer.Platform, viewer.Id, 3)),
            // A user group of the same name wins, as with a command's allowed groups.
            "@REGULARS" when groups?.Exists(group) != true => watch?.IsRegularForAccess(viewer.Platform, viewer.Id) == true,
            _ => viewer.Id.Length > 0 && groups?.UsersIn(group.Trim()).Any(u => u.UserId == viewer.Id &&
                string.Equals(u.Platform, viewer.Platform, StringComparison.OrdinalIgnoreCase)) == true,
        };

        bool Known(ViewerFact? fact) => fact == ViewerFact.Yes || joined && fact == ViewerFact.Unknown;
    }

    private bool ReadInput(CommandRequirement rule, CommandParticipant viewer, int position)
    {
        if (string.IsNullOrWhiteSpace(rule.Name) || !Enum.IsDefined(rule.Input)) return false;
        var value = viewer.Match.Words.ElementAtOrDefault(position);
        if (string.IsNullOrEmpty(value)) return rule.Optional;
        object? input = rule.Input switch
        {
            CommandInput.Text => value,
            CommandInput.WholeNumber when int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) => n,
            CommandInput.Decimal when decimal.TryParse(value, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var d) => d,
            CommandInput.Viewer when value.StartsWith('@') && value.Length > 1 || users?.PresentUsers(viewer.Platform)
                .Any(u => string.Equals(u.UserName, value, StringComparison.OrdinalIgnoreCase)) == true => value,
            _ => null,
        };
        return input is not null && viewer.Inputs.TryAdd(rule.Name.Trim(), input);
    }

    private static bool ReadCost(CommandRequirement rule, IReadOnlyList<string> words, out long amount)
    {
        amount = rule.Amount;
        if (rule.Cost == CommandCost.Fixed) return true;
        if (!Enum.IsDefined(rule.Cost) || rule.Word < 0) return false;
        if (rule.Word > 0)
        {
            if (!Parse(words.ElementAtOrDefault(rule.Word - 1), out amount)) return false;
        }
        else if (words.Count > 0 && !Parse(words[0], out amount) && !Parse(words.ElementAtOrDefault(1), out amount))
            return false;
        return amount >= rule.Amount && (rule.Cost == CommandCost.Minimum || amount <= rule.Maximum);

        static bool Parse(string? text, out long n) => long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
    }
}
