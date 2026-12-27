using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Chat.Moderation;
using Cuebot.Core.Events;
using Cuebot.Core.Users;
using Cuebot.Core.Transfer;

namespace Cuebot.Tests.AutoModeration;

public sealed class AutoModSafetyTests
{
    [Theory]
    [InlineData("automod.setMode")]
    [InlineData("automod.permit")]
    [InlineData("automod.addStrike")]
    [InlineData("automod.removeStrike")]
    public void Changing_moderation_needs_approval_of_the_step(string type)
    {
        var action = new ActionDefinition { Review = new() { Approved = true }, SubActions = [new() { Type = type }] };
        Assert.True(StepApproval.IsLocked(action));
    }

    [Theory]
    [InlineData("automod.setMode")]
    [InlineData("automod.permit")]
    [InlineData("automod.addStrike")]
    [InlineData("automod.removeStrike")]
    [InlineData("automod.resetStrikes")]
    public void An_import_without_a_review_cannot_change_moderation(string type)
    {
        var action = new ActionDefinition { Name = "Chat", SubActions = [new() { Type = type }] };
        var plan = BundleImporter.Preview(new TransferBundle { Actions = [action] }, TransferTarget.Empty);
        var imported = Assert.Single(BundleImporter.Resolve(plan, TransferTarget.Empty).Actions);
        Assert.True(StepApproval.IsLocked(imported));
        Assert.True(Assert.Single(plan.Items).NeedsReview);
    }

    [Fact]
    public async Task Nobody_is_punished_without_an_id_and_roles()
    {
        using var h = new AutoModHarness(s => s.Words.Action = AutoModAction.Ban);
        h.Say("zorp", extra: ("userId", ""));
        h.Bus.Publish(new BotEvent("twitch.chatMessage", new Dictionary<string, object?>
        {
            ["userId"] = "3", ["userName"] = "unknown", ["message"] = "zorp", ["messageId"] = "missing",
        }));
        h.Say("zorp", "4", extra: ("isKnownBot", true));
        h.Say("zorp", "5", extra: ("isPowerUp", true));
        Assert.True(h.Say("fine", "6", extra: [("isReply", true), ("replyParentMessage", "zorp")]));
        await h.Idle();
        Assert.Empty(h.Twitch.Requests);
        Assert.Empty(h.Mod.AllStrikes());
    }

    [Fact]
    public async Task A_strike_step_cannot_punish_a_VIP_or_an_unseen_account()
    {
        using var h = new AutoModHarness(s => s.Strikes[0].Action = AutoModAction.Ban);
        h.Bus.Publish(Tests.Commands.Chat.Message("hello", "user1", "1", roles: ChatRoles.Vip));
        Assert.NotNull(h.Mod.AddStrike("Twitch", "1", "user1", "", out _));
        Assert.NotNull(h.Mod.AddStrike("Twitch", "2", "user2", "", out _));
        h.Bus.Publish(Tests.Commands.Chat.Message("hello", "user3", "3", extra: new() { [ChatHub.PlatformArgsKey] = new Dictionary<string, object?>() }));
        Assert.NotNull(h.Mod.AddStrike("Twitch", "3", "user3", "", out _));
        await h.Idle();
        Assert.Empty(h.Twitch.Requests);
    }

    [Theory]
    [InlineData(AutoModMode.WatchOnly)]
    [InlineData(AutoModMode.Off)]
    public async Task Switching_mode_stops_queued_calls_even_when_turned_back_on(AutoModMode mode)
    {
        using var h = new AutoModHarness(s => (s.Words.Action, s.Words.Message) = (AutoModAction.Ban, "stop"));
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource<ModerationOutcome>(TaskCreationOptions.RunContinuationsAsynchronously);
        h.Twitch.Answer = (_, _) =>
        {
            if (h.Twitch.Requests.Length >= 4) entered.TrySetResult();
            return resume.Task;
        };
        for (var i = 0; i < 12; i++) h.Say("zorp", $"{i}");
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(10));
        h.Mod.SetMode(mode);
        h.Mod.SetMode(AutoModMode.On);
        resume.SetResult(ModerationOutcome.Done());
        await h.Idle();
        Assert.Equal(4, h.Twitch.Requests.Length);
        Assert.Empty(h.Twitch.Sent);
    }

    [Fact]
    public async Task Only_watching_makes_no_lookups_and_does_not_prime_repeat_strikes()
    {
        using var h = new AutoModHarness(s =>
        {
            s.WhoMayChat.Enabled = s.Repeats.Enabled = true;
            s.WhoMayChat.AccountHours = 1;
        }, AutoModMode.WatchOnly);
        h.Say("hello there");
        h.Say("hello there");
        h.Mod.Tick();
        await h.Mod.LookingUp();
        Assert.Equal(0, h.Ages.Asked);
        h.Mod.SetMode(AutoModMode.On);
        Assert.True(h.Say("hello there"));
    }

    [Fact]
    public async Task Undo_does_not_take_a_later_strike_after_a_reset_or_from_a_new_link()
    {
        using var h = new AutoModHarness(s => s.Words.Action = AutoModAction.HideOnly, onDisk: true);
        h.Say("zorp");
        var first = h.Mod.Log()[0];
        h.Mod.ResetAllStrikes();
        h.Say("zorp");
        h.Restart();
        await h.Mod.UndoAsync(first.Id);
        Assert.Equal(1, h.Mod.GetStrikes("Twitch", "1"));
        var second = h.Mod.Log()[1];
        h.Mod.RemoveStrike("Twitch", "1", "");
        h.Say("zorp", "2", "kick");
        h.Links.Link(new("Twitch", "1", "a"), new("Kick", "2", "b"));
        await h.Mod.UndoAsync(second.Id);
        Assert.Equal(1, h.Mod.GetStrikes("Kick", "2"));
    }

    [Fact]
    public async Task An_old_timeout_cannot_lift_a_later_ban()
    {
        using var h = new AutoModHarness(s => s.Words.Action = AutoModAction.Timeout);
        h.Say("zorp");
        await h.Idle();
        var first = h.Mod.Log()[0];
        h.Clock.Run(TimeSpan.FromMinutes(5));
        h.Mod.UpdateSettings(s => s.Words.Action = AutoModAction.Ban);
        h.Say("zorp");
        await h.Idle();
        await h.Mod.UndoAsync(first.Id);
        Assert.DoesNotContain("Unban", h.Twitch.Did);
    }

    [Fact]
    public async Task Two_messages_together_count_once_each()
    {
        using var h = new AutoModHarness(s => s.Words.Action = AutoModAction.HideOnly);
        await Task.WhenAll(Enumerable.Range(0, 2).Select(i => Task.Run(() => h.Say("zorp", messageId: $"same{i}"))));
        Assert.Equal([1, 2], h.Mod.Log().Select(r => r.Strikes).Order());
    }

    [Fact]
    public async Task Limits_count_both_calls_and_excess_messages_stay_local()
    {
        using var h = new AutoModHarness(s => (s.Words.Action, s.MaxActionsPerMinute) = (AutoModAction.Timeout, 4));
        for (var i = 0; i < 100; i++) Assert.False(h.Say("zorp", $"viewer{i}"));
        await h.Idle();
        Assert.Equal(4, h.Twitch.Requests.Length);
    }

    [Fact]
    public async Task Timeouts_use_the_platform_duration()
    {
        using var h = new AutoModHarness(s => (s.Words.Action, s.Words.TimeoutSeconds) = (AutoModAction.Timeout, 100000));
        h.Say("zorp", platform: "youtube");
        h.Mod.UpdateSettings(s => s.Words.TimeoutSeconds = 61);
        h.Say("zorp", platform: "kick");
        await h.Idle();
        Assert.Equal(TimeSpan.FromHours(24), h.YouTube.Requests.Last().Duration);
        Assert.Equal(TimeSpan.FromMinutes(2), h.Kick.Requests.Last().Duration);
    }

    [Fact]
    public void An_allowed_link_does_not_cover_the_next_site()
    {
        using var h = new AutoModHarness(s => (s.Links.Enabled, s.Links.Allowed) = (true, ["example.com"]));
        Assert.Empty(h.Mod.Try("ok.now v1.2.3 notes.txt"));
        Assert.NotEmpty(h.Mod.Try("example.com,other.com"));
        Assert.NotEmpty(h.Mod.Try("https://example.com/a,https://other.net"));
        Assert.NotEmpty(h.Mod.Try("example.com@other.net/path"));
    }

    [Fact]
    public void Imported_strikes_need_an_account_id_even_for_a_known_name()
    {
        using var h = new AutoModHarness();
        h.Say("hello");
        h.Mod.SetStrikes([new() { Platform = "Twitch", UserName = "user1", Count = 3 }]);
        Assert.Empty(h.Mod.AllStrikes());
    }

    [Fact]
    public async Task Rumble_never_mutes_by_name_even_if_manual_moderation_is_enabled()
    {
        using var h = new AutoModHarness(s => { s.Words.Action = AutoModAction.Timeout; s.Words.Message = "stop"; });
        h.Rumble.Available = h.Twitch.Available;
        Assert.False(h.Say("zorp", platform: "rumble"));
        await h.Idle();
        Assert.Empty(h.Rumble.Requests);
        Assert.Empty(h.Rumble.Sent);
    }

    [Fact]
    public async Task Twitch_does_not_act_on_stale_messages()
    {
        using var h = new AutoModHarness();
        var args = h.Message("zorp").Args;
        Assert.False(h.Bus.TryPublish(new BotEvent("twitch.chatMessage", args) { MessageSentAt = h.Clock.Now.AddHours(-6) }));
        await h.Idle();
        Assert.Empty(h.Twitch.Requests);
        Assert.Empty(h.Mod.AllStrikes());
    }

    [Fact]
    public void A_profile_cannot_exceed_the_daily_YouTube_limit()
    {
        using var h = new AutoModHarness(s => s.YouTubeDailyUnits = 10000);
        Assert.Equal(400, h.Mod.Settings.YouTubeDailyUnits);
    }

    [Fact]
    public async Task An_offline_YouTube_chat_gets_no_requests_or_replies()
    {
        using var h = new AutoModHarness(s => s.Words.Message = "stop", onDisk: true);
        h.Parts = p => p with { Live = new StreamLiveState() };
        h.Restart();
        Assert.False(h.Say("zorp", platform: "youtube"));
        await h.Idle();
        Assert.Empty(h.YouTube.Requests);
        Assert.Empty(h.YouTube.Sent);
    }

    [Fact]
    public async Task A_completed_ban_survives_a_crash_with_its_undo_record()
    {
        using var h = new AutoModHarness(s => s.Words.Action = AutoModAction.Ban, onDisk: true);
        h.Mod.Flush();
        h.Say("zorp");
        await h.Idle();
        using var reopened = h.Create();
        Assert.Equal(1, reopened.GetStrikes("Twitch", "1"));
        Assert.NotEmpty(Assert.Single(reopened.Log()).ModLogId);
    }

    [Fact]
    public async Task A_crash_after_a_YouTube_call_cannot_restore_the_quota()
    {
        using var h = new AutoModHarness(s => s.YouTubeDailyUnits = 20, onDisk: true);
        h.Mod.Flush();
        h.Say("zorp", platform: "youtube");
        await h.Idle();
        using var reopened = h.Create(); // only the files on disk, without disposing the running service
        Assert.Equal(20, reopened.UnitsToday("YouTube")!.Value.Used);
    }

    [Fact]
    public async Task A_profile_switch_stops_the_next_request()
    {
        using var h = new AutoModHarness(s => s.Words.Action = AutoModAction.Ban, onDisk: true);
        var switching = false;
        h.Parts = p => p with { Switching = () => switching };
        h.Restart();
        h.Twitch.Answer = (_, _) =>
        {
            switching = true;
            return Task.FromResult(ModerationOutcome.Done());
        };
        h.Say("zorp");
        await h.Idle();
        Assert.Equal(["Delete m1"], h.Twitch.Did);
    }

    [Fact]
    public void Unknown_subscription_passes()
    {
        using var h = new AutoModHarness(s => s.WhoMayChat.Enabled = s.WhoMayChat.SubscribersOnly = true);
        Assert.True(h.Say("hello", extra: ("isSubscriber", null)));
    }

    [Fact]
    public async Task A_reused_name_or_foreign_platform_does_not_choose_the_target()
    {
        using var h = new AutoModHarness(s => s.Strikes[0].Action = AutoModAction.Ban);
        h.Bus.Publish(Tests.Commands.Chat.Message("hi", "alex", "1"));
        h.Bus.Publish(Tests.Commands.Chat.Message("hi", "alex", "2"));
        h.Bus.Publish(Tests.Commands.Chat.Message("hi", "different", "1", "Kick"));
        Assert.NotNull(h.Mod.AddStrike("Twitch", "", "alex", "", out _));
        var result = await Tests.Commands.SubActionHarness.RunAsync(new AddStrikeSubAction(h.Mod),
            new() { ["platform"] = "Kick" }, new() { ["platform"] = "Twitch", ["userId"] = "1", ["userName"] = "alex" });
        Assert.False(result.Success);
        await h.Idle();
        Assert.Empty(h.Kick.Requests);
    }

    [Fact]
    public void Import_cannot_choose_a_permanent_ban()
    {
        using var h = new AutoModHarness();
        var settings = h.Mod.Settings;
        settings.Words.Action = settings.Strikes[0].Action = AutoModAction.Ban;
        h.Mod.Import(settings);
        Assert.Equal(AutoModMode.WatchOnly, h.Mod.Mode);
        Assert.NotEqual(AutoModAction.Ban, h.Mod.Settings.Words.Action);
        Assert.NotEqual(AutoModAction.Ban, h.Mod.Settings.Strikes[0].Action);
    }

    [Fact]
    public void Expired_strikes_are_not_exported_or_revived_by_a_move()
    {
        using var h = new AutoModHarness(s => s.Words.Action = AutoModAction.HideOnly);
        h.Say("zorp", "UC1", "youtube");
        h.Clock.Run(TimeSpan.FromDays(31));
        IViewerDataStore store = h.Mod;
        Assert.Null(store.Export([new("YouTube", "UC1", "")]));
        h.Say("zorp", "2");
        store.MoveTo([new(new("YouTube", "UC1", ""), new("Twitch", "2", "user2"))]);
        Assert.Equal(1, h.Mod.GetStrikes("Twitch", "2"));
    }
}
