namespace Cuebot.Core.Transfer.Profile.Reports;

internal static partial class TextCodes
{
    /// <summary>Cuebot has the same value.</summary>
    private const string AnsweredNames = """
        argcount charityimage charityname date dateday datemonth datemonthname datetime dateyear dayoftheweek linebreak quotedatetime quotegame
        quotenumber quotetext quotetotal raidviewercount streamtwitchtags time timedigits timehour timeminute timesecond twitchadnextduration
        twitchadsnoozecount twitchsubcount twitchsubpoints unicode userdisplayname userid username usertwitchid
        """;

    /// <summary>Cuebot has it for some events or platforms, or writes it in another form.</summary>
    private const string DiffersNames = """
        adduration adisautomatic adnextduration adnextminutes adnexttime adsnoozecount allargs amount amountnumber amountnumberdigits
        argdelimitedcount banreason bitsamount clipurl commandname currencytype donationamount donationamountnumber donationamountnumberdigits
        donationcurrency donationimage donationmessage donationsource donordriveincentivedescription donordriverecipientimageurl
        donordriverecipientname donordriveuserdonationamount donordriveuserdonationcount donordriveuserdonationgoal emotename externalprogramresult
        giftcombocount giftdurationseconds gifthasvisualeffect giftimageurl giftname giftpinnedseconds gifttier gifttype giveawaycommand
        giveawayitem giveawaymaximumentries giveawaytimelimit goalachieved goalcurrentamount goaldescription goaltargetamount goaltype
        hostviewercount hypetrainisgoldenkappa hypetrainisshared hypetrainlevel hypetrainlevelgoal hypetrainlevelpoints hypetraintotallevel
        hypetraintotalpoints hypetraintype isanonymous jewelsamount kicksamount lookupavatarurl lookupdisplayname lookupid lookupsuccess
        lookupusername message messageemotecount messageemotes messageid messageissharedchat messagesourcechannel messagesourcechannelid
        obsfiltername obsfiltervisible obspreviousscenename obsrecordingfilepath obsreplayfilepath obsscenename obssourcename obssourcevisible
        obstransitionname pallypageslug pallypagetitle pollchoice powerupcost powerupname predictionoutcome productname quotelatest quoterandom
        result resultlinenumber rewardcost rewardname scriptresult sharedchathost sharedchathostid sharedchatsessionid shoutoutviewercount
        streamchattercount streamcurrentscene streamfollowercount streamgame streamgameid streamgamename streamingplatform streamislive
        streamstartdate streamstartdatetime streamstarttime streamsubscribercount streamsubscriberpoints streamtitle streamtogetherparticipants
        streamtogetherparticipantscount streamuptimehours streamuptimeminutes streamuptimeseconds streamuptimetotal streamviewercount
        streamyoutubeid subsgiftedamount subsgiftedlifetimeamount suspicioususerbanevasion suspicioususerstatus suspicioususertypes tier
        timeoutlength timeoutreason twitchadnextminutes twitchadnexttime unbanrequeststatus useraccountdate useraccountdays useravatar usercolor
        userfollowage userfollowdate userfollowdays userfollowmonths userfollowyears usergiveawayentries usergiveawaytotalentries userhours
        userisfollower userismod userisspecialtyexcluded userissubscriber userisvip userkickid userlastseenage userlastseendate userlastseendays
        userlastseenprecise usermins usermoderationstrikes usernotes userstreamgame userstreamgamename userstreamislive userstreamtitle
        usersubdurationmonths usersubmonths usersubmonthsgifted usersubplan usersubplanname usersubstreak usersubtier usertime usertitle
        usertotalamountdonated usertotalbitscheered usertotalchatmessagessent usertotalcommandsrun usertotalmonthssubbed usertotalstreamswatched
        usertotalsubsgifted usertotalsubsreceived usertotaltimestagged usertwitchcolor userurl userwatchstreak useryoutubeid
        watchstreakchannelpointsawarded webrequestresult
        """;

    /// <summary>Codes of the other bot without an answer in Cuebot.</summary>
    private const string NotYetNames = """
        aitumbacktrack aitumcode aitumerror aitumheight aitumlasterror aitumoutputactive aitumoutputname aitumoutputreconnecting aitumoutputs
        aitumpreviousscene aitumrecording aitumresponse aitumscene aitumscenes aitumstreaming aitumsuccess aitumversion aitumvirtualcamera
        aitumwidth allitems altstreamtargetchannel bitslifetimeamount cheeramount clipduration clipfeaturedrank clipid clipthumbnail cliptitle
        crowdcontroleffectdescription crowdcontroleffectid crowdcontroleffectimage crowdcontroleffectname crowdcontrolgamename currencyname
        donationtype donordriveeventdonationamount donordriveeventdonationcount donordriveeventdonationgoal donordrivemilestoneamount
        donordrivemilestoneamountnumber donordrivemilestonedescription donordriveteamdonationamount donordriveteamdonationcount
        donordriveteamdonationgoal emoteurl fourthwallitemname gameallpayout gameanswers gamebet gamebetoption gamebetoptions gamebettype
        gamebetwinningoption gamecorrectanswer gamecorrectanswernumber gamehangmananswer gamehangmancurrent gamehangmanfailedguesses gamehitmanname
        gamelockboxhint gamelockboxinspection gamepayout gamequestion gamequeuetotal gameslotsoutcome gametotalamount gameusertype gamevalidbettypes
        gamewinners gamewinnerscount gamewinningbettype gamewordscrambleanswer gamewordscrambleword goalnextsegmentamount goalnextsegmentname
        goalprogressamount goalprogressremaining goalsegmentamount goalsegmentname goaltotalamount hypetrainistreasure isgiftupgrade isprimeupgrade
        itemcost itemname itemtotal joysticktokens kofishopitemname kofitiername latestbitscheeredamount latestdonationamount latestraidviewercount
        latestsubscribersubmonths messageemoteurls messageinmychannel messagenocheermotes messagenoemotes moderationreason musicplayeralbumart
        musicplayeralbumcover musicplayerartist musicplayerdisplay musicplayerduration musicplayerlength musicplayerstate musicplayertitle
        outcomename patreontieramount patreontierimage patreontiername pixelsamount pulsoidheartrate queueposition rahituberstatestatus
        razoboostminutes razoeventid razogift razosamount razotest reason redemptionid rewardid shoutouttarget spellname spellquantity spellvalue
        spellvaluetotal spellvaluetype streambossdamage streambosshealing streambosshealth streamdescription streamfogactivelensid streamfogbeautyon
        streamfogconnected streamfogplayinganim streamfogsource streamgameimage streamissharedchat streamlootscardalertmessage
        streamlootscarddescription streamlootscardhasvideo streamlootscardimage streamlootscardname streamlootscardrarity streamlootscardsound
        streamlootscardvideo streamlootsmessage streamlootspurchasequantity streamthumbnail streamveloratags streamvpzonetags streamyoutubeurl
        substotalpoints targetitemname targetitemtotal throneitemname tiltifycampaignurl tiltifydonationamount tiltifydonationgoal
        tiltifydonationurl tiltifyrewardamount tiltifyrewarddescription tiltifyrewardid tiltifyrewardname timersecondsadjusted topsubgifteramount
        topsubscriberamount topsubstreakamount topsubstreaklength totalitems totalspent twitchclipduration twitchcliprandom twitchclipurl
        useraccountage useralejopronouns useraltstreamcolor useraltstreamid userbitslifetimeamount userdisplayroles userfulldisplayname
        usergamequeueposition userinchat userisregular userjoystickcolor userjoystickid usermodiversarymonths userpatreontier userprimaryrole
        userrazoid userroles userstreamgameimage usersubage usersubbadge usersubdate usersubdays usersubpoints usertrovocustomroles usertrovoid
        userveloracolor userveloraid uservipremainingseconds uservpzonecolor uservpzoneid vconnectassetname vconnectassetscreenshotfilepath
        vconnectassetsuccess vconnectassettype vconnectassetuid vconnecthitforce vconnecthitnormalx vconnecthitnormaly vconnecthitnormalz
        vconnecthitpointx vconnecthitpointy vconnecthitpointz vconnecthitvelocityx vconnecthitvelocityy vconnecthitvelocityz
        vconnectmessageargumentcount vconnectmessagechannel vconnectmessagedata vconnecttriggererror vconnecttriggername vconnecttriggernodeuid
        vconnecttriggersuccess vconnecttriggeruid veadotubepreviousstateid veadotubepreviousstatename veadotubepushtotalk veadotubestateid
        veadotubestatename velorapoll velorapollid voicemodcurrentvoice voltsamount warnreason warudoassetid warudoassetname warudoexpressionactive
        warudoposition warudorotation warudoscale warudoscene warudovisible webhookpayload youtubelatestshortid youtubelatestshorttitle
        youtubelatestshorturl youtubelatestvideoid youtubelatestvideotitle youtubelatestvideourl
        """;
}
