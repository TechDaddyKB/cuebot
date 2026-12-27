using System.Globalization;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>What the settings of one step mean for the move, besides the rule for its kind.</summary>
/// <param name="Blocks">Cuebot cannot do the step like this: it comes over as a note that never runs.</param>
internal sealed record StepCheck(MoveOutcome Outcome, string Text, bool Blocks);

/// <summary>
/// Looks at the settings of steps for platforms, services and overlays. The report and the import both ask here, so that
/// they never tell the streamer different things.
/// </summary>
internal static class StepChecks
{
    public const int YouTube = 3, Twitch = 2, Kick = 7, Rumble = 17, AllPlatforms = 99999;
    private const string NoSoftware = "Your backup does not say which streaming program is your default. Choose the program for this step.";

    /// <summary>The Twitch content labels Cuebot can switch.</summary>
    public static readonly IReadOnlyList<string> ContentLabels = ["DrugsIntoxication", "SexualThemes", "ViolentGraphic", "Gambling", "ProfanityVulgarity"];
    private static readonly long[] AdLengths = [30, 60, 90, 120, 150, 180];

    /// <param name="software">The streaming program the step is for (<see cref="StepDestinations.SoftwareTarget"/>).</param>
    public static IEnumerable<StepCheck> For(SourceStep step, long? software)
    {
        var f = step.Fields;
        var mode = f.Choice("ActionType")?.Number;
        return step.Kind switch
        {
            "StreamingSoftwareActionModel" => Software(f, mode, software),
            "TwitchActionModel" => TwitchStep(step, f, mode),
            "KickActionModel" => mode == 3 ? Reward(f) : mode == 2 ? Tags(f) : Filled(f, "Text", mode == 0 ? "title" : "category"),
            "YouTubeActionModel" => mode == 0 ? Filled(f, "Title", "title") : [],
            "DiscordActionModel" => mode is 0 or 3 ? Discord(f, mode == 3) : [],
            "IFTTTActionModel" => Ifttt(f),
            "PlatformMessageActionModel" => [.. Filled(f, "ChatText", "message"), .. Message(f)],
            "UserLookupActionModel" => [.. Filled(f, "UsernameOrID", "viewer"), .. Lookup(f)],
            "LumiaStreamActionModel" when mode == 0 => [.. Filled(f, "CommandName", "command"),
                .. f.Choice("CommandType")?.Number is 0 or 1 or 2 ? Array.Empty<StepCheck>() : [Blocked("Lumia Stream commands for this platform no longer exist.")]],
            "LumiaStreamActionModel" when mode == 1 && new[] { "ColorDuration", "ColorTransition" }.Any(key =>
                f[key] is { } value && value.Number is not (>= 0 and <= int.MaxValue / 1000d)) => [Missing("valid light duration")],
            "MeldStudioActionModel" when mode is 1 or 2 && f["SceneName"] is { Kind: not (SourceValueKind.Text or SourceValueKind.None) } => [Missing("valid scene name")],
            "MeldStudioActionModel" when mode == 2 && Empty(f, "LayerName") => [Missing("layer")],
            "MeldStudioActionModel" when mode == 5 && f["AudioTrackGain"] is { Number: null } => [Missing("valid track volume")],
            "MeldStudioActionModel" when mode is 1 or 2 or 3 or 4 or 7 or 8 && f["State"] is { Kind: not (SourceValueKind.Flag or SourceValueKind.None) } => [Missing("valid on or off setting")],
            "MeldStudioActionModel" => Filled(f, mode switch { 0 => "SceneName", 1 => "LayerName", 2 => "EffectName", 3 or 4 or 5 => "AudioTrackName", _ => null }, mode switch { 0 => "scene", 1 => "layer", 2 => "effect", _ => "audio track" }),
            "PolyPopActionModel" => [.. Filled(f, "AlertName", "alert"), .. Lines(f.Map("Variables"))],
            "MtionStudioActionModel" => [.. Filled(f, "TriggerID", "trigger"),
                .. f.List("Parameters").Any(p => IsManyLines(p.Fields.Text("Value"))) ? [Blocked("Cuebot cannot send values with more than one line here.")] : Array.Empty<StepCheck>()],
            "TITSActionModel" => Filled(f, mode == 0 ? "ThrowItemID" : "TriggerID", mode == 0 ? "item" : "trigger"),
            "VTubeStudioActionModel" => Filled(f, mode switch { 0 => "ModelID", 2 => "HotKeyID", 3 => "HotKeyName", _ => null }, mode == 0 ? "model" : "hotkey"),
            "VoicemodActionModel" => Voicemod(f, mode),
            "SAMMIActionModel" => Sammi(f, mode),
            "MusicPlayerActionModel" => mode == 2 ? Filled(f, "SearchText", "song") : [],
            "VTSPogActionModel" => mode == 2 ? Filled(f, "AudioFilePath", "sound file") : [],
            "VeadotubeActionModel" => mode is 0 or 1 or 2 or 3 && Empty(f, "StateName") ? Filled(f, "StateID", "avatar state") : [],
            "RahiTuberActionModel" => mode is 0 or 1 ? Filled(f, "State", "avatar state") : [],
            "AitumActionModel" => Aitum(f, mode),
            "WarudoActionModel" when mode == 0 => HasCode(f.Text("Message"))
                ? [Blocked("Replace the text codes in the Warudo message. Viewer text could change its meaning.")]
                : Filled(f, "Message", "message"),
            "OverlayActionModel" when f.Map("OverlayItemV3").Choice("Type")?.Number == 7 => Sound(f.Map("OverlayItemV3")),
            _ => [],
        };
    }

    /// <summary>A text or a number as it was saved, for settings that were numbers in some versions and texts in others.</summary>
    public static string Words(SourceFields fields, string name) => fields[name] switch
    {
        { Text: { } text } => text,
        { Number: { } number } => number.ToString("0.############", CultureInfo.InvariantCulture),
        _ => "",
    };

    private static bool Empty(SourceFields fields, string name) =>
        string.IsNullOrWhiteSpace(fields.Text(name));

    private static StepCheck Blocked(string why, MoveOutcome outcome = MoveOutcome.StaysOff) => new(outcome, why, true);
    private static StepCheck Differs(string what) => new(MoveOutcome.Differs, what, false);
    private static StepCheck Missing(string what) => Blocked($"No {what} is filled in here.", MoveOutcome.NeedsALook);
    private static IEnumerable<StepCheck> Filled(SourceFields f, string? name, string what) => name is not null && Empty(f, name) ? [Missing(what)] : [];
    private static bool IsManyLines(string? text) => text?.AsSpan().IndexOfAny('\r', '\n') >= 0;
    private static bool HasCode(string? text) => text is not null && TextCodes.Code().IsMatch(text);

    private static IEnumerable<StepCheck> Lines(SourceFields map) =>
        map.Any(v => v.Key.AsSpan().IndexOfAny("=\r\n") >= 0 || IsManyLines(v.Value.Text)) ? [Blocked("Cuebot cannot send values with more than one line here.")] : [];

    private static IEnumerable<StepCheck> Software(SourceFields f, long? mode, long? software)
    {
        if (f.Choice("StreamingSoftwareType")?.Number == 0 && software is null or 0) yield return Blocked(NoSoftware, MoveOutcome.NeedsYou);
        if (software == 3 && mode is 4 or 10 or 11 or 12) yield return Blocked("Cuebot cannot do this in Streamlabs Desktop yet.");
        if (software == 4 && mode is 2 or 3 or 4 or 7 or 8 or 10 or 11 or 12 or 14 or 15 or 16) yield return Blocked("The other bot could not do this in Meld Studio either.");
        if (software is not (1 or 3 or 4)) yield break;
        if (mode is not (5 or 6 or 9 or 17) && Empty(f, "ItemName")) yield return Missing(mode == 0 ? "scene" : "source");
        if (mode is 1 or 2 or 3 or 4 or 8 or 10 or 11 && f["Visible"] is { Flag: null }) yield return Missing("visibility setting");
        if (mode == 4 && software == 1 && (f.Map("SourceDimensions").Count == 0 || f.Map("SourceDimensions").Any(v => v.Value.Number is null)))
            yield return Missing("valid source position or size");
        if (mode is 1 or 2 or 3 or 4 or 10 or 11 or 13 && f["ParentName"] is { Kind: not (SourceValueKind.Text or SourceValueKind.None) })
            yield return Missing("valid scene name");
        if (mode == 8 && Empty(f, "ParentName")) yield return Missing("source");
        if (mode == 12 && (Empty(f, "ImageFilePath") || Empty(f, "ImageFormat"))) yield return Missing("picture file");
    }

    public static bool UsesTwitchViewer(SourceFields f, long? mode) =>
        mode is 1 or 2 or 3 or 22 or 26 or 31 or 32 or 33 or 34 && (Empty(f, "Username") || HasCode(f.Text("Username")));

    private static IEnumerable<StepCheck> TwitchStep(SourceStep step, SourceFields f, long? mode)
    {
        foreach (var check in Filled(f, mode switch { 1 => "Username", 18 or 19 => "Text", 21 => "Message", 8 => "PollTitle", 9 => "PredictionTitle", _ => null },
                     mode switch { 1 => "channel", 18 => "title", 19 => "category", 21 => "message", _ => "question" })) yield return check;
        // A malformed target must not fall back to the viewer who ran the command.
        if (UsesTwitchViewer(f, mode) && f["Username"] is { Kind: not (SourceValueKind.Text or SourceValueKind.None) })
            yield return Missing("valid Twitch username");
        else if (UsesTwitchViewer(f, mode))
            yield return Differs("This step only runs for a Twitch viewer. Other chats use different viewer IDs.");
        switch (mode)
        {
            case 2 when f.Map("VIPUserAutomaticRemovalDurationSpan").Integer("Amount") > 0:
                yield return Differs("Cuebot does not take the VIP status away again after some time.");
                break;
            case 4 when f["AdLength"] is { } length && (length.Integer is not { } seconds || !AdLengths.Contains(seconds)):
                yield return Blocked("The length of the ad is not one Twitch offers.", MoveOutcome.NeedsALook);
                break;
            case 5 when f.Flag("ShowInfoInChat"):
                yield return Differs("Cuebot posts the link of the clip in chat with its own words.");
                break;
            case 7:
                foreach (var check in Reward(f)) yield return check;
                break;
            case 8 or 9:
                var options = f.List(mode == 8 ? "PollChoices" : "PredictionOutcomes").Select(o => o.Text ?? "").Where(o => o.Trim().Length > 0).ToList();
                var duration = f[mode == 8 ? "PollDurationSeconds" : "PredictionDurationSeconds"];
                if (duration is not null && (duration.Integer is not { } time || time < (mode == 8 ? 15 : 1) || time > 1800))
                    yield return Blocked(mode == 8 ? "Choose a poll length from 15 to 1800 seconds." : "Choose a prediction window from 1 to 1800 seconds.", MoveOutcome.NeedsALook);
                if (options.Count > (mode == 8 ? 5 : 10)) yield return Blocked(mode == 8 ? "A poll can have up to 5 answers." : "A prediction can have up to 10 outcomes.");
                if (options.Count < 2) yield return Missing("list of answers");
                else if (options.Any(o => o.Contains('|') || IsManyLines(o))) yield return Blocked("One of the answers holds a sign Cuebot uses to separate them.", MoveOutcome.NeedsALook);
                if (mode == 8 && f.Integer("PollBitsCost") > 0) yield return Differs("Viewers cannot vote with Bits in polls Cuebot starts.");
                if (step.Children.Count > 0)
                    yield return Differs(mode == 8 ? "The steps for the end of the poll come over switched off. Move them to an action that starts when a poll ends."
                        : "The steps for the end of the prediction come over switched off. Move them to an action that starts when a prediction ends.");
                break;
            case 20:
                foreach (var check in Tags(f)) yield return check;
                break;
            case 21 when f["SendAnnouncementAsStreamer"]?.Flag == false:
                yield return Differs("Cuebot posts announcements as the streamer.");
                break;
            case 23 when f["ContentClassificationLabelIDs"]?.Kind != SourceValueKind.List || f.List("ContentClassificationLabelIDs").Any(l => string.IsNullOrWhiteSpace(l.Text)):
                yield return Missing("list of content labels");
                break;
            case 23 when f.List("ContentClassificationLabelIDs").Any(l => !ContentLabels.Contains(l.Text ?? "")):
                yield return Differs("One of the content labels is not in Cuebot. It is left out.");
                break;
            case 25 when f["ChatSettingsSlowModeDuration"]?.Integer is null && f["ChatSettingsFollowerModeDuration"]?.Integer is null
                && f["ChatSettingsSubscriberMode"]?.Flag is null && f["ChatSettingsEmoteMode"]?.Flag is null && f["ChatSettingsUniqueChatMode"]?.Flag is null:
                yield return Blocked("This step has no chat setting Cuebot can change. Set the chat delay on Twitch.");
                break;
            case 25 when f["ChatSettingsNonModeratorChatDuration"]?.Integer is not null:
                yield return Differs("Cuebot cannot change the chat delay for viewers who are not moderators.");
                break;
            case 26 when Empty(f, "WarnReason"):
                yield return Differs("The warning had no reason. Twitch needs one, so Cuebot adds a short one. Check the words.");
                break;
            case 31 when f.Choice("SuspiciousUserStatus")?.Number is not (0 or 1):
                yield return Missing("status");
                break;
            case 33 when f.Choice("BlockUserReason")?.Number is > 0:
                yield return Differs("Cuebot does not tell Twitch the reason for the block.");
                break;
            case 35 when f.Choice("RedemptionStatus")?.Number is not (0 or 1):
                yield return Missing("status");
                break;
        }
    }

    private static IEnumerable<StepCheck> Tags(SourceFields f) =>
        f["CustomTags"]?.Kind != SourceValueKind.List || f.List("CustomTags").Any(t => string.IsNullOrWhiteSpace(t.Text)) ? [Missing("valid tag list")] : [];

    private static IEnumerable<StepCheck> Sound(SourceFields item)
    {
        var path = item.Text("FilePath");
        if (string.IsNullOrWhiteSpace(path)) return [Missing("sound file")];
        if (path.Contains("://", StringComparison.Ordinal) || path.Contains('|') || path.Contains("[[redacted:", StringComparison.Ordinal))
            return [Blocked("Choose one sound file on this computer.", MoveOutcome.NeedsYou)];
        return [];
    }

    private static IEnumerable<StepCheck> Reward(SourceFields f)
    {
        if (string.IsNullOrWhiteSpace(f.Text("ChannelPointRewardName")))
            yield return Empty(f, "ChannelPointRewardID") ? Missing("reward")
                : Blocked("The old reward ID belongs to another app. Recreate it and choose the new reward.", MoveOutcome.NeedsYou);
        if (!f.Flag("ChannelPointRewardUpdateCooldownsAndLimits")) yield break;
        foreach (var field in new[] { "MaxPerStream", "MaxPerUser", "GlobalCooldown" })
        {
            var key = "ChannelPointReward" + field;
            var amount = Words(f, key + "String");
            if (string.IsNullOrWhiteSpace(amount)) amount = Words(f, key);
            if (amount.Length == 0 || HasCode(amount)) continue;
            if (!int.TryParse(amount, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n) || field == "GlobalCooldown" && n > int.MaxValue / 60)
                yield return Blocked("Check the reward limits and cooldown. Use whole numbers.", MoveOutcome.NeedsALook);
        }
    }

    private static IEnumerable<StepCheck> Discord(SourceFields f, bool embed)
    {
        if (Empty(f, "ChannelID")) yield return Missing("channel");
        var files = Files(f);
        var hasEmbed = embed && new[] { "EmbedTitle", "EmbedDescription", "EmbedImageURL" }.Any(n => !Empty(f, n));
        if (Empty(f, "MessageText") && files.Local.Count == 0 && !hasEmbed) yield return Missing("message");
        if (files.LeftOut > 0) yield return Differs("Cuebot sends files from this computer only. Web addresses and file names with text codes are left out.");
        if (files.Local.Count > 1) yield return Differs("Cuebot sends each file in a message of its own.");
        if (embed && new[] { "EmbedThumbnailURL", "EmbedAuthorName", "EmbedAuthorIconURL", "EmbedFooterText", "EmbedFooterIconURL" }.Any(n => !Empty(f, n)) || embed && f.Flag("EmbedIncludeTimestamp"))
            yield return Differs("The small picture, author, footer and time of the embed are left out.");
    }

    /// <summary>The files of a Discord message that are on this computer, and how many others there were.</summary>
    public static (IReadOnlyList<string> Local, int LeftOut) Files(SourceFields f)
    {
        var all = (f.Text("FilePath") ?? "").Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var local = all.Where(p => !p.Contains("://", StringComparison.Ordinal) && !HasCode(p)).ToList();
        return (local, all.Length - local.Count);
    }

    private static IEnumerable<StepCheck> Ifttt(SourceFields f)
    {
        foreach (var check in Filled(f, "EventName", "event")) yield return check;
        if (!Empty(f, "EventValue2") || !Empty(f, "EventValue3"))
            yield return Differs("Cuebot sends these values as JSON. In IFTTT, use the Webhooks trigger that receives JSON.");
    }

    private static IEnumerable<StepCheck> Message(SourceFields f)
    {
        var platform = f.Choice("Platform")?.Number;
        if (platform is not (Twitch or YouTube or Kick or Rumble or AllPlatforms))
            yield return Blocked("Check which chat to use. Cuebot supports this on Twitch, YouTube and Kick.", MoveOutcome.NeedsALook);
        if (platform == AllPlatforms) yield return Differs("The message goes to every chat Cuebot is connected to. Platforms Cuebot does not have are left out.");
        if (platform is AllPlatforms or Rumble && f.Flag("SendAsStreamer"))
            yield return Differs("Cuebot uses the sending account set up for each chat here, not always your own.");
    }

    private static IEnumerable<StepCheck> Lookup(SourceFields f) => f.Choice("Platform")?.Number switch
    {
        Twitch => [],
        Kick or YouTube => [Differs("When nobody is found, Cuebot stops the action here.")],
        AllPlatforms => [Blocked("Cuebot looks people up on one platform. Choose which one.", MoveOutcome.NeedsYou)],
        _ => [Blocked("Check which chat to use. Cuebot supports this on Twitch, YouTube and Kick.", MoveOutcome.NeedsALook)],
    };

    private static IEnumerable<StepCheck> Voicemod(SourceFields f, long? mode)
    {
        if (f.Choice("ActionType") is { IsUncertain: true } unsure)
            return [Blocked($"The backup does not say if this was \"{string.Join("\" or \"", unsure.Meanings.Select(MoveTexts.Words))}\". Choose it again.", MoveOutcome.NeedsYou)];
        return mode == 1 ? Filled(f, "VoiceID", "voice") : [];
    }

    private static IEnumerable<StepCheck> Sammi(SourceFields f, long? mode)
    {
        foreach (var check in Filled(f, mode == 2 ? "GlobalVariableName" : "ButtonID", mode == 2 ? "variable" : "button")) yield return check;
        // Words of a viewer could change what the message to SAMMI says, as nothing marks its quotes.
        var texts = mode == 2 ? [f.Text("GlobalVariableName"), f.Text("GlobalVariableValue")]
            : f.Map("ButtonVariables").SelectMany(v => new[] { v.Key, v.Value.Text }).Append(f.Text("ButtonID"));
        if (texts.Any(HasCode)) yield return Blocked("Cuebot cannot safely put text codes into a message to SAMMI yet.");
    }

    private static IEnumerable<StepCheck> Aitum(SourceFields f, long? mode)
    {
        if (f.Choice("Plugin")?.Number is not (0 or 1)) yield return Missing("Aitum program");
        if (mode is 3 or 22 or 23 && Empty(f, "Value")) yield return Missing(mode == 3 ? "scene" : "output");
        if (HasCode(f.Text("Value"))) yield return Blocked("Cuebot cannot safely put text codes into a message to Aitum yet.");
    }
}
