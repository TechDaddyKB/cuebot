using System.Security.Cryptography;
using Cuebot.Core.Commands;

namespace Cuebot.Core.ChatGames;

public sealed record GameDraw(int Index, decimal Gross, string Reels = "");

/// <summary>Pure draws shared by live play and the tester. Gross returns include the bet.</summary>
public sealed class GameRules(Func<int, int>? random = null)
{
    internal int Next(int count) => (random ?? RandomNumberGenerator.GetInt32)(count);

    public GameDraw Draw(ChatGame game, ChatPermission role, long stake, int? heistChance = null)
    {
        var reels = "";
        int index;
        if (game.Kind == ChatGameKind.Slots)
        {
            var symbols = Enumerable.Range(0, 3).Select(_ => game.Symbols[Next(game.Symbols.Length)]).ToArray();
            reels = string.Join(" ", symbols);
            index = Match(game, symbols);
        }
        else
        {
            var roll = Next(100);
            index = 0;
            if (game.Kind == ChatGameKind.Heist && heistChance is int chance) index = roll < Math.Clamp(chance, 0, 100) ? 0 : 1;
            else
                while ((roll -= game.Outcomes[index].Rates[role].Chance) >= 0) index++;
        }
        return new(index, decimal.Floor(stake * game.Outcomes[index].Rates[role].Return), reels);
    }

    private static int Match(ChatGame game, string[] drawn)
    {
        for (var i = 0; i < game.Outcomes.Count - 1; i++)
        {
            var o = game.Outcomes[i];
            if (o.AnyOrder ? o.Symbols.Order(StringComparer.Ordinal).SequenceEqual(drawn.Order(StringComparer.Ordinal))
                : o.Symbols.SequenceEqual(drawn)) return i;
        }
        return game.Outcomes.Count - 1;
    }

    internal static int CrewTier(int won, int players) =>
        won == 0 ? 0 : won == players ? 4 : won * 3 > players * 2 ? 3 : won * 3 > players ? 2 : 1;

    public static decimal AveragePercent(ChatGame game, ChatPermission role)
    {
        if (game.Kind != ChatGameKind.Slots) return game.Outcomes.Sum(o => o.Rates[role].Chance * o.Rates[role].Return);
        var sum = 0m;
        var count = 0;
        foreach (var a in game.Symbols)
        foreach (var b in game.Symbols)
        foreach (var c in game.Symbols)
        {
            sum += game.Outcomes[Match(game, [a, b, c])].Rates[role].Return;
            count++;
        }
        return sum * 100 / count;
    }

    public decimal TryThousand(ChatGame game, ChatPermission role, long stake)
    {
        if (game.Problem() is { } problem) throw new InvalidOperationException(problem);
        return Enumerable.Range(0, 1000).Sum(_ => Draw(game, role, stake).Gross) / 1000;
    }
}
