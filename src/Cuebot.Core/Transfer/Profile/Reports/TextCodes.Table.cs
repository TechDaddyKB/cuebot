using System.Collections.Frozen;

namespace Cuebot.Core.Transfer.Profile.Reports;

internal static partial class TextCodes
{
    // Direct argument bindings. Event-specific ones still need the right trigger.
    internal static readonly FrozenDictionary<string, string> Variables = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["moderationreason"] = "reason",
        ["usermoderationstrikes"] = "strikes",
        ["gamebet"] = "bet",
        ["gamepayout"] = "payout",
        ["gameallpayout"] = "totalPayout",
        ["gamewinners"] = "winners",
        ["gamewinnerscount"] = "winnerCount",
        ["gametotalamount"] = "pot",
        ["gameslotsoutcome"] = "reels",
        ["adduration"] = "duration",
        ["amount"] = "amountText",
        ["amountnumber"] = "amount",
        ["banreason"] = "reason",
        ["bitsamount"] = "bits",
        ["charityimage"] = "charityLogo",
        ["charityname"] = "charityName",
        ["clipurl"] = "clipUrl",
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
        ["giftdurationseconds"] = "gift.durationInSeconds",
        ["giftimageurl"] = "gift.url",
        ["giftname"] = "giftName",
        ["giftpinnedseconds"] = "pinnedTimeSeconds",
        ["gifttier"] = "giftTier",
        ["gifttype"] = "giftType",
        ["giveawaycommand"] = "command",
        ["giveawayitem"] = "title",
        ["giveawaymaximumentries"] = "maxTickets",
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
        ["jewelsamount"] = "jewels",
        ["kicksamount"] = "kicks",
        ["linebreak"] = "crlf",
        ["obsfiltername"] = "filterName",
        ["obspreviousscenename"] = "previousScene",
        ["obsrecordingfilepath"] = "outputPath",
        ["obsreplayfilepath"] = "savedReplayPath",
        ["obsscenename"] = "sceneName",
        ["obssourcename"] = "sourceName",
        ["obstransitionname"] = "transitionName",
        ["pallypageslug"] = "campaignSlug",
        ["pallypagetitle"] = "campaignTitle",
        ["pollchoice"] = "winningChoice",
        ["powerupcost"] = "rewardCost",
        ["powerupname"] = "rewardTitle",
        ["predictionoutcome"] = "winningOutcome",
        ["productname"] = "item",
        ["queueposition"] = "queuePosition",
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
        adisautomatic adnextduration adnextminutes adnexttime adsnoozecount allargs amountnumberdigits argcount argdelimitedcount
        outcomename commandname donationamount donationamountnumberdigits gamequeuetotal gifthasvisualeffect goalachieved isanonymous lookupavatarurl lookupdisplayname
        lookupid lookupsuccess lookupusername message messageemotecount messageemotes messageinmychannel messageissharedchat
        messagenocheermotes messagenoemotes messagesourcechannel messagesourcechannelid obsfiltervisible obssourcevisible quotedatetime
        quotelatest quoterandom quotetotal streamchattercount streamcurrentscene streamfollowercount streamgame streamgameid streamgamename
        streamingplatform streamislive streamstartdate streamstartdatetime streamstarttime streamsubscribercount streamsubscriberpoints
        streamtitle streamtwitchtags streamuptimehours streamuptimeminutes streamuptimeseconds streamuptimetotal streamviewercount
        streamyoutubeid subsgiftedamount subsgiftedlifetimeamount suspicioususertypes twitchadnextduration twitchadnextminutes
        twitchadnexttime twitchadsnoozecount twitchsubcount twitchsubpoints
        """;

    // They only meant something in the event that filled them in. Everywhere else they stay as written.
    private const string EventNames = """
        aitumcode aitumheight aitumlasterror aitumoutputname aitumpreviousscene aitumscene aitumwidth crowdcontroleffectdescription
        crowdcontroleffectid crowdcontroleffectimage crowdcontroleffectname crowdcontrolgamename donationtype fourthwallitemname
        giftcombocount hypetrainistreasure isgiftupgrade isprimeupgrade kofishopitemname kofitiername patreontiername pulsoidheartrate
        reason streamlootscardalertmessage streamlootscarddescription streamlootscardhasvideo streamlootscardimage streamlootscardname
        streamlootscardrarity streamlootscardsound streamlootscardvideo streamlootsmessage streamlootspurchasequantity substotalpoints
        throneitemname usermodiversarymonths usersubplanname usersubpoints veadotubepreviousstateid veadotubepreviousstatename
        veadotubepushtotalk veadotubestateid veadotubestatename warnreason
        """;

    private const string UserNames = """
        useraccountage useraccountdate useraccountdays useravatar usercolor userfollowage userfollowdate userfollowdays userfollowmonths
        userfollowyears usergamequeueposition userinchat userisfollower userismod userissubscriber userisvip userkickid userlastseenage userlastseendate
        userlastseendays userlastseenprecise userstreamgame userstreamgamename userstreamislive userstreamtitle usersubdurationmonths
        usersubmonths usersubplan usersubstreak usersubtier usertotalchatmessagessent usertwitchcolor usertwitchid userurl useryoutubeid
        userhours userid userisregular usermins usertime usertitle
        """;

    private const string NotYetNames = """
        aitumbacktrack aitumerror aitumoutputactive aitumoutputreconnecting aitumoutputs aitumrecording aitumresponse aitumscenes
        aitumstreaming aitumsuccess aitumversion aitumvirtualcamera allitems altstreamtargetchannel bitslifetimeamount cheeramount
        clipduration clipfeaturedrank clipid clipthumbnail cliptitle currencyname donordriveeventdonationamount
        donordriveeventdonationcount donordriveeventdonationgoal donordrivemilestoneamount donordrivemilestoneamountnumber
        donordrivemilestonedescription donordriveteamdonationamount donordriveteamdonationcount donordriveteamdonationgoal emoteurl
        externalprogramresult gameanswers gamebetoption gamebetoptions gamebettype gamebetwinningoption
        gamecorrectanswer gamecorrectanswernumber gamehangmananswer gamehangmancurrent gamehangmanfailedguesses gamehitmanname
        gamelockboxhint gamelockboxinspection gamequestion gameusertype
        gamevalidbettypes gamewinningbettype gamewordscrambleanswer gamewordscrambleword giveawaytimelimit
        goalnextsegmentamount goalnextsegmentname goalprogressamount goalprogressremaining goalsegmentamount goalsegmentname
        goaltotalamount itemcost itemname itemtotal joysticktokens latestbitscheeredamount latestdonationamount latestraidviewercount
        latestsubscribersubmonths messageemoteurls messageid musicplayeralbumart musicplayeralbumcover musicplayerartist
        musicplayerdisplay musicplayerduration musicplayerlength musicplayerstate musicplayertitle patreontieramount
        patreontierimage pixelsamount rahituberstatestatus razoboostminutes razoeventid razogift razosamount razotest
        redemptionid result resultlinenumber rewardid scriptresult shoutouttarget spellname spellquantity spellvalue spellvaluetotal
        spellvaluetype streambossdamage streambosshealing streambosshealth streamdescription streamfogactivelensid streamfogbeautyon
        streamfogconnected streamfogplayinganim streamfogsource streamgameimage streamissharedchat streamthumbnail
        streamtogetherparticipants streamtogetherparticipantscount streamveloratags streamvpzonetags streamyoutubeurl targetitemname
        targetitemtotal tiltifycampaignurl tiltifydonationamount tiltifydonationgoal tiltifydonationurl tiltifyrewardamount
        tiltifyrewarddescription tiltifyrewardid tiltifyrewardname timersecondsadjusted topsubgifteramount topsubscriberamount
        topsubstreakamount topsubstreaklength totalitems totalspent twitchclipduration twitchcliprandom twitchclipurl useralejopronouns
        useraltstreamcolor useraltstreamid userbitslifetimeamount userdisplayroles userfulldisplayname
        userisspecialtyexcluded userjoystickcolor userjoystickid usernotes userpatreontier userprimaryrole
        userrazoid userroles userstreamgameimage usersubage usersubbadge usersubdate usersubdays usertotalamountdonated
        usertotalbitscheered usertotalcommandsrun usertotalmonthssubbed usertotalstreamswatched usertotalsubsgifted usertotalsubsreceived
        usertotaltimestagged usertrovocustomroles usertrovoid userveloracolor userveloraid uservipremainingseconds uservpzonecolor
        uservpzoneid vconnectassetname vconnectassetscreenshotfilepath vconnectassetsuccess vconnectassettype vconnectassetuid
        vconnecthitforce vconnecthitnormalx vconnecthitnormaly vconnecthitnormalz vconnecthitpointx vconnecthitpointy vconnecthitpointz
        vconnecthitvelocityx vconnecthitvelocityy vconnecthitvelocityz vconnectmessageargumentcount vconnectmessagechannel
        vconnectmessagedata vconnecttriggererror vconnecttriggername vconnecttriggernodeuid vconnecttriggersuccess vconnecttriggeruid
        velorapoll velorapollid voicemodcurrentvoice voltsamount warudoassetid warudoassetname warudoexpressionactive warudoposition
        warudorotation warudoscale warudoscene warudovisible webhookpayload youtubelatestshortid youtubelatestshorttitle
        youtubelatestshorturl youtubelatestvideoid youtubelatestvideotitle youtubelatestvideourl
        """;
}
