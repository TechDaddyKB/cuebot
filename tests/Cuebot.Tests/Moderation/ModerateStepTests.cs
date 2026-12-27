using Cuebot.Core.Actions;
using Cuebot.Core.Chat.Moderation;
using Cuebot.Tests.Engine;

namespace Cuebot.Tests.Moderation;

public sealed class ModerateStepTests : IDisposable
{
    private readonly Moderator _twitch = new("Twitch");
    private readonly Moderator _kick = new("Kick");
    private readonly ModerationService _service;
    private readonly EngineHarness _engine;

    public ModerateStepTests()
    {
        _service = new ModerationService(new ChatModerationService([_twitch, _kick], []));
        _engine = new EngineHarness(extra: new ModerateSubAction(() => _service, () => null));
    }

    public void Dispose()
    {
        _engine.Dispose();
        _service.Dispose();
    }

    private static Dictionary<string, object?> Event(string platform = "Twitch") => new(StringComparer.OrdinalIgnoreCase)
    {
        ["platform"] = platform, ["user"] = "Bob", ["userId"] = "u1", ["messageId"] = "m1", ["message"] = "hi",
    };

    private Task<bool> Run(Dictionary<string, object?> args, params (string, string)[] parameters) =>
        _engine.Run(_engine.Add("mod", EngineHarness.Step(ModerateSubAction.Id, parameters)), args);

    [Fact]
    public async Task Acts_on_the_platform_the_event_came_from()
    {
        Assert.True(await Run(Event(), ("duration", "30"), ("reason", "spam")));
        Assert.True(await Run(Event("Kick"), ("action", "Ban")));
        Assert.True(await Run(Event(), ("action", "Delete message")));
        Assert.Equal(["Timeout u1 30 spam", "Delete m1"], _twitch.Calls);
        Assert.Equal(["Ban u1"], _kick.Calls);
    }

    [Theory]
    [InlineData(false, "")]
    [InlineData(true, "after")]
    public async Task A_refusal_ends_an_own_action_but_not_a_command_from_another_bot(bool moved, string ran)
    {
        var action = _engine.Add("roulette", EngineHarness.Step(ModerateSubAction.Id), EngineHarness.Record("after"));
        if (moved) action.Review = new ActionReview { FromProfile = true, Approved = true, ApprovedSteps = [.. StepApproval.Risky(action.SubActions).Select(s => s.Hash)] };
        var mod = Event();
        mod["isModerator"] = true;
        Assert.Equal(moved, await _engine.Run(action, mod));
        Assert.Equal(ran, string.Join(",", _engine.Calls));
        Assert.Empty(_twitch.Calls);
    }

    [Fact]
    public async Task An_empty_name_never_falls_back_to_the_caller()
    {
        Assert.False(await Run(Event(), ("user", "")));
        Assert.False(await Run(Event(), ("user", "%input0%")));
        Assert.False(await Run(Event(), ("user", "Stranger")));   // Twitch needs a viewer it has seen
        Assert.Empty(_twitch.Calls);
    }

    [Fact]
    public async Task Refuses_what_the_platform_cannot_do_and_protected_viewers()
    {
        Assert.False(await Run(Event("Kick"), ("action", "Clear chat")));
        Assert.False(await Run(Event("Rumble")));
        var mod = Event();
        mod["isModerator"] = true;
        Assert.False(await Run(mod));
        Assert.Empty(_twitch.Calls);
        Assert.Empty(_kick.Calls);
    }

    private sealed class Moderator(string platform) : IChatModerator
    {
        public List<string> Calls { get; } = [];
        public bool Refuse { get; set; }
        public string Platform => platform;
        public ChatModerationActions Available => ChatModerationActions.Ban | ChatModerationActions.Timeout | ChatModerationActions.DeleteMessage;
        public Task DeleteMessageAsync(string messageId, CancellationToken ct = default) { Calls.Add($"Delete {messageId}"); return Task.CompletedTask; }
        public Task TimeoutAsync(string userId, string userName, TimeSpan duration, string? reason, CancellationToken ct = default)
        {
            Calls.Add($"Timeout {userId} {duration.TotalSeconds} {reason}".TrimEnd());
            return Task.CompletedTask;
        }
        public Task BanAsync(string userId, string userName, string? reason, CancellationToken ct = default)
        {
            if (Refuse) throw new InvalidOperationException("permission denied"); Calls.Add($"Ban {userId} {reason}".TrimEnd());
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Requires_an_id_on_the_target_platform()
    {
        Assert.False(await Run(Event("Kick"), ("user", "unseen")));
        Assert.False(await Run(Event(), ("platform", "Kick")));
        Assert.False(await Run(Event("")));
        Assert.True(await Run(Event(), ("user", "%userId%")));
        Assert.Equal(["Timeout u1 600"], _twitch.Calls);
        Assert.Empty(_kick.Calls);
    }

    [Fact]
    public async Task Refuses_cross_platform_message_ids_and_a_broadcaster_and_reports_platform_failure()
    {
        Assert.False(await Run(Event(), ("action", "Delete message"), ("platform", "Kick")));
        var owner = Event();
        owner["isBroadcaster"] = true;
        Assert.False(await Run(owner, ("action", "Ban")));
        Assert.Empty(_twitch.Calls);
        Assert.Empty(_kick.Calls);
        _twitch.Refuse = true;
        Assert.False(await Run(Event(), ("action", "Ban")));
        Assert.Contains(_engine.Log.Recent(), e => e.Message.Contains("permission denied", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task A_message_without_a_verified_author_cannot_be_deleted()
    {
        var args = Event();
        args.Remove("userId");
        Assert.False(await Run(args, ("action", "Delete message")));
        Assert.False(await Run(Event(), ("action", "Delete message"), ("messageId", "other")));
        Assert.Empty(_twitch.Calls);
    }
}
