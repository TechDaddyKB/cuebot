using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Desktop.Hotkeys;
using Cuebot.Core.Events;
using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Core.Transfer.Profile.Import;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ImportStartTests
{
    [Fact]
    public async Task Every_saved_event_gets_its_catalog_triggers_or_a_reason()
    {
        await using var w = new ImportWorld();
        var rows = ProfileDestinationCatalog.Default.ByArea[DestinationArea.Event];
        foreach (var row in rows)
            w.Source.AddCommand("EventCommandModel", 2, new() { ["Name"] = row.Key, ["EventType"] = int.Parse(row.Key.Split(':')[0]) }, [Say("$username")]);
        var plan = (await w.ImportAsync()).Plan;
        foreach (var row in rows)
        {
            var action = w.Host.Action(row.Key);
            var item = plan.Items.Single(i => i.Name == row.Key);
            Assert.False(action.Enabled);
            Assert.Equal(row.Targets.Select(t => t.Id).Where(id => id != "twitch.giftSub"), action.Triggers.Select(t => t.Type));
            if (!action.Triggers.Any(t => t.Enabled)) Assert.NotEmpty(item.KeptOff);
        }
        Assert.DoesNotContain("Imported", JsonSerializer.Serialize(new TriggerDefinition()));
        Assert.False((await w.ImportAsync()).Plan.HasChanges);
    }

    private sealed class Events : ITriggerProvider
    {
        public IEnumerable<ITriggerType> GetTriggers() => new[] { "twitch.sub", "twitch.follow", "twitch.rewardRedemption", "webhook.custom" }
            .Select(id => new EventTriggerType(id, "Test", id, id)).Append(new("kick.kicksGifted", "Test", "Kicks", "kick.kicksGifted",
                [new("minKicks", "Minimum", ParameterKind.Number), new("maxKicks", "Maximum", ParameterKind.Number)],
                (e, s, _) => e.Args["kicks"] is int kicks && kicks >= s.GetDouble("minKicks") && kicks <= s.GetDouble("maxKicks")));
    }

    private static ActionEngine Enable(ImportWorld w)
    {
        w.Host.Edit(p => p.Actions.ForEach(a =>
        {
            a.Enabled = true;
            StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
        }));
        return w.Host.Get<ActionEngine>();
    }

    [Fact]
    public async Task Follow_runs_once_for_each_actor_and_the_first_configured_command_wins()
    {
        await using var w = new ImportWorld(s => s.AddSingleton<ITriggerProvider, Events>());
        foreach (var name in new[] { "First", "Second" })
            w.Source.AddCommand("EventCommandModel", 2, new() { ["Name"] = name, ["EventType"] = 210 }, [SourceFixture.Step("WaitActionModel", 7, new() { ["Amount"] = "0" })]);
        var plan = (await w.ImportAsync()).Plan;
        Assert.NotEmpty(plan.Items.Single(i => i.Name == "Second").KeptOff);
        var engine = Enable(w);
        BotEvent Follow(string id) => new("twitch.follow", new Dictionary<string, object?> { ["userId"] = id });
        Assert.True(await Assert.Single(engine.Dispatch(Follow("1"))));
        Assert.Empty(engine.Dispatch(Follow("1")));
        Assert.True(await Assert.Single(engine.Dispatch(Follow("2"))));
    }

    [Fact]
    public async Task Reward_id_and_words_and_single_best_amount_are_kept()
    {
        await using var w = new ImportWorld(s => s.AddSingleton<ITriggerProvider, Events>());
        var reward = Guid.NewGuid().ToString();
        w.Source.AddCommand("TwitchChannelPointsCommandModel", 7, new() { ["Name"] = "Prize", ["ChannelPointRewardID"] = reward }, [Save("$rewardname $message $arg1text")]);
        foreach (var (name, min, max) in new[] { ("Wide", 1, 15), ("Narrow", 4, 9), ("Exact", 5, 5), ("Tie", 5, 5) })
            w.Source.AddCommand("KickKicksCommandModel", 15, new() { ["Name"] = name, ["StartingAmount"] = min, ["EndingAmount"] = max }, [Save(name)]);
        await w.ImportAsync();
        var engine = Enable(w);
        BotEvent Redeem(string id) => new("twitch.rewardRedemption", new Dictionary<string, object?> { ["rewardId"] = id, ["rewardTitle"] = "Tea", ["userInput"] = "$date please" });
        Assert.Empty(engine.Dispatch(Redeem("Tea")));
        Assert.True(await Assert.Single(engine.Dispatch(Redeem(reward))));
        Assert.Equal("Tea $date please $date", w.Host.Globals.Get("output"));
        foreach (var (amount, expected) in new[] { (1, "Wide"), (5, "Exact"), (9, "Narrow") })
        {
            Assert.True(await Assert.Single(engine.Dispatch(new("kick.kicksGifted", new Dictionary<string, object?> { ["kicks"] = amount }))));
            Assert.Equal(expected, w.Host.Globals.Get("output"));
        }
    }

    [Fact]
    public async Task A_reward_that_was_made_again_is_known_by_its_name()
    {
        await using var w = new ImportWorld(s => s.AddSingleton<ITriggerProvider, Events>());
        var (tea, coffee) = (Guid.NewGuid().ToString(), Guid.NewGuid().ToString());
        w.Source.AddCommand("TwitchChannelPointsCommandModel", 7, new() { ["Name"] = "Tea", ["ChannelPointRewardID"] = tea }, [Save("tea")]);
        w.Source.AddCommand("TwitchChannelPointsCommandModel", 7, new() { ["Name"] = "Coffee", ["ChannelPointRewardID"] = coffee }, [Save("coffee")]);
        await w.ImportAsync();
        var engine = Enable(w);
        // The last one has the ID of one command and the title of the other: the ID decides.
        foreach (var (id, title, expected) in new[] { ("new", "tea", "tea"), ("new", "Coffee", "coffee"), (coffee, "Tea", "coffee") })
        {
            Assert.True(await Assert.Single(engine.Dispatch(new("twitch.rewardRedemption", new Dictionary<string, object?> { ["rewardId"] = id, ["rewardTitle"] = title }))));
            Assert.Equal(expected, w.Host.Globals.Get("output"));
        }
        Assert.Empty(engine.Dispatch(new("twitch.rewardRedemption", new Dictionary<string, object?> { ["rewardId"] = "new", ["rewardTitle"] = "Water" })));
    }

    private static JsonObject Save(string text) => SourceFixture.Step("SpecialIdentifierActionModel", 12, new()
    {
        ["SpecialIdentifierName"] = "output", ["ReplacementText"] = text, ["MakeGloballyUsable"] = true,
    });

    [Fact]
    public async Task Webhook_has_a_new_address_and_reads_only_its_own_body_fields()
    {
        await using var w = new ImportWorld(s => s.AddSingleton<ITriggerProvider, Events>());
        var old = w.Source.AddCommand("WebhookCommandModel", 10, new()
        {
            ["Name"] = "Hook", ["JSONParameters"] = new JsonArray(new JsonObject { ["JSONParameterName"] = "a/b", ["SpecialIdentifierName"] = "detail" }),
        }, [Save("$detail")]);
        await w.ImportAsync();
        Assert.DoesNotContain(old, w.Host.State(), StringComparison.OrdinalIgnoreCase);
        var trigger = Assert.Single(w.Host.Action("Hook").Triggers);
        Assert.StartsWith("Imported-", trigger.Settings["hookName"]);
        var engine = Enable(w);
        Assert.True(await Assert.Single(engine.Dispatch(new("webhook.custom", new Dictionary<string, object?> { ["body"] = """{"a":{"b":"%user%"}}""", ["user"] = "no" }))));
        Assert.Equal("%user%", w.Host.Globals.Get("output"));
    }

    [Theory]
    [InlineData(60, "isNewUser")]
    [InlineData(240, "isHighlighted")]
    [InlineData(241, "isUserIntro")]
    [InlineData(1033, "isTeam")]
    [InlineData(1093, "communityGift")]
    public void A_shared_trigger_requires_the_right_flag(int number, string flag)
    {
        var start = new ImportedStart { Event = number };
        Assert.False(ImportedEvents.Matches(start, new Dictionary<string, string>(), new() { [flag] = false }));
        Assert.True(ImportedEvents.Matches(start, new Dictionary<string, string>(), new() { [flag] = true }));
    }

    [Fact]
    public async Task An_event_with_a_cooldown_checks_its_rules_before_each_run()
    {
        await using var w = new ImportWorld();
        var id = w.Source.AddCommand("EventCommandModel", 2, new()
        {
            ["Name"] = "Once", ["EventType"] = 53,
            ["Requirements"] = new JsonObject { ["Requirements"] = new JsonArray(Rule("CooldownRequirementModel", new() { ["Type"] = 0, ["IndividualAmount"] = 90 })) },
        }, [Save("$message")]);
        w.AddChat("Reset", "reset", [SourceFixture.Step("CommandActionModel", 20, new() { ["ActionType"] = 10, ["CommandID"] = id })]);
        await w.ImportAsync();
        var engine = Enable(w);
        Assert.True(await Assert.Single(engine.Dispatch(Commands.Chat.Message("first"))));
        Assert.False(await Assert.Single(engine.Dispatch(Commands.Chat.Message("second"))));
        Assert.Equal("first", w.Host.Globals.Get("output"));
        var reset = w.Host.Action("Reset");
        Assert.Equal("commands.setCooldown", Assert.Single(reset.SubActions).Type);
        Assert.True(await engine.RunAsync(reset));
        Assert.True(await Assert.Single(engine.Dispatch(Commands.Chat.Message("third"))));
        Assert.Equal("third", w.Host.Globals.Get("output"));
    }

    [Theory]
    [InlineData(true, "1", false)]
    [InlineData(true, "2", true)]
    [InlineData(true, "3", false)]
    [InlineData(false, "1", false)]
    [InlineData(false, "3", true)]
    public async Task Subscription_rules_use_the_tier_of_the_event(bool exact, string tier, bool expected)
    {
        await using var w = new ImportWorld(s => s.AddSingleton<ITriggerProvider, Events>());
        w.Source.Json["ExplicitUserRoleRequirements"] = exact;
        w.Source.AddCommand("EventCommandModel", 2, new()
        {
            ["Name"] = "Join", ["EventType"] = 220,
            ["Requirements"] = new JsonObject { ["Requirements"] = new JsonArray(Rule("RoleRequirementModel", new() { ["UserRole"] = 600, ["SubscriberTier"] = 2 })) },
        }, [Save("$usersubtier $username")]);
        var plan = (await w.ImportAsync()).Plan;
        Assert.Empty(plan.Items.Single(i => i.Name == "Join").KeptOff);
        var engine = Enable(w);
        Assert.Equal(expected, await Assert.Single(engine.Dispatch(new("twitch.sub", new Dictionary<string, object?> { ["tier"] = tier, ["userName"] = "Sam", ["userId"] = "12" }))));
        if (expected) Assert.Equal("Tier " + tier + " Sam", w.Host.Globals.Get("output"));
    }

    [Fact]
    public async Task A_hotkey_is_off_and_can_be_undone()
    {
        await using var w = new ImportWorld();
        var command = w.AddChat("Keys", "keys", [Say("hi")]);
        w.Source.Json["HotKeys"] = new JsonObject
        {
            ["Keys"] = new JsonObject { ["CommandID"] = command, ["Trigger"] = 0, ["VirtualKey"] = 112, ["Modifiers"] = 6 },
        };
        await w.ImportAsync();
        var service = w.Host.Get<HotkeyService>();
        var hotkey = Assert.Single(service.Hotkeys);
        Assert.Equal(("Ctrl+Shift+F1", false), (hotkey.Gesture, hotkey.Enabled));
        // Using it as the note says is no edit: a newer backup leaves it on, and an undo takes it away.
        hotkey.Enabled = true;
        await service.SaveAsync(hotkey);
        Assert.False((await w.ImportAsync()).Plan.HasChanges);
        Assert.True(Assert.Single(service.Hotkeys).Enabled);
        Assert.Equal(hotkey.Id.ToString(), w.Host.Action("Keys").Triggers.Single(t => t.Type == HotkeyEvents.Pressed).Settings["hotkey"]);
        await w.Host.Import.UndoAsync();
        Assert.Empty(service.Hotkeys);
    }

    [Fact]
    public async Task Undo_keeps_the_hotkey_of_an_action_that_stays()
    {
        await using var w = new ImportWorld();
        var command = w.AddChat("Keys", "keys", [Say("hi")]);
        w.Source.Json["HotKeys"] = new JsonObject { ["Keys"] = new JsonObject { ["CommandID"] = command, ["Trigger"] = 0, ["VirtualKey"] = 112, ["Modifiers"] = 6 } };
        await w.ImportAsync();
        w.Host.Edit(p => p.Actions.Single().Name = "My keys");
        await w.Host.Import.UndoAsync();
        Assert.Single(w.Host.Get<HotkeyService>().Hotkeys);
    }
}
