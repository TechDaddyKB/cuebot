using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Core.Subathon;

namespace Cuebot.Core.Transfer.Profile.Reports;

/// <summary>
/// What a widget of the source becomes on a Cuebot overlay, and what is different then. The report and the import both ask
/// here, so that they never tell the streamer different things.
/// </summary>
internal sealed partial class WidgetPlan
{
    public const string Code = "code";

    private const int Text = 0, Image = 1, Video = 2, Html = 4, PersistentTimer = 8, Label = 9, StreamBoss = 10, Goal = 11, Chat = 12, Credits = 13,
        Queue = 14, EventList = 15, Leaderboard = 16, PersistentEmotes = 19, Poll = 20, Script = 998, Custom = 999;

    private readonly SourceFields _item;

    private WidgetPlan(SourceWidget widget) => _item = widget.Fields.Map("Item");

    /// <summary>A built-in widget, a kind of <see cref="OverlayLayerTypes"/>, <see cref="Code"/>, or "" when Cuebot has no equal.</summary>
    public string Target { get; private set; } = "";

    /// <summary>The settings that are not Cuebot's own defaults.</summary>
    public JsonObject Settings { get; } = [];

    /// <summary>Why it does not come over although Cuebot has such a widget; null for the reason of the list.</summary>
    public string? Problem { get; private set; }

    /// <summary>What is different, or what the streamer has to do before it works.</summary>
    public List<(MoveOutcome Outcome, string Text)> Notes { get; } = [];

    /// <summary>For a subathon timer and a goal with points. They have no id yet.</summary>
    public SubathonTimer? Timer { get; private set; }
    public GoalLadder? Ladder { get; private set; }

    /// <summary>The streamer wrote or changed its code.</summary>
    public bool HasOwnCode { get; private set; }

    public static WidgetPlan For(SourceWidget widget)
    {
        var plan = new WidgetPlan(widget);
        if (widget.Id.Section != SourceSection.Widgets || !widget.IsKnown || widget.Type is not { } type) return plan;
        if (widget.OwnId is null || widget.OwnId == Guid.Empty)
        {
            plan.None("This widget has no ID. Save it again before importing.");
            return plan;
        }
        plan.HasOwnCode = StandardWidgetCode.Own(widget).Count > 0;
        if (plan.HasOwnCode && type.Number != 17 && TooLarge(plan._item, plan.OwnValues().ToJsonString()))
        {
            plan.None(TooMuchCode);
            return plan;
        }
        plan.Make(type.Number);
        if (plan.Target.Length == 0) return plan;
        plan.Shared();
        return plan;
    }

    private void Make(long type)
    {
        switch (type)
        {
            case Text: TextLayer(); break;
            case Image: Media(OverlayLayerTypes.Image, "image"); break;
            case Video: Media(OverlayLayerTypes.Video, "video"); break;
            case Html or Custom or Script: OwnWidget(); break;
            case PersistentTimer: TimerWidget(); break;
            case Label: LabelWidget(); break;
            case StreamBoss: BossWidget(); break;
            case Goal: GoalWidget(); break;
            case Chat: ChatWidget(); break;
            case Credits: CreditsWidget(); break;
            case EventList: EventWidget(); break;
            case 17: WheelWidget(); break;
            case Leaderboard: LeaderWidget(); break;
            case PersistentEmotes: EmoteWidget(); break;
            case Poll: PollWidget(); break;
            case Queue: QueueWidget(); break;
        }
    }

    private void Shared()
    {
        if (HasOwnCode && Target != Code)
            Differs("Its code is not the standard code this Cuebot knows. The code is kept as a second, hidden layer. It does not run until you read and approve it in the widget editor.");
        if (_item.Any(f => f.Key.EndsWith("Animation", StringComparison.Ordinal) && Animates(f.Value.Fields))) Differs("Its animations stay behind. Cuebot's widget has its own.");
        if (Target != Code && _item.Any(f => f.Key.EndsWith("CommandID", StringComparison.Ordinal) && _item.Id(f.Key) is not null)
            || _item.List("Segments").Any(s => s.Fields.Id("CommandID") is not null))
            Differs("It started commands. Give those commands a trigger in Cuebot.");
        if (_item.Choice("DisplayOption")?.Number == 1) Differs("It had a web address of its own. In Cuebot it is a layer of its overlay.");

        static bool Animates(SourceFields f) => f.Integer("AnimateCSSAnimation") != 0 || f.Integer("WoahCSSAnimation") != 0;
    }

    private void Differs(string text) => Add(MoveOutcome.Differs, text);
    private void NeedsYou(string text) => Add(MoveOutcome.NeedsYou, text);

    private void Add(MoveOutcome outcome, string text)
    {
        if (!Notes.Contains((outcome, text))) Notes.Add((outcome, text));
    }

    private void None(string problem) => (Target, Problem) = ("", problem);

    // ---- layers and own code -----------------------------------------------------------------------------------------

    private void TextLayer()
    {
        Target = OverlayLayerTypes.Text;
        var text = _item.Text("Text") ?? "";
        Settings["text"] = text;
        Settings["font"] = Font(_item) ?? "Inter";
        Settings["size"] = Clamp(_item.Number("FontSize"), 8, 400, 48);
        Settings["color"] = Colour(_item, "FontColor") ?? "#ffffff";
        Settings["weight"] = _item.Flag("Bold") ? "700" : "400";
        Settings["align"] = Align();
        Settings["shadow"] = Colour(_item, "ShadowColor") is not null;
        Settings["background"] = "";
        Settings["padding"] = 0;
        if (_item.Flag("Italics") || _item.Flag("Underline")) Differs("Cuebot's text layer has no italic or underlined text.");
        if (HasTextCodes(text)) NeedsYou("Its text has text codes. Cuebot's text layer does not fill those in, so write a text without them, or use a label.");
    }

    private void Media(string target, string name)
    {
        Target = target;
        Settings["url"] = "";
        Settings["fit"] = "contain";
        if (target == OverlayLayerTypes.Video)
        {
            Settings["loop"] = _item.Flag("Loop");
            Settings["muted"] = _item.Number("Volume") <= 0;
            Settings["volume"] = Clamp(_item.Number("Volume") * 100, 0, 100, 100);
            if (_item.Text("StartTime") is { Length: > 0 } start && start is not ("0" or "00:00:00") || _item.Number("StartTime") > 0) Differs("The video starts at its beginning.");
        }
        var file = _item.Text("FilePath") ?? "";
        if (file.Contains("[[redacted:", StringComparison.Ordinal)) NeedsYou($"Choose the {name} again. Its address contained private information.");
        else if (Uri.TryCreate(file, UriKind.Absolute, out var address) && address.Scheme is "http" or "https" && !HasTextCodes(file)) Settings["url"] = file;
        else if (FileName(file) is { Length: > 0 } own) NeedsYou($"Choose the {name} again in the overlay: {own}");
        else NeedsYou($"Choose the {name} in the overlay.");
    }

    private void OwnWidget()
    {
        if (!HasOwnCode)
        {
            None("It has no code of its own, so there is nothing to show.");
            return;
        }
        Target = Code;
        NeedsYou("It is your own code, made for the other bot. Read and approve it in the widget editor, change what does not work in Cuebot, then show the layer.");
        if (new[] { "Width", "Height", "XPosition", "YPosition" }.Any(f => _item.Number(f) > 0)) Differs("The layer fills the whole overlay. Place your code inside it.");
    }

    private const string TooMuchCode = "The widget code is larger than 5 MB. Shorten it before importing again.";

    private static bool TooLarge(SourceFields fields, string data) =>
        new[] { "Head", "HTML", "CSS", "Javascript" }.Sum(key => Encoding.UTF8.GetByteCount(fields.Text(key) ?? ""))
        + Encoding.UTF8.GetByteCount(data) + 3 > WidgetCode.MaxBytes;

    /// <summary>A page of the source that nobody changed holds only the places where the widgets go.</summary>
    public static bool HasPageCode(SourceFields page) => !TooLarge(page, "{}") && (
        !string.IsNullOrWhiteSpace(page.Text("Head"))
        || new[] { "HTML", "CSS", "Javascript" }.Any(p => page.Text(p)?.Trim() is { Length: > 0 } text && text != "{" + p + "}"));

    /// <summary>What an overlay page is told, besides the reason of the list.</summary>
    public static IEnumerable<string> PageNotes(SourceFields page)
    {
        yield return "The overlay is 1920 by 1080. Change its size if your page had another one.";
        yield return "Add the new address of the overlay to your streaming program.";
        if (TooLarge(page, "{}")) yield return TooMuchCode;
        else if (HasPageCode(page)) yield return "The page had code of its own. It is kept as a hidden layer. It does not run until you read and approve it in the widget editor.";
    }

    /// <summary>What the saved code gets where it names a setting between braces.</summary>
    public JsonObject OwnValues()
    {
        var values = new JsonObject();
        foreach (var (name, value) in _item.Concat(_item.Map("Properties")))
        {
            if (name is "HTML" or "CSS" or "Javascript" or "OldCustomHTML" or "ID" or "FilePath") continue;
            JsonNode? node = value.Kind switch
            {
                SourceValueKind.Text => value.Text,
                SourceValueKind.Flag => value.Flag,
                SourceValueKind.Integer => value.Integer,
                SourceValueKind.Decimal => double.IsFinite(value.Number!.Value) ? value.Number : null,
                _ => null,
            };
            if (node is null) continue;
            values[name] = node;
            // Next to a widget of Cuebot this code is only a hidden copy: a setting in it does nothing.
            if (Target == Code) SourceReads.Mark(_item, name);
        }
        return values;
    }

    // ---- widgets -----------------------------------------------------------------------------------------------------

    private void TimerWidget()
    {
        var seconds = _item.Number("InitialAmount");
        if (!double.IsFinite(seconds) || seconds is < 1 or > int.MaxValue)
        {
            None("Its starting time could not be read.");
            return;
        }
        Target = "subathon";
        Settings["title"] = "";
        Style("timeSize", "timeColor", 16, 300);
        Settings["align"] = Align();
        Timer = new SubathonTimer
        {
            InitialSeconds = seconds, RemainingSeconds = seconds, AddWhilePaused = _item.Flag("AllowAdjustmentWhilePaused"), Values = Values(),
        };
        Differs("The timer waits until you start it, for example with a step in an action.");
        if (_item.Number("MaxAmount") > 0) Differs("The longest time left is not limited. Cuebot limits how long a timer runs in total: set that yourself.");
        if (_item.Flag("DisableOnCompletion")) Differs("It stays on the overlay when the time is up.");
    }

    private void GoalWidget()
    {
        var steps = _item.List("Segments").Select(s => (Name: MoveTexts.Line(s.Fields.Text("Name")), Points: s.Fields.Number("Amount"))).Where(s => double.IsFinite(s.Points) && s.Points > 0).ToList();
        if (steps.Count == 0)
        {
            None("It has no goal amount.");
            return;
        }
        // Each amount counts from the last one, unless they were saved as totals.
        if (_item.Integer("SegmentType") == 0)
            for (var i = 1; i < steps.Count; i++) steps[i] = steps[i] with { Points = steps[i].Points + steps[i - 1].Points };
        if (steps.Any(s => !double.IsFinite(s.Points)))
        {
            None("The goal amounts add up to a number that is too large.");
            return;
        }
        var start = _item.Number("StartingAmountCustom") is var n && double.IsFinite(n) && n > 0 ? n : 0;
        switch (_item.Choice("GoalType")?.Number ?? 0)
        {
            case 0:
                Target = "goalladder";
                Ladder = new GoalLadder { Points = start, Steps = SubathonService.SortSteps(steps.Select((s, i) => new GoalStep
                {
                    Name = s.Name.Length > 0 ? s.Name : "Goal " + (i + 1).ToString(CultureInfo.InvariantCulture), Points = s.Points,
                })), Values = Values() };
                Settings["flash"] = true;
                Style("textSize", "textColor", 8, 80);
                break;
            case 2 or 3:
                var followers = _item.Choice("GoalType")!.Number == 2;
                Target = "goal";
                Settings["type"] = followers ? "follower" : "subscriber";
                Settings["title"] = steps[^1].Name.Length > 0 ? steps[^1].Name : followers ? "Follower goal" : "Subscriber goal";
                Settings["measure"] = "count";
                Settings["period"] = "total";
                Settings["goal"] = steps[^1].Points;
                if (start > 0) Settings["start"] = start;
                Style("textSize", "textColor", 8, 60);
                if (steps.Count > 1) Differs("Cuebot's goal has one amount. The last one was used.");
                Differs("The goal counts all platforms, from what Cuebot has seen. Check the number and set what was counted before.");
                break;
            case 1:
                None("Cuebot has no goal that follows a counter.");
                return;
            default:
                None("Cuebot cannot tell what this goal counts.");
                return;
        }
        Paint("ProgressColor", "barColor", "barColor2");
        Paint("GoalColor", "trackColor");
        if (_item.Map("ResetTracker").Number("Amount") > 0) Differs("It went back to 0 by itself. In Cuebot you reset it.");
    }

    private void LabelWidget()
    {
        var shown = _item.Map("Displays").Select(d => d.Value.Fields).Where(f => f.Flag("IsEnabled")).ToList();
        var usable = shown.Select(f => (Fields: f, Kind: LabelKind(f.Choice("Type")))).FirstOrDefault(d => d.Kind is not null);
        if (usable.Kind is not { } kind)
        {
            None(shown.Count == 0 ? "It shows nothing."
                : shown.Any(f => f.Choice("Type") is null or { IsUncertain: true } or { Number: 9 or 10 or 11 }) ? "Older versions saved this label under another number, so Cuebot cannot tell what it shows. Add a label in Cuebot."
                : "Cuebot has no label for this.");
            return;
        }
        Target = "label";
        var (show, before, after, exact) = LabelFormat(usable.Fields.Text("Format") ?? "", kind.Show);
        (Settings["type"], Settings["show"], Settings["prefix"], Settings["suffix"]) = (kind.Type, show, before, after);
        if (show == "count") Settings["period"] = "total";
        Style("fontSize", "textColor", 10, 120);
        Paint("FontColor", "valueColor");
        Settings["fontWeight"] = _item.Flag("Bold") ? "700" : "400";
        Settings["align"] = Align();
        Settings["shadow"] = Colour(_item, "ShadowColor") is not null;
        if (shown.Count > 1) Differs("It showed several texts in turn. Cuebot's label shows one: add a label for each of the others.");
        if (!exact) Differs("Its text is put together in another way. Check the words around the name.");
        if (show == "count") Differs("The number comes from what Cuebot has seen. Check it.");
    }

    /// <summary>9, 10 and 11 had other meanings in older versions. They are never guessed.</summary>
    private static (string Type, string Show)? LabelKind(SourceChoice? type) => type is null or { IsUncertain: true } ? null : type.Number switch
    {
        2 => ("follower", "latest"),
        3 => ("follower", "count"),
        4 => ("subscriber", "latest"),
        5 => ("subscriber", "count"),
        6 => ("raid", "latest"),
        7 => ("tip", "latest"),
        8 => ("cheer", "latest"),
        _ => null,
    };

    /// <summary>"Newest: {Username}!" is the words before, the name, and the words after.</summary>
    private static (string Show, string Before, string After, bool Exact) LabelFormat(string format, string show)
    {
        if (HasTextCodes(format) || format.Contains('<', StringComparison.Ordinal)) return (show, "", "", false);
        int open = format.IndexOf('{', StringComparison.Ordinal), close = format.LastIndexOf('}');
        if (open < 0 || close < open) return (show, "", "", format.Trim().Length == 0);
        var middle = format[open..(close + 1)];
        var both = middle.Contains("{Username}", StringComparison.Ordinal) && middle.Contains("{Amount}", StringComparison.Ordinal);
        return (both && show == "latest" ? "latestAmount" : show, format[..open], format[(close + 1)..],
            middle == (show == "count" ? "{Amount}" : "{Username}") || middle == "{Username} - {Amount}" && show == "latest");
    }

    private void BossWidget()
    {
        Target = "hypeboss";
        Settings["startHp"] = Math.Max(1, Whole("BaseHealth", 1000));
        Settings["hpIncrease"] = Whole("KillBonusHealth");
        Settings["selfHeal"] = _item.Number("SelfHealingMultiplier") > 0;
        var subs = Tiers("TwitchSubscriptionsAmount");
        Settings["perFollow"] = Amount("FollowAmount");
        Settings["perSub"] = subs.Count > 0 ? subs[0] : 0;
        Settings["perBit"] = Amount("TwitchBitsAmount");
        Settings["perDollar"] = Amount("DonationAmount");
        Settings["perRaider"] = Amount("RaidPerViewAmount");
        Style(null, "textColor", 0, 0);
        Paint("HealthColor", "hpColor", "hpColor2");
        Paint("BackgroundColor", "background");
        Paint("DamageColor", "damageColor");
        if (Amount("RaidAmount") > 0) Differs("A raid does damage for each viewer only.");
        if (subs.Distinct().Count() > 1) Differs("All subs do the damage of tier 1.");
        if (Amount("YouTubeSuperChatAmount") != Amount("DonationAmount")) Differs("Super Chats do the same damage as tips.");
        if (Amount("KickKicksAmount") != Amount("TwitchBitsAmount")) Differs("Kicks do the same damage as bits.");
        if (_item.Number("OverkillBonusHealthMultiplier") > 0) Differs("Damage that is left over does not make the next boss stronger.");
        Other();
    }

    private void ChatWidget()
    {
        Target = "chatbox";
        Settings["direction"] = _item.Flag("AddMessagesToTop") ? "top" : "bottom";
        Settings["hideAfter"] = Clamp(_item.Number("MessageRemovalTime"), 0, 3600, 0);
        Settings["showPronouns"] = _item.Flag("DisplayAlejoPronouns");
        Settings["hideCommands"] = _item.Flag("HideExclamationMessages");
        Settings["showPlatform"] = _item.Flag("ShowPlatformBadge");
        Settings["showBadges"] = _item.Flag("ShowRoleBadge") || _item.Flag("ShowSubscriberBadge") || _item.Flag("ShowSpecialtyBadge");
        Settings["showAlerts"] = false;
        Settings["ignoredUsers"] = string.Join(", ", _item.List("UsernamesToIgnore").Select(v => MoveTexts.Line(v.Text)).Where(n => n.Length > 0));
        Style("fontSize", "textColor", 10, 48);
        Paint("BackgroundColor", "background");
        if (_item.Number("MessageDelayTime") > 0) Differs("Messages show at once, without a delay.");
        if (_item.Flag("IgnoreSpecialtyExcludedUsers")) Differs("Viewers you left out everywhere are shown, unless you add their names to the widget.");
        if (_item.List("ApplicableStreamingPlatforms") is { Count: > 0 } only && !only.Any(p => p.Number == StepChecks.AllPlatforms)) Differs("The chat box shows the chat of every platform you connect.");
    }

    private void CreditsWidget()
    {
        Target = "credits";
        var header = _item.Map("Header");
        Title(header);
        Settings["loop"] = _item.Flag("RunEndlessly");
        Style("nameSize", "textColor", 10, 100);
        if (Colour(header, "FontColor") is { } colour) Settings["headingColor"] = colour;
        if (_item.List("Sections").Any(s => s.Fields.Choice("Type") is null or { IsUncertain: true } or { Number: 60 })) Differs("Older versions saved a part of these credits under another number, so Cuebot cannot tell what it showed.");
        if (_item.List("Sections").Any(s => s.Fields.Choice("Type") is { Number: not (10 or 20 or 21 or 22 or 23 or 24 or 40 or 60 or 200) }))
            Differs("Cuebot's credits show subs, followers, tips, merch, cheers, Kicks and raiders. The other parts stay behind.");
        Differs("Set the speed yourself: the other bot measured it in another way.");
    }

    private void EventWidget()
    {
        Target = "eventlist";
        Settings["showFollower"] = _item.Flag("Follows");
        Settings["showSubscriber"] = _item.Flag("TwitchSubscriptions") || _item.Flag("YouTubeMemberships") || _item.Flag("KickSubscriptions");
        Settings["showTip"] = _item.Flag("Donations");
        Settings["showCharity"] = _item.Flag("Donations");
        Settings["showCheer"] = _item.Flag("TwitchBits");
        Settings["showRaid"] = _item.Flag("Raids");
        Settings["showSuperchat"] = _item.Flag("YouTubeSuperChats");
        Settings["showKicks"] = _item.Flag("KickKicks");
        Settings["showJewels"] = _item.Flag("YouTubeJewels");
        Settings["showMerch"] = false;
        Settings["showRedemption"] = _item.Flag("ChannelPoints");
        Settings["maxItems"] = Clamp(_item.Number("TotalToShow"), 1, 25, 6);
        Settings["direction"] = _item.Flag("AddToTop") ? "top" : "bottom";
        Style("fontSize", "textColor", 10, 48);
        Paint("BackgroundColor", "background");
        if (new[] { "TwitchPowerUps", "Streamloots", "Patreon", "VeloraSubscriptions", "VPZoneSubscriptions", "VeloraCheered", "VPZoneCheered", "JoystickSubscriptions", "RazoSubscriptions", "JoystickTipped", "RazoGift" }.Any(f => _item.Flag(f)))
            Differs("Some of its events do not exist in Cuebot's list.");
        Differs("Cuebot writes the lines of the list itself.");
    }

    private void LeaderWidget()
    {
        if (_item.Choice("LeaderboardType")?.Number != 2)
        {
            None("Cuebot's top list ranks spending only. It cannot rank watch time, balances or subs.");
            return;
        }
        Target = "topspenders";
        Settings["period"] = _item.Choice("TwitchBitsDataRange")?.Number switch { 0 => "day", 1 => "week", 2 => "month", 3 => "year", _ => "alltime" };
        Settings["platform"] = "Twitch";
        Settings["count"] = Clamp(_item.Number("TotalToShow"), 1, 10, 3);
        Title(_item.Map("Header"));
        Style("fontSize", "textColor", 10, 120);
        Settings["align"] = Align();
        Settings["shadow"] = Colour(_item, "ShadowColor") is not null;
        if (_item.Number("TotalToShow") > 10) Differs("Cuebot shows 10 people at most.");
        Differs("It ranks all spending on Twitch, not bits alone, and starts with what Cuebot has seen.");
    }

    private void EmoteWidget()
    {
        Target = "emoterain";
        var style = _item.Choice("AnimationType")?.Number;
        Settings["style"] = style == 1 ? "float" : "rain";
        Settings["perMessage"] = Clamp(_item.Number("PerEmoteShown"), 1, 20, 3);
        Settings["size"] = Clamp(_item.Number("EmoteWidth"), 16, 256, 64);
        Settings["duration"] = Clamp(_item.Number("Duration"), 1, 20, 5);
        Settings["alertBursts"] = false;
        Settings["command"] = "";
        if (style is not (0 or 1)) Differs("Cuebot does not have this movement. The emotes fall like rain.");
        if (_item.Number("ComboCount") > 0) Differs("Emotes show at once, not only after several in a row.");
    }

    private void PollWidget()
    {
        bool polls = _item.Flag("UseWithTwitchPolls"), predictions = _item.Flag("UseWithTwitchPredictions");
        if (!polls && !predictions)
        {
            None("It showed no Twitch polls or predictions, and Cuebot has none of its other uses.");
            return;
        }
        Target = "poll";
        Settings["source"] = "twitch";
        Settings["show"] = polls && predictions ? "both" : polls ? "poll" : "prediction";
        Style("textSize", "textColor", 10, 60);
        Paint("BackgroundColor", "background");
        Paint("BarColor", "barColor");
        if (_item.Flag("UseRandomColors")) Differs("The bars have fixed colours.");
        if (_item.Flag("UseWithTriviaGameCommand") || _item.Flag("UseWithBetGameCommand")) Differs("It does not show trivia and bets.");
    }

    /// <summary>The other bot showed names only, each in a box of the saved size.</summary>
    internal static double QueueRows(SourceFields item) => Math.Floor(Clamp(item.Number("TotalToShow"), 1, 50, 5));

    private void QueueWidget()
    {
        Target = "viewerqueue";
        foreach (var text in new[] { "title", "joinText", "closedText", "moreText" }) Settings[text] = "";
        foreach (var extra in new[] { "showNumbers", "showTotal", "showPlatform" }) Settings[extra] = false;
        Settings["maxItems"] = QueueRows(_item);
        Style("textSize", "textColor", 10, 120);
        Settings["bold"] = _item.Flag("Bold");
        Settings["align"] = Align();
        Settings["radius"] = 0;
        Paint("ShadowColor", "shadowColor");
        Paint("BackgroundColor", "background");
        Paint("BorderColor", "borderColor");
        Differs("The names are in one box, without pictures of the viewers.");
    }

    // ---- settings that many share ------------------------------------------------------------------------------------

    private void Style(string? size, string colour, int least, int most)
    {
        if (Font(_item) is { } font) Settings["fontFamily"] = font;
        if (size is not null && _item.Number("FontSize") > 0) Settings[size] = Clamp(_item.Number("FontSize"), least, most, least);
        Paint("FontColor", colour);
    }

    private void Paint(string field, params string[] settings)
    {
        if (Colour(_item, field) is not { } colour) return;
        foreach (var setting in settings) Settings[setting] = colour;
    }

    private void Title(SourceFields header)
    {
        var title = MoveTexts.Line(header.Text("Text"));
        if (HasTextCodes(title)) Differs("Its title has text codes. Cuebot's widget does not fill those in, so its own title is used.");
        else Settings["title"] = title;
    }

    private EventValues Values()
    {
        var values = new EventValues
        {
            Follow = Amount("FollowAmount"), RaidEach = Amount("RaidAmount"), RaidPerViewer = Amount("RaidPerViewAmount"),
            Per100Bits = Amount("TwitchBitsAmount") * 100, Per100Kicks = Amount("KickKicksAmount") * 100, PerCurrencyUnit = Amount("DonationAmount"),
        };
        var twitch = _item.Map("TwitchSubscriptionsAmount");
        (values.TwitchTier1, values.TwitchTier2, values.TwitchTier3) = (Good(twitch.Number("1")), Good(twitch.Number("2")), Good(twitch.Number("3")));
        var superChats = Amount("YouTubeSuperChatAmount");
        if (superChats != values.PerCurrencyUnit) values.MoneyBySource["YouTube"] = superChats;
        (values.YouTubeMembership, values.KickSub) = (One("YouTubeMembershipsAmount", "YouTube memberships"), One("KickSubscriptionsAmount", "Kick subs"));
        Other();
        return values;

        double One(string field, string name)
        {
            var amounts = Tiers(field);
            if (amounts.Distinct().Count() > 1) Differs($"All {name} count the same. The first amount was used.");
            return amounts.Count > 0 ? amounts[0] : 0;
        }
    }

    private void Other()
    {
        if (new[] { "VeloraCheeredAmount", "VPZoneCheeredAmount", "JoystickTippedAmount", "RazoGiftAmount", "JoystickSubscriptionAmount", "RazoSubscriptionAmount" }.Any(f => Amount(f) > 0)
            || Tiers("VeloraSubscriptionsAmount").Concat(Tiers("VPZoneSubscriptionsAmount")).Any(a => a > 0))
            Differs("Events of platforms that Cuebot does not know do not count.");
    }

    private List<double> Tiers(string field) => [.. _item.Map(field).OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => Good(p.Value.Number ?? 0))];

    private double Amount(string field) => Good(_item.Number(field));

    private static double Good(double amount) => double.IsFinite(amount) && amount > 0 ? Math.Min(amount, 1e9) : 0;

    private long Whole(string field, long missing = 0) => _item[field]?.Number is { } number && double.IsFinite(number) && number > 0 ? (long)Math.Min(number, 1e12) : missing;

    private static double Clamp(double value, double least, double most, double missing) =>
        double.IsFinite(value) && value > 0 ? Math.Round(Math.Clamp(value, least, most), 2) : missing;

    private string Align()
    {
        var align = _item.Choice("TextAlignment")?.Number;
        if (align == 3) Differs("Its text was stretched to both sides. In Cuebot it starts on the left.");
        return align switch
        {
            2 => "right",
            3 => "left",
            // Without a width the box was as wide as its text, so its middle is what stays in place.
            0 when _item.Number("Width") > 0 || !WidgetPlace.IsCentred(_item) => "left",
            _ => "center",
        };
    }

    private static string? Font(SourceFields item) => item.Text("FontName")?.Trim() is { Length: > 0 and < 65 } font && FontName().IsMatch(font) ? font : null;

    private static string? Colour(SourceFields item, string field) => item.Text(field)?.Trim() is { Length: > 0 and < 40 } colour && ColourText().IsMatch(colour) ? colour : null;

    internal static bool HasTextCodes(string text) => TextCode().IsMatch(text);

    /// <summary>The name only: the folders of the streamer's PC are nobody's business.</summary>
    private static string FileName(string path) => MoveTexts.Line(path[(path.LastIndexOfAny(['/', '\\']) + 1)..]);

    [GeneratedRegex(@"^[\p{L}\p{Nd} ._-]+$", RegexOptions.CultureInvariant)]
    private static partial Regex FontName();

    [GeneratedRegex(@"^(#[0-9A-Fa-f]{3,8}|[A-Za-z]+|(rgb|hsl)a?\([0-9., %]+\))$", RegexOptions.CultureInvariant)]
    private static partial Regex ColourText();

    [GeneratedRegex(@"\$\p{L}", RegexOptions.CultureInvariant)]
    private static partial Regex TextCode();
}

/// <summary>Where a widget of the source is on an overlay of 1920 by 1080.</summary>
internal sealed record WidgetPlace(double X, double Y, double Width, double Height, string? Note)
{
    public const int CanvasWidth = 1920, CanvasHeight = 1080;
    private const int Pixels = 2, Random = 3;
    private const string WholePage = "It fills the whole overlay in Cuebot, whatever its place and size were.";

    /// <summary>The saved place is the middle of the widget, in percent.</summary>
    public static bool IsCentred(SourceFields item) => (item.Choice("PositionType")?.Number ?? 0) is not (Pixels or Random);

    public static WidgetPlace For(SourceFields item, string target)
    {
        // These draw over the whole page and place things themselves.
        if (target is WidgetPlan.Code or "credits" or "emoterain")
        {
            string[] own = ["Width", "Height", "XPosition", "YPosition", "XMaximum", "YMaximum"];
            var had = target != WidgetPlan.Code && own.Any(f => item.Number(f) > 0);
            if (had) SourceReads.Same(item, [.. own, "PositionType"]);
            return new(0, 0, CanvasWidth, CanvasHeight, had ? WholePage : null);
        }
        var (width, height) = target switch
        {
            "label" => (700, 70),
            "goal" => (700, 110),
            "goalladder" => (620, 280),
            "eventlist" => (380, 420),
            "topspenders" => (520, 260),
            "subathon" => (640, 200),
            "hypeboss" => (640, 140),
            "poll" => (560, 380),
            "viewerqueue" => (380, 60),
            "chatbox" => (480, 600),
            OverlayLayerTypes.Video => (640, 360),
            OverlayLayerTypes.Image => (400, 300),
            _ => (600, 120),
        };
        var isWheel = target == "wheel";
        double w = isWheel ? Size("Size", 720) : Size("Width", width), h = isWheel ? w : Size("Height", height), x = At("XPosition"), y = At("YPosition");
        // The saved height is that of one name.
        if (target == "viewerqueue") h = Math.Min(h * WidgetPlan.QueueRows(item), OverlayStore.MaxSize);
        if (IsCentred(item)) return new(Math.Round(CanvasWidth * x / 100 - w / 2), Math.Round(CanvasHeight * y / 100 - h / 2), w, h, null);
        var random = item.Choice("PositionType")!.Number == Random;
        return new(x, y, w, h, random ? "It was somewhere else each time. In Cuebot it stays in one place." : null);

        double Size(string field, double missing) => item.Number(field) is var size && double.IsFinite(size) && size >= 1 ? Math.Min(size, OverlayStore.MaxSize) : missing;
        double At(string field) => item.Number(field) is var at && double.IsFinite(at) ? Math.Clamp(at, -OverlayStore.MaxSize, OverlayStore.MaxSize) : 0;
    }
}
