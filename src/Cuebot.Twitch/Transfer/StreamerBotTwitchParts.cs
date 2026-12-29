using System.Globalization;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.StreamerBot;
using Cuebot.Core.Transfer.StreamerBot.Folder;

namespace Cuebot.Twitch.Transfer;

/// <summary>Groups and counters of the channel point rewards. The rewards themselves stay on Twitch untouched.</summary>
internal sealed class StreamerBotTwitchRewardsPart(TwitchService twitch, JsonFile<TwitchSettings> file) : IStreamerBotPart
{
    private const string ToDo = "Your channel point rewards still work: they start your actions and are counted in Cuebot. But Twitch lets only the app that made a reward change it. "
        + "So Cuebot cannot edit, pause, turn on or off or delete rewards that Streamer.bot made, or complete or refund their redemptions; steps that try it fail, and reward group steps skip them. "
        + "If you need that, delete the reward in Streamer.bot and make it again in Cuebot under Twitch, Rewards. The new one needs its group again and counts from 0.";

    public string Id => "twitch-rewards";
    public int Order => 50;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var json = source.Json(StreamerBotSource.Rewards);
        var rewards = StreamerBotRewards.Read(source, StreamerBotSource.TwitchDb, SbJson.Objects(SbJson.Arr(json, "rewards"))
            .Select(r => (SbJson.Str(r, "id"), SbJson.Str(r, "group"), SbJson.Bool(r, "persistCounter"), SbJson.Bool(r, "persistUserCounter"))), out var bad);
        if (rewards.Count == 0 && bad == 0) return null;
        List<string> notes = ["The rewards themselves (title, price, text, color) stay as they are on Twitch."];
        if (SbJson.Arr(json, "autoRewards") is { Count: > 0 }) notes.Add("Twitch's own automatic rewards stay as they are on Twitch too.");
        return StreamerBotRewards.Plan<TwitchRewardState>("Twitch", rewards, bad, notes, rewards.Count > 0 ? [ToDo] : [], twitch.Api.Counters.WithRewards, () =>
        {
            twitch.SaveSettings();
            return file.TrySave();
        });
    }
}

/// <summary>The Twitch sub counter and its subs per round.</summary>
internal sealed class StreamerBotSubCounterPart(TwitchService twitch, JsonFile<TwitchSettings> file) : IStreamerBotPart
{
    public string Id => "twitch-sub-counter";
    public int Order => 51;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var rows = source.Table(StreamerBotSource.TwitchDb, "subCounter");
        int? count = Value("counter"), rollover = Value("rolloverThreshold");
        var bad = rows.Count - (count is null ? 0 : 1) - (rollover is null ? 0 : 1);
        if (rows.Count == 0 || bad == 0 && count is null or 0 && rollover is null or 0) return null;
        var counters = twitch.Api.Counters;
        var (subs, round) = (count ?? 0, rollover ?? 0);
        // A count of several rounds would make every new sub start the "rollover" actions until it is used up.
        var rounds = round > 0 ? subs / round : 0;
        if (rounds > 0) subs %= round;
        var notes = new List<string>();
        if (rounds > 0) notes.Add(Text($"Streamer.bot's count is higher than one round, so Cuebot starts with {rounds:N0} full {(rounds == 1 ? "round" : "rounds")} and {subs:N0}."));
        if (bad > 0) notes.Add(Text($"{bad:N0} other {(bad == 1 ? "value" : "values")} of the sub counter cannot be used and {(bad == 1 ? "stays" : "stay")} out."));
        return new StreamerBotPartPlan
        {
            Title = "Twitch sub counter",
            Text = Text($"The count ({subs:N0})") + (round > 0 ? Text($" and the subs per round ({round:N0}).") : "."),
            Clashes = Differs(counters.SubCounter) && !Untouched(counters.SubCounter) ? 1 : 0,
            Notes = notes,
            Write = write => Task.FromResult(Write(write.Replace)),
        };

        int? Value(string id) => rows.FirstOrDefault(r => r.Text("_id").Equals(id, StringComparison.OrdinalIgnoreCase)) is { } row && row["value"] is not null
            && row.Number("value") is >= 0 and <= int.MaxValue and var n ? (int)n : null;

        bool Differs(SubCounterState now) => now.Count != subs || now.Rollover != round || rounds > 0 && now.RolloverCount != rounds;

        StreamerBotPartDone Write(bool replace)
        {
            var before = counters.SubCounter;
            if (!Differs(before)) return new(["Twitch sub counter: already as it should be."], () => Task.CompletedTask);
            if (!replace && !Untouched(before)) return new(["Twitch sub counter: Cuebot had another count, and that was kept."], () => Task.CompletedTask);
            counters.RestoreSubCounter(new SubCounterState(subs, round, rounds));
            if (Save() is { } error)
            {
                counters.RestoreSubCounter(before);
                Save();
                throw new IOException("Could not save the Twitch sub counter.", error);
            }
            return new(["Twitch sub counter: written."], () =>
            {
                counters.RestoreSubCounter(before);
                return Save() is { } failed ? throw new IOException("Could not put the Twitch sub counter back.", failed) : Task.CompletedTask;
            });
        }
    }

    private static bool Untouched(SubCounterState s) => s is { Count: 0, Rollover: 0, RolloverCount: 0 };
    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);

    private Exception? Save()
    {
        twitch.SaveSettings();
        return file.TrySave();
    }
}
