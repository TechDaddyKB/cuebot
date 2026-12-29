using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer;
using Cuebot.Core.Variables;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users;
using Cuebot.Core.ViewerQueues;
using Cuebot.Tests.Commands;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>The viewer queue of the source: its steps, its two commands and its setting.</summary>
public sealed class ViewerQueueImportTests : IAsyncLifetime
{
    private readonly ImportWorld _w = new();

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => _w.DisposeAsync().AsTask();

    private ImportHost H => _w.Host;
    private ViewerQueue Queue => H.Get<ViewerQueue>();

    private static JsonObject Do(int mode, JsonObject? fields = null)
    {
        var step = Step("GameQueueActionModel", 9, new() { ["ActionType"] = mode });
        foreach (var (key, value) in fields ?? []) step[key] = value?.DeepClone();
        return step;
    }

    private static JsonObject Role(long role, string more = "") =>
        new() { ["RoleRequirement"] = JsonNode.Parse(("{'StreamingPlatform':99999,'UserRole':" + role + more + "}").Replace('\'', '"')) };

    private void Approve() => H.Edit(p => p.Actions.ForEach(a =>
    {
        a.Enabled = true;
        StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
    }));

    private static QueuedViewer Viewer(string name, string input = "") => QueuedViewer.Of("twitch", "id-" + name, name, name, input: input);

    [Theory]
    [InlineData(0, "viewerQueue.join(place=At the end)")]
    [InlineData(1, "viewerQueue.position()")]
    [InlineData(2, "viewerQueue.get(count=5)")]
    [InlineData(3, "viewerQueue.leave()")]
    [InlineData(4, "viewerQueue.take(pick=The first)")]
    [InlineData(5, "viewerQueue.take(pick=A random one)")]
    [InlineData(6, "viewerQueue.take(pick=The first)")]
    [InlineData(7, "viewerQueue.open(mode=Switch, empty=true)")]
    [InlineData(8, "viewerQueue.clear()")]
    [InlineData(9, "viewerQueue.join(place=At the front)")]
    [InlineData(10, "viewerQueue.open(mode=Open, empty=true)")]
    [InlineData(11, "viewerQueue.open(mode=Close, empty=true)")]
    [InlineData(12, "note")]
    public async Task A_step_becomes_the_step_of_Cuebot(int mode, string expected)
    {
        _w.AddChat("Test", "test", [Do(mode)]);
        var item = (await _w.ImportAsync()).Plan.Items.Single(i => i.Name == "Test");
        Assert.Equal(expected, ServiceStepTable.Show(H.Action("Test").SubActions.Single()));
        // The other bot answered in chat by itself, so these need steps for it. The rest was silent.
        Assert.Equal(mode is 0 or 1 or 2 or 9, H.Action("Test").SubActions.Single().Branches.Count > 0);
        Assert.Equal(expected == "note" ? MoveOutcome.NeedsYou : mode is 7 or 8 or 10 or 11 ? MoveOutcome.NeedsYou : mode is 0 or 1 or 2 or 9 ? MoveOutcome.Differs : MoveOutcome.Ready,
            expected == "note" && item.Outcome > MoveOutcome.NeedsYou ? MoveOutcome.NeedsYou : item.Outcome);
    }

    [Theory]
    [InlineData(100, "", false, "", null)]
    [InlineData(600, "", false, "@Subscribers, @Moderators, @Broadcasters", null)]
    [InlineData(500, "", false, "@VIPs, @Subscribers, @Moderators, @Broadcasters", null)]
    [InlineData(500, "", true, "@VIPs", null)]
    [InlineData(600, "", true, "@Subscribers", "higher tiers")]
    [InlineData(600, ",'SubscriberTier':3", true, "@Subscribers T3", null)]
    [InlineData(600, ",'SubscriberTier':2", false, "@Subscribers T2+, @Moderators, @Broadcasters", null)]
    [InlineData(123456, "", false, null, "no group")]
    [InlineData(600, ",'PatreonBenefitID':'x'", false, null, "no group")]
    [InlineData(600, ",'StreamingPlatform':2", false, null, "one platform")]
    public async Task The_first_of_a_role_is_picked_from_the_same_people(long role, string more, bool exact, string? group, string? told)
    {
        _w.Source.Json["ExplicitUserRoleRequirements"] = exact;
        var step = Do(6, Role(role, more.Contains("StreamingPlatform", StringComparison.Ordinal) ? "" : more));
        if (more.Contains("StreamingPlatform", StringComparison.Ordinal)) step["RoleRequirement"]!["StreamingPlatform"] = 2;
        _w.AddChat("Test", "test", [step]);
        var item = (await _w.ImportAsync()).Plan.Items.Single(i => i.Name == "Test");
        var made = H.Action("Test").SubActions.Single();
        Assert.Equal((group is null, group is null ? "" : group), (made.Type == "core.comment", made.Parameters.GetValueOrDefault("group", "")));
        if (told is null) Assert.DoesNotContain(item.Reasons, r => r.Outcome == MoveOutcome.Differs);
        else Assert.Contains(item.Reasons, r => r.Text.Contains(told, StringComparison.Ordinal));
        Assert.All(item.Notes, n => Assert.Contains(item.Reasons, r => r.Text == n));
        Assert.All(item.Placeholders, p => Assert.Contains(item.Reasons, r => p.EndsWith(r.Text, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task Imported_commands_run_the_queue()
    {
        _w.AddChat("Open", "open", [Do(10)]);
        _w.AddChat("Join", "join", [Do(0)]);
        _w.AddChat("Add", "add", [Do(9, new() { ["TargetUsername"] = "$arg1username" })]);
        _w.AddChat("Leave", "leave", [Do(3)]);
        _w.AddChat("Close", "close", [Do(11)]);
        await _w.ImportAsync();
        Approve();
        H.Get<UserRegistry>();
        H.Bus.Publish(Chat.Message("hi", "zoe", "77"));

        await Run("Join", "ann", "");
        Assert.Equal(0, Queue.Total);   // it is closed
        await Run("Open", "ann", "");
        await Run("Join", "ann", "steam ann99");
        await Run("Join", "bob", "");
        await Run("Join", "ann", "");
        await Run("Add", "ann", "@zoe");
        Assert.Equal(["zoe", "ann", "bob"], Queue.Viewers.Select(v => v.UserName));
        await Run("Leave", "ann", "");
        Assert.Equal(["zoe", "bob"], Queue.Viewers.Select(v => v.UserName));
        await Run("Close", "ann", "");
        Assert.Equal((false, 0), (Queue.IsOpen, Queue.Total));

        Task Run(string action, string name, string input)
        {
            var args = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
            {
                ["platform"] = "Twitch", ["user"] = name, ["userName"] = name, ["userId"] = "id-" + name, ["rawInput"] = input,
            };
            var words = input.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < words.Length; i++) args["input" + i] = words[i];
            return H.Get<ActionEngine>().RunAsync(H.Action(action), args);
        }
    }

    [Fact]
    public async Task What_ran_for_joining_and_being_picked_gets_a_trigger()
    {
        static JsonObject Keep(string name, string text) =>
            Step("SpecialIdentifierActionModel", 12, new() { ["SpecialIdentifierName"] = name, ["ReplacementText"] = text, ["MakeGloballyUsable"] = true });
        var joined = _w.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Joined" }, [Keep("lastjoin", "$username is $queueposition of $gamequeuetotal")]);
        var picked = _w.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Picked" }, [Keep("lastpick", "$username wrote $allargs")]);
        _w.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Something else" }, [Say("hi")]);
        _w.AddChat("Again", "again", [Step("CommandActionModel", 20, new() { ["ActionType"] = 2, ["CommandID"] = joined })]);
        (_w.Source.Json["GameQueueUserJoinedCommandID"], _w.Source.Json["GameQueueUserSelectedCommandID"]) = (joined, picked);
        var plan = (await _w.ImportAsync()).Plan;

        Assert.Equal([ViewerQueueEvents.Joined], H.Action("Joined").Triggers.Select(t => t.Type));
        Assert.Equal([ViewerQueueEvents.Taken], H.Action("Picked").Triggers.Select(t => t.Type));
        Assert.False(H.Action("Joined").Enabled);
        Assert.DoesNotContain(H.Profile.Snapshot.Actions, a => a.Name == "Something else");
        Assert.Empty(plan.Items.Single(i => i.Name == "Again").Placeholders);
        Assert.Empty(plan.Items.Single(i => i.Name == "Joined").KeptOff);
        Assert.Contains(plan.Items, i => i.Name == "Command for joining the viewer queue" && i.Outcome == MoveOutcome.Ready);

        Approve();
        H.Get<ActionEngine>().Start();
        Queue.SetOpen(true);
        await Queue.JoinAsync(Viewer("%user%", "my $username code"));
        await Until(() => H.Globals.Get("lastjoin") is not null);
        Assert.Equal("%user% is 1 of 1", H.Globals.Get("lastjoin"));
        await Queue.TakeAsync();
        await Until(() => H.Globals.Get("lastpick") is not null);
        Assert.Equal("%user% wrote my $username code", H.Globals.Get("lastpick"));   // a viewer's words are never filled in
        Assert.False((await _w.ImportAsync()).Plan.HasChanges);
    }

    [Fact]
    public async Task Subscribers_first_comes_over_once_and_can_be_undone()
    {
        _w.Source.Json["GameQueueSubPriority"] = true;
        var plan = (await _w.ImportAsync()).Plan;
        Assert.True(Queue.Settings.SubscribersFirst);
        Assert.Contains(plan.Report.Items, i => i.Name == "Subscribers first in the viewer queue" && i.Outcome == MoveOutcome.Ready);
        Assert.True(Assert.Single(plan.Items, i => i.Name == "Subscribers first in the viewer queue").IsWritten);
        Assert.False((await _w.ImportAsync()).Plan.HasChanges);
        await H.Import.UndoAsync();
        Assert.False(Queue.Settings.SubscribersFirst);
    }

    [Fact]
    public async Task A_rule_the_streamer_switched_off_stays_off()
    {
        _w.Source.Json["GameQueueSubPriority"] = true;
        Queue.UpdateSettings(s => s.MaxSize = 12);
        await _w.ImportAsync();
        Queue.UpdateSettings(s => s.SubscribersFirst = false);
        await _w.ImportAsync();
        Assert.Equal((false, 12), (Queue.Settings.SubscribersFirst, Queue.Settings.MaxSize));
    }

    [Fact]
    public async Task Without_the_setting_nothing_about_the_queue_is_written()
    {
        _w.Source.Json["GameQueueSubPriority"] = false;
        var plan = (await _w.ImportAsync()).Plan;
        Assert.DoesNotContain(plan.Items, i => i.Name.Contains("viewer queue", StringComparison.OrdinalIgnoreCase));
        Assert.False(Queue.Settings.SubscribersFirst);
    }

    private static async Task Until(Func<bool> done)
    {
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        while (!done()) await Task.Delay(10, limit.Token);
    }

    [Theory]
    [InlineData("GameQueueUserJoinedCommandID", "Command for joining the viewer queue")]
    [InlineData("GameQueueUserSelectedCommandID", "Command for being picked from the viewer queue")]
    public async Task A_missing_queue_command_is_not_reported_as_ready(string key, string title)
    {
        _w.Source.Json[key] = Guid.NewGuid();
        var plan = (await _w.ImportAsync()).Plan;
        Assert.Contains(plan.Report.Items, i => i.Name == title && i.Outcome == MoveOutcome.NeedsYou);
        Assert.Contains(plan.Items, i => i.Name == title && i.Outcome == MoveOutcome.NeedsYou);
    }

    [Theory]
    [InlineData("before", 100)]
    [InlineData("refused", 100)]
    [InlineData("joined", 60)]
    public async Task A_crash_during_a_paid_join_recovers_only_unspent_points(string stage, int expected)
    {
        await _w.ImportAsync();
        Queue.SetOpen(stage != "refused");
        var inner = new ActionDefinition { Name = "Inner", SubActions = [new() { Type = "viewerQueue.join" }] };
        var action = new ActionDefinition
        {
            Name = "Join", Triggers = [new() { Type = CommandService.TriggeredEvent, Settings = { ["command"] = "Enter" } }],
            SubActions = [new() { Type = "core.runAction", Parameters = { ["action"] = inner.Name } }],
        };
        action.SubActions.Insert(stage == "before" ? 0 : 1, new() { Type = "core.delay", Parameters = { ["milliseconds"] = "60000" } });
        H.Edit(p => p.Actions.AddRange([action, inner]));
        H.Commands.Save(new()
        {
            Name = "Enter", Commands = ["!enter"],
            ExtraRules = new() { Requirements = [new() { Kind = RequirementKind.Cost, Amount = 40 }] },
        });
        var engine = H.Get<ActionEngine>();
        engine.Start();
        H.Points.Set("Twitch", "1", "alice", 100);
        var commands = H.Get<CommandService>();
        try
        {
            commands.Handle(Chat.Message("!enter"));
            Assert.Equal(60, H.Points.Get("Twitch", "1"));
            H.Get<UserVariables>().Flush();
            var copy = _w.Copy("stopped");
            Assert.Equal(expected, _w.Open(copy).Points.Get("Twitch", "1"));
            Assert.Equal(expected, _w.Open(copy).Points.Get("Twitch", "1")); // no second refund
            if (stage == "joined") Assert.Equal(1, _w.Open(copy).Get<ViewerQueue>().Total);
            else
            {
                var undo = await Assert.ThrowsAsync<ImportFailedException>(() => H.Import.UndoAsync());
                Assert.Contains("queue", undo.Message, StringComparison.OrdinalIgnoreCase);
                await Assert.ThrowsAsync<ImportFailedException>(() => _w.ImportAsync());
            }
        }
        finally
        {
            engine.CancelRuns(action.Id);
            commands.Dispose();
        }
        Assert.Equal(expected, H.Points.Get("Twitch", "1"));
        Assert.Empty(H.Get<UserVariables>().Bets);
        await H.Import.UndoAsync();
    }
}
