using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Overlays.Widgets;

namespace Cuebot.Core.Overlays.Wheels;

public sealed record WheelPrize(string Name, decimal Chance, string Color, decimal Change = 0, Guid? Action = null);

/// <summary>The library element is the wheel's stable identity. Its private settings never go to the widget frame.</summary>
/// <param name="Refund">Cancelling a waiting spin gives back what the viewer paid for it.</param>
public sealed record Wheel(WheelPrize[] Prizes, int Seconds = 6, Guid? Fallback = null,
    bool AlwaysShow = true, bool Tick = false, bool Chime = false, bool Refund = false)
{
    public static Wheel Sample() => new([
        new("Dance", 25, "#5B46B9"), new("Shout-out", 25, "#007870"),
        new("Hydrate", 25, "#B22C58"), new("Sing", 25, "#F6BB48"),
    ]);

    public static Wheel? From(OverlayElement? element) => BuiltInWidgets.KindOf(element) == "wheel"
        ? element!.Settings["wheel"]?.Deserialize<Wheel>(JsonSerializerOptions.Web) ?? Sample() : null;

    public JsonNode Settings() => JsonSerializer.SerializeToNode(this, JsonSerializerOptions.Web)!;

    public void Validate()
    {
        if (Seconds is < 1 or > 60) throw new InvalidOperationException("Choose a spin time from 1 to 60 seconds.");
        if (Prizes is not { Length: >= 2 and <= 40 }) throw new InvalidOperationException("Use 2 to 40 prizes.");
        foreach (var p in Prizes)
        {
            if (p is null || string.IsNullOrWhiteSpace(p.Name) || p.Name.Length > 80)
                throw new InvalidOperationException("Give each prize a name up to 80 letters long.");
            if (p.Color is not { Length: 7 } || p.Color[0] != '#' || !p.Color.Skip(1).All(char.IsAsciiHexDigit))
                throw new InvalidOperationException("Choose a colour for each prize.");
            if (p.Chance is < 0 or > 100 || p.Change is < -100 or > 100 ||
                Math.Round(p.Chance, 2) != p.Chance || Math.Round(p.Change, 2) != p.Change)
                throw new InvalidOperationException("Use percentages up to 100 with at most two decimal places.");
        }
        if (Prizes.Sum(p => p.Chance) != 100 || Prizes.Sum(p => p.Change) != 0)
            throw new InvalidOperationException("Chances must add up to 100% and changes to zero.");
    }

    // Hundredths of a percentage point. A draw belongs to exactly one interval, including at a boundary.
    internal int[] Base => Prizes.Select(p => (int)(100 * p.Chance)).ToArray();

    internal static int Pick(int[] odds, int draw)
    {
        for (int i = 0; i < odds.Length; i++)
            if ((draw -= odds[i]) < 0) return i;
        throw new InvalidOperationException("Reset the chances before spinning.");
    }

    internal int[]? Next(int[] odds, int winner)
    {
        if (Prizes[winner].Change >= 0) return Prizes[winner].Change == 0 ? odds : Base;
        var next = odds.Select((value, i) => value + (int)(100 * Prizes[i].Change)).ToArray();
        return next.Any(n => n is < 0 or > 10000) ? null : next;
    }

    public int TestSpin()
    {
        Validate();
        return Pick(Base, System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000));
    }

    public int[] Simulate()
    {
        Validate();
        var wins = new int[Prizes.Length];
        var odds = Base;
        for (int i = 0; i < 1000; i++)
        {
            int winner = Pick(odds, System.Security.Cryptography.RandomNumberGenerator.GetInt32(10000));
            wins[winner]++;
            odds = Next(odds, winner) ?? throw new InvalidOperationException("A change took a chance outside 0–100%. Try smaller changes.");
        }
        return wins;
    }
}
