namespace Cuebot.Core.Actions.Preview;

/// <summary>What a step that is not previewed leaves behind, so the steps after it can still be previewed.</summary>
/// <param name="VariableSettings">Settings that name the variable it sets ("destination|name": the first one filled in).</param>
/// <param name="GlobalSetting">The setting that names the global variable it changes.</param>
/// <param name="AllGlobals">It can change any global variable.</param>
internal readonly record struct UnpreviewedStep(string[] VariableSettings, string? GlobalSetting = null, bool AllGlobals = false);

/// <summary>
/// The steps known to leave the variables alone, or to set only what their settings name. <c>PreviewArchitectureTests</c>
/// checks each one of <see cref="Inert"/> against its code: it never touches the run's variables, never stops it and takes
/// no branch. What other actions do at the same time (one such a step sets off, for example) is not followed. Any other step (scripts, integrations, steps of unknown types) could set anything.
/// </summary>
public static class UnpreviewedSteps
{
    /// <summary>Steps that only act outside the run.</summary>
    public static IReadOnlyCollection<string> Inert => InertTypes;

    private static readonly HashSet<string> InertTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "animaze.idle", "animaze.loadAvatar", "animaze.loadScene", "animaze.pose", "animaze.quickscene", "animaze.specialAction",
        "animaze.virtualCamera",
        "automod.permit", "automod.setMode",
        "commands.resetCounters",
        "core.log", "core.setActionGroupState", "core.setActionQueueBlocking", "core.setActionQueuePause", "core.setActionState",
        "core.setTriggerState", "core.setWatcherState", "core.writeFile",
        "credits.addCustom", "credits.reset",
        "decks.itemSetBackground", "decks.itemSetIcon", "decks.itemSetState", "decks.itemSetTitle", "decks.itemSetValue", "decks.notify",
        "desktop.setClipboard",
        "discord.addRole", "discord.removeRole", "discord.replyToSlashCommand", "discord.sendDirectMessage", "discord.setStatus",
        "elgato.controlCenter.identify",
        "goals.multiplier", "goals.reset", "goals.setPoints",
        "goxlr.loadEffectPreset", "goxlr.loadMicProfile", "goxlr.loadProfile", "goxlr.setAnimationMode", "goxlr.setButtonColours",
        "goxlr.setFaderChannel", "goxlr.setFaderColours", "goxlr.setFaderMuteFunction", "goxlr.setGlobalColour", "goxlr.setSamplerBank",
        "goxlr.setScribbleText",
        "ifttt.notificationAdvanced", "ifttt.notificationBasic",
        "lumia.chatbotMessage", "lumia.sendAlert", "lumia.sendCommand", "lumia.setColor", "lumia.setLumiaState", "lumia.setStreamMode",
        "lumia.setToDefault", "lumia.setVariable", "lumia.tts",
        "meldstudio.mediaControl", "meldstudio.recordClip", "meldstudio.replay", "meldstudio.sendCommand", "meldstudio.setBrowserLayerUrl",
        "meldstudio.setLayerSource", "meldstudio.setProperty", "meldstudio.setTrackGain", "meldstudio.showStagedScene", "meldstudio.stageScene",
        "meldstudio.toggleVirtualCamera", "meldstudio.widgetEvent",
        "midi.controlChange", "midi.genericEvent", "midi.noteOn", "midi.sysexEvent",
        "nizima.changeModel", "nizima.clearExpressions", "nizima.hotkey", "nizima.stopMotion",
        "obs.createFilter", "obs.createProfile", "obs.createSceneCollection", "obs.mediaControl", "obs.mediaSeek", "obs.openProjector",
        "obs.openSourceDialog", "obs.output", "obs.recording", "obs.removeProfile", "obs.sendCaption", "obs.sendCustomEvent", "obs.setAudioBalance",
        "obs.setAudioMonitor", "obs.setAudioSyncOffset", "obs.setAudioTrack", "obs.setDeinterlace", "obs.setInputSettings", "obs.setOutputSettings",
        "obs.setPersistentData", "obs.setProfile", "obs.setProfileParameter", "obs.setRecordDirectory", "obs.setSceneCollection",
        "obs.setSceneTransitionOverride", "obs.setStreamService", "obs.setTBar", "obs.setTransition", "obs.setTransitionDuration",
        "obs.setTransitionSettings", "obs.setVideoSettings", "obs.splitRecording", "obs.streaming", "obs.studioMode", "obs.studioTransition",
        "obs.triggerHotkey", "obs.triggerHotkeyKeys", "obs.virtualCam",
        "obsbot.moveGimbal", "obsbot.recording", "obsbot.resetGimbal", "obsbot.selectDevice", "obsbot.sendOsc", "obsbot.setAiMode",
        "obsbot.setAutoFraming", "obsbot.setAxisLock", "obsbot.setGimbalPosition", "obsbot.setImage", "obsbot.setMirror", "obsbot.setTrackingMode",
        "obsbot.setTrackingSpeed", "obsbot.setView", "obsbot.setVirtualBackground", "obsbot.setZoom", "obsbot.snapshot", "obsbot.standardMode",
        "obsbot.triggerPreset", "obsbot.zoomLimit",
        "overlays.showAlert",
        "pngtuberRemix.bounce", "pngtuberRemix.loadModel", "pngtuberRemix.move", "pngtuberRemix.shake",
        "points.setGroupMultiplier",
        "rahituber.state",
        "slobs.flipSource", "slobs.hideGroupSources", "slobs.hideSceneSources", "slobs.hideSourceFilters", "slobs.notify", "slobs.recording",
        "slobs.replayBuffer", "slobs.rotateSource", "slobs.setBrowserUrl", "slobs.setFilterState", "slobs.setScene", "slobs.setSceneCollection",
        "slobs.setSceneFilterState", "slobs.setSourceMute", "slobs.setSourceVisibility", "slobs.setText", "slobs.streaming", "slobs.studioMode",
        "speech.clearQueue", "speech.pause", "speech.setAlias", "speech.setEnabled", "speech.setEvents", "speech.setUserVoice", "speech.skip",
        "spending.add", "spending.newStream",
        "spotify.previous", "spotify.setVolume", "spotify.skip",
        "streamTotals.reset", "streamTotals.resetMode", "streamTotals.set", "streamTotals.setGoal", "streamTotals.setLatest",
        "streamTotals.setTopDonation",
        "streamlabs.addPointsToAll", "streamlabs.alertQueue", "streamlabs.createAlert", "streamlabs.emptyJar", "streamlabs.mediaShare",
        "streamlabs.resetPoints", "streamlabs.rollCredits", "streamlabs.spinWheel",
        "subathon.control", "subathon.multiplier", "subathon.setTime",
        "timers.setState", "timers.setGroupState",
        "tits.activateTrigger", "tits.activateTriggerByName",
        "twitch.addTag", "twitch.cancelRaid", "twitch.cancelScheduleSegment", "twitch.clearTags", "twitch.deleteMessage",
        "twitch.deleteScheduleSegment", "twitch.emoteOnly", "twitch.endGuestStarSession", "twitch.endPoll", "twitch.followerMode",
        "twitch.pinMessage", "twitch.removeTag", "twitch.resolveAutomod", "twitch.setContentLabel", "twitch.setShieldMode", "twitch.setTags",
        "twitch.setVacation", "twitch.slowMode", "twitch.subscriberMode", "twitch.uniqueChat", "twitch.unpinMessage",
        "twitch.updateGuestStarSettings", "twitch.updateGuestStarSlot", "twitch.updateGuestStarSlotSettings", "twitch.updatePinnedDuration",
        "twitch.updateRedemption", "twitch.updateStreamInfo",
        "veadotube.resetNode",
        "vmc.clearExpressions",
        "vnyan.sendWebSocket", "vnyan.setAvatarParameter", "vnyan.setParameter",
        "voiceControl.listenForRequest", "voiceControl.setInput",
        "voicemod.selectRandomVoice", "voicemod.setCensorBeep", "voicemod.stopAllSounds",
        "vrchat.typing",
        "vtubestudio.createParameter", "vtubestudio.deleteParameter", "vtubestudio.injectParameters", "vtubestudio.moveItem", "vtubestudio.moveModel",
        "vtubestudio.physics", "vtubestudio.rainbowTint", "vtubestudio.removeAllExpressions", "vtubestudio.resetColorTint",
        "vtubestudio.setParameter", "vtubestudio.sortItem",
        "warudo.message", "warudo.trigger", "warudo.webSocketMessage",
        "websocket.clientSend", "websocket.clientState", "websocket.serverState",
        "youtube.addModerator", "youtube.deleteMessage", "youtube.endPoll", "youtube.removeModerator", "youtube.setCategory",
        "youtube.setDescription", "youtube.setPrivacy", "youtube.setTitle", "youtube.setTitleAndDescription", "youtube.unbanUser",
    };

    private static readonly Dictionary<string, UnpreviewedStep> Writers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["core.setGlobal"] = new(["storeIn"], "name"),
        ["core.deleteGlobal"] = new([], "name"),
        ["core.clearTemporaryGlobals"] = new([], AllGlobals: true),
        ["core.getUserVariable"] = new(["destination|name"]),
        ["core.setUserVariable"] = new(["storeIn"]),
        ["core.deleteUserVariable"] = new([]),
        ["core.clearTemporaryUserVariables"] = new([]),
    };

    internal static UnpreviewedStep? Find(string typeId) =>
        Writers.TryGetValue(typeId, out var writer) ? writer : InertTypes.Contains(typeId) ? new UnpreviewedStep([]) : null;
}
