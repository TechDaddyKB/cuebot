using System.Globalization;
using System.Text.Json.Serialization;
using Cuebot.Core.Commands;

namespace Cuebot.Core.ChatGames;

public enum ChatGameKind { Spin, Slots, Duel, Steal, Heist }
public enum Opponents { Named, Random, Either }
public enum BetStyle { Fixed, Range, Percentage, All }

public sealed class GameReply
{
    public string Text { get; set; } = "";
    public Guid? ActionId { get; set; }
}

public sealed class GameRate
{
    public int Chance { get; set; }
    public decimal Return { get; set; }
    public string ChanceVariable { get; set; } = "";
}

public sealed class GameOutcome
{
    public string Name { get; set; } = "";
    public Dictionary<ChatPermission, GameRate> Rates { get; set; } = [];
    public GameReply Reply { get; set; } = new();
    public string[] Symbols { get; set; } = [];
    public bool AnyOrder { get; set; }
}

/// <summary>Only rules belong in the profile. A round holds its original snapshot until it ends.</summary>
public sealed class ChatGame
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public ChatGameKind Kind { get; set; }
    public bool Enabled { get; set; }
    public string Command { get; set; } = "";
    public string Currency { get; set; } = "points";
    public string Platform { get; set; } = "";
    public BetStyle Bet { get; set; } = BetStyle.Range;
    public long Minimum { get; set; } = 1;
    public long Maximum { get; set; } = 1000;
    public int Percentage { get; set; } = 10;
    public int Seconds { get; set; } = 30;
    public int MinimumPlayers { get; set; } = 2;
    public int PlayerLimit { get; set; } = 100;
    public int PersonWait { get; set; } = 10;
    public int GameWait { get; set; } = 2;
    public ChatPermission StarterRole { get; set; }
    public Opponents Selection { get; set; } = Opponents.Named;
    public bool AllowSteal { get; set; }
    public List<GameOutcome> Outcomes { get; set; } = [];
    public string[] Symbols { get; set; } = [];
    public GameReply Started { get; set; } = new();
    public GameReply Joined { get; set; } = new();
    public GameReply Refunded { get; set; } = new();
    public List<GameReply> CrewResults { get; set; } = [];

    [JsonIgnore] public bool Versus => Kind is ChatGameKind.Duel or ChatGameKind.Steal;

    public IEnumerable<GameReply> Replies() => Outcomes.Select(o => o.Reply).Concat(CrewResults).Append(Started).Append(Joined).Append(Refunded);

    public static ChatGame Template(ChatGameKind kind)
    {
        var g = new ChatGame
        {
            Kind = kind, Name = kind.ToString(),
            Command = kind switch { ChatGameKind.Duel => "!challenge", ChatGameKind.Slots => "!reels", _ => "!" + kind.ToString().ToLowerInvariant() },
        };
        g.Refunded.Text = "%game% ended. Bets returned.";
        if (kind == ChatGameKind.Duel) g.Started.Text = "%targetName%, type %command% to match %user%'s bet of %bet% %currency% within %seconds% seconds.";
        if (kind == ChatGameKind.Heist)
        {
            g.Started.Text = "Join the heist with %command% and your bet. You have %seconds% seconds.";
            foreach (var result in new[] { "No one escaped", "A few escaped", "Some escaped", "Most escaped", "Everyone escaped" })
                g.CrewResults.Add(new() { Text = result + "! %winnerCount% of %players% won. Total paid back: %totalPayout% %currency%." });
        }
        if (kind == ChatGameKind.Slots)
        {
            g.Symbols = ["Star", "Bell", "Moon"];
            g.Outcomes = [Row("Three stars", 0, 10, ["Star", "Star", "Star"]), Row("One of each", 0, 2, g.Symbols), Row("Miss", 0, 0)];
            g.Outcomes[1].AnyOrder = true;
        }
        else
        {
            g.Outcomes = [Row("Win", 45, 2), Row("Loss", 55, 0)];
            if (kind == ChatGameKind.Spin) g.Outcomes.Insert(1, Row("Half back", 10, 0.5m));
            if (kind == ChatGameKind.Spin)
                foreach (var rate in g.Outcomes[^1].Rates.Values) rate.Chance = 45;
        }
        return g;

        GameOutcome Row(string name, int chance, decimal pay, string[]? symbols = null) => new()
        {
            Name = name, Symbols = symbols ?? [],
            Rates = Enum.GetValues<ChatPermission>().Where(r => r != ChatPermission.Broadcaster)
                .ToDictionary(r => r, _ => new GameRate { Chance = chance, Return = pay }),
            Reply = new() { Text = (kind == ChatGameKind.Slots ? "%reels% • " : "") +
                (kind == ChatGameKind.Duel ? "%winner% won %totalPayout% %currency%." :
                kind == ChatGameKind.Steal ? "%user% vs %targetName% • %outcome%. %user% now has %balance% %currency%." :
                "%user% • %outcome%. Got %payout% back, now has %balance% %currency%.") },
        };
    }

    public string? Problem()
    {
        if (Id == Guid.Empty || !Enum.IsDefined(Kind) || !Enum.IsDefined(Bet) || !Enum.IsDefined(Selection) || !Enum.IsDefined(StarterRole))
            return "Choose a known game, bet, role and target rule.";
        if (string.IsNullOrWhiteSpace(Name) || string.IsNullOrWhiteSpace(Currency) || string.IsNullOrWhiteSpace(Command) ||
            !Command.StartsWith('!') || Command.Length < 2 || Command.Any(char.IsWhiteSpace)) return "Give the game a name, a currency and one command like !spin.";
        if (StarterRole == ChatPermission.Broadcaster) return "Choose a starter below broadcaster. The streamer is protected.";
        if (Minimum < 1 || Maximum < Minimum || Percentage is < 1 or > 100) return "Use positive bets, a maximum at least as high as the minimum and 1 to 100 percent.";
        if (Seconds is < 1 or > 3600 || PersonWait is < 0 or > 86400 || GameWait is < 0 or > 86400) return "Use 1 to 3,600 seconds for a round and waits of up to one day.";
        if (MinimumPlayers < 1 || PlayerLimit < MinimumPlayers || PlayerLimit > 500) return "Choose a player limit from the minimum number of players to 500.";
        if (Kind == ChatGameKind.Steal && Enabled && !AllowSteal) return "Tick the box allowing Steal to take points from a recent speaker.";
        if (Kind == ChatGameKind.Heist && CrewResults?.Count != 5) return "Set all five crew results.";
        if (Outcomes is not { Count: >= 2 and <= 32 } || (Versus || Kind == ChatGameKind.Heist) && Outcomes.Count != 2 ||
            Outcomes.Any(o => o is null || string.IsNullOrWhiteSpace(o.Name) || o.Rates is null) ||
            Outcomes.DistinctBy(o => o.Name, StringComparer.OrdinalIgnoreCase).Count() != Outcomes.Count)
            return "Give each result a different name. Use two results for Duel, Steal or Heist.";
        if (CrewResults is null || Replies().Any(r => r?.Text is null)) return "Check the game replies.";
        if (Symbols is null || Outcomes.Any(o => o.Symbols is null || o.Rates.Count != 4))
            return "Set up results for everyone, subscribers, VIPs and moderators.";
        if (Kind == ChatGameKind.Slots && (Symbols is not { Length: >= 2 and <= 20 } || Symbols.Any(string.IsNullOrWhiteSpace) ||
            Outcomes.SkipLast(1).Any(o => o.Symbols is not { Length: 3 } || o.Symbols.Any(s => !Symbols.Contains(s))) ||
            Outcomes[^1].Symbols is not { Length: 0 })) return "Choose 2 to 20 symbols and three for each result. Leave the last result empty for a miss.";
        foreach (var role in Enum.GetValues<ChatPermission>().Where(r => r != ChatPermission.Broadcaster))
        {
            var rates = Outcomes.Select(o => o.Rates.GetValueOrDefault(role)).ToArray();
            if (rates.Any(r => r is null || r.Chance is < 0 or > 100 || r.Return is < 0 or > 1000000 || r.ChanceVariable is null))
                return $"Check {role} chances (0 to 100) and returns (0 to 1,000,000).";
            if (Kind != ChatGameKind.Slots && rates.Sum(r => r!.Chance) != 100) return $"The chances for {role} must add up to 100%.";
            if (Versus && (rates[0]!.Return != 2 || rates[1]!.Return != 0)) return "Duel and Steal pay two bets on a win and zero on a loss.";
        }
        return null;
    }

    internal long Stake(string word, long balance)
    {
        var amount = Bet switch
        {
            BetStyle.Fixed when word.Length == 0 => Minimum,
            BetStyle.All when word.Length == 0 => balance,
            BetStyle.Percentage when word.Length == 0 => (long)((decimal)balance * Percentage / 100),
            BetStyle.Range when word.Equals("all", StringComparison.OrdinalIgnoreCase) => balance,
            BetStyle.Range when word.EndsWith('%') && int.TryParse(word[..^1], NumberStyles.None, CultureInfo.InvariantCulture, out var pct)
                && pct is > 0 and <= 100 => (long)((decimal)balance * pct / 100),
            BetStyle.Range when long.TryParse(word, NumberStyles.None, CultureInfo.InvariantCulture, out var n) => n,
            _ => 0,
        };
        if (amount < Minimum || amount > Maximum) throw new InvalidOperationException(Bet == BetStyle.Range
            ? FormattableString.Invariant($"Bet {Minimum} to {Maximum} points, a percentage or all.") : "Check the bet limits. This game chooses the amount.");
        return amount;
    }
}
