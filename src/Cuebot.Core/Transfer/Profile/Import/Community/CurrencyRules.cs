using Cuebot.Core.Commands;
using Cuebot.Core.Points;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>What a currency of the source is in Cuebot. The report and the import both ask here, so they say the same.</summary>
internal static class CurrencyRules
{
    /// <summary>The other bot writes this number for "no limit".</summary>
    private const long NoLimit = int.MaxValue;

    /// <summary>
    /// The currency with all its rules, still without a variable, and what is different from before. Earning is off: while
    /// both bots run, the viewers would otherwise be paid by both.
    /// </summary>
    public static (PointsCurrency Rules, IReadOnlyList<string> Notes) Of(SourceCurrency source)
    {
        var notes = new List<string>();
        var fields = source.Fields;
        var rules = PointsCurrency.Blank(source.Name);
        rules.Enabled = false;

        long Amount(string field, string what)
        {
            var amount = fields.Integer(field);
            if (amount >= 0) return amount;
            notes.Add($"It took points away {what}. Cuebot does not do that.");
            return 0;
        }

        var watching = Amount("AcquireAmount", "for watching");
        var extras = new Dictionary<string, long>();
        foreach (var (field, group) in new[]
                 {
                     ("FollowerBonus", BuiltInGroups.Followers), ("RegularBonus", BuiltInGroups.Regulars),
                     ("SubscriberBonus", BuiltInGroups.Subscribers), ("ModeratorBonus", BuiltInGroups.Moderators),
                 })
            if (Amount(field, "from a group of viewers") is > 0 and var extra) extras[group] = extra;
        if (source.AcquireInterval is > 0 and <= int.MaxValue)
        {
            (rules.PresentAmount, rules.PresentIntervalMinutes) = (watching, (int)source.AcquireInterval);
            if (extras.Count > 0) rules.GroupExtras = extras;
            if (watching > 0 || extras.Count > 0)
            {
                notes.Add("Cuebot pays everybody who watches at the same moment. The other bot counted the minutes of each viewer.");
                var silent = fields.Integer("MinimumActiveRate");
                if (silent is > 0 and <= int.MaxValue) rules.ActiveMinutes = (int)silent;
                else notes.Add("The other bot also paid viewers who never chat. Cuebot pays the ones who chatted lately, as set on the Users & Groups page.");
            }
        }
        else if (watching > 0 || extras.Count > 0) notes.Add("It had an amount for watching but no minutes, so nobody was paid for watching. Cuebot does the same.");

        rules.FollowBonus = Amount("OnFollowBonus", "for a follow");
        rules.SubscriptionBonus = Amount("OnSubscribeBonus", "for a subscription");
        rules.RaidBonus = Amount("OnHostBonus", "for a raid");
        if (rules.RaidBonus > 0) notes.Add("Its bonus for a host was paid for raids. Cuebot calls it the raid bonus.");
        var tracked = fields.Choice("SpecialTracking")?.Number ?? 0;
        if (tracked is not (0 or 4)) notes.Add("Viewers got it for something of a platform that no longer exists.");
        if (tracked == 4) notes.Add("Viewers got it for Bits. Cuebot does not pay for Bits by itself: make an action for that.");

        if (source.MaxAmount is > 0 and < NoLimit) rules.MaxBalance = source.MaxAmount;
        else if (source.MaxAmount <= 0) notes.Add("The most a viewer could have was 0. In Cuebot there is no limit until you set one.");

        if (source.IsRankSystem) rules.Ranks = Ranks(source, notes);
        if (source.RankUpCommandId is { } up && up != Guid.Empty || source.RankDownCommandId is { } down && down != Guid.Empty)
            notes.Add("It ran a command when somebody got another rank. Give that action the trigger \"Rank up\" or \"Rank down\" in Cuebot.");

        rules.Reset = Reset(source);
        if (rules.Reset is not null) notes.Add("The reset is off until you turn it on, on the Points page under Automatic reset.");
        return (rules, notes);
    }

    private static List<PointsRank> Ranks(SourceCurrency source, List<string> notes)
    {
        var ranks = new List<PointsRank>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var amounts = new HashSet<long>();
        var leftOut = 0;
        foreach (var (name, amount) in source.Ranks)
        {
            var word = name.Trim();
            if (word.Length == 0 || amount < 0 || names.Contains(word) || amounts.Contains(amount))
            {
                leftOut++;
                continue;
            }
            names.Add(word);
            amounts.Add(amount);
            ranks.Add(new(word, amount));
        }
        if (leftOut == 1) notes.Add("One rank was left out, because it has no name or shares its name or its points with another rank.");
        else if (leftOut > 1) notes.Add($"{leftOut} ranks were left out, because they have no name or share their name or their points with another rank.");
        return [.. ranks.OrderBy(r => r.Amount)];
    }

    private static PointsReset? Reset(SourceCurrency source)
    {
        var every = source.ResetInterval?.Number switch
        {
            1 => PointsResetEvery.Year, 2 => PointsResetEvery.Month, 3 => PointsResetEvery.Week, 4 => PointsResetEvery.Day,
            _ => PointsResetEvery.Never,
        };
        if (every == PointsResetEvery.Never) return null;
        // The day it began also says on which weekday or date the resets fall.
        var from = source.Fields.Date("ResetStartCadence");
        return new() { Every = every, First = from is { Year: > 1 } day ? DateOnly.FromDateTime(day.DateTime) : null };
    }
}

/// <summary>A currency of the source while an import is planned.</summary>
/// <param name="Name">Its name in Cuebot.</param>
/// <param name="Variable">The user variable that holds the balances; null when it does not come over.</param>
/// <param name="Problem">Why not.</param>
internal sealed record ImportedCurrency(string Name, string? Variable, string? Problem, PointsCurrency Rules)
{
    public override string ToString() => nameof(ImportedCurrency);
}
