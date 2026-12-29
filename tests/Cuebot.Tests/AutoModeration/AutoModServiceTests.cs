using Cuebot.Core.Chat;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Chat.Moderation;
using Cuebot.Core.Events;
using Cuebot.Core.Users;

namespace Cuebot.Tests.AutoModeration;

public sealed class AutoModServiceTests
{
    // ---- modes ----

    [Fact]
    public void Off_is_the_default_and_nothing_is_in_the_way()
    {
        var log = new Core.Logging.AppLog();
        var bus = new EventBus(log);
        using var mod = new AutoModService(null, bus, log);
        Assert.Equal(AutoModMode.Off, mod.Mode);
        Assert.Null(bus.Allows);
        Assert.DoesNotContain(mod.Settings.Rules(), r => r.Rule.Enabled);
    }

    [Theory]
    [InlineData("twitch")]
    [InlineData("youtube")]
    [InlineData("kick")]
    [InlineData("rumble")]
    public async Task Off_and_watch_only_let_everything_through_and_touch_nobody(string platform)
    {
        foreach (var mode in new[] { AutoModMode.Off, AutoModMode.WatchOnly })
        {
            using var h = new AutoModHarness(s => s.Words.Action = AutoModAction.Ban, mode);
            Assert.True(h.Say("zorp", platform: platform));
            await h.Idle();
            Assert.Equal([platform + ".chatMessage"], h.Everything.Events.Select(e => e.Type));
            Assert.Empty(h.Twitch.Requests.Concat(h.YouTube.Requests).Concat(h.Kick.Requests).Concat(h.Rumble.Requests));
            Assert.Equal(0, h.Mod.GetStrikes(platform, "1"));
            Assert.Equal(mode == AutoModMode.Off ? 0 : 1, h.Mod.Log().Count);
            var expected = platform == "rumble" ? AutoModAction.HideOnly : AutoModAction.Ban;
            Assert.All(h.Mod.Log(), r => Assert.True(r is { WatchOnly: true, Strikes: 1, Text: "zorp" } && r.Action == expected));
            Assert.Empty(h.ModLog.Recent());
        }
    }

    [Fact]
    public void A_new_setup_watches_before_it_is_on()
    {
        using var h = new AutoModHarness(mode: AutoModMode.Off);
        Assert.Equal(AutoModMode.WatchOnly, h.Mod.SetMode(AutoModMode.On));
        Assert.Equal(AutoModMode.On, h.Mod.SetMode(AutoModMode.On));
        Assert.Equal(AutoModMode.Off, h.Mod.SetMode(AutoModMode.Off));
        Assert.Equal(AutoModMode.On, h.Mod.SetMode(AutoModMode.On));
    }

    [Fact]
    public void Neither_changed_settings_nor_an_import_can_turn_it_on()
    {
        using var h = new AutoModHarness(mode: AutoModMode.Off);
        h.Mod.UpdateSettings(s => (s.Mode, s.HasWatched) = (AutoModMode.On, true));
        Assert.Equal(AutoModMode.Off, h.Mod.Mode);
        h.Mod.Import(new AutoModSettings { Mode = AutoModMode.On, HasWatched = true, Words = null!, Strikes = [null!] });
        Assert.Equal(AutoModMode.WatchOnly, h.Mod.Mode);
        Assert.Equal(3, h.Mod.Settings.Strikes.Count);
    }

    [Theory]
    [InlineData("""{"mode":"On"}""", AutoModMode.WatchOnly)]
    [InlineData("""{"mode":"On","hasWatched":true}""", AutoModMode.On)]
    [InlineData("""{"mode":"On","hasWatched":true,"words":null,"strikes":null,"exempt":3,"links":{"exempt":null,"allowed":[null," a.com "],"timeoutSeconds":-5}}""", AutoModMode.On)]
    [InlineData("{}", AutoModMode.Off)]
    public void A_file_changed_by_hand_is_put_right(string json, AutoModMode mode)
    {
        using var h = new AutoModHarness(mode: AutoModMode.Off, onDisk: true);
        h.Mod.Dispose();
        File.WriteAllText(Path.Combine(h.Folder.Path, AutoModService.SettingsFile), json);
        h.Restart();
        Assert.Equal(mode, h.Mod.Mode);
        Assert.InRange(h.Mod.Settings.Links.TimeoutSeconds, 1, 60);
        Assert.Equal(3, h.Mod.Settings.Strikes.Count);
    }

    // ---- who always passes ----

    [Fact]
    public async Task The_streamer_moderators_and_Cuebot_itself_are_never_touched()
    {
        using var h = new AutoModHarness(s => s.Words.Exempt = []);
        h.ProtectedId = "7";
        Assert.True(h.Say("zorp", roles: ChatRoles.Broadcaster));
        Assert.True(h.Say("zorp", roles: ChatRoles.Moderator));
        Assert.True(h.Say("zorp", "7"));
        foreach (var flag in new[] { "isInternal", "isBot", "isBotAccount", "isTest", "isRant" }) Assert.True(h.Say("zorp", extra: (flag, true)));
        Assert.True(h.Say("zorp", extra: ("bits", 100)));
        Assert.False(h.Say("zorp", extra: ("bits", 0)));
        await h.Idle();
        Assert.Single(h.Mod.Log());
        Assert.Single(h.Twitch.Requests);
    }

    [Fact]
    public async Task VIPs_can_be_hidden_but_never_punished()
    {
        using var h = new AutoModHarness();
        Assert.True(h.Say("zorp", roles: ChatRoles.Vip));
        h.Mod.UpdateSettings(s => s.Words.Exempt = []);
        Assert.False(h.Say("zorp", roles: ChatRoles.Vip, messageId: "x"));
        await h.Idle();
        Assert.Empty(h.Twitch.Did);
        Assert.Empty(h.Mod.AllStrikes());
    }

    [Fact]
    public void Groups_can_be_left_alone_and_keep_that_when_renamed()
    {
        using var h = new AutoModHarness(s => s.Words.Exempt = ["Friends", "@Subscribers"]);
        h.Groups.AddUser("Friends", "Twitch", "2", "user2", createGroup: true);
        Assert.Equal((false, true, true), (h.Say("zorp"), h.Say("zorp", "2"), h.Say("zorp", "3", roles: ChatRoles.Subscriber)));
        h.Groups.Rename("Friends", "Pals");
        Assert.True(h.Say("zorp", "2"));
        Assert.Contains("Pals", h.Mod.Settings.Words.Exempt);
    }

    [Fact]
    public void A_message_a_moderator_approved_on_Twitch_passes()
    {
        using var h = new AutoModHarness();
        h.Bus.Publish(new BotEvent("twitch.automodMessageUpdated", new Dictionary<string, object?> { ["status"] = "Approved", ["messageId"] = "a" }));
        h.Bus.Publish(new BotEvent("twitch.automodMessageUpdated", new Dictionary<string, object?> { ["status"] = "Denied", ["messageId"] = "b" }));
        Assert.True(h.Say("zorp", messageId: "a"));
        Assert.False(h.Say("zorp", messageId: "b"));
    }

    // ---- once per message, shared chat, copies ----

    [Fact]
    public async Task The_same_message_on_two_connections_counts_once()
    {
        using var h = new AutoModHarness();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Assert.False(h.Say("zorp", messageId: "same")))));
        await h.Idle();
        Assert.Equal(1, h.Mod.GetStrikes("Twitch", "1"));
        Assert.Single(h.Blocked);
        Assert.Equal(["Delete same"], h.Twitch.Did);
        Assert.False(h.Say("zorp", platform: "kick", messageId: "same"));
        Assert.Single(h.Mod.AllStrikes(), s => s.Platform == "Kick");
    }

    [Fact]
    public async Task A_message_from_another_channel_of_a_shared_chat_is_only_hidden()
    {
        using var h = new AutoModHarness(s => (s.Words.Action, s.Words.Message) = (AutoModAction.Ban, "no"));
        Assert.False(h.Say("zorp", extra: ("isSharedChat", true)));
        await h.Idle();
        Assert.Empty(h.Twitch.Requests);
        Assert.Empty(h.Twitch.Sent);
        Assert.Equal(0, h.Mod.GetStrikes("Twitch", "1"));
        Assert.Equal(true, h.Blocked.Single().Args["isSharedChat"]);
    }

    [Fact]
    public void A_copy_from_another_service_follows_the_original()
    {
        using var h = new AutoModHarness();
        BotEvent Copy(string id) => new("streamelements.chatMessage", new Dictionary<string, object?> { ["platform"] = "twitch", ["messageId"] = id, ["message"] = "zorp" });
        h.Say("zorp", messageId: "bad");
        h.Say("fine", messageId: "good");
        Assert.False(h.Bus.TryPublish(Copy("bad")));
        Assert.True(h.Bus.TryPublish(Copy("good")));
        Assert.True(h.Bus.TryPublish(Copy("never seen")));
        Assert.Single(h.Mod.Log());
    }

    // ---- strikes ----

    [Fact]
    public async Task Strikes_go_up_and_bring_more()
    {
        using var h = new AutoModHarness(s =>
        {
            s.Words.Action = AutoModAction.Delete;
            s.Strikes = [new() { Message = "@%user% %strikes%: %reason% on %platform%" }, new() { Action = AutoModAction.Timeout, TimeoutSeconds = 30 }, new() { Action = AutoModAction.Timeout, TimeoutSeconds = 90 }];
        });
        for (var i = 1; i <= 4; i++)
        {
            Assert.False(h.Say("zorp", messageId: "m" + i));
            await h.Idle();
            h.Clock.Run(TimeSpan.FromMinutes(2));
        }
        Assert.Equal(["Delete m1", "Delete m2", "Timeout 30", "Delete m3", "Timeout 90", "Delete m4", "Timeout 90"], h.Twitch.Did);
        Assert.Equal(["@user1 1: a blocked word on Twitch"], h.Twitch.Sent);
        Assert.Equal([1, 2, 3, 3], h.Everything.OfType(AutoModEvents.Strike).Select(e => e.Args["strikeLevel"]));
        Assert.Equal(4, h.Mod.GetStrikes("Twitch", "1"));
    }

    [Fact]
    public void Linked_accounts_share_their_strikes()
    {
        using var h = new AutoModHarness();
        h.Links.Link(new("Twitch", "1", "a"), new("Kick", "2", "b"));
        h.Say("zorp");
        h.Say("zorp", "2", "kick");
        Assert.Equal((2, 2), (h.Mod.GetStrikes("twitch", "1"), h.Mod.GetStrikes("Kick", "2")));
        Assert.Equal(0, h.Mod.RemoveStrike("Kick", "2", "", 5));
        h.Say("zorp");
        Assert.Equal(1, h.Mod.ResetStrikes("Kick", "2", ""));
        Assert.Empty(h.Mod.AllStrikes());
    }

    [Fact]
    public void Strikes_run_out()
    {
        using var h = new AutoModHarness(s => s.StrikeDays = 7);
        h.Say("zorp");
        h.Clock.Run(TimeSpan.FromDays(6));
        Assert.Equal(1, h.Mod.GetStrikes("Twitch", "1"));
        h.Clock.Run(TimeSpan.FromDays(1));
        Assert.Equal(0, h.Mod.GetStrikes("Twitch", "1"));
        h.Say("zorp");
        Assert.Equal(1, h.Mod.GetStrikes("Twitch", "1"));
        h.Mod.UpdateSettings(s => s.StrikeDays = 0);
        h.Clock.Run(TimeSpan.FromDays(3000));
        Assert.Equal(1, h.Mod.GetStrikes("Twitch", "1"));
        Assert.Equal(1, h.Mod.ResetAllStrikes());
    }

    [Fact]
    public async Task What_was_written_before_the_timeout_gives_no_more_strikes_or_timeouts()
    {
        using var h = new AutoModHarness(s => s.Words.Action = AutoModAction.Timeout);
        for (var i = 0; i < 5; i++) Assert.False(h.Say("zorp"));
        await h.Idle();
        Assert.Single(h.Twitch.Did, d => d == "Timeout 60");
        Assert.Equal(5, h.Twitch.Did.Count(d => d.StartsWith("Delete", StringComparison.Ordinal)));
        Assert.Equal(1, h.Mod.GetStrikes("Twitch", "1"));
        h.Clock.Run(TimeSpan.FromSeconds(61));
        h.Say("zorp");
        Assert.Equal(2, h.Mod.GetStrikes("Twitch", "1"));
    }

    [Fact]
    public async Task A_rule_can_do_without_strikes_and_only_hide()
    {
        using var h = new AutoModHarness(s => (s.Words.Action, s.Words.Strike) = (AutoModAction.HideOnly, false));
        Assert.False(h.Say("zorp"));
        await h.Idle();
        Assert.Empty(h.Twitch.Requests);
        Assert.Empty(h.Mod.AllStrikes());
        Assert.Empty(h.Everything.OfType(AutoModEvents.Strike));
        Assert.Single(h.Blocked);
    }

    // ---- limits and trouble ----

    [Fact]
    public async Task At_most_so_many_a_minute()
    {
        using var h = new AutoModHarness(s => s.MaxActionsPerMinute = 10);
        for (var i = 0; i < 50; i++) Assert.False(h.Say("zorp", "u" + i));
        await h.Idle();
        Assert.Equal(10, h.Twitch.Requests.Length);
        Assert.Equal(40, h.Mod.Log().Count(r => r.Action == AutoModAction.HideOnly && r.Note.Contains("one minute")));
        h.Clock.Run(TimeSpan.FromMinutes(1));
        h.Say("zorp", "late");
        await h.Idle();
        Assert.Equal(11, h.Twitch.Requests.Length);
    }

    [Fact]
    public async Task YouTube_stops_at_the_daily_limit_and_goes_on_the_next_day()
    {
        using var h = new AutoModHarness(s => s.YouTubeDailyUnits = 50, onDisk: true);
        for (var i = 0; i < 4; i++) Assert.False(h.Say("zorp", "u" + i, "youtube", extra: ("liveChatId", "chat")));
        await h.Idle();
        Assert.Equal(2, h.YouTube.Requests.Length);
        Assert.All(h.YouTube.Requests, r => Assert.Equal("chat", r.ChannelId));
        Assert.Equal((40, 50), (h.Mod.UnitsToday("YouTube")!.Value.Used, h.Mod.UnitsToday("YouTube")!.Value.Limit));
        Assert.Equal(2, h.Mod.Log().Count(r => r.Note.Contains("limit of 50")));
        h.Restart();
        Assert.Equal(40, h.Mod.UnitsToday("YouTube")!.Value.Used);
        h.Clock.Run(TimeSpan.FromHours(11));
        h.YouTube.ResetsAt = h.Clock.Now.AddHours(24);
        Assert.Equal(0, h.Mod.UnitsToday("YouTube")!.Value.Used);
        h.Say("zorp", "z", "youtube");
        await h.Idle();
        Assert.Equal(3, h.YouTube.Requests.Length);
        Assert.Null(h.Mod.UnitsToday("Twitch"));
    }

    [Fact]
    public async Task A_timeout_that_failed_does_not_count_as_one()
    {
        using var h = new AutoModHarness(s => s.Words.Action = AutoModAction.Timeout);
        h.Twitch.Answer = (_, _) => Task.FromResult(ModerationOutcome.Failed("Twitch said no"));
        h.Say("zorp");
        await h.Idle();
        Assert.Equal("Twitch said no", h.Mod.Log()[0].Note);
        h.Say("zorp");
        await h.Idle();
        Assert.Equal(2, h.Mod.GetStrikes("Twitch", "1"));
        Assert.Equal(4, h.Twitch.Requests.Length);
    }

    [Fact]
    public async Task A_platform_that_hangs_holds_nothing_up()
    {
        using var h = new AutoModHarness();
        var never = new TaskCompletionSource<ModerationOutcome>();
        h.Twitch.Answer = (_, ct) => never.Task.WaitAsync(ct);
        for (var i = 0; i < 20; i++) Assert.False(h.Say("zorp", "u" + i));
        Assert.True(h.Say("hello"));
        Assert.False(h.Say("zorp", platform: "kick"));
        never.SetResult(ModerationOutcome.Done());
        await h.Idle();
        Assert.Single(h.Kick.Requests);
    }

    [Fact]
    public async Task Rumble_only_hides_and_says_why()
    {
        using var h = new AutoModHarness();
        Assert.False(h.Say("zorp", platform: "rumble"));
        await h.Idle();
        Assert.Empty(h.Rumble.Requests);
        Assert.NotEmpty(h.Mod.Log()[0].Note);
    }

    [Fact]
    public void A_check_that_fails_lets_the_message_through()
    {
        var log = new Core.Logging.AppLog();
        var bus = new EventBus(log) { Allows = _ => throw new InvalidOperationException("broken") };
        var got = 0;
        bus.Subscribe(_ => got++);
        for (var i = 0; i < 100; i++) Assert.True(bus.TryPublish(new BotEvent("twitch.chatMessage")));
        Assert.Equal(100, got);
        Assert.Single(log.Recent(), e => e.Message.Contains("let through"));
    }

    [Fact]
    public async Task One_chat_message_is_enough_when_many_are_blocked()
    {
        using var h = new AutoModHarness(s => s.Words.Message = "%user% %user% %reason%");
        h.Say("zorp", extra: ("userName", "%reason%"));
        h.Say("zorp", "2");
        await h.Idle();
        // What a viewer calls themselves is not read as a placeholder.
        Assert.Contains(Assert.Single(h.Twitch.Sent), new[] { "%reason% %reason% a blocked word", "user2 user2 a blocked word" });
    }

    // ---- undo ----

    [Fact]
    public async Task A_timeout_can_be_taken_back()
    {
        using var h = new AutoModHarness(s => s.Words.Action = AutoModAction.Timeout);
        h.Say("zorp");
        await h.Idle();
        var row = h.Mod.Log()[0];
        Assert.Contains("Lifted", await h.Mod.UndoAsync(row.Id));
        Assert.Equal("Unban", h.Twitch.Did[^1]);
        Assert.Equal(0, h.Mod.GetStrikes("Twitch", "1"));
        Assert.True(h.Mod.Log()[0].Undone);
        Assert.Contains("nothing", await h.Mod.UndoAsync(row.Id));
        h.Say("zorp");
        Assert.Equal(1, h.Mod.GetStrikes("Twitch", "1"));
    }

    [Fact]
    public async Task Undo_takes_the_strike_away_where_a_timeout_cannot_be_ended_early()
    {
        using var h = new AutoModHarness(s => s.Words.Action = AutoModAction.Timeout);
        h.Say("zorp", platform: "YouTube");
        await h.Idle();

        var told = await h.Mod.UndoAsync(h.Mod.Log()[0].Id);

        Assert.Contains("It ends by itself.", told);
        Assert.Contains("Took the strike away.", told);
        Assert.DoesNotContain("Unban", h.YouTube.Did);
        Assert.Equal(0, h.Mod.GetStrikes("YouTube", "1"));
        Assert.True(h.Mod.Log()[0].Undone);
    }

    // ---- who may chat ----

    [Fact]
    public async Task A_new_account_passes_until_its_age_is_known()
    {
        using var h = new AutoModHarness(s => (s.WhoMayChat.Enabled, s.WhoMayChat.AccountHours) = (true, 24));
        h.Ages.Created["1"] = h.Clock.Now.AddHours(-23);
        h.Ages.Created["2"] = h.Clock.Now.AddHours(-25);
        Assert.Equal((true, true), (h.Say("hi"), h.Say("hi", "2")));
        h.Mod.Tick();
        await h.Mod.LookingUp();
        Assert.Equal((false, true, true), (h.Say("hi"), h.Say("hi", "2"), h.Say("hi", "3")));
        Assert.True(h.Say("hi", platform: "kick"));
        Assert.Equal(1, h.Ages.Asked);
        h.Clock.Run(TimeSpan.FromHours(1));
        Assert.True(h.Say("hi"));
        Assert.Empty(h.Mod.AllStrikes());
    }

    [Fact]
    public async Task Only_followers_and_nobody_suffers_when_Twitch_is_offline()
    {
        using var h = new AutoModHarness(s => (s.WhoMayChat.Enabled, s.WhoMayChat.FollowersOnly, s.WhoMayChat.AccountHours) = (true, true, 24));
        h.Ages.Followers.Add("2");
        h.Ages.Offline = true;
        await Ask();
        Assert.Equal((true, true), (h.Say("hi"), h.Say("hi", "2")));
        h.Ages.Offline = false;
        h.Clock.Run(TimeSpan.FromMinutes(11));
        await Ask();
        Assert.Equal((false, true, true), (h.Say("hi"), h.Say("hi", "2"), h.Say("hi", platform: "youtube")));

        async Task Ask()
        {
            h.Say("hi");
            h.Say("hi", "2");
            h.Mod.Tick();
            await h.Mod.LookingUp();
        }
    }

    [Fact]
    public void Only_subscribers()
    {
        using var h = new AutoModHarness(s => (s.WhoMayChat.Enabled, s.WhoMayChat.SubscribersOnly) = (true, true));
        Assert.Equal((false, true, true), (h.Say("hi"), h.Say("hi", roles: ChatRoles.Subscriber), h.Say("hi", roles: ChatRoles.Moderator)));
        Assert.True(h.Say("hi", extra: ("isSubscriber", null)));
    }

    // ---- the other rules, through the whole service ----

    [Fact]
    public void Links_can_be_permitted_for_one_person()
    {
        using var h = new AutoModHarness(s => (s.Links.Enabled, s.Links.Allowed) = (true, ["youtube.com"]));
        Assert.True(h.Say("https://youtube.com/x"));
        Assert.False(h.Say("example.com"));
        h.Mod.Permit("twitch", "", "@User1", TimeSpan.FromSeconds(60));
        Assert.False(h.Say("example.com", "2"));
        Assert.False(h.Say("example.com and example.org"));
        Assert.True(h.Say("example.com", messageId: "p"));
        Assert.True(h.Say("example.com", messageId: "p"));
        Assert.False(h.Say("example.com"));
        h.Mod.Permit("twitch", "1", "", TimeSpan.FromSeconds(60), 2);
        h.Clock.Run(TimeSpan.FromSeconds(60));
        Assert.False(h.Say("example.com"));
    }

    [Fact]
    public void The_same_message_again_and_again()
    {
        using var h = new AutoModHarness(s => s.Repeats.Enabled = true);
        Assert.Equal([true, true, false], new[] { "Join my server!", "join  my SERVER", "JOIN my server!!!" }.Select(t => h.Say(t)));
        Assert.True(h.Say("Join my server!", "2"));
        for (var i = 0; i < 5; i++) Assert.True(h.Say("!points top") && h.Say("gg") && h.Say("different " + i + " text"));
        h.Clock.Run(TimeSpan.FromSeconds(60));
        Assert.True(h.Say("Join my server!"));
    }

    [Theory]
    [InlineData("LET'S GO", true)]
    [InlineData("THIS IS ALL IN CAPITALS", false)]
    [InlineData("This Is A Title Of Something", true)]
    [InlineData("ВСЕ БОЛЬШИМИ БУКВАМИ", false)]
    [InlineData("今日はとても楽しい配信でしたありがとう", true)]
    [InlineData("!!!!!!!!!!!!!!!????????", false)]
    [InlineData("what?!?! no way, really?!", true)]
    [InlineData("¿¿Qué tal?? ¡¡Muy bien!!", true)]
    [InlineData("🎉🎉🎉 happy birthday 🎉🎉🎉", true)]
    [InlineData("🎉🎉🎉🎉🎉🎉🎉🎉🎉🎉🎉🎉🎉🎉🎉🎉", false)]
    public void Capitals_symbols_and_emotes(string text, bool passes)
    {
        using var h = new AutoModHarness(s => s.Capitals.Enabled = s.Symbols.Enabled = s.Emotes.Enabled = true);
        Assert.Equal(passes, h.Say(text));
    }

    [Fact]
    public void Exactly_at_a_limit_passes()
    {
        using var h = new AutoModHarness(s =>
        {
            s.Capitals = new() { Enabled = true, Limit = 5 };
            (s.Length.Enabled, s.Length.MaxLength) = (true, 20);
        });
        Assert.Equal((true, false), (h.Say("ABCDE"), h.Say("ABCDEF")));
        Assert.Equal((true, false), (h.Say(new string('a', 20)), h.Say(new string('a', 21))));
    }

    [Fact]
    public void Trying_a_message_changes_nothing()
    {
        using var h = new AutoModHarness(s => s.Links.Enabled = true);
        Assert.Equal([("words", "zorp"), ("links", "example.com")], h.Mod.Try("z0rp example.com").Select(t => (t.Rule, t.Matched)));
        Assert.Empty(h.Mod.Try("hello"));
        Assert.Empty(h.Mod.Log());
        Assert.Empty(h.Mod.AllStrikes());
    }

    // ---- keeping and forgetting ----

    [Fact]
    public void Everything_is_there_after_a_restart()
    {
        using var h = new AutoModHarness(onDisk: true);
        h.Say("zorp");
        h.Restart();
        Assert.Equal((AutoModMode.On, 1, 1), (h.Mod.Mode, h.Mod.GetStrikes("Twitch", "1"), h.Mod.Log().Count));
        h.Mod.UpdateSettings(s => s.ResetStrikesAtStart = true);
        h.Restart();
        Assert.Equal(0, h.Mod.GetStrikes("Twitch", "1"));
    }

    [Fact]
    public void It_saves_while_running_but_not_for_every_message()
    {
        using var h = new AutoModHarness(onDisk: true);
        var file = Path.Combine(h.Folder.Path, AutoModService.DataFile);
        h.Say("zorp");
        Assert.False(File.Exists(file));
        h.Clock.Run(TimeSpan.FromSeconds(6));
        h.Mod.Tick();
        h.Mod.Flush();
        Assert.Contains("zorp", File.ReadAllText(file));
    }

    [Fact]
    public void The_log_has_an_age_limit_and_a_size_limit()
    {
        using var h = new AutoModHarness(s => (s.LogDays, s.StrikeDays) = (2, 0));
        for (var i = 0; i < 600; i++) h.Say("zorp " + i);
        Assert.Equal(500, h.Mod.Log().Count);
        Assert.Equal("zorp 599", h.Mod.Log()[0].Text);
        h.Clock.Run(TimeSpan.FromDays(2) + TimeSpan.FromMinutes(1));
        h.Mod.Tick();
        Assert.Empty(h.Mod.Log());
        h.Mod.UpdateSettings(s => s.LogDays = 9999);
        Assert.Equal(30, h.Mod.Settings.LogDays);
    }

    [Fact]
    public void Forgetting_a_viewer_leaves_nothing_on_disk()
    {
        using var h = new AutoModHarness(onDisk: true);
        h.Say("zorp secret words");
        h.Say("zorp", "2");
        IViewerDataStore store = h.Mod;
        Assert.NotNull(store.Export([new("Twitch", "1", "user1")]));
        Assert.Equal(1, store.Forget(v => ViewerData.Same(v, "twitch", "1", "")));
        Assert.Equal(0, store.Forget(v => ViewerData.Same(v, "twitch", "1", "")));
        var text = File.ReadAllText(Path.Combine(h.Folder.Path, AutoModService.DataFile));
        Assert.DoesNotContain("secret", text);
        Assert.DoesNotContain("user1", text);
        Assert.Contains("user2", text);
        Assert.Null(store.Export([new("Twitch", "1", "user1")]));
        Assert.Equal(1, h.Mod.GetStrikes("Twitch", "2"));
    }

    [Fact]
    public void Linked_accounts_names_and_the_YouTube_rule()
    {
        using var h = new AutoModHarness(onDisk: true);
        h.Say("zorp", "UC1", "youtube");
        h.Say("zorp", "2");
        IViewerDataStore store = h.Mod;
        Assert.Equal([true, false], store.Holdings("youtube").Select(x => x.WorthKeeping));
        Assert.All(store.Holdings("youtube"), x => Assert.Equal(h.Clock.Now, x.Seen));
        store.Rename("youtube", new Dictionary<string, ViewerName> { ["UC1"] = new("New name", "") });
        Assert.Equal("New name", h.Mod.Log()[1].UserName);
        store.MoveTo([new(new("YouTube", "UC1", ""), new("Twitch", "2", "user2"))]);
        Assert.Equal((0, 2), (h.Mod.GetStrikes("YouTube", "UC1"), h.Mod.GetStrikes("Twitch", "2")));
    }

    [Fact]
    public void Strikes_from_an_import_are_set_at_once()
    {
        using var h = new AutoModHarness(mode: AutoModMode.WatchOnly, onDisk: true);
        h.Mod.SetStrikes([new() { Platform = "twitch", UserId = "5", UserName = "x", Count = 4 }, new() { Platform = "twitch", Count = 4 }, new() { Platform = "kick", UserId = "6" }]);
        Assert.Equal(4, Assert.Single(h.Mod.AllStrikes()).Count);
        h.Restart();
        Assert.Equal(4, h.Mod.GetStrikes("Twitch", "5"));
    }

    // ---- a busy chat ----

    [Fact]
    public async Task Five_thousand_messages_take_no_time()
    {
        using var h = new AutoModHarness(s =>
        {
            foreach (var (_, rule) in s.Rules()) rule.Enabled = true;
            s.Words.Words = Enumerable.Range(0, 500).Select(i => i % 2 == 0 ? $"zorp{i}" : $"*blarg{i}*").ToList();
            s.WhoMayChat.AccountHours = 1;
        });
        for (var i = 0; i < 200; i++) h.Say("hello there " + i, "w" + i);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var blocked = 0;
        for (var i = 0; i < 5000; i++)
            if (!h.Say(i % 50 == 0 ? "xxblarg1xx" : $"message number {i}, just chatting about the game :) 😀", "u" + i % 700)) blocked++;
        watch.Stop();
        await h.Idle();
        Assert.Equal(100, blocked);
        // A minute's worth in a small part of a minute.
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(6), watch.Elapsed.ToString());
    }
}
