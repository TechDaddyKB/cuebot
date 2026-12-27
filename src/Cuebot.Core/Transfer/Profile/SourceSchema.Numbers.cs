namespace Cuebot.Core.Transfer.Profile;

internal static partial class SourceSchema
{
    /// <summary>
    /// What the numbers in fixed lists mean today: <c>List=0 First,1 Second</c>. Continued lines start with a space.
    /// Numbers that had another meaning before are in <see cref="Moved"/>.
    /// </summary>
    private const string NumberTable = """
        ActionTypeEnum=0 Custom,1 Chat,2 Consumables,3 ExternalProgram,4 Input,5 Overlay,6 Sound,7 Wait,8 Counter,9 GameQueue,10 TextToSpeech,11
          WebRequest,12 SpecialIdentifier,13 File,14 Discord,15 Translation,16 Twitter,17 Conditional,18 StreamingSoftware,19 Streamlabs,20 Command,
          21 Serial,22 Moderation,23 OvrStream,24 IFTTT,25 Twitch,26 PixelChat,27 VTubeStudio,28 Voicemod,29 YouTube,30 Trovo,31 PolyPop,32 SAMMI,
          33 InfiniteAlbum,34 TITS,35 MusicPlayer,36 LumiaStream,37 Random,38 Script,39 Group,40 Repeat,41 VTSPog,42 MtionStudio,43 MeldStudio,44
          Kick,45 Velora,46 Veadotube,47 PlatformMessage,48 UserLookup,49 VPZone,50 VConnect,51 RahiTuber,52 AltStream,53 Aitum,54 Streamfog,55
          Warudo,56 RearSilver,57 VelumAvatars
        AitumActionTypeEnum=0 Version,1 AitumGetScenes,2 AitumGetCurrentScene,3 AitumSwitchScene,4 AitumGetStatus,5 AitumStartStreaming,6
          AitumStopStreaming,7 AitumToggleStreaming,8 AitumStartRecording,9 AitumStopRecording,10 AitumToggleRecording,11 AitumPauseRecording,12
          AitumResumeRecording,13 AitumAddChapter,14 AitumStartBacktrack,15 AitumStopBacktrack,16 AitumSaveBacktrack,17 AitumStartVirtualCamera,18
          AitumStopVirtualCamera,19 AitumUpdateStreamServer,20 AitumUpdateStreamKey,21 AitumGetOutputs,22 AitumStartOutput,23 AitumStopOutput,24
          AitumGetOutputStatus,25 AitumSourceVisibility,26 AitumSourceFilterVisibility
        AitumPluginTypeEnum=0 AitumVertical,1 AitumMultistream
        AltStreamActionType=0 SendShoutout,1 FulfillRedemption,2 RefundRedemption,3 GetChannelInfo,4 GetChannelPanels,5 GetChannelRewards,6
          GetChannelEmotes,7 GetChannelTags,8 GetUserProfile,9 GetUserSettings,10 GetUserAchievements,11 GetStickers,12 GetModerators,13 GetRedemptions
        ArgumentsRequirementItemTypeEnum=0 User,1 Number,2 Decimal,3 Text
        ChatEmoteAnimationEnum=0 None,1 Short,2 Loop
        CommandActionTypeEnum=0 RunCommand,1 DisableCommand,2 EnableCommand,3 DisableCommandGroup,4 EnableCommandGroup,5 CancelAllCommands,6
          PauseAllCommands,7 UnpauseAllCommands,8 ToggleCommand,9 ExitCurrentCommand,10 SetCommandCooldown,11 PauseAllUserEntranceCommands,12
          UnpauseAllUserEntranceCommands
        CommandServiceLockTypeEnum=0 PerCommandType,1 PerActionType,2 VisualAudioActions,3 Singular,4 None
        CommandTypeEnum=0 Custom,1 Chat,2 Event,3 Timer,4 ActionGroup,5 Game,6 Remote,7 TwitchChannelPoints,8 PreMade,9 StreamlootsCard,10 Webhook,
          11 TrovoSpell,12 TwitchBits,13 CrowdControlEffect,14 KickChannelPoints,15 KickKicks,16 TwitchCustomPowerUp,17 VeloraChannelPoints,18
          VPZoneChannelPoints,19 AltStreamChannelPoints,1000 UserOnlyChat,99999999 All
        ConditionalComparisionTypeEnum=0 Equals,1 NotEquals,2 GreaterThan,3 GreaterThanOrEqual,4 LessThan,5 LessThanOrEqual,6 Contains,7
          DoesNotContain,8 Between,9 Replaced,10 NotReplaced,11 RegexMatch,12 IsIn,13 IsNotIn
        ConditionalOperatorTypeEnum=0 And,1 Or,2 ExclusiveOr
        ConsumablesActionTypeEnum=0 AddToUser,1 SubtractFromUser,2 AddToSpecificUser,3 AddToAllChatUsers,4 SubtractFromSpecificUser,5
          SubtractFromAllChatUsers,6 ResetForAllUsers,7 ResetForUser
        CooldownTypeEnum=0 Standard,1 PerPerson,2 Group,3 PerPersonGroup
        CounterActionTypeEnum=0 Update,1 Reset,2 Set
        CurrencyRequirementTypeEnum=0 RequiredAmount,1 MinimumOnly,2 MinimumAndMaximum
        CurrencyResetRateEnum=0 Never,1 Yearly,2 Monthly,3 Weekly,4 Daily
        CurrencySpecialTrackingEnum=0 None,1 Sparks,2 Embers,3 FanProgression,4 Bits
        DashboardItemTypeEnum=0 None,1 Chat,2 Alerts,3 Statistics,4 GameQueue,5 SongRequests,6 QuickCommands,7 RedemptionStore
        DashboardLayoutTypeEnum=0 One,1 Two,2 ThreeRight,3 ThreeLeft,4 Four
        DayOfWeek=0 Sunday,1 Monday,2 Tuesday,3 Wednesday,4 Thursday,5 Friday,6 Saturday
        DiscordActionTypeEnum=0 SendMessage,1 MuteSelf,2 DeafenSelf,3 SendEmbed,4 ChangeChannelName
        DurationSpanTypeEnum=0 Seconds,1 Minutes,2 Hours,3 Days,4 Months,5 Years
        EventTypeEnum=0 None,1 ChannelStreamStart,2 ChannelStreamStop,3 ChannelHosted,4 ChannelRaided,10 ChannelFollowed,11 ChannelUnfollowed,20
          ChannelSubscribed,21 ChannelResubscribed,22 ChannelSubscriptionGifted,23 ChannelMassSubscriptionsGifted,50 ChatUserFirstJoin,51 ChatUserPurge,
          52 ChatUserBan,53 ChatMessageReceived,54 ChatUserJoined,55 ChatUserLeft,56 ChatMessageDeleted,57 ChatUserTimeout,58 ChatWhisperReceived,59
          ChatUserEntranceCommand,60 ChatUserFirstMessage,100 ApplicationLaunch,101 ApplicationExit,200 TwitchChannelStreamStart,201
          TwitchChannelStreamStop,202 TwitchChannelHosted,203 TwitchChannelRaided,204 TwitchChannelOutgoingRaidCompleted,205 TwitchChannelUpdated,210
          TwitchChannelFollowed,211 TwitchChannelUnfollowed,220 TwitchChannelSubscribed,221 TwitchChannelResubscribed,222 TwitchChannelSubscriptionGifted,
          223 TwitchChannelMassSubscriptionsGifted,230 TwitchChannelWatchStreak,231 TwitchChannelShoutoutReceived,232 TwitchChannelModiversary,240
          TwitchChannelHighlightedMessage,241 TwitchChannelUserIntro,242 TwitchChannelPowerUpMessageEffect,243 TwitchChannelPowerUpGigantifiedEmote,244
          TwitchChannelPowerUpCelebration,245 TwitchChannelGoalStarted,246 TwitchChannelGoalEnded,247 TwitchChannelGoalProgress,250
          TwitchChannelAdUpcoming,251 TwitchChannelAdStarted,252 TwitchChannelAdEnded,270 TwitchChannelBitsCheered,271 TwitchChannelPointsRedeemed,272
          TwitchChannelCharityDonation,273 TwitchChannelHypeChat,274 TwitchChannelCustomPowerUpRedeemed,280 TwitchChannelHypeTrainBegin,281
          TwitchChannelHypeTrainProgress,282 TwitchChannelHypeTrainEnd,283 TwitchChannelHypeTrainLevelUp,284 TwitchChannelSharedChatStarted,285
          TwitchChannelSharedChatEnded,290 TwitchChannelUserWarned,291 TwitchChannelSuspiciousUserMessage,292 TwitchChannelSuspiciousUserUpdated,293
          TwitchChannelShieldModeStarted,294 TwitchChannelShieldModeEnded,295 TwitchChannelUnbanRequestCreated,296 TwitchChannelUnbanRequestResolved,300
          YouTubeChannelStreamStart,301 YouTubeChannelStreamStop,320 YouTubeChannelNewMember,321 YouTubeChannelMemberMilestone,322
          YouTubeChannelMembershipGifted,323 YouTubeChannelMassMembershipGifted,370 YouTubeChannelSuperChat,371 YouTubeChannelJewelsGift,400
          TrovoChannelStreamStart,401 TrovoChannelStreamStop,403 TrovoChannelRaided,410 TrovoChannelFollowed,420 TrovoChannelSubscribed,421
          TrovoChannelResubscribed,422 TrovoChannelSubscriptionGifted,423 TrovoChannelMassSubscriptionsGifted,470 TrovoChannelSpellCast,471
          TrovoChannelMagicChat,500 GlimeshChannelStreamStart,501 GlimeshChannelStreamStop,510 GlimeshChannelFollowed,520 GlimeshChannelSubscribed,521
          GlimeshChannelResubscribed,522 GlimeshChannelSubscriptionGifted,550 GlimeshChannelDonation,600 KickChannelStreamStart,601 KickChannelStreamStop,
          602 KickChannelUpdated,610 KickChannelFollowed,620 KickChannelSubscribed,621 KickChannelResubscribed,622 KickChannelSubscriptionGifted,623
          KickChannelMassSubscriptionsGifted,670 KickChannelPointsRedeemed,671 KickChannelKicksGifted,700 VeloraChannelStreamStart,701
          VeloraChannelStreamStop,702 VeloraChannelUpdated,710 VeloraChannelFollowed,720 VeloraChannelSubscribed,721 VeloraChannelResubscribed,722
          VeloraChannelSubscriptionGifted,723 VeloraChannelMassSubscriptionsGifted,730 VeloraChannelRaided,770 VeloraChannelPointsRedeemed,771
          VeloraChannelCheered,800 VPZoneChannelStreamStart,801 VPZoneChannelStreamStop,802 VPZoneChannelUpdated,810 VPZoneChannelFollowed,820
          VPZoneChannelSubscribed,821 VPZoneChannelResubscribed,822 VPZoneChannelSubscriptionGifted,823 VPZoneChannelMassSubscriptionsGifted,830
          VPZoneChannelRaided,840 VPZoneChannelClipCreated,841 VPZoneChannelShoutout,870 VPZoneChannelPointsRedeemed,871 VPZoneChannelCheered,900
          JoystickChannelStreamStart,901 JoystickChannelStreamStop,910 JoystickChannelFollowed,920 JoystickChannelSubscribed,921
          JoystickChannelResubscribed,922 JoystickChannelSubscriptionGifted,923 JoystickChannelMassSubscriptionsGifted,971 JoystickChannelTipped,12000
          AltStreamChannelStreamStart,12001 AltStreamChannelStreamStop,12002 AltStreamChannelRaided,12003 AltStreamChannelPointsRedeemed,12004
          AltStreamChannelFollowed,12005 AltStreamMessagePinned,12006 AltStreamMessageUnpinned,12007 AltStreamOutgoingRaidStarted,12008
          AltStreamOutgoingRaidCancelled,12009 AltStreamShoutout,12010 AltStreamSystemMessage,12100 RazoChannelStreamStart,12101 RazoChannelStreamStop,
          12102 RazoChannelFollowed,12103 RazoChannelSubscribed,12104 RazoChannelResubscribed,12105 RazoChannelMassSubscriptionsGifted,12106
          RazoChannelRaided,12107 RazoChannelGift,12108 RazoChannelClipCreated,12109 RazoChannelClipFeatured,12110 RazoChannelBoost,12111
          RazoChannelJumpscare,1999 GenericDonation,1000 StreamlabsDonation,1020 TiltifyDonation,1030 DonorDriveDonation,1031
          DonorDriveDonationIncentive,1032 DonorDriveDonationMilestone,1033 DonorDriveDonationTeamIncentive,1034 DonorDriveDonationTeamMilestone,1040
          TipeeeStreamDonation,1050 TreatStreamDonation,1060 PatreonSubscribed,1070 RainmakerDonation,1080 JustGivingDonation,1090
          StreamlootsCardRedeemed,1091 StreamlootsPackPurchased,1092 StreamlootsPackGifted,1093 StreamlootsPackCommunityGifted,1094
          StreamlootsSubscription,1100 StreamElementsDonation,1101 StreamElementsMerchPurchase,1110 CrowdControlEffectRedeemed,1120
          PulsoidHeartRateChanged,1130 ThroneGiftPurchased,1131 ThroneContribution,1132 ThroneGiftCrowdfunded,1140 FourthwallDonation,1141
          FourthwallOrderPlaced,1142 FourthwallGiftPurchase,1150 KoFiTip,1151 KoFiMembership,1152 KoFiShopOrder,1153 KoFiFirstMembership,1154
          KoFiCommission,1160 PallyDonation,1170 VeadotubeAvatarStateChanged,1171 VeadotubePushToTalkChanged,1180 VConnectTriggerActivated,1181
          VConnectTriggerEnded,1182 VConnectAssetSpawned,1183 VConnectAssetHit,1184 VConnectAssetDespawned,1185 VConnectMessageReceived,1200
          OBSStudioStreamStarted,1201 OBSStudioStreamStopped,1202 OBSStudioRecordingStarted,1203 OBSStudioRecordingStopped,1204 OBSStudioSceneChanged,
          1205 OBSStudioFilterVisibilityChanged,1206 OBSStudioSceneTransitionStarted,1207 OBSStudioSceneTransitionEnded,1208
          OBSStudioSourceVisibilityChanged,1209 OBSStudioReplayBufferSaved,1300 AitumVerticalSceneChanged,1301 AitumVerticalStreamingStarting,1302
          AitumVerticalStreamingStarted,1303 AitumVerticalStreamingStopping,1304 AitumVerticalStreamingStopped,1305 AitumVerticalRecordingStarting,1306
          AitumVerticalRecordingStarted,1307 AitumVerticalRecordingStopping,1308 AitumVerticalRecordingStopped,1309 AitumVerticalBacktrackStarting,1310
          AitumVerticalBacktrackStarted,1311 AitumVerticalBacktrackStopping,1312 AitumVerticalBacktrackStopped,1313 AitumVerticalBacktrackSaving,1314
          AitumVerticalBacktrackSaved,1315 AitumVerticalVirtualCameraStarting,1316 AitumVerticalVirtualCameraStarted,1317
          AitumVerticalVirtualCameraStopping,1318 AitumVerticalVirtualCameraStopped,1319 AitumMultistreamOutputStarted,1320 AitumMultistreamOutputStopped
        FileActionTypeEnum=0 SaveToFile,1 AppendToFile,2 ReadFromFile,3 ReadSpecificLineFromFile,4 ReadRandomLineFromFile,5 RemoveSpecificLineFromFile,6
          RemoveRandomLineFromFile,7 InsertInFileAtSpecificLine,8 InsertInFileAtRandomLine,9 RemoveLineWithSpecificTextFromFile,10 CountLinesInFile,11
          ReadEachLineFromFile,12 SearchFirstOccurrenceInFile,13 SearchAndLoopInFile
        GameCommandTypeEnum=0 Bet,1 Bid,2 CoinPusher,3 Duel,4 Hangman,5 Heist,6 Hitman,7 HotPotato,8 LockBox,9 Roulette,10 RussianRoulette,11
          SlotMachine,12 Spin,13 Steal,14 TreasureDefense,15 Trivia,16 Volcano,17 WordScramble
        GameInfoLookupOrderEnum=0 XboxThenSteam,1 SteamThenXbox,2 XboxOnly,3 SteamOnly,4 None
        GamePlayerSelectionType=0 None,1 Targeted,2 Random
        GameQueueActionType=0 JoinQueue,1 QueuePosition,2 QueueStatus,3 LeaveQueue,4 SelectFirst,5 SelectRandom,6 SelectFirstType,7 EnableDisableQueue,
          8 ClearQueue,9 JoinFrontOfQueue,10 EnableQueue,11 DisableQueue
        HotKeyModifiersEnum=0 None,1 Alt,2 Control,4 Shift,8 Windows
        HotKeyTrigger=0 HotKeyPress,1 HotKeyDown,2 HotKeyUp
        HttpMethodEnum=0 GET,1 POST,2 PUT,3 DELETE
        InfiniteAlbumActionTypeEnum=0 Styles,1 Emotions,2 Instruments,3 SoundEffects
        InputActionTypeEnum=0 Click,1 Press,2 Release
        KickActionType=0 SetTitle,1 SetGame,2 SetCustomTags,3 UpdateChannelPointReward
        LumiaStreamActionCommandTypeEnum=0 ChatCommand,1 TwitchPoint,2 TwitchExtension,3 TrovoSpell
        LumiaStreamActionTypeEnum=0 TriggerCommand,1 SetLightsColor
        MeldStudioActionTypeEnum=0 ShowScene,1 ShowHideLayer,2 ShowHideEffect,3 MuteUnmuteAudioTrack,4 MonitorUnmonitorAudioTrack,5 SetAudioTrackGain,6
          TakeScreenshot,7 StartStopStream,8 StartStopRecording,9 RecordClip
        ModerationActionTypeEnum=0 TimeoutUser,1 PurgeUser,2 ClearChat,3 BanUser,4 UnbanUser,5 ModUser,6 UnmodUser,7 AddModerationStrike,8
          RemoveModerationStrike,9 EnableChat,10 DisableChat,11 ResetModerationStrikes
        ModerationChatInteractiveParticipationEnum=0 None,1 AccountHour,2 AccountDay,3 AccountWeek,4 AccountMonth,5 AccountSixMonths,6 AccountYear,10
          ViewingTenMinutes,11 ViewingThirtyMinutes,12 ViewingOneHour,13 ViewingTwoHours,14 ViewingTenHours,19 FollowerOnly,20 SubscriberOnly,30
          ModeratorOnly,40 EmotesSkillsOnly,41 SkillsOnly,42 EmberSkillsOnly
        MtionStudioParameterTypeEnum=0 Text,1 Number,2 Boolean,3 Enum
        MusicPlayerActionTypeEnum=0 PlayPause,1 Play,2 PlaySpecificSong,3 Pause,4 Stop,5 Next,6 Previous,7 ChangeVolume,8 ChangeFolder,9 ShuffleOn,
          10 ShuffleOff,11 ShuffleToggle,12 RepeatOn,13 RepeatOff,14 RepeatToggle,15 ClearQueue
        OverlayAnimateCSSAnimationType=0 None,1 Random,2 Bounce,3 Flash,4 Pulse,5 RubberBand,6 ShakeX,7 ShakeY,8 HeadShake,9 Swing,10 Tada,11
          Wobble,12 Jello,13 HeartBeat,14 BackInDown,15 BackInLeft,16 BackInRight,17 BackInUp,18 BackOutDown,19 BackOutLeft,20 BackOutRight,21
          BackOutUp,22 BounceIn,23 BounceInDown,24 BounceInLeft,25 BounceInRight,26 BounceInUp,27 BounceOut,28 BounceOutDown,29 BounceOutLeft,30
          BounceOutRight,31 BounceOutUp,32 FadeIn,33 FadeInDown,34 FadeInDownBig,35 FadeInLeft,36 FadeInLeftBig,37 FadeInRight,38 FadeInRightBig,39
          FadeInUp,40 FadeInUpBig,41 FadeInTopLeft,42 FadeInTopRight,43 FadeInBottomLeft,44 FadeInBottomRight,45 FadeOut,46 FadeOutDown,47
          FadeOutDownBig,48 FadeOutLeft,49 FadeOutLeftBig,50 FadeOutRight,51 FadeOutRightBig,52 FadeOutUp,53 FadeOutUpBig,54 FadeOutTopLeft,55
          FadeOutTopRight,56 FadeOutBottomLeft,57 FadeOutBottomRight,58 Flip,59 FlipInX,60 FlipInY,61 FlipOutX,62 FlipOutY,63 LightSpeedInRight,64
          LightSpeedInLeft,65 LightSpeedOutRight,66 LightSpeedOutLeft,67 RotateIn,68 RotateInDownLeft,69 RotateInDownRight,70 RotateInUpLeft,71
          RotateInUpRight,72 RotateOut,73 RotateOutDownLeft,74 RotateOutDownRight,75 RotateOutUpLeft,76 RotateOutUpRight,77 Hinge,78 JackInTheBox,79
          RollIn,80 RollOut,81 ZoomIn,82 ZoomInDown,83 ZoomInLeft,84 ZoomInRight,85 ZoomInUp,86 ZoomOut,87 ZoomOutDown,88 ZoomOutLeft,89
          ZoomOutRight,90 ZoomOutUp,91 SlideInDown,92 SlideInLeft,93 SlideInRight,94 SlideInUp,95 SlideOutDown,96 SlideOutLeft,97 SlideOutRight,98
          SlideOutUp,1000 RandomIn,1001 RandomOut,1002 RandomVisible
        OverlayDiscordReactiveVoiceNameDisplayTypeEnum=0 Hide,1 Username,2 DisplayName,3 ServerDisplayName
        OverlayEmoteEffectV3AnimationType=0 Rain,1 Float,2 Fade,3 Zoom,4 Explosion,5 FallingLeaves,6 ShootingStars,1000 Random
        OverlayEndCreditsSectionTypeEnum=0 Chatters,1 Followers,2 Hosts,3 NewSubscribers,4 Resubscribers,5 GiftedSubs,6 Donations,7 Sparks,8 Embers,9
          Subscribers,10 Moderators,11 FreeFormHTML,12 FreeFormHTML2,13 FreeFormHTML3,14 Bits,15 Raids
        OverlayEndCreditsSectionV3Type=0 Chatters,1 Followers,2 Subscribers,3 Moderators,4 VIPs,5 Regulars,10 Raids,20 NewFollowers,21 NewSubscribers,
          22 Resubscribers,23 GiftedSubscriptions,24 AllSubscriptions,30 FirstTimeChatters,35 ChannelPoints,40 TwitchBits,41 TwitchPowerUps,50
          YouTubeSuperChats,51 YouTubeJewels,60 KickKicks,70 VeloraCheered,71 VPZoneCheered,72 JoystickTipped,73 RazoGift,200 Donations,210
          Streamloots,220 Patreon,221 PatreonMembers,900 HTML,999 CustomSection
        OverlayEndCreditsSpeedEnum=10 Fast,20 Medium,30 Slow
        OverlayEventListItemTypeEnum=0 Followers,1 Hosts,2 Subscribers,3 Donations,4 Milestones,5 Sparks,6 Embers,7 Bits,8 Raids
        OverlayGoalSegmentV3Type=0 Individual,1 Cumulative
        OverlayGoalV3Type=0 Custom,1 Counter,2 Followers,3 Subscribers
        OverlayItemEffectEntranceAnimationTypeEnum=0 None,1 BounceIn,2 BounceInUp,3 BounceInDown,4 BounceInLeft,5 BounceInRight,6 FadeIn,7 FadeInUp,8
          FadeInDown,9 FadeInLeft,10 FadeInRight,11 FlipInX,12 FlipInY,13 LightSpeedIn,14 RotateIn,15 RotateInUp,16 RotateInDown,17 RotateInLeft,18
          RotateInRight,19 SlideInUp,20 SlideInDown,21 SlideInLeft,22 SlideInRight,23 ZoomIn,24 ZoomInUp,25 ZoomInDown,26 ZoomInLeft,27 ZoomInRight,
          28 JackInTheBox,29 RollIn,30 Random
        OverlayItemEffectExitAnimationTypeEnum=0 None,1 BounceOut,2 BounceOutUp,3 BounceOutDown,4 BounceOutLeft,5 BounceOutRight,6 FadeOut,7 FadeOutUp,
          8 FadeOutDown,9 FadeOutLeft,10 FadeOutRight,11 FlipOutX,12 FlipOutY,13 LightSpeedOut,14 RotateOut,15 RotateOutUp,16 RotateOutDown,17
          RotateOutLeft,18 RotateOutRight,19 SlideOutUp,20 SlideOutDown,21 SlideOutLeft,22 SlideOutRight,23 ZoomOut,24 ZoomOutUp,25 ZoomOutDown,26
          ZoomOutLeft,27 ZoomOutRight,28 Hinge,29 RollOut,30 Random
        OverlayItemEffectVisibleAnimationTypeEnum=0 None,1 Bounce,2 Flash,3 Pulse,4 RubberBand,5 Shake,6 Swing,7 Tada,8 Wobble,9 Jello,10 Flip,11
          Random
        OverlayItemModelTypeEnum=0 Text,1 Image,2 Video,3 YouTube,4 HTML,5 WebPage,6 ProgressBar,7 EventList,8 GameQueue,9 ChatMessages,10
          StreamClip,11 Leaderboard,12 Timer,13 TimerTrain,14 StreamBoss,15 SongRequests,16 TickerTape,17 SparkCrystal,18 EndCredits,19 Sound,20
          ClipPlayback
        OverlayItemPositionType=0 Percentage,1 Pixel
        OverlayItemV3DisplayOptionsType=0 OverlayEndpoint,1 SingleWidgetURL
        OverlayItemV3Type=0 Text,1 Image,2 Video,3 YouTube,4 HTML,5 Timer,6 TwitchClip,7 Sound,8 PersistentTimer,9 Label,10 StreamBoss,11 Goal,12
          Chat,13 EndCredits,14 GameQueue,15 EventList,16 Leaderboard,17 Wheel,18 EmoteEffect,19 PersistentEmoteEffect,20 Poll,21
          DiscordReactiveVoice,998 JavascriptScript,999 Custom
        OverlayLabelDisplayV3SettingTypeEnum=0 RotatingDisplays,1 NewestOnly
        OverlayLabelDisplayV3TypeEnum=0 ViewerCount,1 ChatterCount,2 LatestFollower,3 TotalFollowers,4 LatestSubscriber,5 TotalSubscribers,6 LatestRaid,
          7 LatestDonation,8 LatestTwitchBits,9 LatestYouTubeSuperChat,10 LatestKicksGifted,11 LatestSubscriptionGifter,12 LatestVeloraCheered,13
          LatestVPZoneCheered,14 LatestJoystickTipped,15 LatestRazoGift,100 Counter,200 File,300 Date,301 Time,302 CustomText
        OverlayLeaderboardDateRangeV3Enum=0 Daily,1 Weekly,2 Monthly,3 Yearly,4 AllTime
        OverlayLeaderboardTypeV3Enum=0 ViewingTime,1 Consumable,2 TwitchBits,3 CumulativeMonthsSubbed,4 SubsGifted,5 SubscriptionStreak
        OverlayListItemAlignmentTypeEnum=0 Top,1 Center,2 Bottom,100 None
        OverlayPositionV3Type=0 Simple,1 Percentage,2 Pixel,3 Random
        OverlayProgressBarItemTypeEnum=0 Followers,1 Subscribers,2 Donations,5 Custom,7 Bits
        OverlayTickerTapeItemTypeEnum=0 Followers,1 Hosts,2 Subscribers,3 Donations,6 Bits,7 Raids
        OverlayTwitchClipV3ClipType=0 LatestClip,1 RandomClip,2 SpecificClip,3 LatestFeaturedClip,4 RandomFeaturedClip
        OverlayVisualTextItemV3AlignmentTypeEnum=0 Left,1 Center,2 Right,3 Justify
        OverlayWoahCSSAnimationType=0 None,1 Random,2 DealWithIt,3 FlyIn,4 FlyOut,5 LeaveInStyle,6 RotateComplex,7 RotateComplexOut,8 Spin3D,9
          Wowzors
        OvrStreamActionTypeEnum=0 PlayTitle,1 HideTitle,2 EnableTitle,3 DisableTitle,4 UpdateVariables
        PixelChatActionTypeEnum=0 ShowHideSceneComponent,1 TriggerGiveaway,2 TriggerCredits,3 TriggerShoutout,4 TriggerCountdown,5 TriggerCountup,6
          StartStreamathon,7 AddStreamathonTime,8 AddUserToGiveaway
        RahiTuberActionTypeEnum=0 TriggerState,1 StopState,2 GetStateStatus
        RankRequirementMatchTypeEnum=0 GreaterThanOrEqualTo,1 EqualTo,2 LessThanOrEqualTo
        RearSilverActionTypeEnum=0 RearSilverRunSavedAction,1 RearSilverActivatePreset,2 RearSilverLayerVisibility,3 RearSilverGroupVisibility,4
          RearSilverEffectEnabled,5 RearSilverEffectSetting,6 RearSilverEffectRestore,7 RearSilverRunSequence,8 Wait
        RedemptionStorePurchaseRedemptionState=0 AutoRedeemed,1 ManualRedeemNeeded,2 ManualRedeemPerformed
        RequirementErrorCooldownTypeEnum=0 Default,1 PerCommand,2 PerRequirement,3 Singular,4 None
        ResetTypeEnum=0 None,1 Days,2 Weeks,3 Months
        RouletteGameCommandBetType=0 Traditional,1 NumberRange,2 Custom
        SAMMIActionTypeEnum=0 TriggerButton,1 ReleaseButton,2 SetGlobalVariable
        ScriptActionType=0 CSharp,1 Python,2 Javascript
        SettingsBackupRateEnum=0 None,1 Daily,2 Weekly,3 Monthly
        SimpleInputMouseEnum=0 LeftButton,1 RightButton,2 MiddleButton
        SoundActionTypeEnum=0 PlaySound,1 StopAllSounds
        StreamfogActionTypeEnum=0 ApplyLens,1 RemoveLens,2 LensAction,3 ActivateOutfit,4 RandomLens,5 PlayAnimation,6 StopAnimation,7 BeautyOn,8
          BeautyOff,9 CameraStatus
        StreamingPlatformTypeEnum=0 None,1 Mixer,2 Twitch,3 YouTube,4 Trovo,5 Glimesh,6 Facebook,7 Kick,8 Velora,9 VPZone,10 Joystick,11 AltStream,
          12 Razo,13 StreamPlace,14 Fansly,15 BeamStream,16 XLive,17 Rumble,18 OFLive,19 RPlay,20 Piczel,21 StrimFun,22 FacebookLive,23 TikTokLive,
          24 Starvios,25 Chaturbate,26 CamSoda,27 LiveJasmin,28 Bilibili,29 Dailymotion,30 InstagramLive,31 SteamTV,32 Soop,99999 All,100000 Mock
        StreamingSoftwareActionTypeEnum=0 Scene,1 SourceVisibility,2 TextSource,3 WebBrowserSource,4 SourceDimensions,5 StartStopStream,6
          SaveReplayBuffer,7 SceneCollection,8 SourceFilterVisibility,9 StartStopRecording,10 ImageSource,11 MediaSource,12 SaveSourceScreenshot,13
          ToggleSourceVisibility,14 MuteAudioSource,15 UnmuteAudioSource,16 ToggleAudioMute,17 VelumAvatarControl
        StreamingSoftwareTypeEnum=0 DefaultSetting,1 OBSStudio,2 XSplit,3 StreamlabsDesktop,4 MeldStudio,5 VelumStudio
        StreamlabsActionTypeEnum=0 SpinWheel,1 EmptyJar,2 RollCredits
        TITSActionTypeEnum=0 ThrowItem,1 ActivateTrigger
        TextToSpeechProviderType=0 WindowsTextToSpeech,1 ResponsiveVoice,2 TTSMonster,3 AmazonPolly,4 MicrosoftAzureSpeech,5 TikTokTTS,6 EdgeTTS,7
          GoogleCloudTTS,8 Uberduck,9 ElevenLabs,10 TTSMonsterAPI
        TrovoActionType=0 Host,1 EnableSlowMode,2 DisableSlowMode,3 EnableFollowerMode,4 DisableFollowerMode,5 AddUserRole,6 RemoveUserRole,7
          FastClip90Seconds,8 SetTitle,9 SetGame,10 EnableSubscriberMode,11 DisableSubscriberMode
        TwitchActionType=0 Host,1 Raid,2 VIPUser,3 UnVIPUser,4 RunAd,5 Clip,6 StreamMarker,7 UpdateChannelPointReward,8 CreatePoll,9
          CreatePrediction,10 EnableEmoteOnly,11 DisableEmoteOnly,12 EnableFollowersOnly,13 DisableFollowersOnly,14 EnableSlowChat,15 DisableSlowChat,
          16 EnableSubscribersChat,17 DisableSubscriberChat,18 SetTitle,19 SetGame,20 SetCustomTags,21 SendChatAnnouncement,22 SendShoutout,23
          SetContentClassificationLabels,24 SnoozeNextAd,25 SetChatSettings,26 WarnUser,27 ShieldModeOn,28 ShieldModeOff,29 PinMessage,30 UnpinMessage,
          31 SetSuspiciousUserStatus,32 RemoveSuspiciousUserStatus,33 BlockUser,34 UnblockUser,35 UpdateRedemptionStatus
        TwitchAnnouncementColor=0 Primary,1 Blue,2 Green,3 Orange,4 Purple
        TwitchBlockUserReason=0 None,1 Harassment,2 Spam,3 Other
        TwitchRedemptionStatusType=0 Fulfilled,1 Canceled
        TwitchSuspiciousUserStatus=0 ActiveMonitoring,1 Restricted
        UserRoleEnum=0 Banned,100 User,200 TwitchAffiliate,250 TwitchPartner,300 Follower,301 YouTubeSubscriber,400 Regular,500 TwitchVIP,501 KickVIP,
          502 KickOG,503 VeloraVIP,504 VPZonePlus,505 VPZoneFounder,506 VPZoneAmbassador,600 Subscriber,601 YouTubeMember,701 TwitchGlobalMod,751
          TwitchStaff,800 Moderator,850 TwitchChannelEditor,900 Streamer,702 TrovoWarden,752 TrovoAdmin,825 TrovoSuperMod,851 TrovoEditor
        VConnectActionTypeEnum=0 ActivateTrigger,1 SendCustomMessage,2 LookupAsset
        VPZoneActionType=0 SetTitle,1 SetGame,2 SetTags,3 Announce,4 ClearChat,5 BanUser,6 UnbanUser,7 TimeoutUser,8 UntimeoutUser,9
          GrantChannelPoints,10 PinMessage,11 UnpinMessage
        VTSPogAITextToSpeechPromptTypeEnum=-1 Default,0 None,1 IncludePrompt,2 IncludePromptAndMessage
        VTSPogActionTypeEnum=0 TextToSpeech,1 AITextToSpeech,2 PlayAudioFile,3 EnableDisableTextToSpeechQueue,4 ToggleTextToSpeechQueue,5
          SkipCurrentAudio
        VTSPogAudioFileOutputType=0 TTSPet,1 AIPet,2 Soundboard
        VTSPogTextToSpeechProvider=0 Default,1 AmazonPolly,2 TTSMonster,3 StreamElements,4 Animalese,5 WindowsTextToSpeech,6 TikTokTTS,7
          SAMSoftwareAutomaticMouth,8 Elevenlabs,99 Random
        VTubeStudioActionTypeEnum=0 LoadModel,1 MoveModel,2 RunHotKey,3 RunHotKeyByName
        VeadotubeActionTypeEnum=0 SetAvatarState,1 PushAvatarState,2 PopAvatarState,3 ToggleAvatarState,4 SetRandomAvatarState,5 SetPushToTalk
        VeadotubePushToTalkTypeEnum=0 On,1 Off,2 Toggle
        VeloraActionType=0 SetTitle,1 SetGame,2 Announce,3 ClearChat,4 ModUser,5 UnmodUser,6 VIPUser,7 UnVIPUser,8 BanUser,9 UnbanUser,10
          TimeoutUser,11 UntimeoutUser,12 Raid,13 Shoutout,14 GrantChannelPoints,15 DeductChannelPoints,16 CreatePoll,17 EndPoll,18 GetActivePoll
        VeloraAnnounceColor=0 Default,1 Blue,2 Gold,3 Green,4 Red,5 Orange,6 Coral
        VirtualKeyEnum=27 Escape,13 Enter,32 Space,8 Backspace,9 Tab,20 CapsLock,41 Select,44 PrintScreen,189 Minus,187 Equal,188 Comma,190 Period,
          186 Semicolon,192 Accent,222 Apostrophe,191 ForwardSlash,220 Backslash,219 LeftBracket,221 RightBracket,112 F1,113 F2,114 F3,115 F4,116
          F5,117 F6,118 F7,119 F8,120 F9,121 F10,122 F11,123 F12,124 F13,125 F14,126 F15,127 F16,128 F17,129 F18,130 F19,131 F20,132 F21,133
          F22,134 F23,135 F24,48 Digit0,49 Digit1,50 Digit2,51 Digit3,52 Digit4,53 Digit5,54 Digit6,55 Digit7,56 Digit8,57 Digit9,65 A,66 B,67
          C,68 D,69 E,70 F,71 G,72 H,73 I,74 J,75 K,76 L,77 M,78 N,79 O,80 P,81 Q,82 R,83 S,84 T,85 U,86 V,87 W,88 X,89 Y,90 Z,45
          Insert,46 Delete,36 Home,35 End,33 PageUp,34 PageDown,37 LeftArrow,38 UpArrow,39 RightArrow,40 DownArrow,96 NumPad0,97 NumPad1,98
          NumPad2,99 NumPad3,100 NumPad4,101 NumPad5,102 NumPad6,103 NumPad7,104 NumPad8,105 NumPad9,106 NumPadMultiply,107 NumPadAdd,108
          NumPadEnter,109 NumPadSubtract,110 NumPadDecimal,111 NumPadDivide,91 LeftWindows,92 RightWindows,160 LeftShift,161 RightShift,162
          LeftControl,163 RightControl,164 LeftAlt,165 RightAlt,175 VolumeUp,174 VolumeDown,173 VolumeMute,176 MediaNext,177 MediaPrevious,178
          MediaStop,179 MediaPlayPause
        VoicemodActionTypeEnum=0 VoiceChangerOnOff,1 SelectVoice,2 SelectPreviousVoice,3 RandomVoice,4 BeepSoundOnOff,5 PlaySound,6 StopAllSounds,7
          HearMyselfOnOff,8 MuteOnOff
        VoicemodRandomVoiceType=0 AllVoices,1 FavoriteVoices,2 FreeVoices,3 CustomVoices
        WarudoActionType=0 SendJson,1 GetAssetState,2 ShowAsset,3 HideAsset,4 ToggleVisibility,5 SetPosition,6 SetRotation,7 SetScale,8
          EnableExpression,9 DisableExpression,10 ToggleExpression,11 GetExpressionState,12 RunBlueprintTrigger
        WebRequestResponseParseTypeEnum=0 PlainText,1 JSONToSpecialIdentifiers
        YouTubeActionType=0 SetTitleDescription,1 RunAdBreak
        """;
}
