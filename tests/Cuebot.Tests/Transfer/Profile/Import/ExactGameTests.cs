using System.Globalization;
using System.Text.Json.Nodes;
using Cuebot.Core.Chat;
using Cuebot.Core.ChatGames;
using Cuebot.Core.Commands;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>The exact bets, waits, chances and returns of games, each with two values and no two alike.</summary>
public sealed class ExactGameTests
{
    /// <summary>The numbers of a game in the source: the bet, the waits, the round, the players, and the chance and return of each role.</summary>
    private sealed record Numbers(int Least, int Most, int Game, int Person, int Round, int Players, (int Role, int Chance, decimal Return)[] Rates, decimal Lost);

    private static readonly Numbers[] All =
    [
        new(7, 77, 8, 33, 90, 4, [(100, 35, 1.5m), (500, 55, 2.25m), (600, 45, 1.75m), (800, 65, 3m)], 0.5m),
        new(20, 900, 61, 5, 240, 12, [(100, 40, 8m), (500, 20, 6.5m), (600, 30, 4m), (800, 10, 5.25m)], 0.25m),
    ];

    private static JsonObject Rates(IEnumerable<(int Role, int Chance, decimal Return)> rates) =>
        new(rates.Select(r => KeyValuePair.Create(r.Role.ToString(CultureInfo.InvariantCulture), (JsonNode?)new JsonObject { ["UserRole"] = r.Role, ["Probability"] = r.Chance, ["Payout"] = r.Return })));

    /// <summary>"chance x return" for everyone, VIPs, subscribers and moderators.</summary>
    private static string Show(GameOutcome outcome) => string.Join(' ', new[] { ChatPermission.Everyone, ChatPermission.Vip, ChatPermission.Subscriber, ChatPermission.Moderator }
        .Select(role => FormattableString.Invariant($"{outcome.Rates[role].Chance}x{outcome.Rates[role].Return:0.##}")));

    [Theory]
    [InlineData("Spin", 12, 0, "35x1.5 55x2.25 45x1.75 65x3", "65x0.5 45x0.5 55x0.5 35x0.5")]
    [InlineData("Spin", 12, 1, "40x8 20x6.5 30x4 10x5.25", "60x0.25 80x0.25 70x0.25 90x0.25")]
    [InlineData("SlotMachine", 11, 0, "0x1.5 0x2.25 0x1.75 0x3", "0x0 0x0 0x0 0x0")]
    [InlineData("SlotMachine", 11, 1, "0x8 0x6.5 0x4 0x5.25", "0x0 0x0 0x0 0x0")]
    [InlineData("Heist", 5, 0, "35x1.5 55x2.25 45x1.75 65x3", "65x0 45x0 55x0 35x0")]
    [InlineData("Heist", 5, 1, "40x8 20x6.5 30x4 10x5.25", "60x0 80x0 70x0 90x0")]
    [InlineData("Duel", 3, 0, "35x2 55x2 45x2 65x2", "65x0 45x0 55x0 35x0")]
    [InlineData("Duel", 3, 1, "40x2 20x2 30x2 10x2", "60x0 80x0 70x0 90x0")]
    [InlineData("Steal", 13, 0, "35x2 55x2 45x2 65x2", "65x0 45x0 55x0 35x0")]
    [InlineData("Steal", 13, 1, "40x2 20x2 30x2 10x2", "60x0 80x0 70x0 90x0")]
    public async Task Bets_waits_chances_and_returns(string name, int type, int set, string won, string lost)
    {
        var n = All[set];
        await using var w = new ImportWorld();
        var f = ImportGameTests.Fields(type);
        var rules = f["Requirements"]!["Requirements"]!.AsArray();
        (rules[0]!["MinAmount"], rules[0]!["MaxAmount"], rules[1]!["IndividualAmount"], rules[2]!["IndividualAmount"]) = (n.Least, n.Most, n.Game, n.Person);
        if (type is 3 or 5) f["TimeLimit"] = n.Round;
        if (type == 5) f["MinimumParticipants"] = n.Players;
        var win = type switch { 3 or 13 => f["SuccessfulOutcome"]!, 5 => f["UserSuccessOutcome"]!, _ => f["Outcomes"]![0]! };
        win["UserRoleProbabilityPayouts"] = Rates(type == 11 ? n.Rates.Select(r => r with { Chance = 0 }) : n.Rates);
        if (type == 12) f["Outcomes"]![1]!["UserRoleProbabilityPayouts"] = Rates(n.Rates.Select(r => (r.Role, 100 - r.Chance, n.Lost)));
        w.Source.AddCommand(name + "GameCommandModel", 5, f);

        await w.ImportAsync();

        var game = Assert.Single(w.Host.Profile.Snapshot.ChatGames);
        Assert.Equal((BetStyle.Range, n.Least, n.Most, n.Game, n.Person), (game.Bet, game.Minimum, game.Maximum, game.GameWait, game.PersonWait));
        if (type is 3 or 5) Assert.Equal(n.Round, game.Seconds);
        if (type == 5) Assert.Equal(n.Players, game.MinimumPlayers);
        Assert.Equal((won, lost), (Show(game.Outcomes[0]), Show(game.Outcomes[1])));
    }

    [Theory]
    [InlineData(0, 5, 50, BetStyle.Fixed, 5, 5)]
    [InlineData(0, 30, 90, BetStyle.Fixed, 30, 30)]
    [InlineData(1, 6, 60, BetStyle.Range, 6, long.MaxValue)]
    [InlineData(1, 40, 80, BetStyle.Range, 40, long.MaxValue)]
    [InlineData(2, 8, 88, BetStyle.Range, 8, 88)]
    [InlineData(2, 11, 700, BetStyle.Range, 11, 700)]
    public async Task Each_kind_of_bet(int type, int least, int most, BetStyle bet, long minimum, long maximum)
    {
        await using var w = new ImportWorld();
        var f = ImportGameTests.Fields(12, type);
        var cost = f["Requirements"]!["Requirements"]![0]!;
        (cost["MinAmount"], cost["MaxAmount"]) = (least, most);
        w.Source.AddCommand("SpinGameCommandModel", 5, f);
        await w.ImportAsync();
        var game = Assert.Single(w.Host.Profile.Snapshot.ChatGames);
        Assert.Equal((bet, minimum, maximum), (game.Bet, game.Minimum, game.Maximum));
    }
}
