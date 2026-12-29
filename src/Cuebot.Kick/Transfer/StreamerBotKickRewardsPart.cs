using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.StreamerBot.Folder;

namespace Cuebot.Kick.Transfer;

/// <summary>Groups and counters of the Kick channel rewards. The rewards themselves stay on Kick untouched.</summary>
internal sealed class StreamerBotKickRewardsPart(KickService kick, JsonFile<KickSettings> file) : IStreamerBotPart
{
    private const string ToDo = "Your Kick rewards still work: they start your actions and are counted in Cuebot. But Kick lets only the app that made a reward change or delete it, "
        + "so Cuebot cannot do that with rewards that Streamer.bot made. If you need that, delete the reward in Streamer.bot and make it again in Cuebot under Kick, Rewards. The new one counts from 0.";

    public string Id => "kick-rewards";
    public int Order => 52;

    public StreamerBotPartPlan? Plan(StreamerBotSource source)
    {
        var rewards = StreamerBotRewards.Read(source, StreamerBotSource.KickDb, source.Table(StreamerBotSource.KickDb, "channelRewards")
            .Select(r => ((string?)r.Text("_id"), (string?)r.Text("group"), r["persistCounter"] as bool?, r["persistUserCounter"] as bool?)), out var bad);
        if (rewards.Count == 0 && bad == 0) return null;
        return StreamerBotRewards.Plan<KickRewardState>("Kick", rewards, bad, ["The rewards themselves (title, price, text, color) stay as they are on Kick."],
            rewards.Count > 0 ? [ToDo] : [], kick.Counters.WithRewards, () =>
            {
                kick.SaveSettings();
                return file.TrySave();
            });
    }
}
