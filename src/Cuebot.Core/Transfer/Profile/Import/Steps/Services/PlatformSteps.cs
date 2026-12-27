using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>YouTube, Kick and messages to one platform.</summary>
internal sealed class PlatformSteps() : ServiceStep("YouTubeActionModel", "KickActionModel", "PlatformMessageActionModel")
{
    protected override IReadOnlyList<SubActionDefinition>? Make(SourceStep step, SourceFields f, long? mode, SourceStepContext context) => step.Kind switch
    {
        "YouTubeActionModel" when mode == 0 =>
            [context.Make("youtube.setTitleAndDescription", ("title", context.Text(f.Text("Title"))), ("description", context.Text(f.Text("Description"))))],
        "KickActionModel" => mode switch
        {
            0 => [context.Make("kick.setTitle", ("title", context.Text(f.Text("Text"))))],
            1 => [context.Make("kick.setCategory", ("category", context.Text(f.Text("Text"))))],
            2 => [context.Make("kick.setTags", ("tags", TwitchStep.Tags(f, context)))],
            3 => Reward(f, context),
            _ => null,
        },
        "PlatformMessageActionModel" => Message(f, context),
        _ => null,
    };

    private static List<SubActionDefinition> Reward(SourceFields f, SourceStepContext context)
    {
        var reward = context.Text(f.Text("ChannelPointRewardName"));
        SourceReads.Same(f, "ChannelPointRewardID");
        var (text, cost) = (context.Text(f.Text("ChannelPointRewardDescription")), TwitchStep.Price(f, context));
        var color = context.Text(f.Text("ChannelPointRewardBackgroundColor"));
        var steps = new List<SubActionDefinition>
        {
            context.Make("kick.setRewardEnabled", ("reward", reward), ("enabled", YesNo(f.Flag("ChannelPointRewardState")))),
            context.Make("kick.setRewardPaused", ("reward", reward), ("paused", YesNo(f.Flag("ChannelPointRewardPaused")))),
        };
        if (text.Trim().Length > 0) steps.Add(context.Make("kick.setRewardDescription", ("reward", reward), ("description", text)));
        if (cost.Trim().Length > 0) steps.Add(context.Make("kick.setRewardCost", ("reward", reward), ("cost", cost)));
        if (color.Trim().Length > 0) steps.Add(context.Make("kick.setRewardColor", ("reward", reward), ("color", color)));
        context.Item.Note(TwitchStep.RewardNote(reward, cost, text, color));
        return steps;
    }

    private static SubActionDefinition[]? Message(SourceFields f, SourceStepContext context)
    {
        var message = context.Text(f.Text("ChatText"));
        SubActionDefinition Bot(string platform) => context.Make("chat.send", ("platform", platform), ("message", message));
        return (f.Choice("Platform")?.Number, f.Flag("SendAsStreamer")) switch
        {
            (StepChecks.Twitch, true) => [context.Make("twitch.sendMessage", ("message", message), ("sendAs", "Broadcaster"))],
            (StepChecks.YouTube, true) => [context.Make("youtube.sendMessage", ("message", message), ("useBot", StepTexts.No))],
            (StepChecks.Kick, true) => [context.Make("kick.sendMessage", ("message", message), ("useBot", StepTexts.No))],
            (StepChecks.Twitch, _) => [Bot("Twitch")],
            (StepChecks.YouTube, _) => [Bot("YouTube")],
            (StepChecks.Kick, _) => [Bot("Kick")],
            (StepChecks.Rumble, _) => [Bot("Rumble")],
            (StepChecks.AllPlatforms, _) => [Bot(ChatHub.AllPlatforms)],
            _ => null,
        };
    }
}
