using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Chat.Moderation;
using Cuebot.Core.Commands;
using Cuebot.Core.Points;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>
/// The exact value of everything that hurts when it is wrong: who may do what, prices, waits, amounts and limits. Each one
/// with at least two values, and different ones side by side, so that no two fields can be mixed up.
/// </summary>
public sealed class ExactRuleTests
{
    private const string Gems = "c0000000-0000-4000-8000-000000000002";

    private static JsonObject Json(string fields) => JsonNode.Parse("{" + fields.Replace('\'', '"') + "}")!.AsObject();

    private static ImportWorld World()
    {
        var w = new ImportWorld();
        w.Source.Json["Currency"]![Coins]!["Ranks"] = new JsonArray(Json("'Name':'Bud','Amount':10"), Json("'Name':'Boss','Amount':500"));
        w.Source.Json["Currency"]![Gems] = new JsonObject { ["ID"] = Gems, ["Name"] = "Gems", ["SpecialIdentifier"] = "gems", ["ResetInterval"] = 0, ["Ranks"] = new JsonArray(Json("'Name':'Ruby','Amount':20")) };
        w.Source.Json["CooldownGroupAmounts"] = Json("'songs':45,'jokes':130");
        return w;
    }

    private static string Show(CommandRequirement r) => r.Kind switch
    {
        RequirementKind.Cost => $"{r.Cost} {r.Amount} to {r.Maximum} {r.Currency}",
        RequirementKind.Cooldown => $"{r.Cooldown} {r.Seconds} {r.Name}".TrimEnd(),
        RequirementKind.Viewers => $"{r.Amount} viewers in {r.Seconds}{(r.RunForEachViewer ? ", for each" : "")}",
        RequirementKind.Rank => $"{r.Comparison} {r.Name} of {r.Currency}",
        RequirementKind.Roles => string.Join(' ', r.Groups!) + (r.ExactEventTier is { } tier ? $", tier {tier} only" : ""),
        RequirementKind.Argument => $"{r.Name} {r.Input}{(r.Optional ? " or nothing" : "")}",
        _ => r.Kind.ToString(),
    };

    /// <summary>One command for each row, all in one import.</summary>
    private static async Task Rules(ImportWorld w, params (string Type, string Fields, string Expected)[] rows)
    {
        foreach (var (i, row) in rows.Index()) w.AddChat($"Row {i}", $"row{i}", [ImportWorld.Say("x")], [ImportWorld.Rule(row.Type + "RequirementModel", Json(row.Fields))]);
        await w.ImportAsync();
        foreach (var (i, row) in rows.Index())
            Assert.Equal((row.Fields, row.Expected), (row.Fields, string.Join(" + ", (w.Host.Command($"Row {i}").ExtraRules?.Requirements ?? []).Select(Show))));
    }

    [Fact]
    public async Task Prices_waits_ranks_and_numbers_of_viewers()
    {
        await using var w = World();
        await Rules(w,
            ("Currency", $"'CurrencyID':'{Coins}','RequirementType':0,'MinAmount':5,'MaxAmount':50", "Fixed 5 to 0 Coins"),
            ("Currency", $"'CurrencyID':'{Gems}','RequirementType':0,'MinAmount':70,'MaxAmount':700", "Fixed 70 to 0 Gems"),
            ("Currency", $"'CurrencyID':'{Coins}','RequirementType':1,'MinAmount':6,'MaxAmount':60", "Minimum 6 to 0 Coins"),
            ("Currency", $"'CurrencyID':'{Gems}','RequirementType':1,'MinAmount':80,'MaxAmount':800", "Minimum 80 to 0 Gems"),
            ("Currency", $"'CurrencyID':'{Coins}','RequirementType':2,'MinAmount':7,'MaxAmount':77", "Range 7 to 77 Coins"),
            ("Currency", $"'CurrencyID':'{Gems}','RequirementType':2,'MinAmount':12,'MaxAmount':340", "Range 12 to 340 Gems"),
            ("Cooldown", "'Type':0,'IndividualAmount':20,'GroupName':'songs'", "Command 20"),
            ("Cooldown", "'Type':0,'IndividualAmount':75", "Command 75"),
            ("Cooldown", "'Type':1,'IndividualAmount':30,'GroupName':'songs'", "Person 30"),
            ("Cooldown", "'Type':1,'IndividualAmount':95", "Person 95"),
            ("Cooldown", "'Type':2,'IndividualAmount':20,'GroupName':'songs'", "Group 45 songs"),
            ("Cooldown", "'Type':2,'IndividualAmount':20,'GroupName':'jokes'", "Group 130 jokes"),
            ("Cooldown", "'Type':3,'IndividualAmount':20,'GroupName':'songs'", "PersonInGroup 45 songs"),
            ("Cooldown", "'Type':3,'IndividualAmount':20,'GroupName':'jokes'", "PersonInGroup 130 jokes"),
            ("Threshold", "'Amount':3,'TimeSpan':60", "3 viewers in 60"),
            ("Threshold", "'Amount':25,'TimeSpan':11,'RunForEachUser':true", "25 viewers in 11, for each"),
            ("Rank", $"'RankSystemID':'{Coins}','RankName':'Bud','MatchType':0", "AtLeast Bud of Coins"),
            ("Rank", $"'RankSystemID':'{Coins}','RankName':'Boss','MatchType':1", "Equal Boss of Coins"),
            ("Rank", $"'RankSystemID':'{Gems}','RankName':'Ruby','MatchType':2", "AtMost Ruby of Gems"),
            ("Arguments", "'Items':[{'Name':'who','Type':0},{'Name':'count','Type':1,'Optional':true}]", "who Viewer + count WholeNumber or nothing"),
            ("Arguments", "'Items':[{'Name':'size','Type':2,'Optional':true},{'Name':'why','Type':3}]", "size Decimal or nothing + why Text"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Roles_and_subscriber_tiers(bool exact)
    {
        await using var w = World();
        w.Source.Json[CommandRulesImport.ExactRoles] = exact;
        string Up(string all) => exact ? all.Split(' ')[0] : all;
        // Cuebot's tiers mean "this one and higher", so with exact roles only the highest is the same.
        string Tier(string all) => exact ? "Unsupported" : all;
        const string subscribers = "@Subscribers @Moderators @Broadcasters", tier2 = "@Subscribers T2+ @Moderators @Broadcasters", tier3 = "@Subscribers T3 @Moderators @Broadcasters";
        await Rules(w,
            ("Role", "'UserRole':100", ""),
            ("Role", "'UserRole':300", Up("@Followers @Regulars @VIPs @Subscribers @Moderators @Broadcasters")),
            ("Role", "'UserRole':400", Up("@Regulars @VIPs @Subscribers @Moderators @Broadcasters")),
            ("Role", "'UserRole':500", Up("@VIPs @Subscribers @Moderators @Broadcasters")),
            ("Role", "'UserRole':800", Up("@Moderators @Broadcasters")),
            ("Role", "'UserRole':900", "@Broadcasters"),
            ("Role", "'UserRole':600,'SubscriberTier':1", Tier(subscribers)),
            ("Role", "'UserRole':600,'SubscriberTier':2", Tier(tier2)),
            ("Role", "'UserRole':600,'SubscriberTier':3", exact ? BuiltInGroups.SubscribersT3 : tier3.Replace("@Subscribers T3", BuiltInGroups.SubscribersT3, StringComparison.Ordinal)),
            ("Role", "'UserRole':800,'UserRoleList':[300,500]", "@Followers @VIPs"),
            ("Role", "'UserRole':300,'UserRoleList':[400,800]", "@Regulars @Moderators"),
            ("Role", "'UserRole':300,'UserRoleList':[600,800],'SubscriberTier':3", BuiltInGroups.SubscribersT3 + " @Moderators"));
    }

    [Fact]
    public async Task Points_timeouts_volumes_and_cooldowns_of_steps()
    {
        await using var w = World();
        var target = w.AddChat("Target", "target", [ImportWorld.Say("x")]);
        string Points(int mode, string amount, string currency, string more = "") => $"'ActionType':{mode},'Amount':'{amount}','CurrencyID':'{currency}'" + more;
        (string Kind, int Type, string Fields, string Expected)[] rows =
        [
            ("Consumables", 13, Points(0, "5", Coins), "points.add(amount=5, currency=Coins)"),
            ("Consumables", 13, Points(0, "80", Gems), "points.add(amount=80, currency=Gems)"),
            ("Consumables", 13, Points(1, "6", Coins), "points.spend(amount=6, currency=Coins)"),
            ("Consumables", 13, Points(1, "90", Gems), "points.spend(amount=90, currency=Gems)"),
            ("Consumables", 13, Points(2, "7", Coins, ",'Username':'bob'"), "points.add(userName=bob, amount=7, onlyIfPresent=true, currency=Coins)"),
            ("Consumables", 13, Points(2, "70", Gems, ",'Username':'ann','UsersMustBePresent':false"), "points.add(userName=ann, amount=70, onlyIfPresent=false, currency=Gems)"),
            ("Consumables", 13, Points(2, "8", Coins, ",'Username':'bob','UsersMustBePresent':false,'DeductFromUser':true"), "points.transfer(toUserName=bob, amount=8, currency=Coins)"),
            ("Consumables", 13, Points(2, "81", Gems, ",'Username':'ann','UsersMustBePresent':false,'DeductFromUser':true"), "points.transfer(toUserName=ann, amount=81, currency=Gems)"),
            ("Consumables", 13, Points(4, "9", Coins, ",'Username':'bob'"), "points.remove(userName=bob, amount=9, onlyIfPresent=true, currency=Coins)"),
            ("Consumables", 13, Points(4, "91", Gems, ",'Username':'ann','UsersMustBePresent':false"), "points.remove(userName=ann, amount=91, onlyIfPresent=false, currency=Gems)"),
            ("Consumables", 13, Points(3, "10", Coins, ",'UserRoleToApplyTo':800"), "points.changeMany(who=Everyone here now, role=Moderators, currency=Coins, change=Add, amount=10, applyMultipliers=false)"),
            ("Consumables", 13, Points(3, "11", Gems, ",'UserRoleToApplyTo':600"), "points.changeMany(who=Everyone here now, role=Subscribers, currency=Gems, change=Add, amount=11, applyMultipliers=false)"),
            ("Consumables", 13, Points(5, "12", Coins, ",'UserRoleToApplyTo':500"), "points.changeMany(who=Everyone here now, role=VIPs, currency=Coins, change=Remove, amount=12, applyMultipliers=false)"),
            ("Consumables", 13, Points(5, "13", Gems, ",'UserRoleToApplyTo':100"), "points.changeMany(who=Everyone here now, role=Anyone, currency=Gems, change=Remove, amount=13, applyMultipliers=false)"),
            ("Consumables", 13, Points(6, "", Gems), "points.resetAll(currency=Gems)"),
            ("Consumables", 13, Points(7, "", Coins), "points.resetUser(currency=Coins)"),
            ("Moderation", 22, "'ActionType':0,'TargetUsername':'bob','TimeoutAmount':'30','ModerationReason':'Spam'", $"{ModerateSubAction.Id}(action=Time out, user=bob, reason=Spam, duration=30)"),
            ("Moderation", 22, "'ActionType':0,'TargetUsername':'ann','TimeoutAmount':'600','ModerationReason':'Links'", $"{ModerateSubAction.Id}(action=Time out, user=ann, reason=Links, duration=600)"),
            ("Moderation", 22, "'ActionType':1,'TargetUsername':'bob','TimeoutAmount':'30','ModerationReason':'Spam'", $"{ModerateSubAction.Id}(action=Time out, user=bob, reason=Spam, duration=1)"),
            ("Moderation", 22, "'ActionType':3,'TargetUsername':'bob','TimeoutAmount':'30','ModerationReason':'Spam'", $"{ModerateSubAction.Id}(action=Ban, user=bob, reason=Spam)"),
            ("Moderation", 22, "'ActionType':4,'TargetUsername':'ann','ModerationReason':'Sorry'", $"{ModerateSubAction.Id}(action=Unban, user=ann, reason=Sorry)"),
            ("Sound", 3, "'ActionType':0,'FilePath':'a.mp3','VolumeScale':35", "audio.playSound(file=a.mp3, device=, wait=false, volume=35)"),
            ("Sound", 3, "'ActionType':0,'FilePath':'b.mp3','VolumeScale':80,'WaitForFinish':true", "audio.playSound(file=b.mp3, device=, wait=true, volume=80)"),
            ("Wait", 7, "'Amount':'3'", "core.delay(milliseconds=3000)"),
            ("Wait", 7, "'Amount':'0.45'", "core.delay(milliseconds=450)"),
        ];
        foreach (var (i, row) in rows.Index()) w.AddChat($"Row {i}", $"row{i}", [Step(row.Kind + "ActionModel", row.Type, Json(row.Fields))]);
        foreach (var seconds in new[] { "20", "95" })
            w.AddChat("Wait " + seconds, "wait" + seconds, [Step("CommandActionModel", 20, Json($"'ActionType':10,'CommandID':'{target}','Arguments':'{seconds}'"))]);

        await w.ImportAsync();

        foreach (var (i, row) in rows.Index()) Assert.Equal((row.Fields, row.Expected), (row.Fields, ServiceStepTable.Show(Assert.Single(w.Host.Action($"Row {i}").SubActions))));
        foreach (var seconds in new[] { "20", "95" })
        {
            var step = Assert.Single(w.Host.Action("Wait " + seconds).SubActions);
            Assert.Equal(("commands.setCooldown", seconds), (step.Type, step.Parameters["seconds"]));
        }
    }

    [Theory]
    [InlineData(5, 10, 15, 9000, 1, 2, 3, 4, 50, 60, 70, 1, PointsResetEvery.Year)]
    [InlineData(80, 3, 45, 250, 11, 9, 7, 6, 21, 22, 23, 2, PointsResetEvery.Month)]
    [InlineData(6, 60, 20, 777, 40, 30, 20, 10, 90, 80, 65, 3, PointsResetEvery.Week)]
    [InlineData(1, 2, 3, 4, 5, 6, 7, 8, 9, 12, 13, 4, PointsResetEvery.Day)]
    public async Task Every_number_of_a_currency(int amount, int minutes, int silent, int most, int follower, int regular, int subscriber, int moderator, int follow, int subscribe, int raid, int reset, PointsResetEvery every)
    {
        await using var w = World();
        foreach (var (name, value) in new Dictionary<string, int>
        {
            ["AcquireAmount"] = amount, ["AcquireInterval"] = minutes, ["MinimumActiveRate"] = silent, ["MaxAmount"] = most, ["FollowerBonus"] = follower, ["RegularBonus"] = regular,
            ["SubscriberBonus"] = subscriber, ["ModeratorBonus"] = moderator, ["OnFollowBonus"] = follow, ["OnSubscribeBonus"] = subscribe, ["OnHostBonus"] = raid, ["ResetInterval"] = reset,
        }) w.Source.Json["Currency"]![Coins]![name] = value;
        w.Source.Json["Currency"]![Gems]!["AcquireAmount"] = amount + 1000;
        w.Source.Json["Currency"]![Gems]!["AcquireInterval"] = minutes + 1000;

        await w.ImportAsync();

        var (coins, gems) = (w.Host.Points.GetCurrency("Coins")!, w.Host.Points.GetCurrency("Gems")!);
        Assert.Equal((amount, minutes, silent, most), (coins.PresentAmount, coins.PresentIntervalMinutes, coins.ActiveMinutes, coins.MaxBalance));
        Assert.Equal((follow, subscribe, raid), (coins.FollowBonus, coins.SubscriptionBonus, coins.RaidBonus));
        Assert.Equal([("@Followers", follower), ("@Moderators", moderator), ("@Regulars", regular), ("@Subscribers", subscriber)], coins.GroupExtras!.OrderBy(e => e.Key, StringComparer.Ordinal).Select(e => (e.Key, (int)e.Value)));
        Assert.Equal(every, coins.Reset!.Every);
        Assert.Equal([new("Bud", 10), new("Boss", 500)], coins.Ranks!);
        Assert.Equal((amount + 1000, minutes + 1000), (gems.PresentAmount, gems.PresentIntervalMinutes));
        Assert.Equal([new("Ruby", 20)], gems.Ranks!);
    }

    [Theory]
    [InlineData(15, 4, 5, 90, 12)]
    [InlineData(3, 40, 25, 7, 130)]
    public async Task Minutes_and_lines_of_timers_and_hours_of_regulars(int shared, int lines, int one, int two, int hours)
    {
        await using var w = World();
        (w.Source.Json["TimerCommandsInterval"], w.Source.Json["TimerCommandsMinimumMessages"], w.Source.Json["RegularUserMinimumHours"]) = (shared, lines, hours);
        w.Source.Json["CommandGroups"] = Json($"'One':{{'Name':'One','TimerInterval':{one}}},'Two':{{'Name':'Two','TimerInterval':{two}}}");
        foreach (var group in new[] { null, "One", "Two" })
            w.Source.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Timer " + group, ["GroupName"] = group }, [ImportWorld.Say("x")]);

        await w.ImportAsync();

        Assert.Equal([("One", one * 60, 0), ("Timers", shared * 60, lines), ("Two", two * 60, 0)],
            w.Host.Profile.Snapshot.TimerGroups.OrderBy(g => g.Name, StringComparer.Ordinal).Select(g => (g.Name, g.IntervalSeconds, g.MinChatLines)));
        Assert.Equal(hours, w.Host.Get<WatchTimeService>().Settings.RegularHours);
    }

    /// <summary>The source stopped what reached the number, Cuebot what goes over it. A share never counted for a very short message.</summary>
    [Theory]
    [InlineData(70, true, 40, true, "69% of 5, 39% of 5, emotes off")]
    [InlineData(12, false, 25, false, "11 of 0, 24 of 0, emotes 24")]
    [InlineData(55, true, 6, false, "54% of 5, 5 of 0, emotes 5")]
    [InlineData(8, false, 95, true, "7 of 0, 94% of 5, emotes off")]
    [InlineData(0, true, 9, false, "off, 8 of 0, emotes 8")]
    [InlineData(33, true, 0, false, "32% of 5, off, emotes off")]
    public async Task Limits_of_capitals_and_symbols(int capitals, bool capitalShare, int symbols, bool symbolShare, string expected)
    {
        await using var w = new ImportWorld();
        var s = w.Source.Json;
        (s["ModerationCapsBlockCount"], s["ModerationCapsBlockIsPercentage"]) = (capitals, capitalShare);
        (s["ModerationPunctuationBlockCount"], s["ModerationPunctuationBlockIsPercentage"]) = (symbols, symbolShare);
        await w.ImportAsync();
        var rules = w.Host.Get<AutoModService>().Settings;
        Assert.Equal(expected, $"{Show(rules.Capitals)}, {Show(rules.Symbols)}, emotes {(rules.Emotes.Enabled ? rules.Emotes.Limit : "off")}");

        static string Show(CountRule rule) => rule.Enabled ? $"{rule.Limit}{(rule.IsPercent ? "%" : "")} of {rule.MinLength}" : "off";
    }

    /// <summary>Four parts, each with a role of its own. The last one, who may chat, never gave strikes.</summary>
    [Theory]
    [InlineData(300, 400, 500, 600, 0)]
    [InlineData(400, 500, 600, 300, 1)]
    [InlineData(500, 600, 300, 400, 2)]
    [InlineData(600, 300, 400, 500, 3)]
    public async Task Each_part_of_moderation_keeps_its_own_role_and_strikes(int words, int links, int text, int chat, int strikes)
    {
        await using var w = new ImportWorld();
        var s = w.Source.Json;
        s[CommandRulesImport.ExactRoles] = true;
        (s["FilteredWords"], s["BannedWords"], s["ModerationBlockLinks"]) = (new JsonArray("fruit"), new JsonArray("blocked"), true);
        (s["ModerationCapsBlockCount"], s["ModerationPunctuationBlockCount"], s["ModerationPunctuationBlockIsPercentage"], s["ModerationChatInteractiveParticipation"]) = (70, 3, false, 12);
        string[] parts = ["FilteredWords", "BlockLinks", "ChatText", "ChatInteractiveParticipation"];
        int[] roles = [words, links, text, chat];
        foreach (var (i, part) in parts.Index())
        {
            s[$"Moderation{part}ExcemptUserRole"] = roles[i];
            if (i < 3) s[$"Moderation{part}ApplyStrikes"] = i == strikes;
        }
        await w.ImportAsync();
        var r = w.Host.Get<AutoModService>().Settings;
        AutoModRule[][] rules = [[r.Words, r.SevereWords], [r.Links], [r.Capitals, r.Symbols, r.Emotes], [r.WhoMayChat]];
        var groups = new Dictionary<int, string> { [300] = "@Followers", [400] = "@Regulars", [500] = "@VIPs", [600] = "@Subscribers" };
        foreach (var (i, part) in parts.Index())
            Assert.All(rules[i], rule => Assert.Equal((part, groups[roles[i]], i < 3 && i == strikes, true), (part, string.Join(' ', rule.Exempt), rule.Strike, rule.Enabled)));
        Assert.Equal(["fruit"], r.Words.Words);
        Assert.Equal(["blocked"], r.SevereWords.Words);
    }
}
