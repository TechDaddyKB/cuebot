using System.Collections.Frozen;
using Cuebot.Core.Actions;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>
/// The steps after which the other bot simply went on when a program was not connected, or a scene, reward, person or file
/// was not there. Only these get <see cref="SubActionDefinition.AfterMiss"/>; every other step ends its list when it fails.
/// To add one, list it here and mark the errors of its handler with <see cref="StepMisses.AsMiss"/>.
/// </summary>
internal static class CarryOnSteps
{
    private static readonly (string Program, string Steps)[] Lists =
    [
        ("obs", "callVendorRequest getCurrentScene recording replayBuffer screenshot setBrowserUrl setFilterState setImageFile setInputMute setMediaFile setScene setSceneCollection setSourceTransform setSourceVisibility streaming"),
        ("slobs", "getCurrentScene recording replayBuffer setBrowserUrl setFilterState setScene setSceneCollection setSourceMute setSourceVisibility streaming"),
        ("meldstudio", "recordClip recording setEffectState setLayerVisibility setTrackGain setTrackMonitoring setTrackMuted showScene streaming takeScreenshot"),
        ("twitch", "addModerator removeModerator addSuspiciousStatus addVip blockUser clearTags createClip createMarker createPoll createPrediction emoteOnly followerMode getUserInfo removeSuspiciousStatus removeVip runAd sendAnnouncement sendMessage"
            + " sendShoutout setContentLabel setGame setRewardColor setRewardCooldown setRewardEnabled setRewardMaxPerStream setRewardMaxPerUser setRewardPaused setShieldMode setTags setTitle slowMode snoozeAd startRaid"
            + " subscriberMode unblockUser uniqueChat unpinMessage updateRedemption updateReward warn"),
        ("kick", "getUserInfo sendMessage setCategory setRewardColor setRewardCost setRewardDescription setRewardEnabled setRewardPaused setTags setTitle"),
        ("youtube", "addModerator removeModerator getChannelInfo sendMessage setTitleAndDescription"),
        ("chat", "send moderate"),
        ("points", "add remove transfer"),
        ("overlays", "layer showOnce"),
        ("speech", "speak"),
        ("discord", "sendFile sendMessage"),
        ("audio", "playSound"),
        ("subathon", "addTime control"),
        ("goals", "addPoints"),
        ("nowplaying", "mediaControl"),
        ("spotify", "setVolume"),
        ("ifttt", "notificationAdvanced notificationBasic"),
        ("streamlabs", "emptyJar rollCredits spinWheel"),
        ("lumia", "sendCommand setColor"),
        ("polypop", "triggerAlert"),
        ("mtion", "sendTrigger"),
        ("tits", "activateTrigger throwItem"),
        ("vtubestudio", "loadModel moveModel triggerHotkey"),
        ("voicemod", "selectVoice setMute setVoiceChanger"),
        ("veadotube", "changeState setSwitch"),
        ("rahituber", "state"),
    ];

    /// <summary>The types that go on, for example <c>obs.setScene</c>.</summary>
    public static FrozenSet<string> Types { get; } = Lists.SelectMany(l => l.Steps.Split(' ').Select(s => $"{l.Program}.{s}")).ToFrozenSet(StringComparer.Ordinal);

    /// <summary>One step of the source often becomes several files, and the next file does not need the one before it.</summary>
    private const string OnItsOwn = "discord.sendFile";

    /// <summary>
    /// Marks the Cuebot steps one step of the source became, and those inside them. Steps after a marked one need it, so they
    /// are skipped with it. Steps that were marked before belong to another step of the source and stay as they are.
    /// </summary>
    public static void Mark(IReadOnlyList<SubActionDefinition> steps)
    {
        for (var i = 0; i < steps.Count; i++)
        {
            var step = steps[i];
            if (step.AfterMiss is null && Types.Contains(step.Type))
                step.AfterMiss = i == steps.Count - 1 || step.Type == OnItsOwn ? AfterMiss.NextStep : AfterMiss.EndList;
            foreach (var branch in step.Branches.Values) Mark(branch);
        }
    }
}
