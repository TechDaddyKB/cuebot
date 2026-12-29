using System.Globalization;
using System.Text.RegularExpressions;
using Cuebot.Core.ChatGames;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>One conversion for the report and the import. A missing bet, chance or return never gets a template value.</summary>
internal sealed partial class GameMapping(SourceProfile source, SourceCommand command, Func<Guid, string?> currency)
{
    public List<string> Review { get; } = [];
    public List<(SourceCommand Command, GameReply Reply)> Replies { get; } = [];
    private bool _invalid;

    public static bool IsGame(SourceCommand c) => c.IsGame || c.Type?.Number == 5 || c.Kind.EndsWith("GameCommandModel", StringComparison.Ordinal);

    /// <summary>Cuebot has a game like this one. Whether its settings fit is up to <see cref="Read"/>.</summary>
    public static bool Supports(SourceCommand c) => c.Kind is "DuelGameCommandModel" or "HeistGameCommandModel" or "SlotMachineGameCommandModel"
        or "SpinGameCommandModel" or "StealGameCommandModel";

    private void Reject(string problem)
    {
        Review.Add(problem);
        _invalid = true;
    }

    public ChatGame? Read()
    {
        if (!Supports(command)) return null;   // The game itself is missing, so there is nothing to check in its settings.
        var f = command.Fields;
        ChatGameKind? kind = (command.Kind, command.GameType?.Number) switch
        {
            ("DuelGameCommandModel", 3) => ChatGameKind.Duel,
            ("HeistGameCommandModel", 5) => ChatGameKind.Heist,
            ("SlotMachineGameCommandModel", 11) => ChatGameKind.Slots,
            ("SpinGameCommandModel", 12) => ChatGameKind.Spin,
            ("StealGameCommandModel", 13) => ChatGameKind.Steal,
            _ => null,
        };
        if (command.Type?.Number != 5 || kind is null || command.OwnId is null)
        {
            Reject("The game type or ID is missing, unsupported or inconsistent.");
            return null;
        }
        var game = new ChatGame { Kind = kind.Value, Name = MoveTexts.Line(command.Name), PersonWait = 0, GameWait = 0 };
        if (!command.Wildcards && command.Triggers.FirstOrDefault(w => w.Length > 0 && !w.Any(char.IsWhiteSpace) && (command.NeedsExclamation || w.StartsWith('!'))) is { } word)
        {
            game.Command = word.StartsWith('!') ? word : "!" + word;
            if (command.Triggers.Count > 1) Review.Add("The game listened to several words. In Cuebot only one of them starts it. Check which one.");
        }
        else Reject("Choose one literal game command beginning with !. Check spaces and wildcards.");
        if (game.Command.Equals("!bet", StringComparison.OrdinalIgnoreCase)) Review.Add("Check !bet. Predictions can use the same command.");
        if (command.Group is not null) Review.Add("The original command group does not control the game in Cuebot.");
        if (command.Unlocked) Review.Add("The game was unlocked. Cuebot manages simultaneous rounds itself.");
        if (command.Embedded) Review.Add("The game was embedded. Check what should start it in chat.");
        if (command.Steps.Count > 0) Review.Add("The extra steps on the game itself have no start in Cuebot.");
        if (f.HasUnreadDetails) Review.Add("The backup contains game settings Cuebot cannot read. Check them in the original backup.");
        Requirements(game);
        if (game.Versus)
        {
            if (f.Integer("PlayerSelectionType") is not (1 or 2 or 3)) Reject("Choose how to select the other player.");
            game.Selection = f.Integer("PlayerSelectionType") switch { 2 => Opponents.Random, 3 => Opponents.Either, _ => Opponents.Named };
        }
        if (kind is ChatGameKind.Duel or ChatGameKind.Heist)
        {
            if (f.Integer("TimeLimit") is >= 1 and <= 3600 and var seconds) game.Seconds = (int)seconds;
            else Reject("Choose a round time between 1 and 3,600 seconds.");
            game.Started = Hook(f, "StartedCommand");
            game.Refunded = Hook(f, game.Versus ? "NotAcceptedCommand" : "NotEnoughPlayersCommand");
            Invitation(game);
        }
        if (kind == ChatGameKind.Heist)
        {
            if (f.Integer("MinimumParticipants") is >= 1 and <= 500 and var min)
            {
                game.MinimumPlayers = (int)min;
                game.PlayerLimit = Math.Max(game.MinimumPlayers, game.PlayerLimit);
            }
            else Reject("Choose a minimum of 1 to 500 players.");
            game.Joined = Hook(f, "UserJoinCommand");
            foreach (var group in new[] { "None", "LowThirds", "MiddleThirds", "TopThirds", "All" })
                game.CrewResults.Add(Hook(f, group + "SucceedCommand"));
        }
        if (kind is ChatGameKind.Spin or ChatGameKind.Slots)
        {
            foreach (var outcome in f.List("Outcomes")) game.Outcomes.Add(Outcome(game, outcome.Fields));
            if (kind == ChatGameKind.Slots)
            {
                game.Symbols = Symbols(f);
                game.Outcomes.Add(Loss(game, "Miss", Hook(f, "FailureCommand")));
            }
        }
        else
        {
            game.Outcomes.Add(Outcome(game, f.Map(game.Versus ? "SuccessfulOutcome" : "UserSuccessOutcome")));
            game.Outcomes.Add(Loss(game, "Loss", Hook(f, game.Versus ? "FailedCommand" : "UserFailureCommand")));
        }
        if (game.Problem() is { } problem) Reject(problem);
        return _invalid ? null : game;
    }

    private void Requirements(ChatGame game)
    {
        var costs = command.Requirements.Where(r => r.Kind == "CurrencyRequirementModel").ToList();
        // The first rule was the bet. More of them only took points on top, and no win was ever counted from those.
        if (costs.Count > 1) Review.Add("The game had more than one points rule. The first one is the bet in Cuebot. The others also took points each time and do not move.");
        foreach (var other in costs.Skip(1)) SourceReads.Cover(other.Fields);
        if (costs is [var cost, ..] && cost.Fields.Id("CurrencyID") is { } id && currency(id) is { Length: > 0 } variable)
        {
            game.Currency = variable;
            var f = cost.Fields;
            game.Minimum = f.Integer("MinAmount");
            game.Maximum = f.Integer("RequirementType", -1) switch
            {
                0 => game.Minimum, 1 => long.MaxValue, 2 => f.Integer("MaxAmount"), _ => 0,
            };
            if (f.Integer("RequirementType", -1) == 0) game.Bet = BetStyle.Fixed;
            if (f.Integer("RequirementType", -1) is 0 or 1) SourceReads.Same(f, "MaxAmount");   // it only counts in a range
            if (game.Minimum < 1 || game.Maximum < game.Minimum) Reject("Check the bet type and limits. Only positive whole bets can move.");
        }
        else Reject("Choose a points currency for the bets. Free games and missing or ambiguous currencies cannot move.");

        var waits = new HashSet<long>();
        var role = false;
        foreach (var rule in command.Requirements)
        {
            var f = rule.Fields;
            if (f.HasUnreadDetails) Review.Add("Check the unread settings of a game requirement.");
            switch (rule.Kind)
            {
                case "CurrencyRequirementModel": break;
                // The other bot saves these with every game, also when nobody set them.
                case "ArgumentsRequirementModel" when f.List("Items").Count == 0:
                    _ = f.Flag("AssignToSpecialIdentifiers");   // names for words nobody asks for
                    break;
                case "ThresholdRequirementModel" when f.Integer("Amount") <= 1: break;
                case "SettingsRequirementModel" when !f.Flag("DeleteChatMessageWhenRun") && !f.Flag("DontDeleteChatMessageWhenRun") && !f.Flag("ShowOnChatContextMenu"): break;
                case "CooldownRequirementModel":
                    var type = f.Integer("Type", -1);
                    if (type is not (0 or 1) || !string.IsNullOrWhiteSpace(f.Text("GroupName")) || !waits.Add(type) ||
                        f["IndividualAmount"]?.Integer is not (>= 0 and <= 86400 and var seconds))
                        Review.Add("Check a named, repeated or unsupported cooldown. It does not move.");
                    else if (type == 0) game.GameWait = (int)seconds;
                    else game.PersonWait = (int)seconds;
                    break;
                case "RoleRequirementModel":
                    // The two bots order subscribers and VIPs differently.
                    if (role || source.Settings.Flag("ExplicitUserRoleRequirements") || f.List("UserRoleList").Count > 0 ||
                        f.Integer("StreamingPlatform") is not (0 or ViewerAccounts.EveryPlatform) || f.Integer("SubscriberTier", 1) > 1 ||
                        !string.IsNullOrEmpty(f.Text("YouTubeMembershipLevelID")) || !string.IsNullOrEmpty(f.Text("PatreonBenefitID")) ||
                        !string.IsNullOrEmpty(f.Text("TrovoCustomRole")) || f.Integer("UserRole") is not (100 or 500 or 800))
                        Review.Add("Check who can start this game. The role or platform requirement has no exact match.");
                    else game.StarterRole = f.Integer("UserRole") switch { 800 => ChatPermission.Moderator, 100 => ChatPermission.Everyone, _ => ChatPermission.Subscriber };
                    role = true;
                    break;
                default: Review.Add($"Check the {MoveTexts.Words(rule.Kind)} rule. Chat games cannot apply it."); break;
            }
        }
    }

    /// <summary>In Cuebot people join a round with the word that started it. The start message may name another one.</summary>
    private void Invitation(ChatGame game)
    {
        if (game.Command.Length == 0 || Replies.FirstOrDefault(r => r.Reply == game.Started).Command is not { } start) return;
        var words = start.AllSteps().Where(s => s.Kind == "ChatActionModel").SelectMany(s => CommandWord().Matches(s.Fields.Text("ChatText") ?? "")).Select(m => m.Value)
            .Where(w => !w.Equals(game.Command, StringComparison.OrdinalIgnoreCase) && !source.Commands.Any(c => c != command &&
                c.Triggers.Any(t => w.Equals(c.NeedsExclamation && !t.StartsWith('!') ? "!" + t : t, StringComparison.OrdinalIgnoreCase))));
        foreach (var word in words.Distinct(StringComparer.OrdinalIgnoreCase).Take(3))
            Review.Add($"The start message says {MoveTexts.Line(word)}, but in Cuebot viewers join with {MoveTexts.Line(game.Command)}. Change the message.");
    }

    [GeneratedRegex(@"(?<![\w!])![\p{L}\p{N}_]+", RegexOptions.CultureInvariant)]
    private static partial Regex CommandWord();

    private static string[] Symbols(SourceFields f) => [.. f.List("Symbols").Select(s => s.Text ?? "")];

    private GameReply Hook(SourceFields fields, string key)
    {
        var reply = new GameReply();
        if (fields[key] is not { Kind: not SourceValueKind.None } value) return reply;
        if (value.Command is not { Kind: "CustomCommandModel" } inner) Review.Add($"Check {MoveTexts.Words(key)}. Cuebot cannot read its steps.");
        else
        {
            if (inner.Requirements.Count > 0) Review.Add($"The rules on {MoveTexts.Words(key)} need review. Game replies do not check them.");
            Replies.Add((inner, reply));
        }
        return reply;
    }

    private static readonly ChatPermission[] Roles = [ChatPermission.Everyone, ChatPermission.Subscriber, ChatPermission.Vip, ChatPermission.Moderator];

    private GameOutcome Outcome(ChatGame game, SourceFields fields)
    {
        var slots = game.Kind == ChatGameKind.Slots;
        var outcome = new GameOutcome { Reply = Hook(fields, "Command") };
        if (slots) (outcome.Symbols, outcome.AnyOrder) = (Symbols(fields), fields.Flag("AnyOrder"));
        // The other bot calls every new slots result the same and leaves the one of a heist without a name.
        var name = MoveTexts.Line(fields.Text("Name") ?? "");
        if (string.IsNullOrWhiteSpace(name)) name = game.Kind == ChatGameKind.Spin ? "Result" : "Win";
        outcome.Name = slots && Taken(game, name) ? Unused(game, MoveTexts.Line($"{name} ({string.Join(' ', outcome.Symbols)})")) : Unused(game, name);
        var rates = new SortedDictionary<long, GameRate>();
        foreach (var (key, value) in fields.Map("UserRoleProbabilityPayouts"))
        {
            var f = value.Fields;
            var role = f.Choice("UserRole");
            if (role is null || !(key.Equals(role.Name, StringComparison.OrdinalIgnoreCase) || key == role.Number.ToString(CultureInfo.InvariantCulture)))
            {
                Reject("A payout role does not match its saved key. Check the chances and returns.");
                continue;
            }
            if (role.Number is not (100 or 500 or 600 or 601 or 800))
                Review.Add($"Check the payout for role {role.Number.ToString(CultureInfo.InvariantCulture)}. Cuebot has no matching betting role.");
            if (!slots && f["Probability"]?.Integer is not (>= 0 and <= 100))
            {
                Reject("Each chance must be a whole percentage from 0 to 100.");
                continue;
            }
            if (game.Versus && f["Payout"]?.Number != 2) SourceReads.Forget(f, "Payout");
            var gross = 2m; // Duel and Steal always paid two stakes, whatever was saved.
            if (!game.Versus && (f["Payout"]?.Number is not (>= 0 and <= 1000000 and var payout) ||
                !decimal.TryParse(payout.ToString("R", CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out gross) || (double)gross != payout))
            {
                Reject("A return is missing or cannot be represented exactly. Check the payout.");
                continue;
            }
            if (slots && f.Number("Probability") != 0) Review.Add("Slots uses the reels for chances. The saved chance does not apply.");
            var rate = new GameRate { Chance = slots ? 0 : (int)f.Integer("Probability"), Return = gross };
            if (f.Text("ProbabilityExpression") is { } expression && !string.IsNullOrWhiteSpace(expression))
            {
                // A viewer without points had a chance of zero, not the saved one.
                if (game.Kind == ChatGameKind.Heist && ChanceVariable(expression.Trim()) is { } variable)
                {
                    SourceReads.Forget(f, "Probability");
                    (rate.Chance, rate.ChanceVariable) = (0, variable);
                }
                else Review.Add("A chance formula stays in the backup. Cuebot uses only the saved percentage or the reels.");
            }
            if (!rates.TryAdd(role.Number, rate)) Reject("Two payouts map to the same role. Choose one.");
        }

        // The highest entry a viewer reached counted, and a subscriber stood above a VIP there.
        var only = source.Settings.Flag("ExplicitUserRoleRequirements");
        GameRate? Reached(long most, params long[] own) =>
            rates.LastOrDefault(r => r.Key <= most && (!only || r.Key == 100 || own.Contains(r.Key))).Value;
        var vip = Reached(500, 500);
        var subscriber = Reached(601, 600, 601);
        foreach (var (role, rate) in new[]
        {
            (ChatPermission.Everyone, Reached(100)), (ChatPermission.Subscriber, subscriber), (ChatPermission.Vip, vip), (ChatPermission.Moderator, Reached(800, 800)),
        })
        {
            if (rate is null) Reject("Set the base chances and returns for everyone.");
            else outcome.Rates[role] = new() { Chance = rate.Chance, Return = rate.Return, ChanceVariable = rate.ChanceVariable };
        }
        if (!Same(vip, subscriber))
            Review.Add("Check the VIP chances and returns. A VIP who also subscribes had the subscriber ones. In Cuebot they get the VIP ones.");
        if (only && !rates.ContainsKey(800) && !Same(Reached(100), subscriber))
            Review.Add("Check the moderator chances and returns. A moderator who also subscribes had the subscriber ones.");
        return outcome;

        static bool Same(GameRate? a, GameRate? b) => (a?.Chance, a?.Return, a?.ChanceVariable) == (b?.Chance, b?.Return, b?.ChanceVariable);
    }

    private string? ChanceVariable(string expression)
    {
        var matches = source.Currencies.Where(c => c.Identifier.Length > 0 &&
            expression.Equals("$user" + c.Identifier, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        return matches is [var match] ? currency(match.OwnId) : null;
    }

    private static bool Taken(ChatGame game, string name) => game.Outcomes.Any(o => o.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    private static string Unused(ChatGame game, string name)
    {
        var free = name;
        for (var i = 2; Taken(game, free); i++) free = string.Create(CultureInfo.InvariantCulture, $"{name} {i}");
        return free;
    }

    private static GameOutcome Loss(ChatGame game, string name, GameReply reply)
    {
        return new()
        {
            Name = Unused(game, name), Reply = reply, Rates = Roles.ToDictionary(role => role, role => new GameRate
            {
                Chance = game.Kind == ChatGameKind.Slots ? 0 : 100 - (game.Outcomes[0].Rates.GetValueOrDefault(role)?.Chance ?? 0),
            }),
        };
    }
}
