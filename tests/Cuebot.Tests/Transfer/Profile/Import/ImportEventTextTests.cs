using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Events;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>What an event tells its command: the values each text code prints, and whether it runs at all.</summary>
public sealed class ImportEventTextTests
{
    private sealed class Types(params string[] ids) : ITriggerProvider
    {
        public IEnumerable<ITriggerType> GetTriggers() => ids.Select(id => new EventTriggerType(id, "Test", id, id));
    }

    private static JsonObject Save(string text) => SourceFixture.Step("SpecialIdentifierActionModel", 12, new()
    {
        ["SpecialIdentifierName"] = "output", ["ReplacementText"] = text, ["MakeGloballyUsable"] = true,
    });

    private static async Task<(ImportWorld World, ActionEngine Engine)> Start(int number, string text, params string[] types)
    {
        var w = new ImportWorld(s => s.AddSingleton<ITriggerProvider>(new Types(types)));
        w.Source.AddCommand("EventCommandModel", 2, new() { ["Name"] = "Event", ["EventType"] = number }, [Save(text)]);
        await w.ImportAsync();
        w.Host.Edit(p => p.Actions.ForEach(a =>
        {
            a.Enabled = true;
            StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
        }));
        return (w, w.Host.Get<ActionEngine>());
    }

    private static BotEvent Event(string type, string args) => new(type, args.Split(';', StringSplitOptions.RemoveEmptyEntries)
        .Select(a => a.Split('=', 2)).ToDictionary(a => a[0], a => (object?)a[1]));

    [Theory]
    [InlineData(1150, "kofi.donation", "user=Sam;amount=5;kofiType=Donation;message=hi", "$username $userdisplayname $donationsource $donationmessage", "Sam Sam KoFi hi")]
    [InlineData(1150, "kofi.donation", "user=Sam;amount=5", "$donationsource|$donationmessage|$donationtype", "KoFi||")]
    [InlineData(1153, "kofi.subscription", "user=Sam;tier=Gold", "$kofitiername", "Gold")]
    [InlineData(1152, "kofi.shopOrder", "user=Sam;itemCount=2;item0.variation=Red;item0.quantity=2;item1.variation=Blue", "$kofishopitemname", "Red x2, Blue x1")]
    [InlineData(1100, "streamelements.tip", "user=Sam;amount=5", "$donationsource", "StreamElements")]
    [InlineData(1060, "patreon.pledgeCreated", "user=Sam;tier=Fan", "$username $patreontiername", "Sam Fan")]
    [InlineData(220, "twitch.sub", "userName=sam;userId=1;tier=2000;isGift=False", "$usersubplanname|$usersubpoints|$isprimeupgrade|$isgiftupgrade", "Tier 2|2|False|False")]
    [InlineData(220, "twitch.primePaidUpgrade", "userName=sam;userId=1;tier=1000", "$usersubplanname|$isprimeupgrade", "Tier 1|True")]
    [InlineData(223, "twitch.giftBomb", "userName=sam;userId=1;tier=3000;total=5", "$usersubpoints|$substotalpoints", "6|30")]
    [InlineData(290, "twitch.userWarned", "userName=sam;userId=1;reason=spam", "$warnreason", "spam")]
    [InlineData(1094, "streamloots.alert", "user=Sam;isSubscriptionAlert=true;quantity=3;alertMessage=Yes", "$streamlootsmessage $streamlootspurchasequantity", "Yes 3")]
    [InlineData(1300, "obs.vendorEvent", "eventData={\"new_scene\":\"B\",\"old_scene\":\"A\"}", "$aitumpreviousscene>$aitumscene", "A>B")]
    [InlineData(1320, "obs.vendorEvent", "eventData={\"name\":\"Kick\",\"code\":-5,\"last_error\":\"$date\"}", "$aitumoutputname $aitumcode $aitumlasterror", "Kick -5 $date")]
    [InlineData(1320, "obs.vendorEvent", "eventData=[1]", "$aitumoutputname.", ".")]
    [InlineData(1320, "obs.vendorEvent", "eventData={", "$aitumoutputname.", "$aitumoutputname.")]
    public async Task An_event_fills_in_its_text_codes(int number, string type, string args, string text, string expected)
    {
        var (w, engine) = await Start(number, text, type);
        await using var world = w;
        Assert.Equal([type], w.Host.Action("Event").Triggers.Select(t => t.Type).Intersect([type]));
        Assert.True(await Assert.Single(engine.Dispatch(Event(type, args))));
        Assert.Equal(expected, w.Host.Globals.Get("output"));
    }

    /// <summary>Twitch sends its subscription event to every viewer who gets a gift, and the gift has a command of its own.</summary>
    [Fact]
    public async Task A_gifted_subscription_is_not_a_new_subscriber()
    {
        var (w, engine) = await Start(220, "$username", "twitch.sub");
        await using var world = w;
        Assert.Empty(engine.Dispatch(Event("twitch.sub", "userName=lucky;userId=2;tier=1000;isGift=True")));
        Assert.True(await Assert.Single(engine.Dispatch(Event("twitch.sub", "userName=sam;userId=1;tier=1000;isGift=False"))));
        Assert.Equal("sam", w.Host.Globals.Get("output"));
    }

    [Fact]
    public async Task An_upgrade_after_a_subscription_does_not_thank_the_same_viewer_again()
    {
        var (w, engine) = await Start(220, "$username", "twitch.sub", "twitch.giftPaidUpgrade");
        await using var world = w;
        Assert.True(await Assert.Single(engine.Dispatch(Event("twitch.giftPaidUpgrade", "userName=sam;userId=1;tier=1000"))));
        Assert.Empty(engine.Dispatch(Event("twitch.sub", "userName=sam;userId=1;tier=1000;isGift=False")));
    }

    [Theory]
    [InlineData(null, "5")]
    [InlineData(2, "2")]
    [InlineData(90, "5")]
    public async Task The_warning_before_an_ad_comes_once_at_the_chosen_time(int? minutes, string expected)
    {
        await using var w = new ImportWorld();
        if (minutes is { } m) w.Source.Json["TwitchUpcomingAdCommandTriggerAmount"] = m;
        w.Source.AddCommand("EventCommandModel", 2, new() { ["Name"] = "Event", ["EventType"] = 250 }, [Save("x")]);
        await w.ImportAsync();
        Assert.Equal(expected, Assert.Single(w.Host.Action("Event").Triggers).Settings["minutes"]);
    }

    [Fact]
    public async Task A_plugin_event_listens_to_its_own_plugin_only()
    {
        await using var w = new ImportWorld();
        foreach (var number in Enumerable.Range(1300, 21))
            w.Source.AddCommand("EventCommandModel", 2, new() { ["Name"] = number.ToString(), ["EventType"] = number }, [Save("x")]);
        await w.ImportAsync();
        var triggers = Enumerable.Range(1300, 21).Select(n => Assert.Single(w.Host.Action(n.ToString()).Triggers)).ToArray();
        Assert.All(triggers, t => Assert.True(t.Enabled && t.Type == "obs.vendorEvent" && t.Settings["vendor"].Length > 0));
        Assert.Equal(21, triggers.Select(t => t.Settings["vendorEventType"]).Distinct().Count());
    }

    [Fact]
    public async Task A_message_without_emotes_prints_nothing_for_them_and_an_event_without_a_message_keeps_the_code()
    {
        var (w, engine) = await Start(53, "$messageemotecount|$messageemotes|$messagenoemotes|$messageinmychannel");
        await using var world = w;
        Assert.True(await Assert.Single(engine.Dispatch(Commands.Chat.Message("hello"))));
        Assert.Equal("0||hello|true", w.Host.Globals.Get("output"));
    }

    [Fact]
    public async Task Codes_of_one_event_stay_as_written_in_another()
    {
        var (w, engine) = await Start(210, "$username $kofitiername $messageemotecount", "twitch.follow");
        await using var world = w;
        Assert.True(await Assert.Single(engine.Dispatch(Event("twitch.follow", "userName=sam;userId=1"))));
        Assert.Equal("sam $kofitiername $messageemotecount", w.Host.Globals.Get("output"));
    }

    private static IEnumerable<TextCode> Codes(string text, TextCodeNames own) => TextCodes.Code().Matches(text).Select(m => TextCodes.Read(m, text, own));

    [Theory]
    [InlineData("$username $userfollowage $usercoins $arg1text $streamtitle $quoterandom $messageemotecount")]
    [InlineData("$count(aaa,a)$ $userdisplayname, $allargs")]
    public async Task Everyday_codes_are_no_reason_for_a_warning(string text)
    {
        using var source = new SourceFixture();
        using var profile = await source.ReadAsync();
        Assert.All(Codes(text, new(profile)), c => Assert.Equal(TextCodeStatus.Answered, c.Status));
    }

    [Theory]
    [InlineData("", TextCodeStatus.Answered)]
    [InlineData("$quotetext by $quotegame", TextCodeStatus.Differs)]
    public async Task A_quote_format_of_ones_own_is_named(string format, TextCodeStatus expected)
    {
        using var source = new SourceFixture();
        source.Json["QuotesFormat"] = format;
        using var profile = await source.ReadAsync();
        foreach (var code in new[] { "$quoterandom", "$quote5" })
            Assert.Equal(expected, Assert.Single(Codes(code, new(profile))).Status);
        Assert.Equal(TextCodeStatus.Answered, Assert.Single(Codes("$quotetotal", new(profile))).Status);
    }
}
