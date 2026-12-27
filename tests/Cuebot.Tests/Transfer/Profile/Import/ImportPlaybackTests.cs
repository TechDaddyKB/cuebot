using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>One host, fake platform events and a separate observable result for each command.</summary>
public sealed class ImportPlaybackTests
{
    private sealed class Platforms(IEnumerable<string> events) : ITriggerProvider
    {
        public IEnumerable<ITriggerType> GetTriggers() => events.Select(e => new EventTriggerType(e, "Test", e, e));
    }

    [Fact]
    public async Task Thirty_approved_commands_choose_the_expected_action_and_expand_their_inputs_once()
    {
        (int Number, string Trigger, string Text, string Result)[] events =
        [
            (200, "twitch.streamOnline", "live", "live"), (201, "twitch.streamOffline", "ended", "ended"),
            (210, "twitch.follow", "$username", "sam"), (220, "twitch.sub", "$usersubplanname", "Tier 2"),
            (290, "twitch.userWarned", "$warnreason", "spam"), (300, "youtube.broadcastStarted", "on", "on"),
            (301, "youtube.broadcastEnded", "off", "off"), (600, "kick.streamOnline", "start", "start"),
            (601, "kick.streamOffline", "stop", "stop"), (610, "kick.follow", "$username", "sam"),
            (620, "kick.subscription", "$usersubplanname", "Tier 1"), (1060, "patreon.pledgeCreated", "$patreontiername", "Gold"),
            (1100, "streamelements.tip", "$donationsource", "StreamElements"),
            (1150, "kofi.donation", "$donationmessage", "$date"), (1153, "kofi.subscription", "$kofitiername", "Gold"),
            (1320, "obs.vendorEvent", "$aitumoutputname", "Camera"),
        ];
        (int Type, string Kind, string Trigger)[] starts =
        [
            (7, "TwitchChannelPoints", "twitch.rewardRedemption"), (9, "StreamlootsCard", "streamloots.cardRedeemed"),
            (10, "Webhook", "webhook.custom"), (12, "TwitchBits", "twitch.cheer"),
            (13, "CrowdControlEffect", "crowdcontrol.effectSuccess"), (14, "KickChannelPoints", "kick.rewardRedemption"),
            (15, "KickKicks", "kick.kicksGifted"),
        ];
        var platforms = new Platforms(events.Select(e => e.Trigger).Concat(starts.Select(s => s.Trigger)));
        await using var w = new ImportWorld(s => s.AddSingleton<ITriggerProvider>(platforms));
        var f = w.Source;
        var owner = f.AddViewer("17", "sam");
        JsonObject Save(string text) => Step("SpecialIdentifierActionModel", 12, new()
        {
            ["SpecialIdentifierName"] = "result", ["ReplacementText"] = text, ["MakeGloballyUsable"] = true,
        });
        foreach (var (number, trigger, text, _) in events)
            f.AddCommand("EventCommandModel", 2, new() { ["Name"] = trigger, ["EventType"] = number }, [Save(trigger + " " + text)]);
        foreach (var (type, kind, _) in starts)
            f.AddCommand(kind + "CommandModel", type, new()
            {
                ["Name"] = kind, ["StartingAmount"] = 1, ["EndingAmount"] = 10, ["ChannelPointRewardID"] = Pass, ["EffectID"] = "Paint",
                ["JSONParameters"] = new JsonArray(new JsonObject { ["JSONParameterName"] = "detail", ["SpecialIdentifierName"] = "detail" }),
            }, [Save(kind + (type switch { 10 => " $detail", 12 => " $bitsamount", _ => "" }))]);
        f.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Timer" }, [Save("timer")]);
        f.AddCommand("ActionGroupCommandModel", 4, new() { ["Name"] = "Group" }, [Save("first"), Save("second")]);
        f.AddCommand("UserOnlyChatCommandModel", 1000, new()
        {
            ["Name"] = "personal", ["UserID"] = owner, ["Triggers"] = new JsonArray("personal"), ["IncludeExclamation"] = true,
        }, [Save("mine")]);
        w.AddChat("alias", "hello hi", [Save("greet")]);
        w.AddChat("plain", "plain", [Save("plain")], fields: new() { ["IncludeExclamation"] = false });
        w.AddChat("words", "words", [Save("$arg1text")]);
        w.AddChat("wait", "wait", [Save("once")], [ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 1, ["IndividualAmount"] = 60 })]);
        await w.ImportAsync();
        var h = w.Host;
        Assert.Equal(30, h.Profile.Snapshot.Actions.Count);
        h.Edit(p => p.Actions.ForEach(a =>
        {
            a.Enabled = true;
            StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
        }));
        foreach (var command in h.Commands.Snapshot) h.Commands.SetEnabled(command.Id, true);
        var engine = h.Get<ActionEngine>();
        async Task Run(string trigger, string result)
        {
            var args = new Dictionary<string, object?>
            {
                ["userId"] = "17", ["user"] = "sam", ["userName"] = "sam", ["reason"] = "spam", ["bits"] = 5, ["kicks"] = 5,
                ["tier"] = trigger == "twitch.sub" ? "2000" : "Gold", ["isGift"] = false, ["rewardId"] = Pass, ["status"] = "accepted",
                ["message"] = "$date", ["kofiType"] = "Donation", ["eventData"] = """{"name":"Camera"}""",
                ["body"] = """{"detail":"%user%"}""", ["cardName"] = "StreamlootsCard", ["effectName"] = "Paint",
            };
            Assert.True(await Assert.Single(engine.Dispatch(new(trigger, args))), trigger);
            Assert.Equal(result, h.Globals.Get("result"));
        }
        foreach (var (_, trigger, _, result) in events) await Run(trigger, trigger + " " + result);
        foreach (var (type, kind, trigger) in starts) await Run(trigger, kind + (type switch { 10 => " %user%", 12 => " 5", _ => "" }));
        Assert.True(await engine.RunAsync(h.Action("Timer")));
        Assert.Equal("timer", h.Globals.Get("result"));
        Assert.True(await engine.RunAsync(h.Action("Group")));
        Assert.Equal("second", h.Globals.Get("result"));
        IEnumerable<BotEvent> Chat(string text, string id = "17") => h.Get<CommandService>().Handle(Commands.Chat.Message(text, userId: id))
            .Where(e => e.Type == CommandService.TriggeredEvent);
        engine.Start();
        Assert.Empty(Chat("!personal", "18"));
        foreach (var (text, expected) in new[] { ("!personal", "mine"), ("!hi", "greet"), ("plain", "plain"), ("!words $date", "$date"), ("!wait", "once") })
        {
            var completed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            void Done(ActionRunRecord run) => completed.TrySetResult(run.Success);
            engine.RunCompleted += Done;
            Assert.Single(Chat(text));
            Assert.True(await completed.Task.WaitAsync(TimeSpan.FromSeconds(5)), text);
            engine.RunCompleted -= Done;
            Assert.Equal(expected, h.Globals.Get("result"));
        }
        Assert.Empty(Chat("!wait"));
    }
}
