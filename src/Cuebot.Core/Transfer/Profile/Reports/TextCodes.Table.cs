using System.Collections.Frozen;

namespace Cuebot.Core.Transfer.Profile.Reports;

internal static partial class TextCodes
{
    // Direct argument bindings. Event-specific ones still need the right trigger.
    internal static readonly FrozenDictionary<string, string> Variables = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["adduration"] = "duration",
        ["adisautomatic"] = "isAutomatic",
        ["amount"] = "amountText",
        ["amountnumber"] = "amount",
        ["banreason"] = "reason",
        ["bitsamount"] = "bits",
        ["charityimage"] = "charityLogo",
        ["charityname"] = "charityName",
        ["clipid"] = "clipId",
        ["clipurl"] = "clipUrl",
        ["commandname"] = "commandName",
        ["currencytype"] = "currency",
        ["donationamountnumber"] = "amount",
        ["donationcurrency"] = "currency",
        ["donationimage"] = "donorAvatarUrl",
        ["donationmessage"] = "message",
        ["donationsource"] = "service",
        ["donordriveincentivedescription"] = "incentive.description",
        ["donordriverecipientimageurl"] = "recipientImageUrl",
        ["donordriverecipientname"] = "recipientName",
        ["donordriveuserdonationamount"] = "raised",
        ["donordriveuserdonationcount"] = "numDonations",
        ["donordriveuserdonationgoal"] = "goal",
        ["emotename"] = "emoteName",
        ["giftcombocount"] = "comboCount",
        ["giftdurationseconds"] = "gift.durationInSeconds",
        ["gifthasvisualeffect"] = "gift.hasVisualEffect",
        ["giftimageurl"] = "gift.url",
        ["giftname"] = "giftName",
        ["giftpinnedseconds"] = "pinnedTimeSeconds",
        ["gifttier"] = "giftTier",
        ["gifttype"] = "giftType",
        ["giveawaycommand"] = "command",
        ["giveawayitem"] = "title",
        ["giveawaymaximumentries"] = "maxTickets",
        ["goalachieved"] = "isAchieved",
        ["goalcurrentamount"] = "currentAmount",
        ["goaldescription"] = "description",
        ["goaltargetamount"] = "targetAmount",
        ["goaltype"] = "goalType",
        ["hostviewercount"] = "viewers",
        ["hypetrainisgoldenkappa"] = "isGoldenKappa",
        ["hypetrainisshared"] = "isSharedTrain",
        ["hypetrainlevel"] = "level",
        ["hypetrainlevelgoal"] = "goal",
        ["hypetrainlevelpoints"] = "progress",
        ["hypetraintotallevel"] = "level",
        ["hypetraintotalpoints"] = "total",
        ["hypetraintype"] = "trainType",
        ["isanonymous"] = "isAnonymous",
        ["jewelsamount"] = "jewels",
        ["kicksamount"] = "kicks",
        ["linebreak"] = "crlf",
        ["messageemotecount"] = "emoteCount",
        ["messageemotes"] = "emoteNames",
        ["messageid"] = "messageId",
        ["messageissharedchat"] = "isSharedChat",
        ["messagesourcechannel"] = "sourceBroadcasterUserName",
        ["messagesourcechannelid"] = "sourceBroadcasterId",
        ["obsfiltername"] = "filterName",
        ["obsfiltervisible"] = "filterEnabled",
        ["obspreviousscenename"] = "previousScene",
        ["obsrecordingfilepath"] = "outputPath",
        ["obsreplayfilepath"] = "savedReplayPath",
        ["obsscenename"] = "sceneName",
        ["obssourcename"] = "sourceName",
        ["obssourcevisible"] = "visible",
        ["obstransitionname"] = "transitionName",
        ["pallypageslug"] = "campaignSlug",
        ["pallypagetitle"] = "campaignTitle",
        ["pollchoice"] = "winningChoice",
        ["powerupcost"] = "rewardCost",
        ["powerupname"] = "rewardTitle",
        ["predictionoutcome"] = "winningOutcome",
        ["productname"] = "item",
        ["quotegame"] = "quoteGame",
        ["quotenumber"] = "quoteId",
        ["quotetext"] = "quote",
        ["raidviewercount"] = "viewers",
        ["rewardcost"] = "rewardCost",
        ["rewardname"] = "rewardTitle",
        ["sharedchathost"] = "userName",
        ["sharedchathostid"] = "userId",
        ["sharedchatsessionid"] = "sessionId",
        ["shoutoutviewercount"] = "viewers",
        ["streamtogetherparticipantscount"] = "guestStarGuestCount",
        ["streamyoutubeid"] = "broadcastId",
        ["suspicioususerbanevasion"] = "banEvasionEvaluation",
        ["suspicioususerstatus"] = "lowTrustStatus",
        ["suspicioususertypes"] = "types",
        ["tier"] = "tier",
        ["timeoutlength"] = "duration",
        ["timeoutreason"] = "reason",
        ["unbanrequeststatus"] = "status",
        ["userdisplayname"] = "user",
        ["usergiveawayentries"] = "added",
        ["usergiveawaytotalentries"] = "tickets",
        ["username"] = "userName",
        ["usersubmonthsgifted"] = "durationMonths",
        ["userwatchstreak"] = "watchStreak",
        ["watchstreakchannelpointsawarded"] = "channelPointsAwarded",
        ["webrequestresult"] = "httpResponse",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private const string ClockNames = """
        date dateday datemonth datemonthname datetime dateyear dayoftheweek dayoftheweekname time timedigits timehour timeminute timesecond
        """;

    private const string RuntimeNames = """
        adnextduration adsnoozecount allargs amountnumberdigits argcount argdelimitedcount donationamount donationamountnumberdigits
        lastmessage lookupavatarurl lookupdisplayname lookupid lookupsuccess lookupusername message quotedatetime quotelatest quoterandom
        quotetotal streamchattercount streamcurrentscene streamfollowercount streamgame streamgameid streamgamename streamingplatform
        streamislive streamstartdate streamstartdatetime streamstarttime streamsubscribercount streamsubscriberpoints streamtitle
        streamtwitchtags streamuptimehours streamuptimeminutes streamuptimeseconds streamuptimetotal streamviewercount subsgiftedamount
        subsgiftedlifetimeamount twitchadnextduration twitchadsnoozecount twitchsubcount twitchsubpoints
        """;

    private const string UserNames = """
        useraccountage useraccountdate useraccountdays useravatar usercolor userfollowage userfollowdate userfollowdays userfollowmonths
        userfollowyears userinchat userisfollower userismod userissubscriber userisvip userkickid userlastseenage userlastseendate
        userlastseendays userlastseenprecise userstreamgame userstreamgamename userstreamislive userstreamtitle usersubdurationmonths
        usersubmonths usersubplan usersubstreak usersubtier usertotalchatmessagessent usertwitchcolor usertwitchid userurl useryoutubeid
        """;

    private const string NotYetNames = """
        adnextminutes adnexttime aitumbacktrack aitumcode aitumerror aitumheight aitumlasterror aitumoutputactive aitumoutputname
        aitumoutputreconnecting aitumoutputs aitumpreviousscene aitumrecording aitumresponse aitumscene aitumscenes aitumstreaming
        aitumsuccess aitumversion aitumvirtualcamera aitumwidth allitems altstreamtargetchannel bitslifetimeamount cheeramount clipduration
        clipfeaturedrank clipthumbnail cliptitle crowdcontroleffectdescription crowdcontroleffectid crowdcontroleffectimage
        crowdcontroleffectname crowdcontrolgamename currencyname donationtype donordriveeventdonationamount donordriveeventdonationcount
        donordriveeventdonationgoal donordrivemilestoneamount donordrivemilestoneamountnumber donordrivemilestonedescription
        donordriveteamdonationamount donordriveteamdonationcount donordriveteamdonationgoal emoteurl externalprogramresult
        fourthwallitemname gameallpayout gameanswers gamebet gamebetoption gamebetoptions gamebettype gamebetwinningoption gamecorrectanswer
        gamecorrectanswernumber gamehangmananswer gamehangmancurrent gamehangmanfailedguesses gamehitmanname gamelockboxhint
        gamelockboxinspection gamepayout gamequestion gamequeuetotal gameslotsoutcome gametotalamount gameusertype gamevalidbettypes
        gamewinners gamewinnerscount gamewinningbettype gamewordscrambleanswer gamewordscrambleword giveawaytimelimit goalnextsegmentamount
        goalnextsegmentname goalprogressamount goalprogressremaining goalsegmentamount goalsegmentname goaltotalamount hypetrainistreasure
        isgiftupgrade isprimeupgrade itemcost itemname itemtotal joysticktokens kofishopitemname kofitiername latestbitscheeredamount
        latestdonationamount latestraidviewercount latestsubscribersubmonths messageemoteurls messageinmychannel messagenocheermotes
        messagenoemotes moderationreason musicplayeralbumart musicplayeralbumcover musicplayerartist musicplayerdisplay musicplayerduration
        musicplayerlength musicplayerstate musicplayertitle outcomename patreontieramount patreontierimage patreontiername pixelsamount
        pulsoidheartrate queueposition rahituberstatestatus razoboostminutes razoeventid razogift razosamount razotest reason redemptionid
        result resultlinenumber rewardid scriptresult shoutouttarget spellname spellquantity spellvalue spellvaluetotal spellvaluetype
        streambossdamage streambosshealing streambosshealth streamdescription streamfogactivelensid streamfogbeautyon streamfogconnected
        streamfogplayinganim streamfogsource streamgameimage streamissharedchat streamlootscardalertmessage streamlootscarddescription
        streamlootscardhasvideo streamlootscardimage streamlootscardname streamlootscardrarity streamlootscardsound streamlootscardvideo
        streamlootsmessage streamlootspurchasequantity streamthumbnail streamtogetherparticipants streamveloratags streamvpzonetags
        streamyoutubeurl substotalpoints targetitemname targetitemtotal throneitemname tiltifycampaignurl tiltifydonationamount
        tiltifydonationgoal tiltifydonationurl tiltifyrewardamount tiltifyrewarddescription tiltifyrewardid tiltifyrewardname
        timersecondsadjusted topsubgifteramount topsubscriberamount topsubstreakamount topsubstreaklength totalitems totalspent
        twitchadnextminutes twitchadnexttime twitchclipduration twitchcliprandom twitchclipurl useralejopronouns useraltstreamcolor
        useraltstreamid userbitslifetimeamount userdisplayroles userfulldisplayname usergamequeueposition userhours userid userisregular
        userisspecialtyexcluded userjoystickcolor userjoystickid usermins usermoderationstrikes usermodiversarymonths usernotes
        userpatreontier userprimaryrole userrazoid userroles userstreamgameimage usersubage usersubbadge usersubdate usersubdays
        usersubplanname usersubpoints usertime usertitle usertotalamountdonated usertotalbitscheered usertotalcommandsrun
        usertotalmonthssubbed usertotalstreamswatched usertotalsubsgifted usertotalsubsreceived usertotaltimestagged usertrovocustomroles
        usertrovoid userveloracolor userveloraid uservipremainingseconds uservpzonecolor uservpzoneid vconnectassetname
        vconnectassetscreenshotfilepath vconnectassetsuccess vconnectassettype vconnectassetuid vconnecthitforce vconnecthitnormalx
        vconnecthitnormaly vconnecthitnormalz vconnecthitpointx vconnecthitpointy vconnecthitpointz vconnecthitvelocityx
        vconnecthitvelocityy vconnecthitvelocityz vconnectmessageargumentcount vconnectmessagechannel vconnectmessagedata
        vconnecttriggererror vconnecttriggername vconnecttriggernodeuid vconnecttriggersuccess vconnecttriggeruid veadotubepreviousstateid
        veadotubepreviousstatename veadotubepushtotalk veadotubestateid veadotubestatename velorapoll velorapollid voicemodcurrentvoice
        voltsamount warnreason warudoassetid warudoassetname warudoexpressionactive warudoposition warudorotation warudoscale warudoscene
        warudovisible webhookpayload youtubelatestshortid youtubelatestshorttitle youtubelatestshorturl youtubelatestvideoid
        youtubelatestvideotitle youtubelatestvideourl
        """;
}
