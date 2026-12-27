using System.Text.Json.Nodes;
using Cuebot.Core;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Overlays;
using Cuebot.Core.Users;
using Cuebot.Core.ViewerQueues;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Tests.Commands;
using Cuebot.Tests.Moderation;
using Cuebot.Tests.Users.WatchTime;

namespace Cuebot.Tests.ViewerQueues;

/// <summary>The queue itself: its order and rules, one place per person, restarts, new streams, and what it tells triggers and pages.</summary>
public sealed class ViewerQueueTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly AppLog _log = new();
    private readonly TestClock _clock = new();
    private readonly EventBus _bus;
    private readonly GroupStore _groups;
    private readonly AccountLinks _links;
    private readonly UserRegistry _users;
    private readonly FakePlatform _twitch = new("Twitch");
    private readonly EventRecorder _events;
    private readonly List<JsonNode> _sent = [];
    private readonly OverlayFeed _feed;
    private readonly List<ViewerQueue> _opened = [];

    public ViewerQueueTests()
    {
        _bus = new EventBus(_log);
        _groups = new GroupStore(null, _log);
        _links = new AccountLinks(null, _log, _clock);
        _users = new UserRegistry(null, _bus, _log, _clock);
        _feed = new OverlayFeed(_log);
        _feed.Subscribe(m => _sent.Add(JsonNode.Parse(m.Json)!));
        _events = new EventRecorder(_bus, ViewerQueueEvents.Joined, ViewerQueueEvents.Left, ViewerQueueEvents.Taken, ViewerQueueEvents.Opened, ViewerQueueEvents.Closed);
    }

    public void Dispose()
    {
        foreach (var queue in _opened) queue.Dispose();
        _users.Dispose();
        _dir.Dispose();
    }

    private ViewerQueue Create(bool open = true, IdentityLinks? people = null, int random = 0, IViewerStatusSource? status = null, AccountStandings? standings = null)
    {
        var roles = new QueueRoles(_groups, status is null ? null : new ViewerStatusCache([status], time: _clock), null, _users, standings);
        var queue = new ViewerQueue(new AppPaths(_dir.Path), _log, _bus, _feed, roles, _links, people, new StreamLiveState(() => [_twitch]), _clock, new Fixed(random));
        _opened.Add(queue);
        if (open) queue.SetOpen(true);
        return queue;
    }

    /// <summary>Always the number it was given.</summary>
    private sealed class Fixed(int value) : Random
    {
        public override int Next(int maxValue) => Math.Min(value, maxValue - 1);
    }

    private sealed class Status(params string[] followers) : IViewerStatusSource
    {
        public string Platform => "Twitch";
        public Task<bool> IsFollowerAsync(string userId, CancellationToken ct) => Task.FromResult(followers.Contains(userId));
        public Task<int> SubTierAsync(string userId, CancellationToken ct) => throw new InvalidOperationException("not signed in");
    }

    private static QueuedViewer V(string name, ChatRoles roles = ChatRoles.None, string platform = "Twitch", string input = "") =>
        QueuedViewer.Of(platform, "id-" + name, name, name.ToUpperInvariant(), roles, input);

    private static async Task Fill(ViewerQueue queue, params string[] names)
    {
        foreach (var name in names) Assert.True((await queue.JoinAsync(V(name))).Joined);
    }

    private static string Line(ViewerQueue queue) => string.Join(' ', queue.Viewers.Select(v => v.UserName));

    [Fact]
    public async Task It_is_closed_and_writes_nothing_until_it_is_used()
    {
        var queue = Create(open: false);
        Assert.False(queue.IsOpen);
        Assert.Equal(new QueueJoin(QueueJoinOutcome.Closed, 0, 0), await queue.JoinAsync(V("ann")));
        queue.Dispose();
        Assert.Empty(Directory.GetFiles(_dir.Path));
        Assert.Empty(_events.Events);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task Viewers_line_up_in_order_and_joining_again_keeps_the_place()
    {
        var queue = Create();
        await Fill(queue, "ann", "bob", "cat");
        Assert.Equal(new QueueJoin(QueueJoinOutcome.AlreadyIn, 2, 3), await queue.JoinAsync(V("bob")));
        Assert.Equal(new QueueJoin(QueueJoinOutcome.AlreadyIn, 2, 3), await queue.JoinAsync(V("bob"), front: true));
        Assert.Equal(new QueueJoin(QueueJoinOutcome.Joined, 1, 4), await queue.JoinAsync(V("dan"), front: true));
        Assert.Equal("dan ann bob cat", Line(queue));
        Assert.Equal((3, 0, 4), (queue.PositionOf(V("bob")), queue.PositionOf(V("eve")), queue.Total));

        Assert.Equal(3, queue.Leave(V("bob")));
        Assert.Equal(0, queue.Leave(V("bob")));
        Assert.Equal("dan ann cat", Line(queue));
        Assert.Equal(["viewerQueue.opened", .. Enumerable.Repeat("viewerQueue.joined", 4), "viewerQueue.left"], _events.Events.Select(e => e.Type));
        var left = _events.Events[^1].Args;
        Assert.Equal(("BOB", "bob", "id-bob", "Twitch", 3, 3, "left"),
            (left["user"], left["userName"], left["userId"], left["platform"], left["queuePosition"], left["queueTotal"], left["queueReason"]));
    }

    [Fact]
    public async Task Subscribers_first_line_up_behind_the_front_and_the_other_subscribers()
    {
        var queue = Create();
        await Fill(queue, "ann");
        await queue.JoinAsync(V("sue", ChatRoles.Subscriber));
        queue.UpdateSettings(s => s.SubscribersFirst = true);
        Assert.Equal("ann sue", Line(queue));   // turning it on moves nobody
        await queue.JoinAsync(V("tom", ChatRoles.Subscriber));
        await queue.JoinAsync(V("bob"));
        Assert.Equal("ann sue tom bob", Line(queue));

        queue.Clear();
        await Fill(queue, "ann", "bob");
        await queue.JoinAsync(V("fay"), front: true);
        Assert.Equal(2, (await queue.JoinAsync(V("sue", ChatRoles.Subscriber))).Position);
        Assert.Equal(3, (await queue.JoinAsync(V("tom", ChatRoles.Subscriber))).Position);
        Assert.Equal("fay sue tom ann bob", Line(queue));
    }

    [Fact]
    public async Task A_full_queue_and_one_for_some_groups_refuse_and_say_why()
    {
        var queue = Create(status: new Status("id-fan"));
        queue.UpdateSettings(s => { s.MaxSize = 1; s.Who = " @Followers ,Friends"; });
        Assert.Equal("@Followers, Friends", queue.Settings.Who);
        _groups.AddUser("Friends", "twitch", "id-pal", "pal", createGroup: true);

        Assert.Equal(QueueJoinOutcome.NotAllowed, (await queue.JoinAsync(V("ann"))).Outcome);
        Assert.True((await queue.JoinAsync(V("fan"))).Joined);
        Assert.Equal(QueueJoinOutcome.Full, (await queue.JoinAsync(V("pal"))).Outcome);
        queue.UpdateSettings(s => s.MaxSize = 0);
        Assert.True((await queue.JoinAsync(V("pal"))).Joined);
        Assert.True((await queue.JoinAsync(V("me", ChatRoles.Broadcaster))).Joined);

        // A renamed group keeps its meaning, and a platform that cannot answer lets nobody in.
        _groups.Rename("Friends", "Best friends");
        Assert.Equal("@Followers, Best friends", queue.Settings.Who);
        queue.UpdateSettings(s => s.Who = BuiltInGroups.SubscribersT3);
        Assert.Equal("notAllowed", (await queue.JoinAsync(V("sue", ChatRoles.Subscriber))).Reason);
        queue.SetOpen(false);
        Assert.True((await queue.JoinAsync(V("vip"), ignoreRules: true)).Joined);
    }

    [Fact]
    public async Task A_person_gets_one_place_for_all_the_accounts_they_linked()
    {
        _links.Link(new LinkedAccount("twitch", "id-ann", "ann"), new LinkedAccount("kick", "id-anna", "anna"));
        var queue = Create();
        await Fill(queue, "bob", "ann");
        var kick = V("anna", platform: "Kick");
        Assert.Equal(new QueueJoin(QueueJoinOutcome.AlreadyIn, 2, 2), await queue.JoinAsync(kick));
        Assert.Equal(2, queue.PositionOf(kick));
        Assert.Equal(2, queue.Leave(kick));
        Assert.Equal("bob", Line(queue));

        queue.UpdateSettings(s => s.OnePlacePerPerson = false);
        await Fill(queue, "ann");
        Assert.True((await queue.JoinAsync(kick)).Joined);
        Assert.Equal((2, 3), (queue.PositionOf(V("ann")), queue.PositionOf(kick)));
    }

    [Fact]
    public async Task Accounts_only_the_mods_linked_count_as_one_but_the_answer_does_not_give_them_away()
    {
        using var mods = new LinkHarness();
        await mods.LinkAsync(new("Twitch", "id-ann", "ann"), new("Kick", "id-alt", "alt"));
        var queue = Create(people: mods.Links);
        await Fill(queue, "ann");
        var alt = V("alt", platform: "Kick");
        Assert.Equal(new QueueJoin(QueueJoinOutcome.NotAllowed, 0, 1), await queue.JoinAsync(alt));
        Assert.Equal((0, 0), (queue.PositionOf(alt), queue.Leave(alt)));
        mods.Settings.IdentityLinksEnabled = false;
        Assert.True((await queue.JoinAsync(alt)).Joined);
    }

    [Fact]
    public async Task The_next_one_is_the_first_a_random_one_or_the_first_of_a_group()
    {
        var queue = Create(random: 1);
        await queue.JoinAsync(V("ann", input: "steam code"));
        await queue.JoinAsync(V("sue", ChatRoles.Subscriber));
        await queue.JoinAsync(V("mod", ChatRoles.Moderator));
        await queue.JoinAsync(V("tom", ChatRoles.Subscriber));

        Assert.Equal(("mod", 3, 3), Told(await queue.TakeAsync(who: "@VIPs, @Moderators")));
        Assert.Null(await queue.TakeAsync(who: "@VIPs", strict: true));
        Assert.Equal(("tom", 3, 2), Told(await queue.TakeAsync(QueuePick.Random, "@Subscribers")));
        Assert.Equal(("ann", 1, 1), Told(await queue.TakeAsync(who: "@VIPs")));   // nobody has it, so the first
        var args = _events.OfType(ViewerQueueEvents.Taken)[^1].Args;
        Assert.Equal(("ANN", "steam code", "steam code", "code", 1, 1), (args["user"], args["queueInput"], args["rawInput"], args["input1"], args["queuePosition"], args["queueTotal"]));
        Assert.Equal("sue", (await queue.TakeAsync())!.Viewer.UserName);
        Assert.Null(await queue.TakeAsync());

        static (string, int, int) Told(QueueTurn? turn) => (turn!.Viewer.UserName, turn.Position, turn.Total);
    }

    [Fact]
    public async Task Two_presses_at_once_never_take_the_same_viewer()
    {
        var queue = Create();
        await Fill(queue, [.. Enumerable.Range(0, 60).Select(i => "v" + i)]);
        var turns = await Task.WhenAll(Enumerable.Range(0, 60).Select(_ => Task.Run(() => queue.TakeAsync())));
        Assert.Equal(60, turns.Select(t => t!.Viewer.UserName).Distinct().Count());
        // Whatever the threads did, the pages end with what is true now.
        Assert.Equal(0, _sent[^1]["event"]!["total"]!.GetValue<int>());
        var id = queue.Viewers.FirstOrDefault()?.Id ?? "gone";
        Assert.Null(queue.Take(id));
        Assert.False(queue.Remove(id));
        Assert.Equal(0, queue.Move(id, QueueMove.Up));
    }

    [Fact]
    public async Task Places_can_be_moved_and_removed()
    {
        var queue = Create();
        await Fill(queue, "ann", "bob", "cat");
        string Id(string name) => queue.IdOf(V(name))!;
        Assert.Equal(1, queue.Move(Id("bob"), QueueMove.Up));
        Assert.Equal(1, queue.Move(Id("bob"), QueueMove.Up));
        Assert.Equal("bob ann cat", Line(queue));
        Assert.Equal(2, queue.Move(Id("bob"), QueueMove.Down));
        Assert.Equal(1, queue.Move(Id("cat"), QueueMove.Front));
        Assert.Equal(3, queue.Move(Id("cat"), QueueMove.Back));
        Assert.Equal("ann bob cat", Line(queue));
        Assert.True(queue.Remove(Id("ann")));
        Assert.Equal("removed", _events.Events[^1].Args["queueReason"]);
        Assert.Equal(2, queue.Clear());
        Assert.Equal(0, queue.Clear());
        Assert.Equal("removed", _events.Events[^1].Args["queueReason"]);   // emptying starts nothing
    }

    [Fact]
    public async Task Everything_is_there_after_a_restart()
    {
        var queue = Create();
        queue.UpdateSettings(s => { s.SubscribersFirst = true; s.MaxSize = 9000; });
        await Fill(queue, "ann");
        await queue.JoinAsync(V("bob", input: "%user%"), front: true);
        queue.Dispose();

        var again = Create(open: false);
        Assert.True(again.IsOpen);
        Assert.Equal("bob ann", Line(again));
        Assert.Equal(("%user%", true, ViewerQueue.MostViewers), (again.Viewers[0].Input, again.Settings.SubscribersFirst, again.Settings.MaxSize));
        Assert.Equal(2, (await again.JoinAsync(V("sue", ChatRoles.Subscriber))).Position);
        Assert.Single(Directory.GetFiles(_dir.Path));
    }

    [Fact]
    public void Broken_places_in_the_file_are_left_out()
    {
        File.WriteAllText(Path.Combine(_dir.Path, "viewer-queue.json"),
            """{"settings":null,"open":true,"viewers":[null,{"platform":"twitch"},{"platform":"twitch","userId":"1","userName":"ann"}]}""");
        Assert.Equal("ann", Line(Create(open: false)));
    }

    [Fact]
    public async Task A_new_stream_empties_it_only_when_asked_and_a_restart_is_no_new_stream()
    {
        _twitch.IsLive = false;
        var queue = Create();
        await Fill(queue, "ann");
        Online();
        Assert.Equal(1, queue.Total);
        queue.UpdateSettings(s => s.ClearOnStreamStart = true);
        _clock.Advance(3600);
        _bus.Publish(Activity(FeedKind.StreamOffline));
        _clock.Advance(3600);
        _bus.Publish(Activity(FeedKind.StreamOnline, test: true));
        Assert.Equal(1, queue.Total);
        Online();
        Assert.Equal(0, queue.Total);
        Assert.True(queue.IsOpen);

        // Live for an hour, then Cuebot restarts and hears again that the stream is on.
        _twitch.IsLive = true;
        await Fill(queue, "bob");
        for (var i = 0; i < 60; i++) { _clock.Advance(60); queue.Tick(_clock.Now); }
        queue.Dispose();
        _clock.Advance(120);
        var again = Create(open: false);
        Online();
        Assert.Equal("bob", Line(again));

        void Online() => _bus.Publish(Activity(FeedKind.StreamOnline));
    }

    private static BotEvent Activity(FeedKind kind, bool test = false) => new(ChatHub.ActivityEvent,
        new Dictionary<string, object?> { ["platform"] = "Twitch", ["kind"] = kind.ToString(), ["isTest"] = test });

    [Fact]
    public async Task A_banned_viewer_is_out_and_stays_out()
    {
        var settings = new Cuebot.Core.Chat.Moderation.ModerationSettings();
        using var standings = new AccountStandings(_bus, _log, () => settings, time: _clock);
        var queue = Create(standings: standings);
        await Fill(queue, "ann", "bob");
        _bus.Publish(new BotEvent(ChatHub.UserBannedEvent, new Dictionary<string, object?> { ["platform"] = "Twitch", ["userId"] = "id-ann", ["userName"] = "ann" }));
        Assert.Equal("bob", Line(queue));
        Assert.Equal("banned", _events.Events[^1].Args["queueReason"]);
        Assert.Equal(QueueJoinOutcome.NotAllowed, (await queue.JoinAsync(V("ann"))).Outcome);
        Assert.Equal(QueueJoinOutcome.NotAllowed, (await queue.JoinAsync(V("nightbot"))).Outcome);
        Assert.Equal(QueueJoinOutcome.NotAllowed, (await queue.JoinAsync(V("ann"), ignoreRules: true)).Outcome);
    }

    [Fact]
    public async Task Overlay_pages_get_names_and_places_but_no_user_ids_or_typed_words()
    {
        var queue = Create();
        await queue.JoinAsync(QueuedViewer.Of("Twitch", "secret-id", "ann", "<b>Ann</b>", ChatRoles.Subscriber, "my friend code"));
        var message = _sent[^1];
        Assert.Equal(("event", "cuebot-queue"), (message["type"]!.GetValue<string>(), message["listener"]!.GetValue<string>()));
        Assert.Equal(queue.Snapshot().ToJsonString(), message["event"]!.ToJsonString());
        Assert.Equal((true, 1), (message["event"]!["open"]!.GetValue<bool>(), message["event"]!["total"]!.GetValue<int>()));
        var shown = Assert.Single(message["event"]!["viewers"]!.AsArray())!.AsObject();
        Assert.Equal(["id", "name", "platform"], shown.Select(p => p.Key));
        Assert.Equal("<b>Ann</b>", shown["name"]!.GetValue<string>());
        Assert.DoesNotContain("secret-id", message.ToJsonString());

        await Fill(queue, [.. Enumerable.Range(0, 150).Select(i => "v" + i)]);
        Assert.Equal((151, ViewerQueue.MostShown), (_sent[^1]["event"]!["total"]!.GetValue<int>(), _sent[^1]["event"]!["viewers"]!.AsArray().Count));
    }

    [Fact]
    public async Task Forgetting_renaming_moving_and_exporting_viewers()
    {
        var queue = Create();
        IViewerDataStore store = queue;
        await queue.JoinAsync(V("ann", platform: "YouTube", input: "hello"));
        await Fill(queue, "bob");
        Assert.Equal([new ViewerHolding("id-ann", "ann", true, Written: _clock.Now) { OtherName = "ANN" }], store.Holdings("youtube"));

        store.Rename("youtube", new Dictionary<string, ViewerName> { ["id-ann"] = new("Annie", "@annie") });
        Assert.Equal("Annie", queue.Viewers[0].ShownName);
        Assert.Equal("Annie", _sent[^1]["event"]!["viewers"]![0]!["name"]!.GetValue<string>());

        var row = Assert.Single(store.Export([new("YouTube", "id-ann", "Annie")])!.AsArray())!;
        Assert.Equal((1, "hello"), (row["position"]!.GetValue<int>(), row["input"]!.GetValue<string>()));
        Assert.Null(store.Export([new("Kick", "id-ann", "somebody")]));

        // The place goes to the linked account, and only the name of that one is left in the file.
        _links.Link(new("youtube", "id-ann", "Annie"), new("twitch", "id-annt", "ann_t"));
        store.MoveTo([new(new("youtube", "id-ann", "Annie"), new("twitch", "id-annt", "ann_t"))]);
        Assert.Equal("ann_t bob", Line(queue));
        Assert.DoesNotContain("nnie", await File.ReadAllTextAsync(Path.Combine(_dir.Path, "viewer-queue.json")));
        store.MoveTo([new(new("twitch", "id-annt", "ann_t"), new("twitch", "id-bob", "bob"))]);
        Assert.Equal("bob", Line(queue));

        Assert.Equal(0, store.Forget(v => v.UserId == "id-ann"));
        Assert.Equal(1, store.Forget(v => v.UserId == "id-bob"));
        Assert.DoesNotContain("bob", await File.ReadAllTextAsync(Path.Combine(_dir.Path, "viewer-queue.json")));
        Assert.Equal(0, _sent[^1]["event"]!["total"]!.GetValue<int>());
    }

    [Fact]
    public async Task Imported_wallet_links_never_identify_or_control_another_place()
    {
        var group = new AccountLinkGroup { Accounts = [new("twitch", "id-ann", "ann"), new("kick", "id-alt", "alt") { Imported = true }] };
        _links.Replace(new Dictionary<string, AccountLinkGroup?> { [group.Id] = group });
        var queue = Create();
        await Fill(queue, "ann");
        var alt = V("alt", platform: "Kick");
        Assert.Equal((0, null, 0), (queue.PositionOf(alt), queue.IdOf(alt), queue.Leave(alt)));
        Assert.True((await queue.JoinAsync(alt)).Joined);
        Assert.Equal(1, queue.Leave(V("ann")));
        Assert.Equal(0, queue.PositionOf(V("ann")));
    }

    [Fact]
    public async Task Transferring_a_place_does_not_give_away_roles_or_private_words()
    {
        var queue = Create();
        await queue.JoinAsync(V("ann", ChatRoles.Moderator, "YouTube", "private"));
        _links.Link(new("youtube", "id-ann", "ann"), new("twitch", "other", "another"));
        ((IViewerDataStore)queue).MoveTo([new(new("youtube", "id-ann", "ann"), new("twitch", "other", "another"))]);
        Assert.Null(await queue.TakeAsync(who: "@Moderators", strict: true));
        Assert.Null(Assert.Single(queue.Viewers).Input);
        Assert.DoesNotContain("private", await File.ReadAllTextAsync(Path.Combine(_dir.Path, "viewer-queue.json")));
    }

    [Fact]
    public async Task Random_selection_checks_more_than_the_first_follower()
    {
        var queue = Create(random: 1, status: new Status("id-ann", "id-cat"));
        await Fill(queue, "ann", "bob", "cat");
        Assert.Equal("cat", (await queue.TakeAsync(QueuePick.Random, "@Followers", strict: true))?.Viewer.UserName);
    }

    [Fact]
    public async Task Cancellation_does_not_change_the_line()
    {
        var queue = Create();
        await Fill(queue, "ann");
        var stopped = new CancellationToken(true);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queue.JoinAsync(V("bob"), ct: stopped));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queue.TakeAsync(ct: stopped));
        Assert.Equal("ann", Line(queue));
    }

    [Fact]
    public async Task An_imported_link_grants_neither_regular_access_nor_a_place_on_removal()
    {
        var group = new AccountLinkGroup { Accounts = [new("youtube", "id-ann", "ann") { Imported = true }, new("kick", "id-alt", "alt")] };
        using var watch = new WatchTimeService(null, _bus, _log, _users, _links, time: _clock);
        watch.UpdateSettings(s => s.RegularHours = 1);
        watch.Add("youtube", "id-ann", "ann", 90);
        _links.Replace(new Dictionary<string, AccountLinkGroup?> { [group.Id] = group });
        var queue = Create();
        await queue.JoinAsync(V("ann", platform: "YouTube"));
        ((IViewerDataStore)queue).MoveTo([new(new("youtube", "id-ann", "ann"), new("kick", "id-alt", "alt"))]);
        Assert.Empty(queue.Viewers);
        Assert.False(new QueueRoles(watch: watch).IsAny("@Regulars", V("alt", platform: "Kick")));
    }

    private sealed class PendingStatus : IViewerStatusSource
    {
        public string Platform => "Twitch";
        public TaskCompletionSource<bool> Answer { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task<bool> IsFollowerAsync(string userId, CancellationToken ct) => Answer.Task;
        public Task<int> SubTierAsync(string userId, CancellationToken ct) => Task.FromResult(0);
    }

    [Fact]
    public async Task A_rule_change_during_a_lookup_applies_before_joining()
    {
        var status = new PendingStatus();
        var queue = Create(status: status);
        queue.UpdateSettings(s => s.Who = "@Followers");
        var join = queue.JoinAsync(V("ann"));
        Assert.False(join.IsCompleted);
        queue.UpdateSettings(s => s.Who = "@Subscribers");
        status.Answer.SetResult(true);
        Assert.Equal(QueueJoinOutcome.NotAllowed, (await join).Outcome);
    }

    [Fact]
    public async Task A_take_in_progress_cannot_take_a_new_arrival_after_a_clear()
    {
        var status = new PendingStatus();
        var queue = Create(status: status);
        await Fill(queue, "ann");
        var take = queue.TakeAsync(who: "@Followers");
        Assert.False(take.IsCompleted);
        queue.Clear();
        await Fill(queue, "bob");
        status.Answer.SetResult(true);
        Assert.Null(await take);
        Assert.Equal("bob", Line(queue));
    }

    [Fact]
    public async Task A_burst_of_joins_never_overfills_or_duplicates_a_place()
    {
        var queue = Create();
        queue.UpdateSettings(s => s.MaxSize = 50);
        var joins = await Task.WhenAll(Enumerable.Range(0, 200).Select(i => Task.Run(() => queue.JoinAsync(V("v" + (i % 80))))));
        Assert.Equal(50, queue.Viewers.Select(v => v.UserId).Distinct().Count());
        Assert.Equal(Enumerable.Range(1, 50), joins.Where(j => j.Joined).Select(j => j.Position).Order());
        Assert.Equal(50, _events.OfType(ViewerQueueEvents.Joined).Count);
    }

    [Fact]
    public async Task Returning_with_the_same_account_does_not_reuse_the_old_place()
    {
        var viewer = V("ann");
        var queue = Create();
        await queue.JoinAsync(viewer);
        var old = queue.IdOf(viewer)!;
        queue.Clear();
        await queue.JoinAsync(viewer);
        Assert.Null(queue.Take(old));
        Assert.Equal(1, queue.Total);
    }

    [Fact]
    public async Task An_unlinked_account_cannot_inherit_a_place_from_an_old_move()
    {
        var queue = Create();
        await queue.JoinAsync(V("ann", platform: "YouTube"));
        ((IViewerDataStore)queue).MoveTo([new(new("youtube", "id-ann", "ann"), new("kick", "id-alt", "alt"))]);
        Assert.Empty(queue.Viewers);
    }

    [Fact]
    public async Task A_paid_place_that_could_not_be_saved_stays_out_of_the_line_and_its_next_save()
    {
        var queue = Create();
        Assert.Null(queue.TrySave());
        var obstacle = Path.Combine(_dir.Path, "viewer-queue.json.tmp");
        Directory.CreateDirectory(obstacle);
        try
        {
            await Assert.ThrowsAsync<IOException>(() => queue.JoinAsync(V("ann"), false, false, default, () => Assert.Fail("No place was saved.")));
            Assert.Empty(queue.Viewers);
            Assert.Empty(_events.OfType(ViewerQueueEvents.Joined));
        }
        finally { Directory.Delete(obstacle); }
        Assert.Null(queue.TrySave());
        Assert.Empty(Create(open: false).Viewers);
    }
}
