using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>YouTube, Kick, messages to one platform and looking somebody up.</summary>
internal sealed class PlatformSteps() : ServiceStep("YouTubeActionModel", "KickActionModel", "PlatformMessageActionModel", "UserLookupActionModel")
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
        "UserLookupActionModel" => Lookup(f, context),
        _ => null,
    };

    private static List<SubActionDefinition> Reward(SourceFields f, SourceStepContext context)
    {
        var name = context.Text(f.Text("ChannelPointRewardName"));
        var reward = name.Trim().Length > 0 ? name : f.Text("ChannelPointRewardID") ?? "";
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

    /// <summary>The text codes of a lookup read the "target" variables, whichever platform they come from.</summary>
    private static SubActionDefinition[]? Lookup(SourceFields f, SourceStepContext context)
    {
        var user = context.Text(f.Text("UsernameOrID"));
        SubActionDefinition Set(string name, string value) => context.Make("core.setArgument", ("name", name), ("value", value));
        return f.Choice("Platform")?.Number switch
        {
            StepChecks.Twitch => [context.Make("twitch.getUserInfo", ("user", user))],
            StepChecks.Kick => [context.Make("kick.getUserInfo", ("user", user)), Set("targetProfileImageUrl", "%targetProfilePicture%"), Set("targetFound", "true")],
            StepChecks.YouTube =>
            [
                context.Make("youtube.getChannelInfo", ("user", user)), Set("targetUserName", "%channelTitle%"), Set("targetUser", "%channelTitle%"),
                Set("targetUserId", "%channelId%"), Set("targetProfileImageUrl", "%channelProfileImageUrl%"), Set("targetFound", "true"),
            ],
            _ => null,
        };
    }
}
