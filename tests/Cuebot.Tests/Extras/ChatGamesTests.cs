using System.Text.Json;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.ChatGames;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Extras;

public sealed class ChatGamesTests
{
    internal sealed class Table : IDisposable
    {
        public readonly TestClock Clock = new();
        public readonly AppLog Log = new();
        public readonly ProfileService Profile;
        public readonly EventBus Bus;
        public readonly UserVariables Vars;
        public readonly AccountLinks Links;
        public readonly PointsService Points;
        public readonly RoundCoordinator Games;
        public readonly List<string> Said = [];
        public readonly EventRecorder Events;
        public int Roll;
        public Table(AppPaths? paths = null, Func<int, int>? next = null)
        {
            Bus = new(Log);
            Profile = new(null, Log);
            Vars = new(paths, Log, Clock);
            Links = new(null, Log, Clock);
            Points = new(Vars, null, Bus, Log, time: Clock, links: Links);
            Games = new(Profile, Points, Bus, Log, new(Points, Clock, links: Links), Clock, new(next ?? (n => Roll % n)))
            {
                Send = (_, text) => { Said.Add(text); return Task.CompletedTask; }, Variables = Vars,
            };
            Events = new(Bus, "chatGame.outcome", "chatGame.phase", "chatGame.refunded");
        }

        public ChatGame Add(ChatGameKind kind, Action<ChatGame>? setup = null)
        {
            var g = ChatGame.Template(kind);
            g.Enabled = true;
            g.AllowSteal = kind == ChatGameKind.Steal;
            g.PersonWait = g.GameWait = 0;
            setup?.Invoke(g);
            (Profile.Profile.ChatGames ??= []).Add(g);
            Profile.NotifyChanged();
            return g;
        }

        public void Say(string text, string id = "a", string platform = "twitch", ChatRoles role = ChatRoles.None,
            string? name = null, string? message = null, int age = 0, bool bot = false, bool reply = false)
        {
            var args = (reply ? Chat.Reply(text, name ?? id, id) : Chat.Message(text, name ?? id, id, platform, role)).Args.ToDictionary();
            text = (string)args["message"]!;
            args["isBot"] = bot;
            Bus.Publish(new BotEvent(ChatHub.MessageEvent, args)
            {
                ChatSource = ChatMessage.Create(platform, message ?? Guid.NewGuid().ToString(), name ?? id, id, text, Clock.Now.AddSeconds(-age)),
            });
        }

        public void Advance(int seconds)
        {
            Clock.Advance(seconds);
            Games.Tick(Clock.Now);
        }

        public long Balance(string id = "a") => Points.Get("twitch", id);
        public void Fund(string id = "a", long amount = 100) => Points.Set("twitch", id, id, amount);
        public void Dispose()
        {
            Games.Dispose();
            Points.Dispose();
            Vars.Dispose();
            Profile.Dispose();
        }
    }

    [Fact]
    public void Old_profiles_stay_empty_and_a_bad_role_table_cannot_charge()
    {
        using var t = new Table();
        t.Fund();
        t.Say("!spin 50");
        Assert.Empty(t.Profile.Snapshot.ChatGames);
        Assert.DoesNotContain("chatGames", JsonSerializer.Serialize(t.Profile.Profile, Json.Options));
        Assert.DoesNotContain("chatGames", TransferCodec.ToJson(new()));
        var game = t.Add(ChatGameKind.Spin, g => g.Outcomes[0].Rates[ChatPermission.Vip].Chance++);
        Assert.Contains("Vip must add up to 100%", game.Problem());
        t.Say("!spin 50");
        Assert.Equal(100, t.Balance());
        Assert.Empty(t.Said);
    }

    [Fact]
    public void A_game_command_sent_as_a_reply_plays()
    {
        using var t = new Table();
        t.Fund();
        t.Add(ChatGameKind.Spin);
        t.Say("!spin 50", reply: true);
        Assert.NotEqual(100, t.Balance());
        Assert.Single(t.Said);
    }

    [Fact]
    public void Role_odds_boundaries_single_expansion_replay_and_linked_cooldowns()
    {
        using var t = new Table();
        t.Fund();
        t.Links.Link(new("twitch", "a", "a"), new("kick", "b", "b"));
        var g = t.Add(ChatGameKind.Spin, g =>
        {
            g.GameWait = 1;
            g.PersonWait = 5;
            g.Outcomes[0].Rates[ChatPermission.Moderator].Chance = 55;
            g.Outcomes[2].Rates[ChatPermission.Moderator].Chance = 35;
        });
        t.Roll = 45;
        t.Say("!spin 51", name: "%balance% $math(1+1)$", message: "one");
        Assert.Equal(74, t.Balance());
        Assert.Contains("%balance% $math(1+1)$", t.Said.Single());
        Assert.Contains("now has 74", t.Said.Single());
        t.Advance(2);
        t.Say("!spin all", "b", "kick");
        Assert.Equal(74, t.Balance());
        t.Advance(4);
        t.Say("!spin 51", message: "one");
        t.Say("!spin 51", message: "");
        t.Say("!spin all", age: 31);
        Assert.Equal(74, t.Balance());
        t.Say("!spin 50%", "b", "kick", ChatRoles.Moderator);
        Assert.Equal(111, t.Balance());
        Assert.Equal(95, GameRules.AveragePercent(g, ChatPermission.Everyone));
        Assert.Equal(20, new GameRules(_ => 0).TryThousand(g, ChatPermission.Everyone, 10));
        Assert.Equal(111, t.Balance());
    }

    [Theory]
    [InlineData(BetStyle.Fixed, 10)]
    [InlineData(BetStyle.All, 101)]
    [InlineData(BetStyle.Percentage, 25)]
    public void Automatic_amounts_only_take_the_agreed_bet(BetStyle style, long amount)
    {
        using var t = new Table();
        t.Fund(amount: 101);
        t.Add(ChatGameKind.Spin, g => { g.Bet = style; g.Percentage = 25; g.Minimum = 10; });
        t.Say("!spin 19");
        Assert.Equal(101, t.Balance());
        t.Say("!spin");
        Assert.Equal(101 + amount, t.Balance());
    }

    [Fact]
    public void Slots_draw_independently_and_the_first_matching_multiset_wins()
    {
        var rolls = new Queue<int>([0, 1, 0, 1, 1, 0]);
        using var t = new Table(next: _ => rolls.Dequeue());
        t.Add(ChatGameKind.Slots, g =>
        {
            g.Outcomes[0].Symbols = ["Star", "Star", "Bell"];
            g.Outcomes[0].AnyOrder = true;
            g.Outcomes[1].Symbols = ["Star", "Bell", "Star"];
        });
        t.Fund();
        t.Say("!reels 10");
        Assert.Equal(190, t.Balance());
        t.Say("!reels 10");
        Assert.Equal(180, t.Balance());
        Assert.Contains("Star Bell Star", t.Said[0]);
    }

    [Fact]
    public void Duel_accepts_only_the_chosen_player_before_deadline_and_refunds_all_waits()
    {
        using var t = new Table();
        t.Fund();
        t.Fund("b");
        var g = t.Add(ChatGameKind.Duel, g => g.GameWait = g.PersonWait = 100);
        t.Say("hi", "b");
        t.Say("!challenge @b 40");
        t.Say("!challenge", "c");
        Assert.Equal(60, t.Balance());
        t.Clock.Advance(30);
        t.Say("!challenge", "b");
        Assert.Equal(100, t.Balance());
        Assert.Null(t.Games.Status(g.Id));
        t.Say("!challenge @b 40");
        t.Roll = 99;
        t.Say("!challenge", "b");
        Assert.Equal(60, t.Balance());
        Assert.Equal(140, t.Balance("b"));
        Assert.Contains("b won 80", t.Said[^1]);
    }

    [Fact]
    public void Steal_requires_a_recent_public_eligible_player_and_never_burns_a_capped_transfer()
    {
        using var t = new Table();
        t.Points.UpdateSettings(s => { s.MaxBalance = 150; s.IgnoredUsers = ["ignored"]; });
        t.Add(ChatGameKind.Steal);
        t.Fund();
        foreach (var name in new[] { "a", "b", "ignored", "nightbot", "owner", "robot", "quiet" }) t.Fund(name);
        t.Say("hi", "b");
        t.Advance(301);
        t.Say("hi", "owner", role: ChatRoles.Broadcaster);
        t.Say("hi", "robot", bot: true);
        t.Say("hi", "nightbot");
        t.Say("hi", "ignored");
        foreach (var name in new[] { "a", "b", "ignored", "nightbot", "owner", "robot", "quiet" }) t.Say($"!steal @{name} 20");
        Assert.Empty(t.Events.Events);
        t.Say("hi", "b");
        t.Say("!steal @b 60");
        Assert.Equal(100, t.Balance());
        Assert.Equal(100, t.Balance("b"));
        t.Say("!steal @b 20");
        Assert.Equal(120, t.Balance());
        Assert.Equal(80, t.Balance("b"));
        t.Roll = 99;
        t.Say("!steal @b 20");
        Assert.Equal(100, t.Balance());
        Assert.Equal(80, t.Balance("b"));
    }

    [Fact]
    public void Heist_uses_each_players_role_and_variable_at_close_and_sends_two_lines()
    {
        using var t = new Table();
        var g = t.Add(ChatGameKind.Heist, g =>
        {
            g.PlayerLimit = 30;
            g.Outcomes[0].Rates[ChatPermission.Subscriber].ChanceVariable = "luck";
        });
        t.Roll = 80;
        for (var i = 0; i < 31; i++)
        {
            var id = ChatArgs.Invariant(i);
            t.Fund(id);
            t.Say("!heist 10", id, role: i < 12 ? ChatRoles.Subscriber : ChatRoles.None);
            t.Vars.Set("twitch", id, id, "luck", i == 10 ? "bad" : i == 11 ? "-5" : "500", true);
        }
        Assert.Equal(30, t.Games.Status(g.Id)!.Players);
        t.Advance(30);
        Assert.Equal(2, t.Said.Count);
        Assert.Contains("A few escaped! 10 of 30", t.Said.Last());
        Assert.Equal(110, t.Balance("0"));
        Assert.Equal(90, t.Balance("10"));
        Assert.Equal(100, t.Balance("30"));
        Assert.Equal(2, GameRules.CrewTier(2, 3));
    }

    [Fact]
    public void Two_rounds_share_one_wallet_reserve_cap_room_and_respect_outside_changes()
    {
        using var t = new Table();
        t.Points.UpdateSettings(s => s.MaxBalance = 120);
        t.Fund();
        t.Links.Link(new("twitch", "a", "a"), new("youtube", "b", "b"));
        var g = t.Add(ChatGameKind.Heist);
        t.Add(ChatGameKind.Heist, h => { h.Name = "Second"; h.Command = "!second"; });
        t.Say("!heist 40", "b", "youtube");
        t.Say("!heist 20");
        t.Say("!second 70");
        Assert.Equal(60, t.Balance());
        t.Say("!second 30");
        Assert.Equal(30, t.Balance());
        Assert.Equal(50, t.Points.Add("twitch", "a", "a", 80));
        Assert.Throws<InvalidOperationException>(() => t.Vars.Set("twitch", "a", "a", "points", 120, true));
        Assert.Throws<InvalidOperationException>(() => t.Points.UpdateSettings(s => s.MaxBalance = 10));
        var id = t.Games.Status(g.Id)!.Id;
        Assert.True(t.Games.Close(g.Id, id, true));
        Assert.False(t.Games.Close(g.Id, id, true));
        Assert.Equal(90, t.Balance());
        t.Points.TrySpend("twitch", "a", "a", 60, out _);
        t.Games.Dispose();
        Assert.Equal(60, t.Balance());
    }

    [Fact]
    public void Highest_balance_clips_gross_prizes_and_reports_the_store_value()
    {
        using var t = new Table();
        t.Fund(amount: long.MaxValue);
        t.Add(ChatGameKind.Spin, g => g.Maximum = long.MaxValue);
        t.Say("!spin all");
        Assert.Equal(long.MaxValue, t.Balance());
        Assert.Contains("now has 9223372036854775807", t.Said.Single());
        t.Fund(amount: 95);
        t.Points.UpdateSettings(s => s.MaxBalance = 100);
        t.Say("!spin 30");
        Assert.Equal(100, t.Balance());
        Assert.Contains("Got 35 back, now has 100", t.Said.Last());
    }

    [Fact]
    public void A_changed_currency_is_refused_and_a_reset_or_erasure_cannot_revive_a_bet()
    {
        using var t = new Table();
        var c = t.Points.AddCurrency("stars");
        t.Points.Set("twitch", "a", "a", 100, c.Name);
        t.Points.Set("twitch", "b", "b", 100, c.Name);
        var g = t.Add(ChatGameKind.Heist, g => g.Currency = c.VariableName);
        t.Say("!heist 50");
        t.Say("!heist 50", "b");
        Assert.Throws<InvalidOperationException>(() => t.Points.RemoveCurrency(c.Name, true));
        Assert.Throws<InvalidOperationException>(() => t.Points.UpdateCurrency(c.Name, x => x.VariableName = "new"));
        t.Vars.DeleteUser("twitch", "a");
        t.Points.Set("twitch", "a", "a", 7, c.Name);
        t.Advance(30);
        Assert.Equal(7, t.Points.Get("twitch", "a", c.Name));
        Assert.Equal(100, t.Points.Get("twitch", "b", c.Name));
        t.Say("!heist 5");
        t.Points.ResetAll(currency: c.Name);
        t.Advance(30);
        Assert.Null(t.Games.Status(g.Id));
        Assert.Empty(t.Vars.Snapshot());
        Assert.True(t.Points.RemoveCurrency(c.Name));
    }

    [Fact]
    public void Keeper_moves_even_an_all_in_bet_and_forget_erases_the_other_entries()
    {
        using var t = new Table();
        using var users = new UserRegistry(null, t.Bus, t.Log);
        using var data = new ViewerData([t.Vars, t.Points, t.Links, t.Games], users, t.Log, t.Clock, links: t.Links);
        t.Add(ChatGameKind.Heist);
        t.Points.Set("youtube", "yt", "old", 100);
        t.Links.Link(new("youtube", "yt", "old"), new("twitch", "a", "a"));
        t.Say("!heist all"); // all the funds came from the linked YouTube account
        data.Rename("youtube", new Dictionary<string, ViewerName> { ["yt"] = new("new", "") });
        Assert.Contains(data.Holdings("youtube"), h => h.UserName == "new" && h.WorthKeeping);
        Assert.Contains("100", data.Export("youtube", "yt", "new")["chat games"]!.ToString());
        var plan = data.PreviewForget(new("youtube", "yt", "new"), false);
        Assert.Single(plan.Moves);
        Assert.False(data.Forget(plan).Incomplete);
        Assert.Equal(100, t.Balance());
        Assert.Empty(data.Holdings("youtube"));
        t.Say("!heist 25");
        data.Forget("twitch", "a", "a");
        t.Advance(40);
        Assert.Equal(0, t.Balance());
        Assert.Null(data.Export("twitch", "a", "a")["chat games"]);
    }

    [Fact]
    public void A_game_bundle_carries_rules_and_actions_only_and_remaps_copies_off()
    {
        using var t = new Table();
        var action = new ActionDefinition { Name = "Bell" };
        t.Profile.Profile.Actions.Add(action);
        var game = t.Add(ChatGameKind.Steal, g => g.Outcomes[0].Reply.ActionId = action.Id);
        var bundle = BundleExporter.Create(t.Profile.Snapshot, [], [], new() { ChatGameIds = { game.Id } });
        var copy = TransferCodec.DecodeBundle(TransferCodec.Encode(bundle));
        Assert.Single(copy.Actions);
        var target = TransferTarget.From(t.Profile.Snapshot, [], []);
        var plan = BundleImporter.Preview(copy, target);
        var changes = BundleImporter.Resolve(plan, target);
        var imported = Assert.Single(changes.ChatGames);
        Assert.False(imported.Enabled || imported.AllowSteal);
        Assert.NotEqual(game.Id, imported.Id);
        Assert.Equal(Assert.Single(changes.Actions).Id, imported.Outcomes[0].Reply.ActionId);
        Assert.NotEqual(action.Id, imported.Outcomes[0].Reply.ActionId);
    }

    [Theory]
    [InlineData(0, 140)]
    [InlineData(99, 60)]
    public void Crash_images_before_entry_after_each_charge_and_after_commit_recover_twice(int roll, int final)
    {
        var root = Directory.CreateTempSubdirectory("chat-game-");
        try
        {
            var paths = new AppPaths(Path.Combine(root.FullName, "first"));
            var live = paths.File(UserVariables.FileName);
            using var t = new Table(paths);
            var game = t.Add(ChatGameKind.Heist);
            t.Roll = roll;
            t.Fund();
            t.Fund("b");
            t.Vars.Flush();
            Restart(100);
            t.Say("!heist 40");
            Assert.Equal(60, t.Balance());
            Restart(100);
            t.Say("!heist 40", "b");
            Restart(100);
            var round = t.Games.Status(game.Id)!.Id;
            Assert.True(t.Games.Close(game.Id, round));
            Assert.False(t.Games.Close(game.Id, round));
            Assert.Equal(final, t.Balance());
            Restart(final);

            void Restart(long expected)
            {
                var crash = new AppPaths(Path.Combine(root.FullName, "restart"));
                File.Copy(live, crash.File(UserVariables.FileName), true);
                for (var i = 0; i < 2; i++)
                {
                    using var recovered = new Table(crash);
                    Assert.Equal(expected, recovered.Balance());
                    Assert.Equal(expected, recovered.Balance("b"));
                    Assert.Empty(recovered.Events.Events);
                    Assert.DoesNotContain("openBets", File.ReadAllText(crash.File(UserVariables.FileName)));
                }
            }
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void A_failed_write_cannot_debit_or_publish_and_retries_only_as_a_refund()
    {
        var root = Directory.CreateTempSubdirectory("chat-game-write-");
        try
        {
            var paths = new AppPaths(root.FullName);
            var temp = paths.File(UserVariables.FileName + ".tmp");
            using var t = new Table(paths);
            var g = t.Add(ChatGameKind.Heist, g => g.MinimumPlayers = 1);
            t.Fund();
            t.Vars.Flush();
            Directory.CreateDirectory(temp);
            t.Say("!heist 40");
            Assert.Equal(100, t.Balance());
            Assert.Null(t.Games.Status(g.Id));
            Directory.Delete(temp);
            t.Say("!heist 40");
            Directory.CreateDirectory(temp);
            t.Advance(31);
            Assert.Equal(60, t.Balance());
            Assert.Empty(t.Events.OfType("chatGame.outcome"));
            Directory.Delete(temp);
            t.Advance(1);
            Assert.Equal(100, t.Balance());
            Assert.Single(t.Events.OfType("chatGame.refunded"));
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public async Task Scheduled_reset_waits_for_a_round_and_a_late_close_cannot_settle_a_new_one()
    {
        using var t = new Table();
        var g = t.Add(ChatGameKind.Heist);
        t.Points.BackupBeforeReset = () => "before";
        t.Points.ScheduleReset(null, PointsResetEvery.Day);
        t.Clock.Advance(86390);
        t.Fund();
        t.Say("!heist 40");
        var old = t.Games.Status(g.Id)!.Id;
        t.Advance(11);
        t.Points.Tick(t.Clock.Now);
        await t.Points.ResetDone;
        Assert.Equal(60, t.Balance());
        t.Advance(30);
        t.Say("!heist 30");
        Assert.False(t.Games.Close(g.Id, old));
        Assert.Equal(70, t.Balance());
        t.Advance(31);
        Assert.Equal(100, t.Balance());
        t.Points.Tick(t.Clock.Now);
        await t.Points.ResetDone;
        Assert.Equal(0, t.Balance());
    }

    [Fact]
    public async Task Concurrent_cancel_and_settlement_choose_one_commit()
    {
        using var t = new Table();
        var g = t.Add(ChatGameKind.Heist, g => g.MinimumPlayers = 1);
        t.Fund();
        t.Say("!heist 40");
        var id = t.Games.Status(g.Id)!.Id;
        var done = await Task.WhenAll(Enumerable.Range(0, 10).Select(i => Task.Run(() => t.Games.Close(g.Id, id, i % 2 == 0))));
        Assert.Single(done, x => x);
        Assert.Contains(t.Balance(), new long[] { 100, 140 });
        Assert.Equal(1, t.Events.OfType("chatGame.outcome").Count + t.Events.OfType("chatGame.refunded").Count);
    }

    [Fact]
    public void Ten_thousand_rounds_reconcile_to_the_published_prizes_and_the_known_odds()
    {
        var rng = new Random(728);
        var expectedRolls = new Random(728);
        using var t = new Table(next: rng.Next);
        t.Add(ChatGameKind.Spin);
        t.Fund(amount: 1000000);
        long expected = 1000000;
        for (var i = 1; i <= 10000; i++)
        {
            var bet = i % 59 + 1;
            var roll = expectedRolls.Next(100);
            var paid = roll < 45 ? bet * 2 : roll < 55 ? bet / 2 : 0;
            t.Say("!spin " + ChatArgs.Invariant(bet));
            var result = Assert.Single(t.Events.Events).Args;
            expected += paid - bet;
            Assert.Equal((long)paid, result["payout"]);
            Assert.Equal(expected, result["balance"]);
            Assert.Equal(expected, t.Balance());
            t.Events.Clear();
            Assert.Empty(t.Vars.Bets);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Erasing_a_held_balance_commits_before_the_next_tick(bool reset)
    {
        var root = Directory.CreateTempSubdirectory("chat-game-erase-");
        try
        {
            var paths = new AppPaths(root.FullName);
            using var t = new Table(paths);
            t.Add(ChatGameKind.Heist);
            t.Fund();
            t.Say("!heist all");
            Assert.Contains("openBets", File.ReadAllText(paths.File(UserVariables.FileName)));
            if (reset) t.Points.ResetAll();
            else ((IViewerDataStore)t.Vars).Forget(v => v.UserId == "a");
            using var reopened = new UserVariables(paths, t.Log, t.Clock);
            Assert.Empty(reopened.Snapshot());
            t.Advance(31);
            Assert.Single(t.Said);
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void Switching_profiles_refunds_the_old_profile_and_replayed_messages_do_not_charge_again()
    {
        var root = Directory.CreateTempSubdirectory("chat-game-swap-");
        try
        {
            var one = new AppPaths(Path.Combine(root.FullName, "one"), root.FullName);
            var two = new AppPaths(Path.Combine(root.FullName, "two"), root.FullName);
            using (var t = new Table(one))
            {
                t.Add(ChatGameKind.Spin);
                t.Add(ChatGameKind.Heist);
                t.Fund();
                t.Say("!spin 20", message: "settled");
                t.Say("!heist 50", message: "pending");
                Assert.Equal(70, t.Balance());
            }
            using (var second = new Table(two)) Assert.Equal(0, second.Balance());
            using var again = new Table(one);
            again.Add(ChatGameKind.Spin);
            again.Add(ChatGameKind.Heist);
            again.Say("!spin 20", message: "settled");
            again.Say("!heist 50", message: "pending");
            Assert.Empty(again.Events.Events);
            Assert.Equal(120, again.Balance());
        }
        finally { root.Delete(true); }
    }

    [Fact]
    public void Changing_links_and_removing_a_game_return_the_original_shares()
    {
        using var t = new Table();
        t.Fund(amount: 30);
        t.Points.Set("kick", "k", "k", 70);
        var g = t.Add(ChatGameKind.Heist, h => h.MinimumPlayers = 1);
        t.Say("!heist 25");
        t.Links.Link(new("twitch", "a", "a"), new("kick", "k", "k"));
        t.Advance(31);
        Assert.Equal(100, t.Balance());
        t.Say("!heist 90");
        Assert.Equal(10, t.Balance());
        t.Profile.Profile.ChatGames = null;
        t.Profile.NotifyChanged();
        Assert.Null(t.Games.Status(g.Id));
        Assert.Equal(30L, t.Vars.Get("twitch", "a", "points"));
        Assert.Equal(70L, t.Vars.Get("kick", "k", "points"));
    }
}
