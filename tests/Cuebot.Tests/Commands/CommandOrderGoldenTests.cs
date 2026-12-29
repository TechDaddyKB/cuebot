using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Transfer.StreamerBot;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Tests.Golden;

namespace Cuebot.Tests.Commands;

/// <summary>
/// Pins the order normal (imported) commands are handled in today: matching, who may, cooldowns, use counters, and then
/// whatever the action does, points included. Options added later must leave this as it is.
/// </summary>
public sealed class CommandOrderGoldenTests : IDisposable
{
    private readonly AppLog _log = new();
    private readonly TestClock _clock = new();
    private readonly EventBus _bus;
    private readonly CommandStore _store;
    private readonly GroupStore _groups;
    private readonly CommandService _service;

    public CommandOrderGoldenTests()
    {
        _bus = new EventBus(_log);
        _store = new CommandStore(null, _log);
        _groups = new GroupStore(null, _log);
        _service = new CommandService(_store, _groups, _bus, _log, _clock);
        var json = GoldenFile.ReadInput("StreamerBotGolden", "commands.input.json");
        foreach (var command in new StreamerBotImporter().Convert(json).Bundle.Commands) _store.Save(command);
    }

    public void Dispose()
    {
        _service.Dispose();
        _store.Dispose();
        _groups.Dispose();
        _log.Dispose();
    }

    [Fact]
    public void Matching_permissions_cooldowns_and_counters_happen_in_this_order()
    {
        var transcript = new List<string>();
        var seconds = 0;
        void Say(int wait, string user, string text, ChatRoles roles = ChatRoles.None, Dictionary<string, object?>? extra = null)
        {
            _clock.Advance(wait);
            seconds += wait;
            var events = _service.Handle(Chat.Message(text, user, userId: user, roles: roles, extra: extra));
            var results = events.Select(e =>
            {
                string A(string key) => e.Args.GetValueOrDefault(key)?.ToString() ?? "";
                return e.Type switch
                {
                    CommandService.TriggeredEvent => $"{A("commandName")} runs (command '{A("command")}', input '{A("input")}', count {A("counter")}, own {A("userCounter")})",
                    CommandService.CooldownEvent => $"{A("commandName")} waits ({A("cooldownType")} {A("remaining")}s, all {A("globalCooldownLeft")}s, own {A("userCooldownLeft")}s)",
                    _ => $"{A("commandName")} refuses ({A("deniedReason")}, needs {A("requiredRole")})",
                };
            });
            transcript.Add($"{seconds}s {user}: {text} -> {string.Join("; ", results)}");
        }

        Say(0, "alice", "!hello there world"); // both commands with this word, in the order they are kept
        Say(1, "alice", "!hi"); // aliases share the cooldown; the longer wait is named
        Say(1, "bob", "!HELLO");
        Say(1, "carol", "!hello", ChatRoles.Broadcaster); // never waits, and starts no cooldown
        Say(8, "bob", "!hello"); // the refused try did not count or restart anything
        Say(1, "alice", "!hello");
        Say(0, "alice", "!hellothere");
        Say(0, "alice", "say !hello");
        Say(0, "alice", "!list");
        Say(1, "alice", "!list"); // one refusal in 5 s is reported
        Say(5, "alice", "!list", ChatRoles.Moderator);
        Say(0, "bob", "!list");
        Say(1, "bob", "!list");
        Say(0, "mallory", "!open"); // refused before the cooldown, which is not started
        Say(0, "alice", "!open");
        Say(1, "mallory", "!open", ChatRoles.Broadcaster);
        Say(0, "alice", "!off");
        Say(0, "alice", "!hello", extra: new() { ["isBot"] = true });
        Say(0, "alice", "!hello", extra: new() { ["isInternal"] = true });

        GoldenFile.Check(transcript, "StreamerBotGolden", "commands.golden.json");
    }

    [Fact]
    public async Task Points_are_taken_by_the_action_after_the_cooldown_started_and_are_not_given_back()
    {
        using var points = new PointsService(new UserVariables(null, _log, _clock), null, _bus, _log, time: _clock);
        using var profile = new ProfileService(null, _log);
        var pay = _store.Snapshot.Single(c => c.Name == "Pay");
        profile.Profile.Actions.Add(new ActionDefinition
        {
            Name = "Buy",
            Triggers = [new TriggerDefinition { Type = "command.triggered", Settings = { ["command"] = pay.Id.ToString() } }],
            SubActions =
            [
                new SubActionDefinition { Type = "points.spend", Parameters = { ["amount"] = "100", ["stopIfNotEnough"] = "true" } },
                new SubActionDefinition { Type = "core.runAction", Parameters = { ["action"] = "No such action" } },
            ],
        });
        profile.NotifyChanged();
        var registry = new Registry([new SpendPointsSubAction(points), new RunActionSubAction(profile)], [.. new CommandTriggers(_store).GetTriggers()]);
        using var engine = new ActionEngine(_bus, profile, registry, new GlobalVariables(null, _log), _log);
        var runs = new System.Collections.Concurrent.ConcurrentQueue<ActionRunRecord>();
        var beforeCharge = new System.Collections.Concurrent.ConcurrentQueue<(TimeSpan Cooldown, long Uses)>();
        var userKey = CommandStore.UserKey("Twitch", "1", "alice");
        engine.SubActionStarting += step =>
        {
            if (step.Step.Type == "points.spend")
                beforeCharge.Enqueue((_service.Cooldowns.UserRemaining(pay.Id.ToString(), userKey), _store.GetCounter(pay.Id)));
        };
        engine.RunCompleted += runs.Enqueue;
        engine.Start();
        points.Add("Twitch", "1", "alice", 150);

        async Task<string> Try(string user, string userId, int expectedRuns)
        {
            var e = Assert.Single(_service.Handle(Chat.Message("!pay", user, userId)));
            await Engine.EngineHarness.Until(() => runs.Count == expectedRuns, "the run");
            return e.Type;
        }

        // Paid, then a later step fails: the points stay spent and the cooldown stays.
        Assert.Equal(CommandService.TriggeredEvent, await Try("alice", "1", 1));
        Assert.False(runs.Last().Success);
        Assert.Equal(50, points.Get("Twitch", "1"));
        Assert.Equal(CommandService.CooldownEvent, await Try("alice", "1", 1));
        Assert.Equal(50, points.Get("Twitch", "1"));

        // Too few points: the command still counts and its cooldown still starts.
        _clock.Advance(60);
        Assert.Equal(CommandService.TriggeredEvent, await Try("alice", "1", 2));
        Assert.True(runs.Last().Success);
        Assert.Equal(50, points.Get("Twitch", "1"));
        Assert.Equal(CommandService.CooldownEvent, await Try("alice", "1", 2));
        Assert.Equal(2, _store.GetCounter(pay.Id));
        Assert.Equal([(TimeSpan.FromSeconds(60), 1L), (TimeSpan.FromSeconds(60), 2L)], beforeCharge);
    }
}
