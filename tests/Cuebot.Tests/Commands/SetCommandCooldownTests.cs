using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Users;

namespace Cuebot.Tests.Commands;

public sealed class SetCommandCooldownTests : IDisposable
{
    private readonly AppLog _log = new();
    private readonly TestClock _clock = new();
    private readonly CommandStore _store;
    private readonly CommandService _service;
    private readonly string _key;
    private readonly string _one = CommandStore.UserKey("Twitch", "1", "a");
    private readonly string _two = CommandStore.UserKey("Twitch", "2", "b");

    public SetCommandCooldownTests()
    {
        _store = new CommandStore(null, _log);
        var command = new CommandDefinition { Name = "Hello", Commands = ["!hello"] };
        _store.Save(command);
        _key = command.Id.ToString();
        _service = new CommandService(_store, new Cuebot.Core.Users.GroupStore(null, _log, new EventBus(_log)), new EventBus(_log), _log, _clock);
    }

    private CooldownTracker Cooldowns => _service.Cooldowns;

    private void Start()
    {
        foreach (var user in (string[])[_one, _two])
        {
            Cooldowns.Clear(_key, null);
            Cooldowns.TryStart(_key, user, TimeSpan.FromSeconds(60), TimeSpan.FromSeconds(100));
        }
    }

    private Task<SubActionHarness.Result> Run(string change, string which, string seconds = "30", string user = "%userId%") =>
        SubActionHarness.RunAsync(new SetCommandCooldownSubAction(_store, _service),
            new() { ["command"] = "Hello", ["change"] = change, ["which"] = which, ["seconds"] = seconds, ["user"] = user },
            new() { ["platform"] = "Twitch", ["userId"] = "1" });

    private double Global => Cooldowns.GlobalRemaining(_key).TotalSeconds;
    private double One => Cooldowns.UserRemaining(_key, _one).TotalSeconds;
    private double Two => Cooldowns.UserRemaining(_key, _two).TotalSeconds;

    [Theory]
    [InlineData("Set to", "30", 30)]
    [InlineData("Set to", "0", 0)]
    [InlineData("Clear", "not used", 0)]
    [InlineData("Shorten by", "15", 45)]
    [InlineData("Shorten by", "600", 0)]
    [InlineData("Lengthen by", "15", 75)]
    public async Task Changes_the_shared_cooldown_only(string change, string seconds, double expected)
    {
        Start();
        Assert.True((await Run(change, SetCommandCooldownSubAction.Everyone, seconds)).Success);
        Assert.Equal(expected, Global);
        Assert.Equal(100, One);
        Assert.Equal(100, Two);
    }

    [Theory]
    [InlineData("One viewer's cooldown", 60, 70, 100)]
    [InlineData("Every viewer's cooldown", 60, 70, 70)]
    [InlineData("All of them", 30, 70, 70)]
    public async Task Reaches_the_chosen_cooldowns(string which, double global, double one, double two)
    {
        Start();
        Assert.True((await Run("Shorten by", which)).Success);
        Assert.Equal(global, Global);
        Assert.Equal(one, One);
        Assert.Equal(two, Two);
    }

    [Fact]
    public async Task Sets_a_cooldown_that_was_not_running()
    {
        Assert.True((await Run("Set to", SetCommandCooldownSubAction.OneViewer, "20")).Success);
        Assert.Equal(20, One);
        Assert.Equal(0, Global);
    }

    [Theory]
    [InlineData("")]
    [InlineData("%nobody%")]
    public async Task Missing_viewer_fails_and_changes_nothing(string user)
    {
        Start();
        Assert.False((await Run("Clear", SetCommandCooldownSubAction.OneViewer, user: user)).Success);
        Assert.Equal(60, Global);
        Assert.Equal(100, One);
    }

    [Fact]
    public async Task Bad_number_fails_and_changes_nothing()
    {
        Start();
        Assert.False((await Run("Set to", SetCommandCooldownSubAction.Everything, "soon")).Success);
        Assert.Equal(60, Global);
    }

    public void Dispose()
    {
        _store.Dispose();
        _log.Dispose();
    }

    [Fact]
    public async Task Rules_share_names_across_commands_but_keep_personal_and_shared_slots_separate()
    {
        var command = _store.Find("Hello")!;
        command.ExtraRules = new() { Requirements = [
            new() { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.Command, Seconds = 60 },
            new() { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.Group, Name = "Games", Seconds = 60 },
            new() { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.Group, Name = " games ", Seconds = 60 },
            new() { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.PersonInGroup, Name = "games", Seconds = 60 },
            new() { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.Person, Seconds = 60 },
        ] };
        _store.Save(command);
        Assert.True((await Run("Lengthen by", SetCommandCooldownSubAction.Everyone)).Success);
        Assert.Equal(30, Cooldowns.GlobalRemaining("group:GAMES").TotalSeconds);
        Assert.Equal(30, Cooldowns.GlobalRemaining($"rule:{_key}:0").TotalSeconds);
        Assert.True((await Run("Set to", SetCommandCooldownSubAction.OneViewer)).Success);
        Assert.Equal(30, Cooldowns.UserRemaining($"rule:{_key}:4", "twitch:1").TotalSeconds);
        Cooldowns.Restart("group:GAMES", "twitch:2", TimeSpan.FromSeconds(50));
        Assert.True((await Run("Shorten by", SetCommandCooldownSubAction.AllViewers, "10")).Success);
        Assert.Equal(20, Cooldowns.UserRemaining("group:GAMES", "twitch:1").TotalSeconds);
        Assert.Equal(40, Cooldowns.UserRemaining("group:GAMES", "twitch:2").TotalSeconds);
        Assert.Equal(30, Cooldowns.GlobalRemaining("group:GAMES").TotalSeconds);
    }

    [Fact]
    public async Task One_viewer_uses_the_linked_person_for_rules_and_the_account_for_classic_timers()
    {
        var command = _store.Find("Hello")!;
        command.ExtraRules = new() { Requirements = [
            new() { Kind = RequirementKind.Cooldown, Cooldown = CommandCooldown.PersonInGroup, Name = "Fun", Seconds = 60 },
        ] };
        _store.Save(command);
        var links = new AccountLinks(null, _log, _clock);
        links.Link(new("Twitch", "1", "a"), new("Kick", "k", "other"));
        var requirements = new CommandRequirements(links: links, cooldowns: Cooldowns);
        var bus = new EventBus(_log);
        var service = new CommandService(_store, new GroupStore(null, _log, bus), bus, _log, _clock,
            requirements: () => requirements, cooldowns: Cooldowns);
        var result = await SubActionHarness.RunAsync(new SetCommandCooldownSubAction(_store, service),
            new() { ["command"] = "Hello", ["change"] = "Set to", ["which"] = SetCommandCooldownSubAction.OneViewer },
            new() { ["platform"] = "Twitch", ["userId"] = "1" });
        Assert.True(result.Success);
        Assert.Equal(30, One);
        Assert.Equal(30, Cooldowns.UserRemaining("group:FUN", "linked:" + links.GroupOf("kick", "k")!.Id).TotalSeconds);
    }
}
