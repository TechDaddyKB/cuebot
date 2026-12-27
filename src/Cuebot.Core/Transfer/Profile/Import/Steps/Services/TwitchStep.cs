using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>Everything a step can do on the Twitch channel.</summary>
internal sealed class TwitchStep() : ServiceStep("TwitchActionModel")
{
    private static readonly string[] Colors = ["primary", "blue", "green", "orange", "purple"];

    protected override IReadOnlyList<SubActionDefinition>? Make(SourceStep step, SourceFields f, long? mode, SourceStepContext context)
    {
        SubActionDefinition Do(string type, params (string, string)[] settings) => context.Make("twitch." + type, settings);
        var user = context.Text(f.Text("Username"));   // no name means the viewer who started it, in both bots
        var text = context.Text(f.Text("Text"));
        IReadOnlyList<SubActionDefinition>? steps = mode switch
        {
            1 => [Do("startRaid", ("user", user))],
            2 => [Do("addVip", ("user", user))],
            3 => [Do("removeVip", ("user", user))],
            4 => [Do("runAd", ("length", Commands.ChatArgs.Invariant((int)f.Integer("AdLength", 60))))],
            5 => Clip(f, context),
            6 => [Do("createMarker", ("description", context.Text(f.Text("StreamMarkerDescription"))))],
            7 => Reward(f, context),
            8 => Vote(step, context, Do("createPoll", ("title", context.Text(f.Text("PollTitle"))), ("choices", Lines(f, "PollChoices", context)),
                ("duration", Saved(f, "PollDurationSeconds", "60")), ("pointsPerVote", Saved(f, "PollChannelPointsCost", "0"))), "When the poll ends"),
            9 => Vote(step, context, Do("createPrediction", ("title", context.Text(f.Text("PredictionTitle"))), ("outcomes", Lines(f, "PredictionOutcomes", context)),
                ("window", Saved(f, "PredictionDurationSeconds", "120"))), "When the prediction ends"),
            10 or 11 => [Do("emoteOnly", ("enabled", YesNo(mode == 10)))],
            12 => [Do("followerMode", ("enabled", StepTexts.Yes), ("minutes", OrZero(Text(f, "TimeLength", context))))],
            13 => [Do("followerMode", ("enabled", StepTexts.No))],
            14 => [Do("slowMode", [("enabled", StepTexts.Yes), .. Filled(("seconds", Text(f, "TimeLength", context)))])],
            15 => [Do("slowMode", ("enabled", StepTexts.No))],
            16 or 17 => [Do("subscriberMode", ("enabled", YesNo(mode == 16)))],
            18 => [Do("setTitle", ("title", text))],
            19 => [Do("setGame", ("game", text))],
            20 when f.List("CustomTags").Count == 0 => [Do("clearTags")],
            20 => [Do("setTags", ("tags", Tags(f, context)))],
            21 => [Do("sendAnnouncement", ("message", context.Text(f.Text("Message"))), ("color", Color(f)))],
            22 => [Do("sendShoutout", ("user", user))],
            23 => Labels(f, Do),
            24 => [Do("snoozeAd")],
            25 => ChatSettings(f, context),
            26 => [Do("warn", ("user", user), ("reason", context.Text(f.Text("WarnReason")) is { } reason && reason.Trim().Length > 0 ? reason : "Please follow the rules of this chat."))],
            27 or 28 => [Do("setShieldMode", ("enabled", YesNo(mode == 27)))],
            29 => SendAndPin(f, context),
            30 => [Do("unpinMessage")],
            31 => [Do("addSuspiciousStatus", ("user", user), ("status", f.Choice("SuspiciousUserStatus")?.Number == 1 ? "Restricted" : "Active Monitoring"))],
            32 => [Do("removeSuspiciousStatus", ("user", user))],
            33 => [Do("blockUser", ("user", user))],
            34 => [Do("unblockUser", ("user", user))],
            35 => [Do("updateRedemption", ("status", f.Choice("RedemptionStatus")?.Number == 1 ? "Cancel" : "Fulfil"))],
            _ => null,
        };
        // The fallback userId and redemptionId belong to the platform that started this action.
        if (steps is null || mode != 35 && !StepChecks.UsesTwitchViewer(f, mode)) return steps;
        var guard = context.Make(SwitchSubAction.Id, ("input", "%platform%"), ("cases", "Twitch"));
        guard.Branches["Twitch"] = [.. steps];
        guard.Branches[SwitchSubAction.Default] = [];
        return [guard];
    }

    public static string Tags(SourceFields f, SourceStepContext context) =>
        string.Join(", ", f.List("CustomTags").Select(t => context.Text(t.Text)).Where(t => t.Trim().Length > 0));

    private static string Saved(SourceFields f, string name, string missing) => StepChecks.Words(f, name) is { Length: > 0 } saved ? saved : missing;
    private static string OrZero(string text) => text.Trim().Length == 0 ? "0" : text;
    private static string Color(SourceFields f) => f.Choice("Color")?.Number is >= 0 and < 5 and var color ? Colors[color] : Colors[0];

    private static string Lines(SourceFields f, string name, SourceStepContext context) =>
        string.Join('\n', f.List(name).Select(o => context.Text(o.Text)).Where(o => o.Trim().Length > 0));

    private static SubActionDefinition[] Clip(SourceFields f, SourceStepContext context)
    {
        var clip = context.Make("twitch.createClip", Filled(("title", context.Text(f.Text("ClipTitle"))), ("duration", StepChecks.Words(f, "ClipDuration"))));
        return f.Flag("ShowInfoInChat") ? [clip, context.Make("twitch.sendMessage", ("message", "New clip: %clipUrl%"))] : [clip];
    }

    private static SubActionDefinition[] Vote(SourceStep step, SourceStepContext context, SubActionDefinition start, string title)
    {
        if (step.Children.Count == 0) return [start];
        // Only the end of the vote knows the winner, so these steps must not run now.
        var later = context.Make(GroupSubAction.Id, ("name", title));
        later.Enabled = false;
        later.Branches[GroupSubAction.Steps] = context.Steps(step.Children);
        foreach (var child in later.Branches[GroupSubAction.Steps]) child.Enabled = false;
        return [start, later];
    }

    /// <summary>The list says which labels are on; every other label is off afterwards.</summary>
    private static SubActionDefinition[] Labels(SourceFields f, Func<string, (string, string)[], SubActionDefinition> make)
    {
        var on = f.List("ContentClassificationLabelIDs").Select(l => l.Text).ToHashSet();
        return [.. StepChecks.ContentLabels.Select(l => make("setContentLabel", [("label", l), ("enabled", YesNo(on.Contains(l)))]))];
    }

    /// <summary>
    /// The other bot sends the text as the streamer with Twitch's pin mark, which holds it for 20 minutes. Only the message
    /// that was just sent is pinned: when none was, nothing happens.
    /// </summary>
    private static SubActionDefinition[] SendAndPin(SourceFields f, SourceStepContext context)
    {
        var message = context.Text(f.Text("PinMessageText"));
        var id = context.OwnVariable("sentMessage");
        var send = context.Make("twitch.sendMessage", ("message", message), ("sendAs", "Broadcaster"), ("messageIdVariable", id));
        var sent = context.Make("core.if", ("left", $"%{id}%"), ("operator", "is not empty"));
        sent.Branches[IfSubAction.True] = [context.Make("twitch.pinMessage", ("messageId", $"%{id}%"), ("duration", "1200"))];
        return [send, sent];
    }

    /// <summary>A setting without a value was left as it is, and 0 switched it off.</summary>
    private static List<SubActionDefinition>? ChatSettings(SourceFields f, SourceStepContext context)
    {
        var steps = new List<SubActionDefinition>();
        void Timed(string type, string name, string unit)
        {
            if (f[name]?.Integer is not { } time) return;
            steps.Add(time > 0 ? context.Make(type, ("enabled", StepTexts.Yes), (unit, StepChecks.Words(f, name))) : context.Make(type, ("enabled", StepTexts.No)));
        }
        void Flag(string type, string name)
        {
            if (f[name]?.Flag is { } on) steps.Add(context.Make(type, ("enabled", YesNo(on))));
        }
        Timed("twitch.slowMode", "ChatSettingsSlowModeDuration", "seconds");
        Timed("twitch.followerMode", "ChatSettingsFollowerModeDuration", "minutes");
        Flag("twitch.subscriberMode", "ChatSettingsSubscriberMode");
        Flag("twitch.emoteOnly", "ChatSettingsEmoteMode");
        Flag("twitch.uniqueChat", "ChatSettingsUniqueChatMode");
        return steps.Count > 0 ? steps : null;
    }

    private static List<SubActionDefinition> Reward(SourceFields f, SourceStepContext context)
    {
        // Cuebot has to make the reward again, and that gives it a new id. Its name stays.
        var reward = context.Text(f.Text("ChannelPointRewardName"));
        var (prompt, cost) = (context.Text(f.Text("ChannelPointRewardDescription")), Price(f, context));
        var color = context.Text(f.Text("ChannelPointRewardBackgroundColor"));
        var steps = new List<SubActionDefinition>
        {
            context.Make("twitch.setRewardEnabled", ("reward", reward), ("enabled", YesNo(f.Flag("ChannelPointRewardState")))),
            context.Make("twitch.setRewardPaused", ("reward", reward), ("paused", YesNo(f.Flag("ChannelPointRewardPaused")))),
        };
        if (Filled(("prompt", prompt), ("cost", cost)) is { Length: > 0 } texts) steps.Add(context.Make("twitch.updateReward", [("reward", reward), .. texts]));
        if (color.Trim().Length > 0) steps.Add(context.Make("twitch.setRewardColor", ("reward", reward), ("color", color)));
        if (f.Flag("ChannelPointRewardUpdateCooldownsAndLimits"))
        {
            steps.Add(context.Make("twitch.setRewardMaxPerStream", ("reward", reward), ("max", Limit(f, "MaxPerStream", context))));
            steps.Add(context.Make("twitch.setRewardMaxPerUser", ("reward", reward), ("max", Limit(f, "MaxPerUser", context))));
            steps.Add(context.Make("twitch.setRewardCooldown", ("reward", reward), ("seconds", Times(Limit(f, "GlobalCooldown", context), 60))));   // saved in minutes
        }
        context.Item.Note(RewardNote(reward, cost, prompt, color));
        return steps;
    }

    /// <summary>What the streamer needs to make the reward again.</summary>
    public static string RewardNote(string reward, string cost, string text, string color) =>
        $"Reward \"{MoveTexts.Line(reward)}\": " + (Filled(("cost", cost), ("text", MoveTexts.Line(text)), ("colour", color)) is { Length: > 0 } known
            ? string.Join(", ", known.Select(k => $"{k.Item1} {k.Item2}")) + "." : "this step does not say its cost.");

    /// <summary>The cost, or nothing when it stays as it is.</summary>
    public static string Price(SourceFields f, SourceStepContext context)
    {
        var cost = Text(f, "ChannelPointRewardCostString", context);
        if (cost.Trim().Length == 0 && f.Integer("ChannelPointRewardCost") > 0) cost = StepChecks.Words(f, "ChannelPointRewardCost");
        return StepTexts.TryNumber(cost, out var number) && number <= 0 ? "" : cost;
    }

    private static string Limit(SourceFields f, string name, SourceStepContext context)
    {
        var limit = Text(f, $"ChannelPointReward{name}String", context);
        if (limit.Trim().Length > 0) return limit;
        return f.Integer("ChannelPointReward" + name) is > 0 and var old ? old.ToString(System.Globalization.CultureInfo.InvariantCulture) : "0";
    }
}
