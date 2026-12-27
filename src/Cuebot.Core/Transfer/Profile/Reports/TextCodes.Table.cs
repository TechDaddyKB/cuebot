using System.Collections.Frozen;

namespace Cuebot.Core.Transfer.Profile.Reports;

internal static partial class TextCodes
{
    // Direct argument bindings. Event-specific ones still need the right trigger.
    internal static readonly FrozenDictionary<string, string> Variables = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["adduration"] = "duration",
        ["adisautomatic"] = "isAutomatic",
        ["banreason"] = "reason",
        ["bitsamount"] = "bits",
        ["charityimage"] = "charityLogo",
        ["charityname"] = "charityName",
        ["clipid"] = "clipId",
        ["clipurl"] = "clipUrl",
        ["commandname"] = "commandName",
        ["donationamountnumber"] = "amount",
        ["donationcurrency"] = "currency",
        ["donationmessage"] = "message",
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
        ["powerupcost"] = "rewardCost",
        ["powerupname"] = "rewardTitle",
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
        ["suspicioususerbanevasion"] = "banEvasionEvaluation",
        ["suspicioususerstatus"] = "lowTrustStatus",
        ["suspicioususertypes"] = "types",
        ["timeoutlength"] = "duration",
        ["timeoutreason"] = "reason",
        ["unbanrequeststatus"] = "status",
        ["userdisplayname"] = "user",
        ["username"] = "userName",
        ["userwatchstreak"] = "watchStreak",
        ["watchstreakchannelpointsawarded"] = "channelPointsAwarded",
        ["webrequestresult"] = "httpResponse",
    }.ToFrozenDictionary(StringComparer.Ordinal);

    private const string ClockNames = """
        date dateday datemonth datemonthname datetime dateyear dayoftheweek dayoftheweekname time timedigits timehour timeminute timesecond
        """;

    private const string RuntimeNames = """
        adnextduration adsnoozecount allargs argcount argdelimitedcount donationamount donationamountnumberdigits lastmessage message
        quotedatetime quotelatest quoterandom quotetotal streamchattercount streamfollowercount streamgame streamgameid streamgamename
        streamingplatform streamislive streamstartdate streamstartdatetime streamstarttime streamsubscribercount streamsubscriberpoints
        streamtitle streamtwitchtags streamuptimehours streamuptimeminutes streamuptimeseconds streamuptimetotal streamviewercount
        subsgiftedamount subsgiftedlifetimeamount twitchadnextduration twitchadsnoozecount twitchsubcount twitchsubpoints
        """;

    private const string UserNames = """
        useraccountdate useraccountdays useravatar usercolor userfollowage userfollowdate userfollowdays userfollowmonths userfollowyears
        userisfollower userismod userissubscriber userisvip userkickid userlastseendate userlastseendays userlastseenprecise userstreamgame
        userstreamgamename userstreamislive userstreamtitle usersubdurationmonths usersubmonths usersubplan usersubstreak usersubtier
        usertotalchatmessagessent usertwitchcolor usertwitchid userurl useryoutubeid
        """;

    private const string NotYetNames = """
        adnextminutes adnexttime aitumbacktrack aitumcode aitumerror aitumheight aitumlasterror aitumoutputactive aitumoutputname
        aitumoutputreconnecting aitumoutputs aitumpreviousscene aitumrecording aitumresponse aitumscene aitumscenes aitumstreaming
        aitumsuccess aitumversion aitumvirtualcamera aitumwidth allitems altstreamtargetchannel amount amountnumber amountnumberdigits
        bitslifetimeamount cheeramount clipduration clipfeaturedrank clipthumbnail cliptitle crowdcontroleffectdescription
        crowdcontroleffectid crowdcontroleffectimage crowdcontroleffectname crowdcontrolgamename currencyname currencytype donationimage
        donationsource donationtype donordriveeventdonationamount donordriveeventdonationcount donordriveeventdonationgoal
        donordriveincentivedescription donordrivemilestoneamount donordrivemilestoneamountnumber donordrivemilestonedescription
        donordriverecipientimageurl donordriverecipientname donordriveteamdonationamount donordriveteamdonationcount
        donordriveteamdonationgoal donordriveuserdonationamount donordriveuserdonationcount donordriveuserdonationgoal emotename emoteurl
        externalprogramresult fourthwallitemname gameallpayout gameanswers gamebet gamebetoption gamebetoptions gamebettype
        gamebetwinningoption gamecorrectanswer gamecorrectanswernumber gamehangmananswer gamehangmancurrent gamehangmanfailedguesses
        gamehitmanname gamelockboxhint gamelockboxinspection gamepayout gamequestion gamequeuetotal gameslotsoutcome gametotalamount
        gameusertype gamevalidbettypes gamewinners gamewinnerscount gamewinningbettype gamewordscrambleanswer gamewordscrambleword
        giftcombocount giftdurationseconds gifthasvisualeffect giftimageurl giftname giftpinnedseconds gifttier gifttype giveawaycommand
        giveawayitem giveawaymaximumentries giveawaytimelimit goalnextsegmentamount goalnextsegmentname goalprogressamount
        goalprogressremaining goalsegmentamount goalsegmentname goaltotalamount hypetrainistreasure isgiftupgrade isprimeupgrade itemcost
        itemname itemtotal jewelsamount joysticktokens kicksamount kofishopitemname kofitiername latestbitscheeredamount
        latestdonationamount latestraidviewercount latestsubscribersubmonths lookupavatarurl lookupdisplayname lookupid lookupsuccess
        lookupusername messageemoteurls messageinmychannel messagenocheermotes messagenoemotes moderationreason musicplayeralbumart
        musicplayeralbumcover musicplayerartist musicplayerdisplay musicplayerduration musicplayerlength musicplayerstate musicplayertitle
        outcomename pallypageslug pallypagetitle patreontieramount patreontierimage patreontiername pixelsamount pollchoice
        predictionoutcome productname pulsoidheartrate queueposition rahituberstatestatus razoboostminutes razoeventid razogift razosamount
        razotest reason redemptionid result resultlinenumber rewardid scriptresult shoutouttarget spellname spellquantity spellvalue
        spellvaluetotal spellvaluetype streambossdamage streambosshealing streambosshealth streamcurrentscene streamdescription
        streamfogactivelensid streamfogbeautyon streamfogconnected streamfogplayinganim streamfogsource streamgameimage streamissharedchat
        streamlootscardalertmessage streamlootscarddescription streamlootscardhasvideo streamlootscardimage streamlootscardname
        streamlootscardrarity streamlootscardsound streamlootscardvideo streamlootsmessage streamlootspurchasequantity streamthumbnail
        streamtogetherparticipants streamtogetherparticipantscount streamveloratags streamvpzonetags streamyoutubeid streamyoutubeurl
        substotalpoints targetitemname targetitemtotal throneitemname tier tiltifycampaignurl tiltifydonationamount tiltifydonationgoal
        tiltifydonationurl tiltifyrewardamount tiltifyrewarddescription tiltifyrewardid tiltifyrewardname timersecondsadjusted
        topsubgifteramount topsubscriberamount topsubstreakamount topsubstreaklength totalitems totalspent twitchadnextminutes
        twitchadnexttime twitchclipduration twitchcliprandom twitchclipurl useraccountage useralejopronouns useraltstreamcolor
        useraltstreamid userbitslifetimeamount userdisplayroles userfulldisplayname usergamequeueposition usergiveawayentries
        usergiveawaytotalentries userhours userid userinchat userisregular userisspecialtyexcluded userjoystickcolor userjoystickid
        userlastseenage usermins usermoderationstrikes usermodiversarymonths usernotes userpatreontier userprimaryrole userrazoid userroles
        userstreamgameimage usersubage usersubbadge usersubdate usersubdays usersubmonthsgifted usersubplanname usersubpoints usertime
        usertitle usertotalamountdonated usertotalbitscheered usertotalcommandsrun usertotalmonthssubbed usertotalstreamswatched
        usertotalsubsgifted usertotalsubsreceived usertotaltimestagged usertrovocustomroles usertrovoid userveloracolor userveloraid
        uservipremainingseconds uservpzonecolor uservpzoneid vconnectassetname vconnectassetscreenshotfilepath vconnectassetsuccess
        vconnectassettype vconnectassetuid vconnecthitforce vconnecthitnormalx vconnecthitnormaly vconnecthitnormalz vconnecthitpointx
        vconnecthitpointy vconnecthitpointz vconnecthitvelocityx vconnecthitvelocityy vconnecthitvelocityz vconnectmessageargumentcount
        vconnectmessagechannel vconnectmessagedata vconnecttriggererror vconnecttriggername vconnecttriggernodeuid vconnecttriggersuccess
        vconnecttriggeruid veadotubepreviousstateid veadotubepreviousstatename veadotubepushtotalk veadotubestateid veadotubestatename
        velorapoll velorapollid voicemodcurrentvoice voltsamount warnreason warudoassetid warudoassetname warudoexpressionactive
        warudoposition warudorotation warudoscale warudoscene warudovisible webhookpayload youtubelatestshortid youtubelatestshorttitle
        youtubelatestshorturl youtubelatestvideoid youtubelatestvideotitle youtubelatestvideourl
        """;
}
