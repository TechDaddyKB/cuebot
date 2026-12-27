using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Events;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.AutoModeration;

public sealed class AutoModActionTests : IDisposable
{
    private readonly AutoModHarness _h = new(s => (s.Links.Enabled, s.Strikes[1].Action) = (true, AutoModAction.Timeout));
    private static readonly Dictionary<string, object?> Ann = new() { ["platform"] = "Twitch", ["userId"] = "1", ["user"] = "Ann", ["userName"] = "ann" };

    public void Dispose() => _h.Dispose();

    private static Task<SubActionHarness.Result> Run(ISubActionHandler step, params (string, string)[] p) =>
        SubActionHarness.RunAsync(step, p.ToDictionary(x => x.Item1, x => x.Item2), Ann);

    [Fact]
    public async Task Strikes_can_be_given_read_and_taken_away()
    {
        _h.Bus.Publish(Tests.Commands.Chat.Message("hi", "ann", "1"));
        Assert.Equal(1, (await Run(new AddStrikeSubAction(_h.Mod))).Args["strikes"]);
        Assert.Equal(2, (await Run(new AddStrikeSubAction(_h.Mod), ("reason", "rude %user%"))).Args["strikes"]);
        await _h.Idle();
        Assert.Equal(["Timeout 60"], _h.Twitch.Did);
        Assert.Empty(_h.Blocked);
        Assert.Equal(2, _h.Everything.OfType(AutoModEvents.Strike).Count);
        Assert.Equal(2, (await Run(new GetStrikesSubAction(_h.Mod))).Args["strikes"]);
        Assert.Equal(1, (await Run(new RemoveStrikeSubAction(_h.Mod))).Args["strikes"]);
        Assert.False((await Run(new RemoveStrikeSubAction(_h.Mod), ("count", "-1"))).Success);
        Assert.Equal(1, (await Run(new ResetStrikesSubAction(_h.Mod))).Args["strikesReset"]);
        Assert.Equal(0, (await Run(new ResetStrikesSubAction(_h.Mod), ("who", "Everyone"))).Args["strikesReset"]);
        Assert.False((await Run(new GetStrikesSubAction(_h.Mod), ("userName", "nobody"))).Success);
    }

    [Fact]
    public async Task A_step_gives_no_strike_to_moderators_nor_while_off()
    {
        _h.Bus.Publish(Tests.Commands.Chat.Message("hi", "ann", "1", roles: ChatRoles.Moderator));
        Assert.False((await Run(new AddStrikeSubAction(_h.Mod))).Success);
        _h.Mod.SetMode(AutoModMode.WatchOnly);
        Assert.True((await Run(new AddStrikeSubAction(_h.Mod), ("userId", "2"))).Success);
        Assert.Empty(_h.Mod.AllStrikes());
        _h.Mod.SetMode(AutoModMode.Off);
        Assert.False((await Run(new AddStrikeSubAction(_h.Mod), ("userId", "2"))).Success);
    }

    [Fact]
    public async Task The_mode_and_permits_have_steps()
    {
        Assert.True((await Run(new PermitLinksSubAction(_h.Mod), ("userName", "@user9"))).Success);
        Assert.True(_h.Say("example.com", "9"));
        Assert.False((await Run(new PermitLinksSubAction(_h.Mod), ("seconds", "0"))).Success);
        Assert.True((await Run(new SetAutoModModeSubAction(_h.Mod), ("mode", "Off"))).Success);
        Assert.Null(_h.Bus.Allows);
        using var fresh = new AutoModHarness(mode: AutoModMode.Off);
        Assert.False((await Run(new SetAutoModModeSubAction(fresh.Mod), ("mode", "On"))).Success);
        Assert.Equal(AutoModMode.WatchOnly, fresh.Mod.Mode);
    }

    [Fact]
    public void Triggers_can_ask_for_a_rule_a_strike_and_a_platform()
    {
        var triggers = new AutoModTriggers(_h.Hub).GetTriggers().ToDictionary(t => t.TypeId);
        _h.Say("zorp");
        Assert.Equal((true, true, false, false), (Runs(AutoModEvents.MessageBlocked), Runs(AutoModEvents.MessageBlocked, ("rule", "words"), ("platform", "Twitch")),
            Runs(AutoModEvents.MessageBlocked, ("rule", "links")), Runs(AutoModEvents.MessageBlocked, ("platform", "Kick"))));
        Assert.Equal((true, true, false), (Runs(AutoModEvents.Strike), Runs(AutoModEvents.Strike, ("level", "1")), Runs(AutoModEvents.Strike, ("level", "2"))));

        bool Runs(string type, params (string, string)[] settings)
        {
            var e = _h.Everything.OfType(type).Single();
            return triggers[type].Matches(e, new TriggerDefinition(), new ParameterValues(settings.ToDictionary(x => x.Item1, x => x.Item2)), new Dictionary<string, object?>(e.Args));
        }
    }
}
