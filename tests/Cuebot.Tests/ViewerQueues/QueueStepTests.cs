using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Giveaways;
using Cuebot.Core.Points;
using Cuebot.Core.Users;
using Cuebot.Core.ViewerQueues;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Tests.ViewerQueues;

/// <summary>The queue's steps, triggers and ready-made commands in a whole Cuebot, with chat messages coming in.</summary>
public sealed class QueueStepTests : IAsyncDisposable
{
    private sealed class Sender(string platform) : IChatSender
    {
        public List<string> Sent { get; } = [];
        public string Platform => platform;
        public bool CanSend => true;

        public Task SendAsync(string text, CancellationToken ct = default)
        {
            lock (Sent) Sent.Add(text);
            return Task.CompletedTask;
        }

        public string Last
        {
            get { lock (Sent) return Sent.LastOrDefault() ?? ""; }
        }
    }

    private readonly TempDir _dir = new();
    private readonly Sender _twitch = new("Twitch");
    private readonly ServiceProvider _services;

    public QueueStepTests()
    {
        _services = new ServiceCollection().AddCuebotCore(new AppPaths(_dir.Path)).AddSingleton<IChatSender>(_twitch).BuildServiceProvider();
        Get<ActionEngine>().Start();
        Get<CommandService>();
        Get<UserRegistry>();
    }

    private T Get<T>() where T : notnull => _services.GetRequiredService<T>();
    private ViewerQueue Queue => Get<ViewerQueue>();

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        _dir.Dispose();
    }

    private void Say(string text, string user = "Ann", string id = "1", bool subscriber = false) => Get<EventBus>().Publish(new BotEvent(ChatHub.MessageEvent,
        new Dictionary<string, object?>
        {
            ["platform"] = "Twitch", ["user"] = user, ["userName"] = user.ToLowerInvariant(), ["userId"] = id, ["message"] = text,
            ["messageId"] = Guid.NewGuid().ToString(), ["isSubscriber"] = subscriber,
        }));

    /// <summary>Says it and waits for the answer in chat.</summary>
    private async Task<string> Ask(string text, string user = "Ann", string id = "1")
    {
        int before;
        lock (_twitch.Sent) before = _twitch.Sent.Count;
        Say(text, user, id);
        await Until(() => { lock (_twitch.Sent) return _twitch.Sent.Count > before; });
        return _twitch.Last;
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }

    private async Task MakeCommands()
    {
        foreach (var starter in QueueStarters.List)
        {
            await Get<CommandStarters>().CreateAsync(starter);
            await Get<CommandStarters>().SetEnabledAsync(starter, true);
            var command = Get<CommandStore>().Get(starter.CommandId)!;
            command.UserCooldownSeconds = 0;
            Get<CommandStore>().Save(command);
        }
    }

    private async Task<Dictionary<string, object?>> Run(string type, Dictionary<string, string>? parameters = null, Dictionary<string, object?>? args = null)
    {
        ActionRunRecord? record = null;
        void Done(ActionRunRecord r) => record = r;
        var engine = Get<ActionEngine>();
        engine.RunCompleted += Done;
        try { Assert.True(await engine.RunAsync(new ActionDefinition { Name = "Try", SubActions = [new() { Type = type, Parameters = parameters ?? [] }] }, args)); }
        finally { engine.RunCompleted -= Done; }
        return new(record!.Arguments!, StringComparer.OrdinalIgnoreCase);
    }

    private static Dictionary<string, object?> From(string user, string id, string input = "") =>
        new(StringComparer.OrdinalIgnoreCase) { ["platform"] = "Twitch", ["user"] = user, ["userName"] = user.ToLowerInvariant(), ["userId"] = id, ["rawInput"] = input };

    [Fact]
    public async Task The_ready_made_commands_answer_in_every_case()
    {
        await MakeCommands();
        Assert.Equal("Ann, the queue is closed.", await Ask("!join"));
        Queue.SetOpen(true);
        Assert.Equal("Nobody is waiting.", await Ask("!queue"));
        Assert.Equal("Ann, you are not in the queue.", await Ask("!position"));
        Assert.Equal("Ann, you are number 1 in the queue.", await Ask("!join"));
        Assert.Equal("Bob, you are number 2 in the queue.", await Ask("!join", "Bob", "2"));
        Assert.Equal("Bob, you already have place 2.", await Ask("!join", "Bob", "2"));
        Assert.Equal("Bob, you are number 2 of 2.", await Ask("!position", "Bob", "2"));
        Assert.Equal("Waiting: 2. Next up: 1. Ann, 2. Bob", await Ask("!queue"));
        Queue.UpdateSettings(s => s.MaxSize = 2);
        Assert.Equal("Cat, the queue is full.", await Ask("!join", "Cat", "3"));
        Queue.UpdateSettings(s => { s.MaxSize = 0; s.Who = BuiltInGroups.Moderators; });
        Assert.Equal("Cat, you cannot join this queue right now.", await Ask("!join", "Cat", "3"));
        Assert.Equal("Ann left the queue.", await Ask("!leave"));
        Assert.Equal("Ann, you are not in the queue.", await Ask("!leave"));
    }

    [Fact]
    public async Task What_joining_cost_is_given_back_when_the_viewer_did_not_get_in()
    {
        await MakeCommands();
        var command = Get<CommandStore>().Get(QueueStarters.List[0].CommandId)!;
        command.ExtraRules = new CommandRules { Requirements = [new() { Kind = RequirementKind.Cost, Amount = 40 }] };
        Get<CommandStore>().Save(command);
        var points = Get<PointsService>();
        points.Set("Twitch", "1", "ann", 100);

        await Ask("!join");
        await Until(() => points.Get("Twitch", "1") == 100);
        Queue.SetOpen(true);
        await Ask("!join");
        Assert.Equal(60, points.Get("Twitch", "1"));
        await Ask("!join");
        await Until(() => points.Get("Twitch", "1") == 60);
        // Nothing failed: the run is an ordinary one in the history.
        Assert.All(Get<ActionEngine>().History.Entries, e => Assert.Equal(ActionRunState.Completed, e.State));
    }

    [Fact]
    public async Task Steps_say_what_happened_in_variables()
    {
        Queue.SetOpen(true);
        var join = await Run("viewerQueue.join", args: From("Ann", "1", "code %user% 42"));
        Assert.Equal((1, 1, true, ""), (join["queuePosition"], join["queueTotal"], join["queueOpen"], join["queueReason"]));
        await Run("viewerQueue.join", new() { ["place"] = "At the front" }, From("Bob", "2"));
        var list = await Run("viewerQueue.get", new() { ["count"] = "1" });
        Assert.Equal(("1. Bob", "@bob", "Bob", 2, false), (list["queueList"], list["queueUsers"], list["queueUser1"], list["queueTotal"], list.ContainsKey("queueUser2")));

        // Somebody waiting is found by name, with or without the @.
        var place = await Run("viewerQueue.position", new() { ["userName"] = "@ANN" }, From("Mod", "9"));
        Assert.Equal(2, place["queuePosition"]);
        Assert.Equal(1, (await Run("viewerQueue.move", new() { ["userName"] = "ann" }, From("Mod", "9")))["queuePosition"]);
        Assert.Equal("unknownViewer", (await Run("viewerQueue.leave", new() { ["userName"] = "nobody" }, From("Mod", "9")))["queueReason"]);

        var taken = await Run("viewerQueue.take", args: From("Mod", "9"));
        Assert.Equal(("Ann", "ann", "1", "Twitch", "code %user% 42", "Mod", 1),
            (taken["queueUser"], taken["queueUserName"], taken["queueUserId"], taken["queuePlatform"], taken["queueInput"], taken["user"], taken["queueTotal"]));
        Assert.Equal(1, (await Run("viewerQueue.clear"))["queueCleared"]);
        Assert.Equal(("empty", ""), ((await Run("viewerQueue.take"))["queueReason"], (await Run("viewerQueue.take"))["queueUser"]));

        Assert.Equal(false, (await Run("viewerQueue.open", new() { ["mode"] = "Switch" }))["queueOpen"]);
        Assert.Equal("closed", (await Run("viewerQueue.join", args: From("Cat", "3")))["queueReason"]);
        Assert.Equal("", (await Run("viewerQueue.join", new() { ["ignoreRules"] = "true" }, From("Cat", "3")))["queueReason"]);
        await Run("viewerQueue.open", new() { ["mode"] = "Close", ["empty"] = "true" });
        Assert.Equal(0, Queue.Total);
    }

    [Fact]
    public async Task A_known_viewer_can_be_added_by_name_with_the_roles_they_have()
    {
        Queue.SetOpen(true);
        Queue.UpdateSettings(s => s.Who = BuiltInGroups.Subscribers);
        Say("hi", "Sue", "5", subscriber: true);
        Assert.Equal(1, (await Run("viewerQueue.join", new() { ["userName"] = "sue" }, From("Mod", "9", "sue")))["queuePosition"]);
        var sue = Assert.Single(Queue.Viewers);
        Assert.Equal(("5", "Sue", null), (sue.UserId, sue.ShownName, sue.Input));   // what the mod typed is not hers
        Assert.Equal("unknownViewer", (await Run("viewerQueue.join", new() { ["userName"] = "stranger" }, From("Mod", "9")))["queueReason"]);
        Assert.Equal("unknownViewer", (await Run("viewerQueue.join"))["queueReason"]);
    }

    [Fact]
    public async Task Being_taken_starts_an_action_for_that_viewer_and_their_words_stay_text()
    {
        await Get<ProfileService>().EditAsync(p => p.Actions.Add(new ActionDefinition
        {
            Name = "Your turn", Triggers = [new() { Type = "viewerQueue.taken", Settings = { ["platform"] = "Twitch" } }],
            SubActions = [new() { Type = "chat.send", Parameters = { ["platform"] = "All", ["message"] = "@%userName% is up with %queueInput%, %queueTotal% left" } }],
        }));
        Queue.SetOpen(true);
        await Queue.JoinAsync(QueuedViewer.Of("Twitch", "1", "ann", "Ann", input: "%queueTotal% $math(1+1)$"));
        await Queue.TakeAsync();
        await Until(() => _twitch.Last.Length > 0);
        Assert.Equal("@ann is up with %queueTotal% $math(1+1)$, 0 left", _twitch.Last);
    }

    [Fact]
    public void A_giveaway_with_the_same_word_is_pointed_out()
    {
        var join = QueueStarters.List[0];
        Assert.Empty(Get<CommandStarters>().Conflicts(join));
        Get<Cuebot.Core.Giveaways.Giveaways>().Open(new GiveawayOptions { Title = "Game", Command = "!join" });
        Assert.Contains("giveaway", Assert.Single(Get<CommandStarters>().Conflicts(join)));
        Assert.Empty(Get<CommandStarters>().Conflicts(join, "!play"));
    }

    [Theory]
    [InlineData("closed", 0)]
    [InlineData("not allowed", 0)]
    [InlineData("full", 0)]
    [InlineData("already in", 0)]
    [InlineData("second refused", 1)]
    [InlineData("later failure", 1)]
    [InlineData("cancel after join", 1)]
    public async Task One_price_for_a_place_in_a_waited_for_action(string scenario, int paid)
    {
        await MakeCommands();
        var starter = QueueStarters.List[0];
        var command = Get<CommandStore>().Get(starter.CommandId)!;
        command.ExtraRules = new CommandRules
        {
            Requirements = [new() { Kind = RequirementKind.Cost, Amount = 40 }],
            RefundOnFailure = scenario is "later failure" or "cancel after join",
        };
        Get<CommandStore>().Save(command);
        Queue.SetOpen(scenario != "closed");
        if (scenario == "not allowed") Queue.UpdateSettings(s => s.Who = "@Subscribers");
        if (scenario == "full")
        {
            Queue.UpdateSettings(s => s.MaxSize = 1);
            await Queue.JoinAsync(QueuedViewer.Of("Twitch", "2", "bob"));
        }
        if (scenario == "already in") await Queue.JoinAsync(QueuedViewer.Of("Twitch", "1", "ann"));
        var inner = new ActionDefinition { Name = "Try joining", SubActions = [new() { Type = "viewerQueue.join" }] };
        await Get<ProfileService>().EditAsync(p =>
        {
            p.Actions.Add(inner);
            var action = p.Actions.Single(a => a.Id == starter.ActionId);
            action.SubActions = [new() { Type = "core.runAction", Parameters = { ["action"] = inner.Name, ["wait"] = "true" } }];
            if (scenario == "second refused") action.SubActions.Add(new() { Type = "viewerQueue.join" });
            if (scenario == "later failure") action.SubActions.Add(new() { Type = "test.missing" });
            if (scenario == "cancel after join") action.SubActions.Add(new() { Type = "core.delay", Parameters = { ["milliseconds"] = "60000" } });
        });
        var points = Get<PointsService>();
        points.Set("Twitch", "1", "ann", 100);
        var refunds = 0;
        points.Changed += change => { if (change.Reason == "refund") Interlocked.Increment(ref refunds); };
        var engine = Get<ActionEngine>();
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        engine.RunCompleted += r => { if (r.ActionName != inner.Name) done.TrySetResult(); };
        Say("!join");
        if (scenario == "cancel after join") engine.CancelRuns(starter.ActionId);
        await done.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Get<CommandService>().Dispose(); // wait for all receipts
        Assert.Equal((100L - 40 * paid, 1 - paid), (points.Get("Twitch", "1"), refunds));
        Assert.Equal(scenario == "already in" || paid == 1, Queue.Viewers.Any(v => v.UserId == "1"));
    }

    [Fact]
    public async Task A_name_or_a_trigger_id_does_not_cross_platforms()
    {
        Queue.SetOpen(true);
        await Queue.JoinAsync(QueuedViewer.Of("Kick", "1", "ann"));
        Assert.Equal(0, (await Run("viewerQueue.leave", new() { ["userName"] = "ann" }, From("Mod", "9")))["queuePosition"]);
        Assert.Equal(0, (await Run("viewerQueue.leave", new() { ["platform"] = "Kick" }, From("Ann", "1")))["queuePosition"]);
        await Queue.JoinAsync(QueuedViewer.Of("Twitch", "2", "ann"));
        Assert.Equal(2, (await Run("viewerQueue.leave", new() { ["userName"] = "ann" }, From("Mod", "9")))["queuePosition"]);
        Assert.Equal("kick", Assert.Single(Queue.Viewers).Platform);
    }

    [Fact]
    public async Task Chat_updates_the_waiting_name_by_id_and_a_new_owner_cannot_use_the_old_name()
    {
        Queue.SetOpen(true);
        await Queue.JoinAsync(QueuedViewer.Of("Twitch", "1", "ann", "Ann", ChatRoles.Moderator));
        Say("hi", "Nova", "1");
        Say("hi", "Ann", "2");
        Assert.Equal("Nova", Assert.Single(Queue.Viewers).ShownName);
        Assert.Equal(0, (await Run("viewerQueue.leave", new() { ["userName"] = "ann" }, From("Mod", "9")))["queuePosition"]);
        var turn = await Queue.TakeAsync();
        Assert.Equal(("nova", ChatRoles.None), (turn!.Viewer.UserName, turn.Viewer.Roles));
    }

    [Fact]
    public async Task Repeated_queue_reads_do_not_reuse_a_name_after_it_is_forgotten()
    {
        Queue.SetOpen(true);
        await Queue.JoinAsync(QueuedViewer.Of("Twitch", "1", "ann"));
        var args = await Run("viewerQueue.get");
        Assert.Equal("ann", args["queueUser1"]);
        var viewers = Get<ViewerData>();
        Assert.NotNull(viewers.Export("Twitch", "1", "ann")["viewer queue"]);
        Assert.False(viewers.Forget("Twitch", "1", "ann").Incomplete);
        Assert.Null(viewers.Export("Twitch", "1", "ann")["viewer queue"]);
        Assert.DoesNotContain("ann", Queue.Snapshot().ToJsonString());
        Assert.False((await Run("viewerQueue.get", args: args)).ContainsKey("queueUser1"));
    }

    [Fact]
    public async Task A_called_action_that_checks_its_own_price_returns_a_refused_join_once()
    {
        await MakeCommands();
        var starter = QueueStarters.List[0];
        var command = Get<CommandStore>().Get(starter.CommandId)!;
        command.ExtraRules = new CommandRules { Requirements = [new() { Kind = RequirementKind.Cost, Amount = 40 }] };
        Get<CommandStore>().Save(command);
        var points = Get<PointsService>();
        points.Set("Twitch", "1", "ann", 100);
        var refunds = 0;
        points.Changed += change => { if (change.Reason == "refund") refunds++; };
        var call = new ActionDefinition
        {
            Name = "Pay in the child",
            SubActions = [new() { Type = "core.runAction", Parameters = { ["action"] = starter.ActionId.ToString(), ["checkRules"] = "true" } }],
        };
        await Get<ActionEngine>().RunAsync(call, From("Ann", "1"));
        Assert.Equal((100L, 1), (points.Get("Twitch", "1"), refunds));
        Queue.SetOpen(true);
        await Get<ActionEngine>().RunAsync(call, From("Ann", "1"));
        Assert.Equal((60L, 1), (points.Get("Twitch", "1"), refunds));
    }
}
