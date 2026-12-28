using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>One step of the source and what it becomes.</summary>
/// <param name="Expected">The Cuebot steps as <see cref="ServiceStepTable.Show"/> writes them; "note" for one that never runs.</param>
/// <param name="Told">The words of each difference the streamer is told, or parts of them.</param>
public sealed record ServiceStepRow(string Name, string Kind, int Type, string Fields, string Expected, params string[] Told)
{
    public JsonObject Step()
    {
        var step = SourceFixture.Step(Kind + "ActionModel", Type, JsonNode.Parse("{" + Fields.Replace('\'', '"') + "}")!.AsObject());
        step["Name"] = Kind;
        return step;
    }
}

/// <summary>Every step for a streaming program, a platform, a service or the overlay that Cuebot can do.</summary>
public static class ServiceStepTable
{
    private const string Note = "note";
    private const string Default = "no global default", RewardAgain = "Check your Twitch rewards", KickAgain = "Check your Kick rewards";
    private const string OtherPlayer = "controls another player", NoAnswer = "does not automatically tell chat", KickNoAnswer = "does not post the error in chat";
    private const string BottomCopy = "bottom copy", Test = "Test it first", Json = "sent through a local web request", Failure = "can stop the rest of the steps";

    private static ServiceStepRow Obs(int mode, string fields, string expected, params string[] told) => new($"OBS {mode}", "StreamingSoftware", 18, $"'StreamingSoftwareType':1,'ActionType':{mode},{fields}", expected, told);
    private static ServiceStepRow Desktop(int mode, string fields, string expected, params string[] told) => new($"Streamlabs Desktop {mode}", "StreamingSoftware", 18, $"'StreamingSoftwareType':3,'ActionType':{mode},{fields}", expected, told);
    private static ServiceStepRow MeldScene(int mode, string fields, string expected, params string[] told) => new($"Meld as streaming program {mode}", "StreamingSoftware", 18, $"'StreamingSoftwareType':4,'ActionType':{mode},{fields}", expected, told);
    private static ServiceStepRow Row(string kind, int type, int mode, string fields, string expected, params string[] told) => new($"{kind} {mode}", kind, type, $"'ActionType':{mode}{(fields.Length > 0 ? "," : "")}{fields}", expected, told);
    private static ServiceStepRow Twitch(int mode, string fields, string expected, params string[] told) => Row("Twitch", 25, mode, fields, expected, told);
    private static ServiceStepRow Meld(int mode, string fields, string expected) => Row("MeldStudio", 43, mode, fields, expected);
    private static ServiceStepRow Aitum(int mode, string fields, string expected, params string[] told) => Row("Aitum", 53, mode, fields, expected, [Test, .. told]);
    private static string Vendor(string request, string data = "{}", string vendor = "aitum-vertical-canvas") => $"obs.callVendorRequest(vendor={vendor}, requestType={request}, requestData={data})";
    private static string Web(string body) => "core.httpRequest(method=POST, url=http://localhost:9450/api, body=" + body + ", contentType=application/json)";

    public static IReadOnlyList<ServiceStepRow> Rows { get; } =
    [
        // Streaming programs
        Obs(0, "'ItemName':'Game'", "obs.setScene(scene=Game)"),
        Obs(1, "'ItemName':'Cam','ParentName':'Game','Visible':true", "obs.setSourceVisibility(scene=Game, source=Cam, state=Visible)", BottomCopy),
        Obs(1, "'ItemName':'Cam','Visible':false", "obs.getCurrentScene() + obs.setSourceVisibility(scene=%obsScene%, source=Cam, state=Hidden)", BottomCopy) with { Name = "OBS 1 on the scene of now" },
        Obs(2, "'ItemName':'Words','ParentName':'Game','Visible':true,'SourceText':'Hi','SourceTextFilePath':'Z:\\\\words.txt'",
            "obs.getCurrentScene() + core.writeFile(path=Z:\\words.txt, content=Hi, mode=Overwrite, newLine=false) + obs.setSourceVisibility(scene=Game, source=Words, state=Visible)"),
        Obs(3, "'ItemName':'Web','ParentName':'Game','Visible':true,'SourceURL':'https://example.org'",
            "obs.setBrowserUrl(input=Web, url=https://example.org) + obs.setSourceVisibility(scene=Game, source=Web, state=Visible)"),
        Obs(4, "'ItemName':'Cam','ParentName':'Game','Visible':true,'SourceDimensions':{'X':10,'Y':-20,'Rotation':90,'XScale':0.5,'YScale':1.5}",
            "obs.setSourceTransform(scene=Game, source=Cam, positionX=10, positionY=-20, scaleX=0.5, scaleY=1.5, rotation=90) + obs.setSourceVisibility(scene=Game, source=Cam, state=Visible)"),
        Obs(4, "'ItemName':'Cam','ParentName':'Game','Visible':false,'SourceDimensions':{'X':-33,'Y':44,'Rotation':-15,'XScale':2,'YScale':0.25}",
            "obs.setSourceTransform(scene=Game, source=Cam, positionX=-33, positionY=44, scaleX=2, scaleY=0.25, rotation=-15) + obs.setSourceVisibility(scene=Game, source=Cam, state=Hidden)") with { Name = "Another place of a source" },
        Obs(1, "'ItemName':'Cam','Visible':'no'", Note) with { Name = "Invalid visibility" },
        Obs(4, "'ItemName':'Cam','SourceDimensions':{'X':false}", Note) with { Name = "Invalid dimensions" },
        Obs(0, "'ItemName':42", Note, "No scene") with { Name = "Numeric scene name" },
        Obs(8, "'ItemName':'Blur','ParentName':['Cam'],'Visible':true", Note, "No source") with { Name = "List for a filter source" },
        Obs(1, "'ItemName':'Cam','ParentName':42,'Visible':true", Note) with { Name = "Invalid parent is not the live scene" },
        Obs(5, "'Visible':false", "obs.streaming(mode=Toggle)"),
        Obs(6, "'Visible':false", "obs.replayBuffer(mode=Save)"),
        Obs(7, "'ItemName':'Show'", "obs.setSceneCollection(sceneCollection=Show)"),
        Obs(8, "'ItemName':'Blur','ParentName':'Cam','Visible':false", "obs.setFilterState(source=Cam, filter=Blur, state=Disable)"),
        Obs(9, "'Visible':false", "obs.recording(mode=Toggle)"),
        Obs(10, "'ItemName':'Logo','ParentName':'Game','Visible':true,'SourceURL':'Z:\\\\a.png'",
            "obs.setImageFile(input=Logo, file=Z:\\a.png) + obs.setSourceVisibility(scene=Game, source=Logo, state=Visible)"),
        Obs(11, "'ItemName':'Clip','ParentName':'Game','Visible':true,'SourceURL':'Z:\\\\a.mp4'",
            "obs.setMediaFile(input=Clip, file=Z:\\a.mp4) + obs.setSourceVisibility(scene=Game, source=Clip, state=Visible)"),
        Obs(12, "'ItemName':'Cam','ImageFilePath':'Z:\\\\shot','ImageFormat':'png','ImageWidth':640,'ImageHeight':360", "obs.screenshot(source=Cam, file=Z:\\shot.png, width=640, height=360)", "Choose a file on the OBS computer"),
        Obs(12, "'ItemName':'Cam','ImageFilePath':'Z:\\\\shot','ImageFormat':'jpg','ImageWidth':200,'ImageHeight':320", "obs.screenshot(source=Cam, file=Z:\\shot.jpg, width=200, height=320)", "Choose a file on the OBS computer") with { Name = "A tall picture" },
        Obs(13, "'ItemName':'Cam','ParentName':'Game'", "obs.setSourceVisibility(scene=Game, source=Cam, state=Toggle)", BottomCopy),
        Obs(14, "'ItemName':'Mic'", "obs.setInputMute(input=Mic, state=Mute)"),
        Obs(15, "'ItemName':'Mic'", "obs.setInputMute(input=Mic, state=Unmute)"),
        Obs(16, "'ItemName':'Mic'", "obs.setInputMute(input=Mic, state=Toggle)"),
        Obs(0, "'Visible':true", Note, "No scene is filled in") with { Name = "OBS 0 without a scene" },
        new("The default program", "StreamingSoftware", 18, "'StreamingSoftwareType':0,'ActionType':0,'ItemName':'Game'", "obs.setScene(scene=Game)", Default),

        Desktop(0, "'ItemName':'Game'", "slobs.setScene(scene=Game)"),
        Desktop(1, "'ItemName':'Cam','Visible':true", "slobs.getCurrentScene() + slobs.setSourceVisibility(scene=%slobsScene%, source=Cam, state=Visible)"),
        Desktop(2, "'ItemName':'Words','ParentName':'Game','Visible':true,'SourceText':'Hi','SourceTextFilePath':'Z:\\\\words.txt'",
            "slobs.getCurrentScene() + core.writeFile(path=Z:\\words.txt, content=Hi, mode=Overwrite, newLine=false) + slobs.setSourceVisibility(scene=Game, source=Words, state=Visible)"),
        Desktop(3, "'ItemName':'Web','ParentName':'Game','Visible':true,'SourceURL':'https://example.org'",
            "slobs.setBrowserUrl(source=Web, url=https://example.org) + slobs.setSourceVisibility(scene=Game, source=Web, state=Visible)"),
        Desktop(4, "'ItemName':'Cam','ParentName':'Game'", Note, "cannot do this in Streamlabs Desktop"),
        Desktop(5, "'Visible':false", "slobs.streaming(mode=Toggle)"),
        Desktop(6, "'Visible':false", "slobs.replayBuffer(mode=Save)"),
        Desktop(7, "'ItemName':'Show'", "slobs.setSceneCollection(collection=Show)"),
        Desktop(8, "'ItemName':'Blur','ParentName':'Cam','Visible':true", "slobs.setFilterState(source=Cam, filter=Blur, state=Enable)"),
        Desktop(9, "'Visible':false", "slobs.recording(mode=Toggle)"),
        Desktop(10, "'ItemName':'Logo'", Note, "cannot do this in Streamlabs Desktop"),
        Desktop(11, "'ItemName':'Clip'", Note, "cannot do this in Streamlabs Desktop"),
        Desktop(12, "'ItemName':'Cam'", Note, "cannot do this in Streamlabs Desktop"),
        Desktop(13, "'ItemName':'Cam','ParentName':'Game'", "slobs.setSourceVisibility(scene=Game, source=Cam, state=Toggle)"),
        Desktop(14, "'ItemName':'Mic'", "slobs.setSourceMute(source=Mic, state=Mute)"),
        Desktop(15, "'ItemName':'Mic'", "slobs.setSourceMute(source=Mic, state=Unmute)"),
        Desktop(16, "'ItemName':'Mic'", "slobs.setSourceMute(source=Mic, state=Toggle)"),

        MeldScene(0, "'ItemName':'Game'", "meldstudio.showScene(scene=Game)"),
        MeldScene(1, "'ItemName':'Cam','Visible':true", "meldstudio.setLayerVisibility(scene=, layer=Cam, state=Visible)"),
        MeldScene(5, "'Visible':false", "meldstudio.streaming(state=Toggle)"),
        MeldScene(6, "'Visible':false", "meldstudio.recordClip()"),
        MeldScene(9, "'Visible':false", "meldstudio.recording(state=Toggle)"),
        MeldScene(13, "'ItemName':'Cam','ParentName':'Game'", "meldstudio.setLayerVisibility(scene=Game, layer=Cam, state=Toggle)"),
        MeldScene(8, "'ItemName':'Blur','ParentName':'Cam'", Note, "could not do this in Meld Studio either"),

        // Twitch
        Twitch(2, "'Username':42", Note) with { Name = "Malformed VIP target" },
        Twitch(33, "'Username':'$username'", "core.switch(input=%platform%, cases=Twitch)", "only runs for a Twitch viewer") with { Name = "Twitch viewer name from another chat" },
        Twitch(1, "'Username':'bob'", "twitch.startRaid(user=bob)"),
        Twitch(2, "'Username':'bob'", "twitch.addVip(user=bob)"),
        Twitch(2, "'Username':'bob','VIPUserAutomaticRemovalDurationSpan':{'Amount':3,'Type':3}", "twitch.addVip(user=bob)", "does not take the VIP status away") with { Name = "Twitch 2 for some days" },
        Twitch(3, "'Username':''", "core.switch(input=%platform%, cases=Twitch)", "only runs for a Twitch viewer"),
        Twitch(4, "'AdLength':60", "twitch.runAd(length=60)", NoAnswer),
        Twitch(4, "'AdLength':90", "twitch.runAd(length=90)", NoAnswer) with { Name = "A longer ad" },
        Twitch(4, "", "twitch.runAd(length=60)", NoAnswer) with { Name = "Default ad length" },
        Twitch(4, "'AdLength':4294967326", Note, "length of the ad") with { Name = "Invalid ad length" },
        Twitch(20, "'CustomTags':[]", "twitch.clearTags()") with { Name = "Remove all tags" },
        Twitch(23, "'ContentClassificationLabelIDs':false", Note) with { Name = "Malformed labels" },
        Twitch(25, "'ChatSettingsNonModeratorChatDuration':2", Note) with { Name = "Only chat delay" },
        Twitch(8, "'PollTitle':'Next?','PollDurationSeconds':0,'PollChoices':['A','B']", Note) with { Name = "Invalid poll length" },
        Twitch(9, "'PredictionTitle':'Win?','PredictionDurationSeconds':2000,'PredictionOutcomes':['A','B']", Note) with { Name = "Invalid prediction length" },
        Twitch(4, "'AdLength':'bad'", Note) with { Name = "Unreadable ad length" },
        Twitch(5, "'ClipTitle':'Wow','ShowInfoInChat':true", "twitch.createClip(title=Wow) + twitch.sendMessage(message=New clip: %clipUrl%)", "with its own words"),
        Twitch(6, "'StreamMarkerDescription':'Here'", "twitch.createMarker(description=Here)", NoAnswer),
        Twitch(7, "'ChannelPointRewardID':'obsolete'", Note, "choose the new reward") with { Name = "Old Twitch reward ID" },
        Twitch(7, "'ChannelPointRewardName':'Stretch','ChannelPointRewardUpdateCooldownsAndLimits':true,'ChannelPointRewardGlobalCooldownString':'9999999999'", Note) with { Name = "Impossible reward cooldown" },
        Twitch(7, "'ChannelPointRewardID':'r1','ChannelPointRewardName':'Hydrate','ChannelPointRewardDescription':'Drink','ChannelPointRewardState':true,'ChannelPointRewardPaused':false,'ChannelPointRewardBackgroundColor':'#112233','ChannelPointRewardCostString':'250','ChannelPointRewardUpdateCooldownsAndLimits':true,'ChannelPointRewardMaxPerStreamString':'5','ChannelPointRewardMaxPerUserString':'2','ChannelPointRewardGlobalCooldownString':'3'",
            "twitch.setRewardEnabled(reward=Hydrate, enabled=true) + twitch.setRewardPaused(reward=Hydrate, paused=false) + twitch.updateReward(reward=Hydrate, prompt=Drink, cost=250) + twitch.setRewardColor(reward=Hydrate, color=#112233)" +
            " + twitch.setRewardMaxPerStream(reward=Hydrate, max=5) + twitch.setRewardMaxPerUser(reward=Hydrate, max=2) + twitch.setRewardCooldown(reward=Hydrate, seconds=180)", RewardAgain),
        Twitch(7, "'ChannelPointRewardName':'Stretch','ChannelPointRewardState':false,'ChannelPointRewardPaused':true,'ChannelPointRewardCostString':'75','ChannelPointRewardUpdateCooldownsAndLimits':true,'ChannelPointRewardMaxPerStreamString':'9','ChannelPointRewardMaxPerUserString':'4','ChannelPointRewardGlobalCooldownString':'10'",
            "twitch.setRewardEnabled(reward=Stretch, enabled=false) + twitch.setRewardPaused(reward=Stretch, paused=true) + twitch.updateReward(reward=Stretch, cost=75)" +
            " + twitch.setRewardMaxPerStream(reward=Stretch, max=9) + twitch.setRewardMaxPerUser(reward=Stretch, max=4) + twitch.setRewardCooldown(reward=Stretch, seconds=600)", RewardAgain) with { Name = "Another reward" },
        Twitch(8, "'PollTitle':'Next?','PollDurationSeconds':90,'PollChannelPointsCost':10,'PollBitsCost':0,'PollChoices':['A','B']", "twitch.createPoll(title=Next?, choices=A/B, duration=90, pointsPerVote=10)"),
        Twitch(8, "'PollTitle':'Next?','PollDurationSeconds':45,'PollChannelPointsCost':200,'PollBitsCost':0,'PollChoices':['A','B']", "twitch.createPoll(title=Next?, choices=A/B, duration=45, pointsPerVote=200)") with { Name = "A shorter poll" },
        Twitch(9, "'PredictionTitle':'Win?','PredictionDurationSeconds':60,'PredictionOutcomes':['Yes','No']", "twitch.createPrediction(title=Win?, outcomes=Yes/No, window=60)"),
        Twitch(9, "'PredictionTitle':'Win?','PredictionDurationSeconds':300,'PredictionOutcomes':['Yes','No']", "twitch.createPrediction(title=Win?, outcomes=Yes/No, window=300)") with { Name = "A longer prediction" },
        Twitch(10, "", "twitch.emoteOnly(enabled=true)"),
        Twitch(11, "", "twitch.emoteOnly(enabled=false)"),
        Twitch(12, "'TimeLength':'10'", "twitch.followerMode(enabled=true, minutes=10)"),
        Twitch(12, "'TimeLength':'45'", "twitch.followerMode(enabled=true, minutes=45)") with { Name = "Followers of 45 minutes" },
        Twitch(13, "", "twitch.followerMode(enabled=false)"),
        Twitch(14, "'TimeLength':'30'", "twitch.slowMode(enabled=true, seconds=30)"),
        Twitch(14, "'TimeLength':'5'", "twitch.slowMode(enabled=true, seconds=5)") with { Name = "Slow by 5 seconds" },
        Twitch(15, "", "twitch.slowMode(enabled=false)"),
        Twitch(16, "", "twitch.subscriberMode(enabled=true)"),
        Twitch(17, "", "twitch.subscriberMode(enabled=false)"),
        Twitch(18, "'Text':'New title'", "twitch.setTitle(title=New title)"),
        Twitch(19, "'Text':'Chess'", "twitch.setGame(game=Chess)"),
        Twitch(20, "'CustomTags':['cozy','english']", "twitch.setTags(tags=cozy, english)"),
        Twitch(21, "'Message':'Hi','Color':2", "twitch.sendAnnouncement(message=Hi, color=green)"),
        Twitch(21, "'Message':'Hi','SendAnnouncementAsStreamer':false", "twitch.sendAnnouncement(message=Hi, color=primary)", "as the streamer") with { Name = "Announce as bot" },
        Twitch(22, "'Username':'bob'", "twitch.sendShoutout(user=bob)"),
        Twitch(23, "'ContentClassificationLabelIDs':['Gambling']", "twitch.setContentLabel(label=DrugsIntoxication, enabled=false) + twitch.setContentLabel(label=SexualThemes, enabled=false)" +
            " + twitch.setContentLabel(label=ViolentGraphic, enabled=false) + twitch.setContentLabel(label=Gambling, enabled=true) + twitch.setContentLabel(label=ProfanityVulgarity, enabled=false)"),
        Twitch(24, "", "twitch.snoozeAd()"),
        Twitch(25, "'ChatSettingsSlowModeDuration':15,'ChatSettingsFollowerModeDuration':0,'ChatSettingsSubscriberMode':null,'ChatSettingsEmoteMode':true,'ChatSettingsUniqueChatMode':false,'ChatSettingsNonModeratorChatDuration':2",
            "twitch.slowMode(enabled=true, seconds=15) + twitch.followerMode(enabled=false) + twitch.emoteOnly(enabled=true) + twitch.uniqueChat(enabled=false)", "chat delay"),
        Twitch(25, "'ChatSettingsSlowModeDuration':40,'ChatSettingsFollowerModeDuration':25,'ChatSettingsSubscriberMode':true,'ChatSettingsEmoteMode':false,'ChatSettingsUniqueChatMode':true",
            "twitch.slowMode(enabled=true, seconds=40) + twitch.followerMode(enabled=true, minutes=25) + twitch.subscriberMode(enabled=true) + twitch.emoteOnly(enabled=false) + twitch.uniqueChat(enabled=true)") with { Name = "Other chat settings" },
        Twitch(26, "'Username':'bob','WarnReason':'Be nice'", "twitch.warn(user=bob, reason=Be nice)"),
        Twitch(27, "", "twitch.setShieldMode(enabled=true)"),
        Twitch(28, "", "twitch.setShieldMode(enabled=false)"),
        Twitch(29, "'PinMessageText':'Read the rules'", "twitch.sendPinnedMessage(message=Read the rules)"),
        Twitch(29, "'PinMessageText':' '", Note, "No message is filled in") with { Name = "Twitch 29 without words" },
        Twitch(30, "", "twitch.unpinMessage()"),
        Twitch(31, "'Username':'bob','SuspiciousUserStatus':1", "twitch.addSuspiciousStatus(user=bob, status=Restricted)"),
        Twitch(32, "'Username':'bob'", "twitch.removeSuspiciousStatus(user=bob)"),
        Twitch(33, "'Username':'bob','BlockUserReason':1", "twitch.blockUser(user=bob)", "reason for the block"),
        Twitch(34, "'Username':'bob'", "twitch.unblockUser(user=bob)"),
        Twitch(35, "'RedemptionStatus':1", "core.switch(input=%platform%, cases=Twitch)", RewardAgain),

        // The other platforms
        Row("YouTube", 29, 0, "'Title':'T','Description':'D'", "youtube.setTitleAndDescription(title=T, description=D)"),
        Row("Kick", 44, 0, "'Text':'T'", "kick.setTitle(title=T)", KickNoAnswer),
        Row("Kick", 44, 1, "'Text':'Chess'", "kick.setCategory(category=Chess)", KickNoAnswer),
        Row("Kick", 44, 2, "'CustomTags':['cozy','english']", "kick.setTags(tags=cozy, english)", KickNoAnswer),
        Row("Kick", 44, 2, "'CustomTags':[]", "kick.setTags(tags=)", KickNoAnswer) with { Name = "Remove Kick tags" },
        Row("Kick", 44, 3, "'ChannelPointRewardID':'old'", Note, "choose the new reward") with { Name = "Old Kick reward ID" },
        Row("Kick", 44, 3, "'ChannelPointRewardID':'r1','ChannelPointRewardName':'Hydrate','ChannelPointRewardDescription':'Drink','ChannelPointRewardState':true,'ChannelPointRewardPaused':true,'ChannelPointRewardBackgroundColor':'#112233','ChannelPointRewardCostString':'250'",
            "kick.setRewardEnabled(reward=Hydrate, enabled=true) + kick.setRewardPaused(reward=Hydrate, paused=true) + kick.setRewardDescription(reward=Hydrate, description=Drink) + kick.setRewardCost(reward=Hydrate, cost=250) + kick.setRewardColor(reward=Hydrate, color=#112233)", KickAgain),
        new("A message to YouTube", "PlatformMessage", 47, "'ChatText':'Hi','Platform':3", "chat.send(platform=YouTube, message=Hi)"),
        new("An own message on Twitch", "PlatformMessage", 47, "'ChatText':'Hi','Platform':2,'SendAsStreamer':true", "twitch.sendMessage(message=Hi, sendAs=Broadcaster)"),
        new("An own message on YouTube", "PlatformMessage", 47, "'ChatText':'Hi','Platform':3,'SendAsStreamer':true", "youtube.sendMessage(message=Hi, useBot=false)"),
        new("An own message on Kick", "PlatformMessage", 47, "'ChatText':'Hi','Platform':7,'SendAsStreamer':true", "kick.sendMessage(message=Hi, useBot=false)"),
        new("A message to all", "PlatformMessage", 47, "'ChatText':'Hi','Platform':99999", "chat.send(platform=All, message=Hi)", "every chat Cuebot is connected to"),
        new("A message to a platform Cuebot does not have", "PlatformMessage", 47, "'ChatText':'Hi','Platform':8", Note, "Check which chat to use"),

        // Services
        Row("Discord", 14, 0, "'ChannelID':12,'MessageText':'Hi'", Note, "No channel") with { Name = "Numeric Discord channel" },
        Row("Discord", 14, 0, "'ChannelID':'12','MessageText':'Hi'", "discord.sendMessage(channel=12, text=Hi)"),
        Row("Discord", 14, 0, "'ChannelID':'12','MessageText':'Hi','FilePath':'Z:\\\\a.png|Z:\\\\b.png|https://example.org/c.png'",
            "discord.sendFile(channel=12, path=Z:\\a.png, text=Hi) + discord.sendFile(channel=12, path=Z:\\b.png)", "from this computer only", "message of its own") with { Name = "Discord 0 with files" },
        Row("Discord", 14, 3, "'ChannelID':'12','EmbedTitle':'T','EmbedDescription':'D','EmbedURL':'https://example.org','EmbedColor':'#112233','EmbedImageURL':'https://example.org/a.png','EmbedAuthorName':'Me'",
            "discord.sendMessage(channel=12, embedTitle=T, embedDescription=D, embedUrl=https://example.org, embedColor=#112233, embedImage=https://example.org/a.png)", "author, footer and time"),
        new("IFTTT with one value", "IFTTT", 24, "'EventName':'lamp','EventValue1':'on'", "ifttt.notificationBasic(eventName=lamp, text=on)"),
        new("IFTTT with three values", "IFTTT", 24, "'EventName':'lamp','EventValue1':'on','EventValue2':'','EventValue3':'red'", "ifttt.notificationAdvanced(eventName=lamp, arguments=Value1=on/Value2=/Value3=red)", "receives JSON"),
        Row("Streamlabs", 19, 0, "", "streamlabs.spinWheel()"),
        Row("Streamlabs", 19, 1, "", "streamlabs.emptyJar()"),
        Row("Streamlabs", 19, 2, "", "streamlabs.rollCredits()"),
        Row("MusicPlayer", 35, 0, "", "nowplaying.mediaControl(command=PlayPause)", OtherPlayer),
        Row("MusicPlayer", 35, 1, "", "nowplaying.mediaControl(command=Play)", OtherPlayer),
        Row("MusicPlayer", 35, 2, "'SearchText':'a song'", "spotify.addToQueue(song=a song)", "only plays queued tracks"),
        Row("MusicPlayer", 35, 3, "", "nowplaying.mediaControl(command=Pause)", OtherPlayer),
        Row("MusicPlayer", 35, 5, "", "nowplaying.mediaControl(command=Next)", OtherPlayer),
        Row("MusicPlayer", 35, 6, "", "nowplaying.mediaControl(command=Previous)", OtherPlayer),
        Row("MusicPlayer", 35, 7, "'Volume':40", "spotify.setVolume(volume=40)", "lacks local files"),
        Row("MusicPlayer", 35, 7, "'Volume':75", "spotify.setVolume(volume=75)", "lacks local files") with { Name = "Louder music" },
        Row("SAMMI", 32, 0, "'ButtonID':'b1','ButtonVariables':{'who':'a \\\"b\\\"'}",
            Web("""{"request":"setVariable","name":"who","value":"a \"b\"","buttonID":"b1"}""") + " + " + Web("""{"request":"triggerButton","buttonID":"b1"}"""), Json),
        Row("SAMMI", 32, 1, "'ButtonID':'b1'", Web("""{"request":"releaseButton","buttonID":"b1"}"""), Json),
        Row("SAMMI", 32, 2, "'GlobalVariableName':'mood','GlobalVariableValue':'good'", Web("""{"request":"setVariable","name":"mood","value":"good"}"""), Json),
        Row("SAMMI", 32, 2, "'GlobalVariableName':'mood','GlobalVariableValue':'$username'", Note, "cannot safely put text codes") with { Name = "SAMMI 2 with words of a viewer" },
        Aitum(3, "'Plugin':0,'Value':'Game','Width':1080", Vendor("switch_scene", """{"scene":"Game"}"""), "Not brought over: width"),
        Aitum(5, "'Plugin':0,'Width':1080,'Height':1920", Vendor("start_streaming", """{"width":1080,"height":1920}""")),
        Aitum(5, "'Plugin':0,'Width':1440,'Height':810", Vendor("start_streaming", """{"width":1440,"height":810}""")) with { Name = "A wide canvas" },
        Aitum(6, "'Plugin':0", Vendor("stop_streaming")),
        Aitum(7, "'Plugin':0", Vendor("toggle_streaming")),
        Aitum(8, "'Plugin':0", Vendor("start_recording")),
        Aitum(9, "'Plugin':0", Vendor("stop_recording")),
        Aitum(10, "'Plugin':0", Vendor("toggle_recording")),
        Aitum(11, "'Plugin':0", Vendor("pause_recording")),
        Aitum(12, "'Plugin':0", Vendor("unpause_recording")),
        Aitum(13, "'Plugin':0,'Value':'Boss'", Vendor("add_chapter", """{"chapter_name":"Boss"}""")),
        Aitum(14, "'Plugin':0", Vendor("start_backtrack")),
        Aitum(15, "'Plugin':0", Vendor("stop_backtrack")),
        Aitum(16, "'Plugin':0,'Value':''", Vendor("save_backtrack")),
        Aitum(17, "'Plugin':0", Vendor("start_virtual_camera")),
        Aitum(18, "'Plugin':0", Vendor("stop_virtual_camera")),
        Aitum(22, "'Plugin':1,'Value':'Out','Width':5", Vendor("start_output", """{"name":"Out"}""", "aitum-multistream"), "Not brought over: width"),
        Aitum(23, "'Plugin':1,'Value':'Out'", Vendor("stop_output", """{"name":"Out"}""", "aitum-multistream")),

        // Programs around the stream
        Meld(0, "'SceneName':'Game'", "meldstudio.showScene(scene=Game)"),
        Meld(1, "'SceneName':'Game','LayerName':'Cam','State':true", "meldstudio.setLayerVisibility(scene=Game, layer=Cam, state=Visible)"),
        Meld(2, "'SceneName':'Game','LayerName':'Cam','EffectName':'Blur','State':false", "meldstudio.setEffectState(scene=Game, layer=Cam, effect=Blur, state=Disabled)"),
        Meld(3, "'AudioTrackName':'Mic','State':true", "meldstudio.setTrackMuted(track=Mic, state=Muted)"),
        Meld(4, "'AudioTrackName':'Mic','State':null", "meldstudio.setTrackMonitoring(track=Mic, state=Toggle)"),
        Meld(5, "'AudioTrackName':'Mic','AudioTrackGain':-20", "meldstudio.setTrackGain(track=Mic, gain=0.1)"),
        Meld(5, "'AudioTrackName':'Mic','AudioTrackGain':-40", "meldstudio.setTrackGain(track=Mic, gain=0.01)") with { Name = "A quieter track" },
        Meld(1, "'SceneName':false,'LayerName':'Cam'", Note) with { Name = "Invalid Meld scene" },
        Meld(2, "'EffectName':'Blur'", Note) with { Name = "Meld effect without a layer" },
        Meld(5, "'AudioTrackName':'Mic','AudioTrackGain':'bad'", Note) with { Name = "Invalid gain is not full volume" },
        Meld(7, "'State':'false'", Note) with { Name = "Invalid stream state is not a toggle" },
        Meld(6, "", "meldstudio.takeScreenshot()"),
        Meld(7, "'State':true", "meldstudio.streaming(state=Start)"),
        Meld(8, "'State':false", "meldstudio.recording(state=Stop)"),
        Meld(9, "", "meldstudio.recordClip()"),
        Row("LumiaStream", 36, 0, "'CommandType':1,'CommandName':'Party'", "lumia.sendCommand(command=Party, commandType=twitch-points)"),
        Row("LumiaStream", 36, 0, "'CommandType':3,'CommandName':'Party'", Note, "no longer exist") with { Name = "LumiaStream 0 for a platform that closed" },
        Row("LumiaStream", 36, 1, "'ColorDuration':1000000000000000000000000000", Note) with { Name = "Impossible light duration" },
        Row("LumiaStream", 36, 1, "'ColorHex':'#112233','ColorBrightness':80,'ColorTransition':0.5,'ColorDuration':3,'ColorHold':true",
            "lumia.setColor(color=#112233, brightness=80, duration=3000, transition=500, hold=true)"),
        Row("LumiaStream", 36, 1, "'ColorHex':'#aabbcc','ColorBrightness':25,'ColorTransition':4,'ColorDuration':1.5,'ColorHold':false",
            "lumia.setColor(color=#aabbcc, brightness=25, duration=1500, transition=4000, hold=false)") with { Name = "Another light" },
        new("PolyPop", "PolyPop", 31, "'AlertName':'Boom','Variables':{'who':'bob','n':'2'}", "polypop.triggerAlert(alertName=Boom, variables=who=bob/n=2)"),
        new("mtion studio", "MtionStudio", 42, "'ClubhouseID':'c1','TriggerID':'t1','Parameters':[{'Type':0,'Value':'a'},{'Type':0,'Value':''},{'Type':1,'Value':'3'}]",
            "mtion.sendTrigger(trigger=t1, parameters=0=a/2=3)", "right clubhouse is open"),
        Row("TITS", 34, 0, "'ThrowItemID':'i1','ThrowDelayTime':0.25,'ThrowAmount':'5'", "tits.throwItem(item=i1, delay=0.25, amount=5)"),
        Row("TITS", 34, 0, "'ThrowItemID':'i2','ThrowDelayTime':2,'ThrowAmount':'30'", "tits.throwItem(item=i2, delay=2, amount=30)") with { Name = "Throwing more" },
        Row("TITS", 34, 1, "'TriggerID':'t1'", "tits.activateTrigger(trigger=t1)"),
        Row("Warudo", 55, 0, "'Message':'$message'", Note) with { Name = "Viewer text in Warudo" },
        Row("Warudo", 55, 0, "'Message':'{}'", "warudo.webSocketMessage(message={})", "Check the message before enabling it"),

        // Avatars and voices
        Row("VTubeStudio", 27, 0, "'ModelID':'m1'", "vtubestudio.loadModel(model=m1)"),
        Row("VTubeStudio", 27, 1, "'MovementTimeInSeconds':0.5,'MovementRelative':true,'MovementX':0.25,'MovementY':null,'Rotation':90,'Size':null", "vtubestudio.moveModel(time=0.5, relative=true, positionX=0.25, rotation=90)"),
        Row("VTubeStudio", 27, 1, "'MovementTimeInSeconds':2,'MovementRelative':false,'MovementX':-0.5,'MovementY':0.75,'Rotation':-45,'Size':12", "vtubestudio.moveModel(time=2, relative=false, positionX=-0.5, positionY=0.75, rotation=-45, size=12)") with { Name = "Every place of an avatar" },
        Row("VTubeStudio", 27, 1, "'MovementTimeInSeconds':1,'MovementRelative':true,'MovementX':null,'MovementY':0.1,'Rotation':null,'Size':-30", "vtubestudio.moveModel(time=1, relative=true, positionY=0.1, size=-30)") with { Name = "Only up and smaller" },
        Row("VTubeStudio", 27, 2, "'ModelID':'m1','HotKeyID':'h1'", "vtubestudio.triggerHotkey(hotkey=h1)"),
        Row("VTubeStudio", 27, 3, "'HotKeyName':'Wave'", "vtubestudio.triggerHotkey(hotkey=Wave)"),
        Row("Voicemod", 28, 0, "'State':true", "voicemod.setVoiceChanger(state=On)"),
        Row("Voicemod", 28, 1, "'VoiceID':'v1'", "voicemod.selectVoice(voice=v1)"),
        Row("Voicemod", 28, 8, "'State':false", "voicemod.setMute(state=Off)"),
        .. Enumerable.Range(2, 6).Select(moved => Row("Voicemod", 28, moved, "'State':true,'SoundFileName':'a','RandomVoiceType':0", Note, "The backup does not say if this was")),
        Row("Veadotube", 46, 0, "'StateName':'Happy','StateID':'1'", "veadotube.changeState(mode=Set, state=Happy)"),
        Row("Veadotube", 46, 1, "'StateID':'1'", "veadotube.changeState(mode=Push, state=1)"),
        Row("Veadotube", 46, 2, "'StateName':'Happy'", "veadotube.changeState(mode=Pop, state=Happy)"),
        Row("Veadotube", 46, 3, "'StateName':'Happy'", "veadotube.changeState(mode=Toggle, state=Happy)"),
        Row("Veadotube", 46, 4, "", "veadotube.changeState(mode=Random)"),
        Row("Veadotube", 46, 5, "'PushToTalkType':1", "veadotube.setSwitch(state=Off)"),
        Row("RahiTuber", 51, 0, "'State':'Happy'", "rahituber.state(state=Happy, how=Press)", Failure),
        Row("RahiTuber", 51, 1, "'State':'Happy'", "rahituber.state(state=Happy, how=Release)", Failure),
        Row("VTSPog", 41, 2, "'AudioFilePath':'Z:\\\\a.mp3'", "audio.playSound(file=Z:\\a.mp3, wait=false)", "output through the pet"),

        // The overlay
        new("Fractional sound volume", "Overlay", 5, "'OverlayItemV3':{'$type':'OverlaySoundV3Model','Type':7,'FilePath':'ding.wav','Volume':0.333}", "overlays.showOnce(overlay=page, kind=Sound, seconds=0, media=, volume=33.3)", "temporary items play above", "Choose the picture"),
        new("Remote overlay sound", "Overlay", 5, "'OverlayItemV3':{'$type':'OverlaySoundV3Model','Type':7,'FilePath':'https://example.invalid/sound.mp3'}", Note),
        new("An overlay sound", "Overlay", 5, "'OverlayItemV3':{'$type':'OverlaySoundV3Model','Type':7,'FilePath':'Z:\\\\a.mp3','Volume':0.4}", "overlays.showOnce(overlay=page, kind=Sound, seconds=0, media=, volume=40)", "temporary items play above", "Choose the picture"),
    ];

    /// <summary>"type(key=value, key=value) + type()", with a slash for a new line.</summary>
    public static string Show(SubActionDefinition step)
    {
        if (TransferReferences.Walk([step]).Any(s => s.Parameters.GetValueOrDefault(BundleImporter.PlaceholderMarkerKey) == SourceStepTranslators.PlaceholderSource)) return step.Enabled ? "a note that runs" : Note;
        var steps = step.Type == "core.group" ? step.Branches.Values.Single() : [step];
        return string.Join(" + ", steps.Select(s => $"{s.Type}({string.Join(", ", s.Parameters.Select(p => $"{p.Key}={(s.Type == "overlays.showOnce" && p.Key == "overlay" && Guid.TryParse(p.Value, out _) ? "page" : p.Value.ReplaceLineEndings("/"))}"))})"));
    }
}
