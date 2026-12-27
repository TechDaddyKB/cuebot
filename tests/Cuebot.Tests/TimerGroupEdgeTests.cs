using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Logging;
using Cuebot.Tests.ChatExtras;

namespace Cuebot.Tests;

/// <summary>Edits, restarts, gates and nested turns in the middle of a rotation.</summary>
public sealed partial class TimerGroupTests
{
    [Fact]
    public async Task A_locked_action_uses_only_its_turn()
    {
        using var h = new Harness();
        var action = new ActionDefinition
        {
            Name = "Imported", Review = new ActionReview(),
            SubActions = [new() { Type = "chat.send", Parameters = { ["message"] = "first" } }],
        };
        h.Profile.Profile.Actions.Add(action);
        h.Group("second").Members.Insert(0, new TimerGroupMember { ActionId = action.Id });
        h.Profile.NotifyChanged();
        await h.Tick();
        await h.Tick(10);
        Assert.Empty(h.Engine.History.Entries);
        Assert.Empty(h.Twitch.Messages);
        await h.Tick(10);
        Assert.Equal(["second"], h.Twitch.Messages);
        StepApproval.Approve(action, []);
        h.Profile.NotifyChanged();
        await h.Tick(10);
        Assert.Equal(["second", "first"], h.Twitch.Messages);
    }

    [Fact]
    public async Task Ordered_rotation_follows_edits_made_between_turns()
    {
        using var h = new Harness();
        var group = h.Group("a", "b", "c");
        await h.Tick();
        await h.Tick(10);
        (group.Members[0], group.Members[2]) = (group.Members[2], group.Members[0]);   // c b a, last ran a
        h.Profile.NotifyChanged();
        await h.Tick(10);
        group.Members.Insert(1, new TimerGroupMember { Message = "new" });              // c new b a, last ran c
        h.Profile.NotifyChanged();
        await h.Tick(10);
        group.Members.Single(m => m.Message == "b").Enabled = false;
        group.Members.RemoveAll(m => m.Message == "new");
        h.Profile.NotifyChanged();
        await h.Tick(10);
        Assert.Equal(["a", "c", "new", "a"], h.Twitch.Messages);
    }

    [Fact]
    public async Task Rotation_continues_when_the_last_item_is_deleted_before_a_restart()
    {
        using var root = new TempDir();
        var paths = new AppPaths(root.Path);
        using (var h = new Harness(paths))
        {
            var group = h.Group("a", "b", "c");
            await h.Tick();
            await h.Tick(10);
            await h.Tick(10);
            group.Members.RemoveAll(m => m.Message == "b");
            h.Profile.NotifyChanged();
        }
        using var restarted = new Harness(paths);
        await restarted.Tick();
        await restarted.Tick(10);
        await restarted.Tick(10);
        Assert.Equal(["c", "a"], restarted.Twitch.Messages);
    }

    [Fact]
    public async Task Another_profile_folder_has_its_own_position()
    {
        using var root = new TempDir();
        using var otherRoot = new TempDir();
        async Task<List<string>> Run(TempDir folder, bool add)
        {
            using var h = new Harness(new AppPaths(folder.Path));
            if (add) h.Group("a", "b", "c");
            await h.Tick();
            await h.Tick(10);
            return h.Twitch.Messages;
        }
        Assert.Equal(["a"], await Run(root, add: true));
        Assert.Equal(["a"], await Run(otherRoot, add: true));
        Assert.Equal(["b"], await Run(root, add: false));
        Assert.Equal(["b"], await Run(otherRoot, add: false));
    }

    [Fact]
    public async Task Shuffle_round_takes_in_edits_and_never_repeats_an_item_back_to_back()
    {
        using var h = new Harness();
        var group = h.Group("a", "b", "c", "d");
        group.Shuffle = true;
        h.Profile.NotifyChanged();
        await h.Tick();
        await h.Tick(10);
        await h.Tick(10);
        var unplayed = group.Members.Where(m => !h.Twitch.Messages.Contains(m.Message!)).ToList();
        unplayed[0].Enabled = false;
        group.Members.Add(new TimerGroupMember { Message = "e" });
        h.Profile.NotifyChanged();
        await h.Tick(10);
        await h.Tick(10);
        Assert.Equal(4, h.Twitch.Messages.Distinct().Count());
        Assert.DoesNotContain(unplayed[0].Message, h.Twitch.Messages);

        for (var i = 0; i < 40; i++)
        {
            // Switching to order and back starts a new round.
            group.Shuffle = i % 4 != 0;
            h.Profile.NotifyChanged();
            await h.Tick(10);
        }
        Assert.All(h.Twitch.Messages.Zip(h.Twitch.Messages.Skip(1)), pair => Assert.NotEqual(pair.First, pair.Second));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task One_item_repeats_and_a_group_with_all_items_off_waits(bool shuffle)
    {
        using var h = new Harness();
        var group = h.Group("only");
        group.Shuffle = shuffle;
        h.Profile.NotifyChanged();
        await h.Tick();
        await h.Tick(10);
        await h.Tick(10);
        group.Members[0].Enabled = false;
        h.Profile.NotifyChanged();
        await h.Tick(10);
        Assert.False(h.Timers.TryRunNextGroup("Default"));
        group.Members[0].Enabled = true;
        h.Profile.NotifyChanged();
        await h.Tick();
        Assert.Equal(["only", "only"], h.Twitch.Messages);
        await h.Tick(10);
        Assert.Equal(3, h.Twitch.Messages.Count);
    }

    [Fact]
    public async Task Changing_the_interval_starts_the_wait_again()
    {
        using var h = new Harness();
        var group = h.Group("a", "b");
        await h.Tick();
        await h.Tick(9);
        group.IntervalSeconds = 20;
        h.Profile.NotifyChanged();
        await h.Tick(5);
        await h.Tick(19);
        Assert.Empty(h.Twitch.Messages);
        await h.Tick(1);
        Assert.Equal(["a"], h.Twitch.Messages);
    }

    [Fact]
    public async Task A_due_group_short_of_chat_runs_once_when_the_lines_arrive()
    {
        using var h = new Harness();
        var group = h.Group("a", "b");
        group.MinChatLines = 2;
        h.Profile.NotifyChanged();
        await h.Tick();
        await h.Tick(13);
        h.ChatLine();
        await h.Tick(1);
        Assert.Empty(h.Twitch.Messages);
        h.ChatLine();
        await h.Tick(1);
        Assert.Equal(["a"], h.Twitch.Messages);
        for (var i = 0; i < 5; i++) h.ChatLine();
        await h.Tick(9);
        Assert.Single(h.Twitch.Messages);
        await h.Tick(1);
        Assert.Equal(["a", "b"], h.Twitch.Messages);
    }

    [Theory]
    [InlineData("isInternal", false)]
    [InlineData("isBotAccount", false)]
    [InlineData("isModerator", true)]
    public async Task Cuebots_own_messages_do_not_keep_a_group_going(string flag, bool counts)
    {
        using var h = new Harness();
        h.Group("a").MinChatLines = 1;
        h.Profile.NotifyChanged();
        await h.Tick();
        h.ChatLine(flag);
        await h.Tick(10);
        Assert.Equal(counts ? 1 : 0, h.Twitch.Messages.Count);
    }

    [Fact]
    public async Task Going_live_after_a_long_time_offline_gives_one_turn()
    {
        using var h = new Harness();
        h.Group("a", "b").OnlyWhileLive = true;
        h.Profile.NotifyChanged();
        await h.Tick();
        for (var i = 0; i < 100; i++) await h.Tick(5);
        h.Twitch.IsLive = true;
        for (var i = 0; i < 2; i++) await h.Tick(5);
        Assert.Equal(["a"], h.Twitch.Messages);
        h.Twitch.IsLive = false;
        for (var i = 0; i < 10; i++) await h.Tick(5);
        Assert.Single(h.Twitch.Messages);
    }

    [Fact]
    public async Task Master_switch_lets_a_running_item_finish_and_a_busy_group_does_not_hold_up_another()
    {
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var finish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var h = new Harness(new HoldStep(entered, finish));
        var hold = new ActionDefinition { Name = "Hold", SubActions = [new() { Type = "test.hold" }] };
        h.Profile.Profile.Actions.Add(hold);
        h.Group("after").Members.Insert(0, new TimerGroupMember { ActionId = hold.Id });
        h.Group("other");

        await h.Tick();
        var running = h.Tick(10);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Equal("other", await h.Twitch.FirstMessage.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        h.Profile.Profile.TimerGroupsPaused = true;
        h.Profile.NotifyChanged();
        await h.Tick(100);
        finish.SetResult();
        await running;
        await h.Tick(100);
        Assert.Equal(["other"], h.Twitch.Messages);

        h.Profile.Profile.TimerGroupsPaused = false;
        h.Profile.NotifyChanged();
        await h.Tick();
        await h.Tick(9);
        Assert.Single(h.Twitch.Messages);
        await h.Tick(1);
        Assert.Equal(["after", "other", "other"], h.Twitch.Messages.Order());
    }

    [Fact]
    public async Task Closing_during_a_run_ends_it_and_keeps_the_position()
    {
        using var root = new TempDir();
        var paths = new AppPaths(root.Path);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task running;
        using (var h = new Harness(paths, new HoldStep(entered, new TaskCompletionSource())))
        {
            var hold = new ActionDefinition { Name = "Hold", SubActions = [new() { Type = "test.hold" }] };
            h.Profile.Profile.Actions.Add(hold);
            h.Group("after").Members.Insert(0, new TimerGroupMember { ActionId = hold.Id });
            h.Profile.NotifyChanged();
            await h.Tick();
            running = h.Tick(10);
            await entered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            h.Timers.Dispose();
            await running.WaitAsync(TimeSpan.FromSeconds(5));
            await h.Tick(10);
            Assert.False(h.Timers.TryRunNextGroup("Default"));
        }
        using var restarted = new Harness(paths);
        await restarted.Tick();
        await restarted.Tick(10);
        Assert.Equal(["after"], restarted.Twitch.Messages);
    }

    [Fact]
    public async Task Run_next_inside_a_group_cannot_go_round_in_circles()
    {
        using var h = new Harness();
        SubActionDefinition Next(string group) => new() { Type = "timers.runNextInGroup", Parameters = { ["group"] = group } };
        SubActionDefinition Say(string text) => new() { Type = "chat.send", Parameters = { ["message"] = text } };
        var one = new ActionDefinition { Name = "One", SubActions = [Next("A"), Say("own %timerGroupStarted%"), Next("B"), Say("B %timerGroupStarted%")] };
        var two = new ActionDefinition { Name = "Two", SubActions = [Next("A"), Say("back %timerGroupStarted%")] };
        h.Profile.Profile.Actions.AddRange([one, two]);
        foreach (var (name, action) in new[] { ("A", one), ("B", two) })
        {
            var group = h.Group();
            group.Name = name;
            group.IntervalSeconds = name == "A" ? 10 : 1000;
            group.Members.Add(new TimerGroupMember { ActionId = action.Id });
        }
        h.Profile.NotifyChanged();

        await h.Tick();
        await h.Tick(10);
        for (var i = 0; i < 500 && h.Messages().Length < 3; i++) await Task.Delay(10);
        Assert.Equal(["B true", "back false", "own false"], h.Messages().Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Edits_chat_and_ticks_at_the_same_time_are_safe()
    {
        using var root = new TempDir();
        using var h = new Harness(new AppPaths(root.Path));
        var group = h.Group("a", "b", "c");
        group.IntervalSeconds = 1;
        group.Shuffle = true;
        h.Profile.NotifyChanged();
        await Task.WhenAll(
            Task.Run(() =>
            {
                for (var i = 0; i < 150; i++)
                {
                    if (i % 2 == 0) group.Members.Add(new TimerGroupMember { Message = $"m{i}" });
                    else group.Members.RemoveAt(0);
                    h.Profile.NotifyChanged();
                }
            }),
            Task.Run(() => { for (var i = 0; i < 2000; i++) h.ChatLine(); }),
            Task.Run(async () => { for (var i = 0; i < 300; i++) await h.Tick(1); }),
            Task.Run(() => { for (var i = 0; i < 300; i++) h.Timers.TryRunNextGroup("Default"); }));
        await h.Tick(1);
        var before = h.Messages().Length;
        await h.Tick(1);
        Assert.InRange(before, 1, 602);
        Assert.InRange(h.Messages().Length, before, before + 1);
    }

    [Fact]
    public async Task A_member_with_its_own_platforms_uses_them_instead_of_the_groups()
    {
        using var h = new Harness();
        var post = new ActionDefinition
        {
            Name = "Post", SubActions = [new() { Type = "chat.send", Parameters = { ["message"] = "%platform%" } }],
        };
        h.Profile.Profile.Actions.Add(post);
        var group = h.Group("all", "kick");
        group.Platforms = ["Twitch"];
        group.Members[1].Platforms = ["Kick"];
        group.Members.Add(new TimerGroupMember { ActionId = post.Id, Platforms = ["Kick"] });
        h.Profile.NotifyChanged();
        await h.Tick();
        for (var i = 0; i < 3; i++) await h.Tick(10);
        Assert.Equal(["all"], h.Twitch.Messages);
        Assert.Equal(["kick", "Kick"], h.Kick.Messages);
    }

    [Fact]
    public void A_saved_file_without_groups_stays_the_same_byte_for_byte()
    {
        using var root = new TempDir();
        var file = new AppPaths(root.Path).File("actions.json");
        var saved = """
            {
              "version": 1,
              "actions": [],
              "timers": [
                {
                  "id": "6f0f2f3e-8d5c-4f0e-9d0a-0e5a4c1b2d3e",
                  "name": "Regular",
                  "intervalSeconds": 60,
                  "enabled": true,
                  "repeat": true,
                  "randomInterval": false,
                  "minIntervalSeconds": 60,
                  "maxIntervalSeconds": 300,
                  "minChatLines": 0,
                  "cron": null
                }
              ],
              "queues": []
            }
            """.ReplaceLineEndings();
        File.WriteAllText(file, saved);
        using (var h = new Harness(new AppPaths(root.Path)))
        {
            h.Timers.Tick();
            h.ChatLine();
            h.Profile.NotifyChanged();
        }
        Assert.Equal(saved, File.ReadAllText(file));
        Assert.False(File.Exists(new AppPaths(root.Path).File("timer-group-progress.json")));
    }

    [Fact]
    public async Task A_hand_edited_group_without_a_members_list_is_an_empty_group()
    {
        using var root = new TempDir();
        File.WriteAllText(new AppPaths(root.Path).File("actions.json"),
            """{"version":1,"timerGroups":[{"name":"Default","intervalSeconds":10,"members":null}]}""");
        using var h = new Harness(new AppPaths(root.Path));
        await h.Tick();
        await h.Tick(10);
        Assert.Empty(Assert.Single(h.Profile.Snapshot.TimerGroups).Members);
    }
}
