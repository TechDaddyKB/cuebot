using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Desktop.Hotkeys;
using Cuebot.Core.Events;
using Cuebot.Core.Variables;
using Cuebot.Core.Transfer.Profile.Import;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Triggers of imported commands after the streamer changed them, and events nobody in chat caused.</summary>
public sealed class ImportStartRulesTests
{
    private sealed class Types : ITriggerProvider
    {
        private static double Number(string text) => double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;

        public IEnumerable<ITriggerType> GetTriggers() =>
        [
            new EventTriggerType("twitch.rewardRedemption", "Test", "Reward", "twitch.rewardRedemption", [new("rewardTitle", "Reward")],
                (e, s, _) => s["rewardTitle"].Length == 0 || s["rewardTitle"] == e.Args.GetString("rewardTitle")),
            new EventTriggerType("twitch.cheer", "Test", "Cheer", "twitch.cheer",
                [new("minBits", "Minimum", ParameterKind.Number) { DefaultValue = "1" }, new("maxBits", "Maximum", ParameterKind.Number) { DefaultValue = "0" }],
                (e, s, _) => Number(e.Args.GetString("bits")) is var bits && bits >= Number(s["minBits"]) && (Number(s["maxBits"]) <= 0 || bits <= Number(s["maxBits"]))),
            .. new[] { "twitch.subGift", "twitch.giftBomb", "twitch.giftSub", "twitch.adRun", "youtube.giftMembershipReceived", "youtube.membershipGift", "youtube.messageDeleted", "streamlabs.donation" }
                .Select(id => new EventTriggerType(id, "Test", id, id)),
        ];
    }

    private sealed class Channel : ISourceTextProvider
    {
        public string Platform => "Twitch";
        public Task<IReadOnlyDictionary<string, object?>> ReadAsync(SourceTextQuery query, string user, CancellationToken ct) =>
            Task.FromResult<IReadOnlyDictionary<string, object?>>(new Dictionary<string, object?> { ["broadcastUserName"] = "host", ["broadcastUserId"] = "77" });
    }

    private static ImportWorld World() => new(s => s.AddSingleton<ITriggerProvider, Types>().AddSingleton<ISourceTextProvider, Channel>());

    private static ActionEngine Enable(ImportWorld w)
    {
        w.Host.Edit(p => p.Actions.ForEach(a =>
        {
            a.Enabled = true;
            StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
        }));
        foreach (var command in w.Host.Commands.Snapshot) w.Host.Commands.SetEnabled(command.Id, true);
        return w.Host.Get<ActionEngine>();
    }

    private static JsonObject Save(string text) => SourceFixture.Step("SpecialIdentifierActionModel", 12, new()
    {
        ["SpecialIdentifierName"] = "output", ["ReplacementText"] = text, ["MakeGloballyUsable"] = true,
    });

    private static BotEvent Event(string type, params (string Key, object? Value)[] args) => new(type, args.ToDictionary(a => a.Key, a => a.Value));

    [Fact]
    public async Task A_reward_chosen_again_in_the_trigger_replaces_the_old_reward_id()
    {
        await using var w = World();
        var old = Guid.NewGuid().ToString();
        w.Source.AddCommand("TwitchChannelPointsCommandModel", 7, new() { ["Name"] = "Prize", ["ChannelPointRewardID"] = old }, [Save("$rewardname")]);
        await w.ImportAsync();
        var engine = Enable(w);
        Assert.Empty(engine.Dispatch(Event("twitch.rewardRedemption", ("rewardId", "new"), ("rewardTitle", "Tea"))));
        w.Host.Edit(p => p.Actions.Single().Triggers.Single().Settings["rewardTitle"] = "Tea");
        Assert.True(await Assert.Single(engine.Dispatch(Event("twitch.rewardRedemption", ("rewardId", "new"), ("rewardTitle", "Tea")))));
        Assert.Empty(engine.Dispatch(Event("twitch.rewardRedemption", ("rewardId", old), ("rewardTitle", "Coffee"))));
    }

    [Fact]
    public async Task Amounts_changed_in_the_trigger_count_and_the_smallest_range_still_wins()
    {
        await using var w = World();
        foreach (var (name, min, max) in new[] { ("Wide", 1, 100), ("Narrow", 10, 20) })
            w.Source.AddCommand("TwitchBitsCommandModel", 13, new() { ["Name"] = name, ["StartingAmount"] = min, ["EndingAmount"] = max }, [Save(name)]);
        await w.ImportAsync();
        var engine = Enable(w);
        async Task Cheer(int bits, string? expected)
        {
            var runs = engine.Dispatch(Event("twitch.cheer", ("bits", bits), ("userName", "sam"), ("userId", "1")));
            Assert.Equal(expected is null ? 0 : 1, runs.Count);
            foreach (var run in runs) Assert.True(await run);
            if (expected is not null) Assert.Equal(expected, w.Host.Globals.Get("output"));
        }
        await Cheer(15, "Narrow");
        await Cheer(500, null);
        w.Host.Edit(p =>
        {
            p.Actions.Single(a => a.Name == "Narrow").Triggers.Single().Settings["maxBits"] = "0";
            p.Actions.Single(a => a.Name == "Wide").Triggers.Single().Settings["maxBits"] = "50";
        });
        await Cheer(500, "Narrow");
        await Cheer(15, "Wide");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_key_press_counts_as_the_streamer_for_roles_platform_and_name(bool forModerators)
    {
        await using var w = World();
        var rules = forModerators ? new JsonArray(Rule("RoleRequirementModel", new() { ["UserRole"] = 800 })) : [];
        var command = w.AddChat("Keys", "keys", [Save("$username")], rules, fields: new() { ["Platform"] = 2 });
        w.Source.Json["HotKeys"] = new JsonObject { ["Keys"] = new JsonObject { ["CommandID"] = command, ["Trigger"] = 0, ["VirtualKey"] = 112, ["Modifiers"] = 0 } };
        await w.ImportAsync();
        var engine = Enable(w);
        var hotkey = Assert.Single(w.Host.Get<HotkeyService>().Hotkeys);
        Assert.True(await Assert.Single(engine.Dispatch(Event(HotkeyEvents.Pressed, ("hotkeyId", hotkey.Id.ToString()), ("hotkeyName", hotkey.Name)))));
        Assert.Equal("host", w.Host.Globals.Get("output"));
    }

    [Theory]
    [InlineData("userName", "sam")]
    [InlineData("isAnonymous", true)]
    public async Task A_viewer_or_somebody_unknown_never_counts_as_the_streamer(string key, object value)
    {
        await using var w = World();
        w.Source.AddCommand("EventCommandModel", 2, new()
        {
            ["Name"] = "Mods", ["EventType"] = 1000,
            ["Requirements"] = new JsonObject { ["Requirements"] = new JsonArray(Rule("RoleRequirementModel", new() { ["UserRole"] = 800 })) },
        }, [Save("ran")]);
        await w.ImportAsync();
        var engine = Enable(w);
        Assert.False(await Assert.Single(engine.Dispatch(Event("streamlabs.donation", ("amount", 5), (key, value)))));
        Assert.False(w.Host.Globals.Contains("output"));
    }

    private static async Task<ActionEngine> Gifts(ImportWorld w, int limit, int single, int bundle)
    {
        w.Source.Json["MassGiftedSubsFilterAmount"] = limit;
        foreach (var number in new[] { single, bundle })
            w.Source.AddCommand("EventCommandModel", 2, new() { ["Name"] = number.ToString(), ["EventType"] = number }, [Save("x")]);
        await w.ImportAsync();
        return Enable(w);
    }

    /// <summary>One gift bundle is thanked once: as a bundle above the limit, as single gifts below it.</summary>
    [Theory]
    [InlineData(1, 1, 0, 1)]
    [InlineData(1, 5, 1, 0)]
    [InlineData(3, 2, 0, 2)]
    [InlineData(3, 5, 1, 0)]
    [InlineData(0, 2, 1, 2)]
    public async Task A_twitch_gift_bundle_runs_the_right_commands(int limit, int gifts, int bundles, int singles)
    {
        await using var w = World();
        var engine = await Gifts(w, limit, 222, 223);
        Assert.Equal(bundles, engine.Dispatch(Event("twitch.giftBomb", ("total", gifts), ("communityGiftId", "g"), ("userId", "1"))).Count);
        var ran = 0;
        for (var i = 0; i < gifts; i++)
            ran += engine.Dispatch(Event("twitch.subGift", ("communityGiftId", "g"), ("subBombCount", gifts), ("userId", "1"), ("recipientUserName", "v" + i))).Count;
        Assert.Equal(singles, ran);
        Assert.True(await Assert.Single(engine.Dispatch(Event("twitch.subGift", ("communityGiftId", ""), ("subBombCount", 0), ("userId", "1"), ("recipientUserName", "one")))));
    }

    [Theory]
    [InlineData(1, 5, 1, 0)]
    [InlineData(3, 2, 0, 2)]
    [InlineData(3, 5, 1, 0)]
    [InlineData(0, 2, 1, 0)]
    public async Task Youtube_receipts_of_a_thanked_bundle_stay_quiet(int limit, int gifts, int bundles, int singles)
    {
        await using var w = World();
        var engine = await Gifts(w, limit, 322, 323);
        Assert.Equal(bundles, engine.Dispatch(Event("youtube.membershipGift", ("total", gifts), ("messageId", "g"), ("userId", "giver"))).Count);
        var ran = 0;
        for (var i = 0; i < gifts; i++)
            ran += engine.Dispatch(Event("youtube.giftMembershipReceived", ("giftId", "g"), ("gifterId", "giver"), ("userId", "v" + i), ("userName", "v" + i))).Count;
        Assert.Equal(singles, ran);
    }

    private sealed class HeldClock : TimeProvider
    {
        public Action? Fire { get; private set; }
        public TimeSpan Wait { get; private set; }

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            (Fire, Wait) = (() => callback(state), dueTime);
            return new Held();
        }

        private sealed class Held : ITimer
        {
            public bool Change(TimeSpan dueTime, TimeSpan period) => true;
            public void Dispose() { }
            public ValueTask DisposeAsync() => ValueTask.CompletedTask;
        }
    }

    [Fact]
    public async Task The_end_of_an_ad_still_runs_its_command_after_an_unrelated_edit()
    {
        var clock = new HeldClock();
        await using var w = new ImportWorld(s => s.AddSingleton<ITriggerProvider, Types>()
            .AddSingleton(new GlobalVariables(null, new Core.Logging.AppLog(), new TextEnvironment { Clock = clock })));
        w.Source.AddCommand("EventCommandModel", 2, new() { ["Name"] = "Ad", ["EventType"] = 252 }, [Save("back")]);
        await w.ImportAsync();
        var engine = Enable(w);
        var run = Assert.Single(engine.Dispatch(Event("twitch.adRun", ("duration", 90), ("userId", "77"))));
        w.Host.Edit(p => p.Actions.Add(new ActionDefinition { Name = "Something else" }));
        Assert.False(run.IsCompleted);
        Assert.Equal(TimeSpan.FromSeconds(90), clock.Wait);
        clock.Fire!();
        Assert.True(await run);
        Assert.Equal("back", w.Host.Globals.Get("output"));
    }

    [Theory]
    [InlineData(52, "twitch.userBanned", "host|sam|@sam")]
    [InlineData(57, "twitch.userTimedOut", "host|sam|@sam")]
    [InlineData(290, "twitch.userWarned", "mo|sam|@sam")]
    [InlineData(292, "twitch.suspiciousUserUpdate", "mo|sam|@sam")]
    [InlineData(204, "twitch.raidSend", "host|sam|sam")]
    [InlineData(56, "twitch.chatMessageDeleted", "sam|sam|sam")]
    public async Task What_happens_to_a_viewer_makes_them_the_target(int number, string type, string expected)
    {
        await using var w = new ImportWorld(s => s.AddSingleton<ITriggerProvider>(new One(type)).AddSingleton<ISourceTextProvider, Channel>());
        w.Source.AddCommand("EventCommandModel", 2, new() { ["Name"] = "Seen", ["EventType"] = number }, [Save("$username|$targetusername|$arg1text")]);
        await w.ImportAsync();
        var engine = Enable(w);
        Assert.True(await Assert.Single(engine.Dispatch(Event(type, ("user", "Sam"), ("userName", "sam"), ("userId", "5"), ("moderator", "Mo"), ("moderatorUserName", "mo"), ("moderatorUserId", "6")))));
        Assert.Equal(expected, w.Host.Globals.Get("output"));
    }

    private sealed class One(string id) : ITriggerProvider
    {
        public IEnumerable<ITriggerType> GetTriggers() => [new EventTriggerType(id, "Test", id, id)];
    }

    [Fact]
    public async Task A_message_deleted_on_youtube_names_the_viewer_who_wrote_it()
    {
        await using var w = World();
        w.Source.AddCommand("EventCommandModel", 2, new() { ["Name"] = "Gone", ["EventType"] = 56 }, [Save("$username")]);
        await w.ImportAsync();
        var engine = Enable(w);
        Assert.True(await Assert.Single(engine.Dispatch(Event("youtube.messageDeleted", ("messageId", "m"), ("targetUser", "Sam"), ("moderator", "Mo")))));
        Assert.Equal("Sam", w.Host.Globals.Get("output"));
    }
}
