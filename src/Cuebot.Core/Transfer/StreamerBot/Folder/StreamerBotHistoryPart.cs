using System.Globalization;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>
/// What is left of the platform databases. Watch streaks and sub months, which no platform tells later, become saved viewer
/// variables; everything else is named with the reason why it stays out.
/// </summary>
internal sealed class StreamerBotHistoryPart(UserVariables variables, TimeProvider? time = null) : IStreamerBotPart
{
    public const string WatchStreak = "twitchWatchStreak", SubMonths = "twitchSubMonths";
    private const string Platform = "twitch";

    /// <summary>Read by other parts.</summary>
    private static readonly HashSet<(string, string)> Elsewhere =
    [
        (StreamerBotSource.TwitchDb, "bits"), (StreamerBotSource.TwitchDb, "subscriptionHistory"), (StreamerBotSource.TwitchDb, "giftBombHistory"), (StreamerBotSource.TwitchDb, "subCounter"),
        (StreamerBotSource.TwitchDb, "rewardRedemptionCounts"), (StreamerBotSource.TwitchDb, "rewardRedemptionUserCounts"), (StreamerBotSource.TwitchDb, "customPowerUpRedemptions"),
        (StreamerBotSource.YouTubeDb, "superChat"), (StreamerBotSource.YouTubeDb, "superSticker"), (StreamerBotSource.YouTubeDb, "jewelsGifted"),
        (StreamerBotSource.KickDb, "subscriptionHistory"), (StreamerBotSource.KickDb, "kicksHistory"), (StreamerBotSource.KickDb, "channelRewards"),
        (StreamerBotSource.KickDb, "rewardRedemptionCounts"), (StreamerBotSource.KickDb, "rewardRedemptionUserCounts"),
    ];

    private readonly TimeProvider _time = time ?? TimeProvider.System;

    public string Id => "history";
    public int Order => 62;

    private sealed record Value(string UserId, string Name, long Number);

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var bad = 0;
        var streaks = Streaks(source, ref bad);
        var months = Months(source, ref bad);
        var values = new Dictionary<string, List<Value>> { [WatchStreak] = streaks, [SubMonths] = months };
        var notes = Notes(source);
        if (bad > 0) notes.Add($"{Number(bad)} watch streak or sub {(bad == 1 ? "record" : "records")} without a viewer or a number {(bad == 1 ? "stays" : "stay")} out.");
        if (streaks.Count + months.Count + notes.Count == 0) return null;
        var texts = new List<string>();
        if (streaks.Count > 0) texts.Add($"{Number(streaks.Count)} Twitch watch {(streaks.Count == 1 ? "streak" : "streaks")} (viewer variable {WatchStreak})");
        if (months.Count > 0) texts.Add($"the months subscribed of {Number(months.Count)} Twitch {(months.Count == 1 ? "viewer" : "viewers")} (viewer variable {SubMonths})");
        if (months.Count > 0) notes.Add($"{SubMonths} is the number at each viewer's last sub that Streamer.bot saw. Cuebot does not raise it by itself.");
        if (streaks.Count > 0) notes.Add($"{WatchStreak} is the last streak each viewer shared. Cuebot does not raise it by itself.");
        return new StreamerBotPartPlan
        {
            Title = "Other history",
            Text = texts.Count > 0 ? Capital(string.Join(" and ", texts)) + "." : "Nothing to bring over; the notes say what stays out.",
            Clashes = values.Sum(v => Exchanges(v.Key, v.Value, false).Clashes),
            Notes = notes,
            Write = write => Task.FromResult(Write(values, write.Replace)),
        };
    }

    private static string Number(long n) => n.ToString("N0", CultureInfo.InvariantCulture);
    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    private static List<Value> Streaks(StreamerBotSource source, ref int bad)
    {
        var rows = source.Table(StreamerBotSource.TwitchDb, "watchStreak");
        var people = rows.Count > 0 ? new StreamerBotPeople(source) : null;
        var values = new Dictionary<string, Value>(StringComparer.Ordinal);
        foreach (var row in rows)
            if (row.Text("_id") is { Length: > 0 } id && row.Number("watchStreak") is > 0 and var streak) values[id] = new Value(id, people!.Name(Platform, id), streak);
            else bad++;
        return [.. values.Values];
    }

    private static List<Value> Months(StreamerBotSource source, ref int bad)
    {
        var last = new Dictionary<string, (DateTimeOffset At, Value Value)>(StringComparer.Ordinal);
        foreach (var row in source.Table(StreamerBotSource.TwitchDb, "subscriptionHistory"))
        {
            if (row.Text("userId") is not { Length: > 0 } id || row.Time("subscribedAt") is not { } at)
            {
                bad++;
                continue;
            }
            if (row.Number("cumulativeMonths") is > 0 and var months && (!last.TryGetValue(id, out var known) || at > known.At)) last[id] = (at, new Value(id, row.Text("userName"), months));
        }
        return [.. last.Values.Select(v => v.Value)];
    }

    private (List<VariableExchange> Exchanges, int Clashes) Exchanges(string name, List<Value> values, bool replace)
    {
        var now = variables.ExactValues(name);
        var at = _time.GetUtcNow();
        var clashes = 0;
        var exchanges = new List<VariableExchange>();
        foreach (var value in values)
        {
            var before = now.GetValueOrDefault(ViewerMove.Key(Platform, value.UserId));
            if (before is not null)
            {
                if (VariableValues.TryGetNumber(before.Value, out var number) && number == value.Number) continue;
                clashes++;
                if (!replace) continue;
            }
            exchanges.Add(new VariableExchange(Platform, value.UserId, value.Name, name, before, new StoredVariable(VariableValues.Normalize(value.Number), true, at)));
        }
        return (exchanges, clashes);
    }

    private StreamerBotPartDone Write(Dictionary<string, List<Value>> values, bool replace)
    {
        List<VariableExchange> all;
        int kept, tries = 0;
        do
        {
            // A chat message can change a value between looking and writing.
            if (++tries > 5) throw new IOException("The viewer variables keep changing. Try again.");
            var sets = values.Select(v => Exchanges(v.Key, v.Value, replace)).ToList();
            all = [.. sets.SelectMany(s => s.Exchanges)];
            kept = replace ? 0 : sets.Sum(s => s.Clashes);
        }
        while (!variables.Exchange(all));
        try
        {
            variables.FlushChecked();
        }
        catch
        {
            PutBack();
            throw;
        }
        var lines = new List<string>();
        if (values.Values.Any(v => v.Count > 0)) lines.Add($"Other history: {Number(all.Count)} viewer {(all.Count == 1 ? "variable" : "variables")} written.");
        if (kept > 0) lines.Add($"Other history: {Number(kept)} viewer {(kept == 1 ? "variable" : "variables")} had something else in Cuebot, and that was kept.");
        return new StreamerBotPartDone(lines, () =>
        {
            PutBack();
            variables.FlushChecked();
            return Task.CompletedTask;
        });

        // One by one: a value somebody changed since is theirs, and must not keep the others from going back.
        void PutBack()
        {
            var back = all.Select(e => e with { Before = e.After, After = e.Before }).ToList();
            if (variables.Exchange(back)) return;
            foreach (var one in back) variables.Exchange([one]);
        }
    }

    private static List<string> Notes(StreamerBotSource source)
    {
        var notes = new List<string>();
        var said = new HashSet<(string, string)>(Elsewhere);

        Say([(StreamerBotSource.TwitchDb, "rewardRedemptions")], n => $"The list of {n} reward redemptions stays out: Cuebot keeps counts per reward, not every redemption.");
        Say([(StreamerBotSource.TwitchDb, "powerUpsRedemptionCollection"), (StreamerBotSource.TwitchDb, "powerUpsRedemptionCountsCollection"), (StreamerBotSource.TwitchDb, "powerUpsRedemptionUserCountsCollection")],
            n => $"{n} records of used power-ups and their counts stay out: Cuebot does not count power-ups, and those without a saved price cannot count as support.");
        Say([(StreamerBotSource.TwitchDb, "customPowerUpsCollection")], _ => "Your custom power-ups stay as they are on Twitch, and Cuebot reads them there.");
        Say([(StreamerBotSource.TwitchDb, "raidHistory")], n => $"The list of {n} past raids stays out: Cuebot keeps no list of raids.");
        Say([(StreamerBotSource.TwitchDb, "hypeTrainHistory")], n => $"The list of {n} past hype trains stays out: Cuebot keeps no list of hype trains.");
        string[] platformLists = ["moderators", "vips", "subscribers", "userColors", "userPronouns", "pronouns"];
        Say([.. from db in (string[])[StreamerBotSource.TwitchDb, StreamerBotSource.YouTubeDb, StreamerBotSource.KickDb] from table in platformLists select (db, table)],
            _ => "Lists of moderators, VIPs, subscribers, chat colors and pronouns stay out: Cuebot gets them from the platforms again.");
        said.Add((StreamerBotSource.TwitchDb, "watchStreak"));
        if (source.Tables(StreamerBotSource.TrovoDb).Any()) notes.Add("The Trovo data stays out: Cuebot has no Trovo.");
        var unknown = new[] { StreamerBotSource.TwitchDb, StreamerBotSource.YouTubeDb, StreamerBotSource.KickDb }
            .SelectMany(db => source.Tables(db).Where(t => !said.Contains((db, t))).Order(StringComparer.Ordinal).Select(t => $"{t} ({db}, {Number(source.Table(db, t).Count)})")).ToList();
        if (unknown.Count > 0) notes.Add($"Cuebot does not know what these records of Streamer.bot are for, so they stay out: {string.Join(", ", unknown)}.");
        return notes;

        void Say((string Db, string Table)[] tables, Func<string, string> text)
        {
            said.UnionWith(tables);
            if (tables.Sum(t => source.Table(t.Db, t.Table).Count) is > 0 and var count) notes.Add(text(Number(count)));
        }
    }
}
