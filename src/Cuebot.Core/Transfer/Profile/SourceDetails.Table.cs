namespace Cuebot.Core.Transfer.Profile;

internal static partial class SourceDetails
{
    /// <summary>
    /// <c>Type.Field=default | what it is called</c>. A star stands for every type, a minus for the other bot's own bookkeeping
    /// and for what every item is asked for anyway: its name, its switch, its overlay.
    /// Fields that start empty, off or zero and whose name says it all need no line.
    /// </summary>
    private const string Table = """
        -*.ID
        -*.Version
        *.AITextToSpeechPromptType | how the AI voice is asked
        *.AITextToSpeechStoreInMemory | whether the AI remembers the text
        *.AnimationType | kind of animation
        *.AudioOutputType | who hears it
        *.JSONParameters | names in the received data
        *.ModelID | avatar model
        *.ShowSpecialtyBadge | show special badge
        *.AnimateCSSAnimation | animation
        *.WoahCSSAnimation | animation
        *.ApplicableStreamingPlatforms | platforms it counts for
        *.AssignToSpecialIdentifiers | names for the words
        *.ChannelPointRewardCostString | channel point reward cost
        *.ChannelPointRewardGlobalCooldownString | channel point reward global cooldown
        *.ChannelPointRewardMaxPerStreamString | channel point reward max per stream
        *.ChannelPointRewardMaxPerUserString | channel point reward max per user
        *.ChatText | text for chat
        *.ComparisionType | how it compares
        *.CommandType | kind of command
        *.ConsumableID | what it hands out
        *.ContentClassificationLabelIDs | content labels
        *.CSS | style code
        *.CustomHeaders | extra request details
        *.CustomTotalAmount | total amount
        *.DelayBeforeAnimation | delay
        *.DeleteChatMessageWhenRun | deleting the chat message
        *.DisplayAlejoPronouns | pronouns
        *.DisplaySetting | who sees it
        *.DontDeleteChatMessageWhenRun | keeping the chat message
        *.DontShowNoDataError | hiding the message about missing data
        *.EnableDisableTextToSpeechQueue | switching the speech queue
        *.Expression | formula
        *.ExtendVIPRemoval | longer VIP time
        *.EventValue1 | first value
        *.EventValue2 | second value
        *.EventValue3 | third value
        *.GoalType | what the goal counts
        *.Head | code of the page head
        *.HTML | page code
        *.HttpMethod | how the web address is asked
        *.IgnoreSpecialtyExcludedUsers | leaving out viewers on the ignore list
        *.IsEmbedded | belonging to another command
        *.IsPercentagePosition | place in percent
        *.IsPixelPosition | place in pixels
        *.IsPrimary | being the first
        *.IsWhisper | sending it as a whisper
        *.ItemTypeName | kind of item
        *.ItemType | kind of item
        *.Javascript | script code
        *.JSONParameterName | name in the received data
        *.JSONToSpecialIdentifiers | names for parts of the answer
        *.LeaderboardType | what the list ranks
        *.MakeGloballyUsable | use in other commands
        *.MatchType | how the rank is compared
        *.Modifier | extra key
        *.MovementX | place from the left
        *.MovementY | place from the top
        *.OldCustomHTML | page code of an older version
        *.OverlayItemV3 | overlay item
        *.PatreonBenefitID | Patreon level
        *.PlayerSelectionType | how players are picked
        *.PositionType | how the place is set
        *.PreMadeType | which built-in command
        *.PushToTalkType | push to talk
        *.RandomVoiceType | which random voices
        *.ReplaceSpecialIdentifiersInFunctions | text codes in function values
        *.RequirementType | how the amount is checked
        *.RunWidgetFunctionID | function of the widget
        *.RunWidgetFunctionName | function of the widget
        *.RunWidgetFunctionParameters | values for the function of the widget
        *.SegmentType | how the steps of the goal count
        *.ShellExecute | opening it as Windows does
        *.ShouldMuteDeafen | muting or deafening
        *.ShouldProcessMath | working out sums
        *.SpecialIdentifier | text code
        *.SpecialIdentifierName | text code
        *.SpecialTracking | what earns it
        *.SSML | speech markup
        *.StreamingSoftwareType | streaming program
        *.TargetID | target
        *.TextAlignment | text direction
        *.TextToSpeechProvider | speech service
        *.TimeSpan | time
        *.TransferText | text or text code
        *.Type | kind
        *.Url | web address
        *.SourceURL | web address
        *.EmbedURL | web address of the embed
        *.EmbedImageURL | picture of the embed
        *.EmbedAuthorURL | web address of the author
        *.EmbedAuthorIconURL | picture of the author
        *.EmbedFooterIconURL | picture in the footer
        *.EmbedThumbnailURL | small picture of the embed
        *.EmbedIncludeTimestamp | time of the embed
        *.UserRole | who can use it
        *.UserRoleList | who can use it
        *.UserRoleToApplyTo | role it is limited to
        *.UserRoleProbabilityPayouts | chances and prizes by role
        *.UsernameOrID | viewer
        *.Value1 | first value
        *.Value2 | second value
        *.Value3 | third value
        *.VIPUserAutomaticRemovalDurationSpan | time until the VIP status ends
        *.VirtualKey | key
        *.X | place from the left
        *.Y | place from the top
        *.Z | order of layers
        *.Layer | order of layers
        *.XMaximum | farthest place from the left
        *.XMaximumExpression | farthest place from the left
        *.XPosition | place from the left
        *.XPositionExpression | place from the left
        *.XScale | width
        *.YMaximum | farthest place from the top
        *.YMaximumExpression | farthest place from the top
        *.YPosition | place from the top
        *.YPositionExpression | place from the top
        *.YScale | height
        *.YouTubeMembershipLevelID | YouTube membership level
        *.Wildcards | words anywhere in the message
        -ActionModelBase.Type
        -ActionModelBase.Name
        -ActionModelBase.Enabled
        -CommandModelBase.Type
        -CommandModelBase.Name
        -CommandModelBase.IsEnabled
        -ConditionalActionModel.CommandID
        -OverlayItemV3ModelBase.Type
        -OverlayWidgetV3Model.Name
        -OverlayItemV3ModelBase.OverlayEndpointID
        -OverlayWidgetV3Model.IsEnabled
        -OverlayEndpointV3Model.Name
        -CurrencyModel.Name
        -CurrencyModel.Ranks
        ConsumablesActionModel.UserRoleToApplyTo=100
        ConsumablesActionModel.UsersMustBePresent=true
        CurrencyModel.MaxAmount=2147483647
        InventoryModel.DefaultMaxAmount=99
        OverlayEventListV3Model.JoystickSubscriptionsDetailsTemplate={Event}
        OverlayEventListV3Model.RazoSubscriptionsDetailsTemplate={Event}
        OverlayStreamBossV3Model.CompoundPreviousBossHealth=true
        OverlayWheelV3Model.WheelClickVolume=1
        OverlayLabelDisplayV3Model.UserFallback | saved viewer
        OverlayLabelDisplayV3Model.UserID | viewer
        RoleProbabilityPayoutModel.Payout=none | prize for winning
        RoleProbabilityPayoutModel.Probability=none | fixed chance of winning
        ResetTracker.DayOfTheWeek=1
        ResetTracker.DayOfTheMonth=1
        RoleRequirementModel.StreamingPlatform=99999
        RoleRequirementModel.SubscriberTier=1
        SettingsV3Model.SAMMIPortNumber=9450
        SettingsV3Model.DefaultStreamingSoftware=1
        SettingsV3Model.MaxMessagesInChat=100
        SettingsV3Model.MaxUsersShownInChat=100
        SettingsV3Model.ChatFontSize=13
        SettingsV3Model.MassGiftedSubsFilterAmount=1
        SettingsV3Model.YouTubeShortsVideoLengthCap=180
        SettingsV3Model.YouTubeOnlyPublicVideos=true
        SettingsV3Model.RequirementErrorsCooldownAmount=10
        SettingsV3Model.DelimitedArgumentsSeparator=|
        SettingsV3Model.TwitchMassGiftedSubsFilterAmount=1
        SettingsV3Model.TwitchUpcomingAdCommandTriggerAmount=5
        SettingsV3Model.NotificationChatMessageSoundVolume=100
        SettingsV3Model.NotificationChatTaggedSoundVolume=100
        SettingsV3Model.NotificationChatWhisperSoundVolume=100
        SettingsV3Model.NotificationServiceConnectSoundVolume=100
        SettingsV3Model.NotificationServiceDisconnectSoundVolume=100
        SettingsV3Model.TimerCommandsInterval=10
        SettingsV3Model.TimerCommandsMinimumMessages=10
        SettingsV3Model.RunTimersOnlyWhenLive=true
        SettingsV3Model.GiveawayCommand=giveaway
        SettingsV3Model.GiveawayTimer=1
        SettingsV3Model.GiveawayMaximumEntries=1
        SettingsV3Model.GiveawayReminderInterval=5
        SettingsV3Model.GiveawayRequireClaim=true
        SettingsV3Model.ModerationFilteredWordsExcemptUserRole=800
        SettingsV3Model.ModerationFilteredWordsApplyStrikes=true
        SettingsV3Model.ModerationCapsBlockIsPercentage=true
        SettingsV3Model.ModerationPunctuationBlockIsPercentage=true
        SettingsV3Model.ModerationChatTextExcemptUserRole=800
        SettingsV3Model.ModerationChatTextApplyStrikes=true
        SettingsV3Model.ModerationBlockLinksExcemptUserRole=800
        SettingsV3Model.ModerationBlockLinksApplyStrikes=true
        SettingsV3Model.ModerationChatInteractiveParticipationExcemptUserRole=800
        SettingsV3Model.ModerationFollowEventMaxInQueue=10
        SettingsV3Model.OverlayPortNumber=8111
        SettingsV3Model.VTubeStudioPortNumber=8001
        SettingsV3Model.VTubeStudioIPAddress=127.0.0.1
        SettingsV3Model.VConnectPortNumber=39542
        SettingsV3Model.WarudoWebSocketAddress=ws://localhost:19190
        SettingsV3Model.RahiTuberPortNumber=8000
        SettingsV3Model.TITSPortNumber=42069
        SettingsV3Model.PulsoidCommandTriggerDelay=3
        SettingsV3Model.MusicPlayerVolume=100
        SettingsV3Model.RedemptionStoreChatPurchaseCommand=!purchase
        SettingsV3Model.RedemptionStoreModRedeemCommand=!redeem
        TimerCommandModel.Platform=99999
        TreasureDefenseGameCommandModel.KingTimeLimit=60
        TriviaGameQuestionModel.Enabled=true
        TwitchActionModel.AdLength=60
        TwitchActionModel.ChannelPointRewardCost=-1
        TwitchActionModel.ChannelPointRewardMaxPerStream=-1
        TwitchActionModel.ChannelPointRewardMaxPerUser=-1
        TwitchActionModel.ChannelPointRewardGlobalCooldown=-1
        TwitchActionModel.SendAnnouncementAsStreamer=true
        TwitchActionModel.ChatSettingsSlowModeDuration=none
        TwitchActionModel.ChatSettingsFollowerModeDuration=none
        TwitchActionModel.ChatSettingsSubscriberMode=none
        TwitchActionModel.ChatSettingsEmoteMode=none
        TwitchActionModel.ChatSettingsUniqueChatMode=none
        TwitchActionModel.ChatSettingsNonModeratorChatDuration=none
        """;
}
