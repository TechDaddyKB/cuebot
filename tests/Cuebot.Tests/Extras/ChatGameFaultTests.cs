using System.Security.Cryptography;
using System.Text;
using Cuebot.Core;
using Cuebot.Core.Chat;
using Cuebot.Core.ChatGames;
using Cuebot.Core.Commands;
using Cuebot.Core.Points;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Table = Cuebot.Tests.Extras.ChatGamesTests.Table;

namespace Cuebot.Tests.Extras;

/// <summary>Points are never made or lost, whatever fails and in whatever order.</summary>
public sealed class ChatGameFaultTests : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("chat-game-fault-");

    public void Dispose() => _root.Delete(true);

    private AppPaths Paths(string name) => new(Path.Combine(_root.FullName, name));

    private static decimal Available(UserVariables vars) =>
        vars.Snapshot().Where(v => v.Name == "points").Sum(v => Convert.ToDecimal(v.Value, System.Globalization.CultureInfo.InvariantCulture));

    private static decimal Everything(Table t) => t.Vars.Locked(() => Available(t.Vars) + t.Vars.Bets.Sum(b => (decimal)b.Amount));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Random_games_with_failed_saves_crashes_and_restarts_keep_every_point(int seed)
    {
        var random = new Random(seed);
        var paths = Paths("live");
        var file = paths.File(UserVariables.FileName);
        var blocked = file + ".tmp";   // a folder with this name makes every save fail
        string[] people = ["a", "b", "c", "d", "e"];
        string[] platforms = ["twitch", "kick"];
        decimal expected = 0;
        var (settled, returned) = (0, 0);
        var seen = new HashSet<decimal> { 0 };
        var t = Open();
        try
        {
            foreach (var p in people)
                foreach (var platform in platforms) expected += t.Points.Set(platform, p, p, 200);
            t.Vars.Flush();
            seen.Add(expected);
            for (var i = 0; i < 700; i++)
            {
                var who = people[random.Next(people.Length)];
                var other = people[random.Next(people.Length)];
                var platform = platforms[random.Next(2)];
                var bet = random.Next(4) switch { 0 => "all", 1 => "50%", _ => random.Next(-2, 90).ToString(System.Globalization.CultureInfo.InvariantCulture) };
                var before = Everything(t);
                switch (random.Next(16))
                {
                    case 0 or 1: Play("!spin " + bet); break;
                    case 2: Play("!reels " + bet); break;
                    case 3: Play("!steal " + bet); break;
                    case 4: Play($"!challenge @{other} {bet}"); break;
                    case 5: Play("!challenge"); break;
                    case 6 or 7: Play("!heist " + bet); break;
                    case 8: Play("!second " + bet); break;
                    case 9: Advance(random.Next(40)); break;
                    case 10:
                        foreach (var g in t.Profile.Snapshot.ChatGames)
                            if (t.Games.Status(g.Id) is { } round)
                                try { t.Games.Close(g.Id, round.Id, random.Next(2) == 0); }
                                catch (InvalidOperationException) { Assert.True(Directory.Exists(blocked)); }
                        break;
                    case 11:
                        t.Points.Add(platform, who, who, random.Next(-60, 60));
                        expected += Everything(t) - before;
                        break;
                    case 12:
                        try { t.Points.Transfer(platform, who, who, platform, other, other, random.Next(1, 50)); }
                        catch (InvalidOperationException) { }
                        break;
                    case 13:
                        if (random.Next(2) == 0) t.Links.Link(new("twitch", who, who), new("kick", other, other));
                        else t.Links.Unlink("twitch", who);
                        break;
                    case 14:
                        if (Directory.Exists(blocked)) Directory.Delete(blocked);
                        else if (random.Next(2) == 0) Directory.CreateDirectory(blocked);
                        break;
                    default:
                        if (random.Next(3) > 0) break;
                        if (Directory.Exists(blocked)) Directory.Delete(blocked);
                        t.Dispose();
                        t = Open();
                        Assert.Empty(t.Vars.Bets);
                        break;
                }
                Collect();
                Assert.Equal(expected, Everything(t));
                Assert.DoesNotContain(t.Vars.Snapshot(), v => VariableValues.TryGetNumber(v.Value, out var n) && n < 0);
                seen.Add(expected);
                if (i % 5 != 0) continue;
                // The computer stops here: what is on disk is one whole moment from before, with all bets given back.
                var crash = Paths("crash");
                File.Copy(file, crash.File(UserVariables.FileName), true);
                using var recovered = new UserVariables(crash, t.Log, t.Clock);
                if (Directory.Exists(blocked)) Assert.Contains(Available(recovered), seen);
                else
                {
                    t.Vars.Flush();
                    File.Copy(file, crash.File(UserVariables.FileName), true);
                    using var again = new UserVariables(crash, t.Log, t.Clock);
                    Assert.Equal(expected, Available(again));
                }

                void Play(string text) { t.Clock.Advance(1); t.Say(text, who, platform); }
            }
            Assert.True(settled > 60 && returned > 5, $"{settled} games paid out and {returned} were returned");
        }
        finally
        {
            if (Directory.Exists(blocked)) Directory.Delete(blocked);
            t.Dispose();
        }

        Table Open()
        {
            var table = new Table(paths, random.Next);
            table.Points.UpdateSettings(s => s.MaxBalance = seed % 2 == 0 ? 0 : 450);
            foreach (var kind in Enum.GetValues<ChatGameKind>())
                table.Add(kind, g =>
                {
                    g.Selection = kind == ChatGameKind.Steal ? Opponents.Random : Opponents.Named;
                    if (kind != ChatGameKind.Spin) return;
                    foreach (var rate in g.Outcomes[0].Rates.Values) rate.Return = 2.5m;
                });
            table.Add(ChatGameKind.Heist, g => (g.Name, g.Command, g.MinimumPlayers) = ("Second", "!second", 1));
            return table;
        }

        void Advance(int seconds)
        {
            t.Clock.Advance(seconds);
            t.Games.Tick(t.Clock.Now);
        }

        // Each game says what it took and what it gave back. Nothing else may change the total.
        void Collect()
        {
            foreach (var e in t.Events.Events)
            {
                if (e.Type == "chatGame.refunded") returned++;
                if (e.Type == "chatGame.outcome" && !e.Args.GetString("game").StartsWith("Heist", StringComparison.Ordinal) && e.Args.GetString("game") != "Second"
                    || e.Args.GetString("phase") == "finished")
                {
                    expected += (decimal)e.Args["totalPayout"]! - (decimal)e.Args["pot"]!;
                    settled++;
                }
            }
            t.Events.Clear();
        }
    }

    [Fact]
    public async Task Bets_payments_cancels_and_saves_at_the_same_time_neither_deadlock_nor_lose_points()
    {
        using var t = new Table(Paths("busy"), RandomNumberGenerator.GetInt32);
        t.Add(ChatGameKind.Spin);
        var heist = t.Add(ChatGameKind.Heist, g => g.MinimumPlayers = 1);
        decimal games = 0, paid = 0;
        var gate = new object();
        using var listen = t.Bus.Subscribe(e =>
        {
            if (e.Type == "chatGame.outcome" && e.Args.GetString("game") == "Spin" || e.Args.GetString("phase") == "finished")
                lock (gate) games += (decimal)e.Args["totalPayout"]! - (decimal)e.Args["pot"]!;
        });
        foreach (var id in new[] { "a", "b", "c", "d" }) t.Fund(id, 100000);
        var work = new[] { "a", "b", "c", "d" }.Select(id => Task.Run(() =>
        {
            for (var i = 0; i < 40; i++)
            {
                t.Say("!spin 7", id);
                t.Say("!heist 9", id);
                t.Points.Add("twitch", id, id, 3);
                lock (gate) paid += 3;
                if (t.Games.Status(heist.Id) is { } round) t.Games.Close(heist.Id, round.Id, i % 3 == 0);
                t.Vars.Flush();
                t.Games.Tick(t.Clock.Now);
                _ = ((IViewerDataStore)t.Games).Export([new("twitch", id, id)]);
            }
        })).ToArray();
        await Task.WhenAll(work).WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(400000 + games + paid, Everything(t));
    }

    [Fact]
    public void An_earlier_failed_save_never_overwrites_a_bet_and_a_plain_save_keeps_it()
    {
        var paths = Paths("order");
        var file = paths.File(UserVariables.FileName);
        using var vars = new UserVariables(paths, new());
        vars.Set("twitch", "a", "a", "points", 100L, true);
        Directory.CreateDirectory(file + ".tmp");
        vars.Flush();
        Directory.Delete(file + ".tmp");
        vars.WithBetLock(() => vars.CommitBets([new(Guid.NewGuid(), "twitch", "a", "points", 30)], [("twitch", "a", null, "points", 70)]));
        vars.Flush();
        Assert.Contains("openBets", File.ReadAllText(file), StringComparison.Ordinal);
        vars.Set("twitch", "b", "b", "points", 1L, true);
        vars.Flush();
        var saved = File.ReadAllText(file);
        Assert.Contains("openBets", saved, StringComparison.Ordinal);
        Assert.Contains("70", saved, StringComparison.Ordinal);
    }

    [Fact]
    public void Odd_bets_in_a_file_never_stop_Cuebot_from_starting()
    {
        var paths = Paths("odd");
        File.WriteAllText(paths.File(UserVariables.FileName), """
            {"version":1,"openBets":[
              {"round":"6f1a1f0e-0000-0000-0000-000000000001","platform":"twitch","id":"a","variable":"points","amount":40},
              {"round":"6f1a1f0e-0000-0000-0000-000000000001","platform":"twitch","id":"a","variable":"points","amount":-500},
              {"round":"6f1a1f0e-0000-0000-0000-000000000001","platform":null,"id":null,"variable":null,"amount":5},
              {"round":"6f1a1f0e-0000-0000-0000-000000000001","platform":"twitch","id":"rich","variable":"points","amount":50},
              null],
             "users":[
              {"platform":"Twitch","userId":"a","userName":"a","variables":{"points":60}},
              {"platform":"twitch","userId":"a","userName":"a","variables":{"luck":5}},
              {"platform":null,"userId":null,"variables":null},
              {"platform":"twitch","userId":"rich","userName":"rich","variables":{"points":9223372036854775800}}]}
            """);
        using var vars = new UserVariables(paths, new());
        Assert.Equal(100L, vars.Get("twitch", "a", "points"));
        Assert.Equal(long.MaxValue, vars.Get("twitch", "rich", "points"));
    }

    [Fact]
    public void A_damaged_file_with_bets_is_backed_up_as_it_is()
    {
        var damaged = """{"version":1,"openBets":[{"round":"6f1a1f0e-0000-0000-0000-000000000001","platf"""u8.ToArray();
        using var source = new MemoryStream(damaged) { Position = 11 };
        using var target = new MemoryStream();
        Assert.False(UserVariables.CopyWithoutBets(source, target));
        Assert.Equal(11, source.Position);
        Assert.Equal(0, target.Length);
    }

    [Fact]
    public void A_clock_set_back_does_not_hold_the_bets_for_longer_than_a_round()
    {
        using var t = new Table();
        var g = t.Add(ChatGameKind.Heist, h => h.MinimumPlayers = 1);
        t.Fund();
        t.Say("!heist 40");
        t.Advance(-3600);
        Assert.Equal(60, t.Balance());
        Assert.Equal(t.Clock.Now.AddSeconds(30), t.Games.Status(g.Id)!.EndsAt);
        t.Advance(30);
        Assert.Null(t.Games.Status(g.Id));
        Assert.Equal(140, t.Balance());
    }

    [Fact]
    public void A_command_refund_arrives_in_full_while_a_bet_fills_the_highest_balance()
    {
        using var t = new Table();
        t.Points.UpdateSettings(s => s.MaxBalance = 100);
        t.Add(ChatGameKind.Heist);
        t.Fund();
        var command = new CommandDefinition { ExtraRules = new() { Requirements = [new() { Kind = RequirementKind.Cost, Amount = 10 }] } };
        var chat = new Dictionary<string, object?> { ["platform"] = "twitch", ["userId"] = "a", ["user"] = "a" };
        var charge = new CommandRequirements(t.Points, t.Clock).CheckAndCharge(command, chat, new("!x", "", []));
        Assert.Equal(90, t.Balance());
        t.Points.Add("twitch", "a", "a", 10);
        t.Say("!heist all");
        Assert.Equal(0, t.Balance());
        charge.Refund();
        Assert.Equal(10, t.Balance());
        t.Advance(31);   // too few players
        Assert.Equal(110, t.Balance());
    }

    [Theory]
    [InlineData("rumble", 200)]
    [InlineData("youtube", 200)]
    [InlineData("twitch", 500)]
    public void Two_messages_at_most_for_a_large_crew_and_each_short_enough_for_the_chat(string platform, int limit)
    {
        using var t = new Table();
        t.Add(ChatGameKind.Heist, g => { g.PlayerLimit = 500; foreach (var r in g.CrewResults) r.Text = "👑 Won: %winners%"; });
        for (var i = 0; i < 200; i++)
        {
            var id = "viewer_with_a_name_" + ChatArgs.Invariant(i);
            t.Points.Set(platform, id, id, 100);
            t.Say("!heist 10", id, platform);
        }
        t.Advance(31);
        Assert.Equal(2, t.Said.Count);
        Assert.All(t.Said, text => Assert.InRange(text.Length, 1, limit));
        Assert.EndsWith("…", t.Said[1]);
        Assert.Contains("viewer_with_a_name_199", t.Events.Events.Last().Args.GetString("winners"));
    }

    [Fact]
    public void Real_draws_use_the_system_generator_and_match_the_listed_odds()
    {
        var game = ChatGame.Template(ChatGameKind.Spin);
        var rules = new GameRules();
        var hits = new int[3];
        for (var i = 0; i < 100000; i++) hits[rules.Draw(game, ChatPermission.Everyone, 1).Index]++;
        // Six standard deviations: a fair draw fails this about once in 500 million runs.
        Assert.InRange(hits[0], 45000 - 950, 45000 + 950);
        Assert.InRange(hits[1], 10000 - 570, 10000 + 570);
        Assert.InRange(hits[2], 45000 - 950, 45000 + 950);
        var every = Enumerable.Range(0, 100).Select(n => new GameRules(_ => n).Draw(game, ChatPermission.Everyone, 1).Index).ToArray();
        Assert.Equal([45, 10, 45], every.GroupBy(i => i).OrderBy(g => g.Key).Select(g => g.Count()));
    }
}
