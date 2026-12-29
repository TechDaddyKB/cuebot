using System.Globalization;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.ChatGames;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Points;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Variables;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ImportGameTests
{
    private static JsonObject Rate(int role, int chance, decimal payout) => new() { ["UserRole"] = role, ["Probability"] = chance, ["Payout"] = payout };

    private static JsonObject Hook(string name) => new()
    {
        ["$type"] = "CustomCommandModel", ["Type"] = 0, ["Name"] = name, ["IsEnabled"] = true, ["IsEmbedded"] = true,
        ["Actions"] = new JsonArray(Say("$gamebet $gamepayout $gameallpayout $gamewinners $gamewinnerscount $gametotalamount $gameslotsoutcome")),
    };

    private static JsonObject Win(int chance = 40, decimal payout = 2) => new()
    {
        ["Name"] = "Win", ["Command"] = Hook("Won"),
        ["UserRoleProbabilityPayouts"] = new JsonObject { ["100"] = Rate(100, chance, payout), ["TwitchVIP"] = Rate(500, chance + 10, payout) },
    };

    private static JsonObject Cost(int type = 2) => Rule("CurrencyRequirementModel", new()
        { ["CurrencyID"] = SourceFixture.Coins, ["RequirementType"] = type, ["MinAmount"] = 5, ["MaxAmount"] = 50 });

    internal static JsonObject Fields(int type, int bet = 2)
    {
        var f = new JsonObject
        {
            ["GameType"] = type, ["Name"] = "Test", ["Triggers"] = new JsonArray("play"), ["IncludeExclamation"] = true,
            ["Requirements"] = new JsonObject { ["Requirements"] = new JsonArray(Cost(bet),
                Rule("CooldownRequirementModel", new() { ["Type"] = 0, ["IndividualAmount"] = 6 }),
                Rule("CooldownRequirementModel", new() { ["Type"] = 1, ["IndividualAmount"] = 17 }),
                Rule("RoleRequirementModel", new() { ["UserRole"] = 800 })) },
        };
        if (type is 3 or 5) (f["TimeLimit"], f["StartedCommand"]) = (123, Hook("Start"));
        if (type is 3 or 13) (f["PlayerSelectionType"], f["SuccessfulOutcome"], f["FailedCommand"]) = (3, Win(), Hook("Lost"));
        if (type == 3) f["NotAcceptedCommand"] = Hook("Declined");
        if (type == 5)
        {
            f["MinimumParticipants"] = 120;
            f["UserSuccessOutcome"] = Win(41, 1.25m);
            f["UserSuccessOutcome"]!["UserRoleProbabilityPayouts"]!["100"]!["ProbabilityExpression"] = "$usercoins";
            foreach (var name in new[] { "UserJoin", "NotEnoughPlayers", "UserFailure", "NoneSucceed", "LowThirdsSucceed", "MiddleThirdsSucceed", "TopThirdsSucceed", "AllSucceed" })
                f[name + "Command"] = Hook(name);
        }
        if (type == 11)
        {
            f["Symbols"] = new JsonArray("red", "blue", "blue");
            var win = Win(0, 3.75m);
            win["UserRoleProbabilityPayouts"]!["TwitchVIP"]!["Probability"] = 0;
            win["Symbols"] = new JsonArray("blue", "red", "blue");
            win["AnyOrder"] = true;
            f["Outcomes"] = new JsonArray(win);
            f["FailureCommand"] = Hook("No match");
        }
        if (type == 12)
            f["Outcomes"] = new JsonArray(Win(40, 2.75m), new JsonObject
            {
                ["Name"] = "Lost", ["UserRoleProbabilityPayouts"] = new JsonObject { ["User"] = Rate(100, 60, 0), ["500"] = Rate(500, 50, 0) },
            });
        return f;
    }

    [Theory]
    [InlineData("Spin", 12, ChatGameKind.Spin, 0)]
    [InlineData("SlotMachine", 11, ChatGameKind.Slots, 1)]
    [InlineData("Duel", 3, ChatGameKind.Duel, 2)]
    [InlineData("Steal", 13, ChatGameKind.Steal, 2)]
    [InlineData("Heist", 5, ChatGameKind.Heist, 2)]
    public async Task Games_use_exact_rates_and_locked_replies(string name, int type, ChatGameKind kind, int bet)
    {
        await using var w = new ImportWorld();
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
        w.Source.AddCommand(name + "GameCommandModel", 5, Fields(type, bet));
        var source = await w.ReadAsync();
        var plan = w.Host.Import.Planner.Plan(source);
        var line = Assert.Single(plan.Items, i => i.Group == MoveGroup.Games);
        Assert.True(line.IsWritten, line.Why + string.Join(", ", line.KeptOff));
        Assert.Empty(line.KeptOff);
        Assert.True(line.WasOn);
        Assert.Empty(w.Host.Profile.Snapshot.ChatGames);
        await w.Host.Import.ApplyAsync(plan);
        var game = Assert.Single(w.Host.Profile.Snapshot.ChatGames);
        Assert.Null(game.Problem());
        Assert.Equal((kind, false, false, "!play", 6, 17, ChatPermission.Moderator), (game.Kind, game.Enabled, game.AllowSteal, game.Command, game.GameWait, game.PersonWait, game.StarterRole));
        Assert.Equal(w.Host.Points.Currencies.Single(c => c.Imported is not null).VariableName, game.Currency);
        Assert.Equal((bet == 0 ? BetStyle.Fixed : BetStyle.Range, 5L, bet switch { 0 => 5, 1 => long.MaxValue, _ => 50 }), (game.Bet, game.Minimum, game.Maximum));
        var win = game.Outcomes[0];
        Assert.Equal(type switch { 12 => 2.75m, 11 => 3.75m, 5 => 1.25m, _ => 2m }, win.Rates[ChatPermission.Subscriber].Return);
        Assert.Equal(type switch { 11 => 0, 5 => 51, _ => 50 }, win.Rates[ChatPermission.Moderator].Chance);
        Assert.Equal(win.Rates[ChatPermission.Vip].Chance, win.Rates[ChatPermission.Subscriber].Chance);
        Assert.Equal(0, game.Outcomes[1].Rates[ChatPermission.Vip].Return);
        if (type is 3 or 5) Assert.Equal(123, game.Seconds);
        if (game.Versus) Assert.Equal(Opponents.Either, game.Selection);
        if (type == 11)
        {
            Assert.Equal(["red", "blue", "blue"], game.Symbols);
            Assert.True(win.AnyOrder);
            Assert.Equal(["blue", "red", "blue"], win.Symbols);
            Assert.Empty(game.Outcomes[1].Symbols);
        }
        if (type == 5)
        {
            Assert.Equal((120, 120), (game.MinimumPlayers, game.PlayerLimit));
            Assert.Equal((0, game.Currency), (win.Rates[ChatPermission.Everyone].Chance, win.Rates[ChatPermission.Everyone].ChanceVariable));
            Assert.Equal(["NoneSucceed", "LowThirdsSucceed", "MiddleThirdsSucceed", "TopThirdsSucceed", "AllSucceed"],
                game.CrewResults.Select(r => w.Host.Profile.Snapshot.FindAction(r.ActionId!.Value)!.Name.Split(" - ")[1]));
        }
        var replies = game.Replies().Where(r => r.ActionId.HasValue).ToList();
        Assert.Equal(type switch { 3 => 4, 5 => 10, 12 => 1, _ => 2 }, replies.Count);
        Assert.All(replies, r =>
        {
            var action = w.Host.Profile.Snapshot.FindAction(r.ActionId!.Value)!;
            Assert.False(action.Enabled);
            Assert.True(StepApproval.IsLocked(action));
            Assert.Equal("%bet% " + (game.Versus ? "%bet%" : "%payout%") + " %totalPayout% %winners% %winnerCount% %pot% %reels%", action.SubActions.Single().Parameters["message"]);
        });
        await w.RestartAsync();
        Assert.False(w.Host.Import.Planner.Plan(source).HasChanges);
        Assert.Empty(w.Host.Import.PreviewUndo()!.StillUsing);
        await w.Host.Import.UndoAsync();
        Assert.Empty(w.Host.Profile.Snapshot.ChatGames);
        Assert.Empty(w.Host.Profile.Snapshot.Actions);
    }

    /// <summary>What the other bot saves when somebody makes a game and changes nothing but its bet.</summary>
    [Theory]
    [InlineData("SlotMachine", 11)]
    [InlineData("Heist", 5)]
    [InlineData("Spin", 12)]
    public async Task A_game_nobody_named_the_results_of_comes_over_without_false_alarms(string name, int type)
    {
        await using var w = new ImportWorld();
        var f = Fields(type);
        var rules = f["Requirements"]!["Requirements"]!.AsArray();
        rules.Add(Rule("ArgumentsRequirementModel", new() { ["Items"] = new JsonArray(), ["AssignToSpecialIdentifiers"] = true }));
        rules.Add(Rule("ThresholdRequirementModel", new() { ["Amount"] = 0, ["TimeSpan"] = 0, ["RunForEachUser"] = false }));
        rules.Add(Rule("SettingsRequirementModel", new() { ["DeleteChatMessageWhenRun"] = false, ["DontDeleteChatMessageWhenRun"] = false, ["ShowOnChatContextMenu"] = false }));
        if (type == 5) f["UserSuccessOutcome"]!["Name"] = "";
        if (type == 12) foreach (var outcome in f["Outcomes"]!.AsArray()) outcome!["Name"] = null;
        if (type == 11)
        {
            var again = f["Outcomes"]![0]!.DeepClone();
            again["Symbols"] = new JsonArray("red", "red", "blue");
            var third = again.DeepClone();
            f["Outcomes"]!.AsArray().Add(again);
            f["Outcomes"]!.AsArray().Add(third);
            foreach (var outcome in f["Outcomes"]!.AsArray()) outcome!["Name"] = "Outcome";
        }
        w.Source.AddCommand(name + "GameCommandModel", 5, f);
        var plan = (await w.ImportAsync()).Plan;
        Assert.Empty(plan.Items.Single(i => i.Group == MoveGroup.Games).KeptOff);
        var game = Assert.Single(w.Host.Profile.Snapshot.ChatGames);
        Assert.Null(game.Problem());
        Assert.Equal(type switch
        {
            11 => ["Outcome", "Outcome (red red blue)", "Outcome (red red blue) 2", "Miss"],
            12 => ["Result", "Result 2"],
            _ => ["Win", "Loss"],
        }, game.Outcomes.Select(o => o.Name));
        var said = Assert.Single(plan.Report.Items, i => i.Group == MoveGroup.Games).Reasons;
        Assert.DoesNotContain(said, r => r.Where.Contains("Rule", StringComparison.Ordinal) || r.Text.Contains("Unused commands", StringComparison.Ordinal));
        Assert.Contains(said, r => r.Text.Contains("It starts switched off", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_first_points_rule_is_the_bet_and_one_of_several_words_starts_the_game()
    {
        await using var w = new ImportWorld();
        var f = Fields(12, bet: 0);
        f["Requirements"]!["Requirements"]!.AsArray().Add(Cost(2));
        f["Triggers"] = new JsonArray("two words", "spinme", "whirl");
        w.Source.AddCommand("SpinGameCommandModel", 5, f);
        var plan = (await w.ImportAsync()).Plan;
        var game = Assert.Single(w.Host.Profile.Snapshot.ChatGames);
        Assert.Equal((BetStyle.Fixed, 5L, 5L, "!spinme"), (game.Bet, game.Minimum, game.Maximum, game.Command));
        var kept = plan.Items.Single(i => i.Group == MoveGroup.Games).KeptOff;
        Assert.Contains(kept, k => k.Contains("more than one points rule", StringComparison.Ordinal));
        Assert.Contains(kept, k => k.Contains("several words", StringComparison.Ordinal));
        // The limit of a fixed bet meant nothing, and one sentence is enough for the other rule.
        Assert.DoesNotContain(plan.Report.Items.Single(i => i.Group == MoveGroup.Games).Reasons, r => r.Text.Contains("max amount", StringComparison.OrdinalIgnoreCase));
    }

    [Theory]
    [InlineData("Duel", 3)]
    [InlineData("Heist", 5)]
    public async Task A_start_message_with_another_word_is_named(string name, int type)
    {
        await using var w = new ImportWorld();
        w.AddChat("Rules", "rules", [Say("Be nice")]);
        var f = Fields(type);
        f["StartedCommand"]!["Actions"] = new JsonArray(Say("Wow!! Type !fight or !play now. See !rules"));
        w.Source.AddCommand(name + "GameCommandModel", 5, f);
        var plan = (await w.ImportAsync()).Plan;
        const string said = "The start message says !fight, but in Cuebot viewers join with !play. Change the message.";
        Assert.Equal([said], plan.Items.Single(i => i.Group == MoveGroup.Games).KeptOff);
        Assert.Contains(plan.Report.Items.Single(i => i.Group == MoveGroup.Games).Reasons, r => r.Text == said);
    }

    [Fact]
    public async Task A_changed_game_is_called_by_its_own_name()
    {
        await using var w = new ImportWorld();
        w.Source.AddCommand("SpinGameCommandModel", 5, Fields(12));
        await w.ImportAsync();
        w.Host.Edit(p => p.ChatGames![0].GameWait = 77);
        Assert.Equal("chat games — Test", Assert.Single((await w.ImportAsync()).Plan.Edits).Label);
    }

    [Fact]
    public async Task A_game_that_stays_behind_never_asks_to_be_checked_in_Cuebot()
    {
        await using var w = new ImportWorld();
        var free = Fields(12);
        free["Requirements"] = null;
        w.Source.AddCommand("SpinGameCommandModel", 5, free);
        var trivia = Fields(12);
        (trivia["Name"], trivia["GameType"]) = ("Quiz", 15);
        trivia["CorrectAnswerCommand"] = Hook("Right");
        trivia["CorrectAnswerCommand"]!["Actions"] = new JsonArray(Say("$gamequestion $nosuchcode"));
        w.Source.AddCommand("TriviaGameCommandModel", 5, trivia);
        var plan = (await w.ImportAsync()).Plan;
        Assert.Empty(w.Host.Profile.Snapshot.ChatGames);
        var report = plan.Report.Items.Where(i => i.Group == MoveGroup.Games).ToList();
        Assert.Equal(2, report.Count);
        Assert.DoesNotContain(report.SelectMany(i => i.Reasons), r => r.Text.Contains("starts switched off", StringComparison.Ordinal));
        Assert.Contains(report.Single(i => i.Name == "Test").Reasons, r => r.Text == GameImport.Skipped);
        var quiz = report.Single(i => i.Name == "Quiz");
        Assert.Contains("Cuebot cannot import Trivia", Assert.Single(quiz.Reasons).Text, StringComparison.Ordinal);
        Assert.Contains(plan.Items.Single(i => i.Name == "Quiz").Reasons, r => r.Text.Contains("Cuebot cannot import Trivia", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Tasks, t => t.Items.Contains("Quiz"));
    }

    /// <summary>Per role: everyone, subscriber, VIP, moderator. A viewer got the highest entry they reached, and VIP was below subscriber.</summary>
    [Theory]
    [InlineData(false, "100=10 600=20 800=30", 10, 20, 10, 30, "VIP")]
    [InlineData(false, "100=10 500=20", 10, 20, 20, 20, "")]
    [InlineData(false, "100=10 601=20", 10, 20, 10, 20, "VIP")]
    [InlineData(false, "100=10 600=20 601=25", 10, 25, 10, 25, "VIP")]
    [InlineData(false, "100=10 300=20", 10, 20, 20, 20, "role 300")]
    [InlineData(false, "100=10 500=20 701=30", 10, 20, 20, 30, "role 701")]
    [InlineData(false, "100=10 501=20", 10, 20, 10, 20, "role 501")]
    [InlineData(false, "100=10 900=20", 10, 10, 10, 10, "role 900")]
    [InlineData(true, "100=10 500=20", 10, 10, 20, 10, "VIP")]
    [InlineData(true, "100=10 600=20", 10, 20, 10, 10, "moderator")]
    [InlineData(true, "100=10 300=20 800=30", 10, 10, 10, 30, "role 300")]
    public async Task Each_role_keeps_the_chance_and_return_it_had(bool only, string saved, int everyone, int subscriber, int vip, int moderator, string review)
    {
        await using var w = new ImportWorld();
        w.Source.Json["ExplicitUserRoleRequirements"] = only;
        var f = Fields(12);
        f["Requirements"]!["Requirements"]!.AsArray().RemoveAt(3);
        JsonObject win = [], lose = [];
        foreach (var entry in saved.Split(' ').Select(e => e.Split('=')))
        {
            var (role, chance) = (int.Parse(entry[0], CultureInfo.InvariantCulture), int.Parse(entry[1], CultureInfo.InvariantCulture));
            win[entry[0]] = Rate(role, chance, chance / 10m);
            lose[entry[0]] = Rate(role, 100 - chance, 0);
        }
        f["Outcomes"]![0]!["UserRoleProbabilityPayouts"] = win;
        f["Outcomes"]![1]!["UserRoleProbabilityPayouts"] = lose;
        w.Source.AddCommand("SpinGameCommandModel", 5, f);
        var plan = (await w.ImportAsync()).Plan;
        var rates = Assert.Single(w.Host.Profile.Snapshot.ChatGames).Outcomes[0].Rates;
        foreach (var (role, chance) in new[] { (ChatPermission.Everyone, everyone), (ChatPermission.Subscriber, subscriber), (ChatPermission.Vip, vip), (ChatPermission.Moderator, moderator) })
            Assert.Equal((role, chance, chance / 10m), (role, rates[role].Chance, rates[role].Return));
        var kept = plan.Items.Single(i => i.Group == MoveGroup.Games).KeptOff;
        if (review.Length == 0) Assert.Empty(kept);
        else Assert.Contains(kept, text => text.Contains(review, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("Duel", 3)]
    [InlineData("Steal", 13)]
    public async Task The_unused_return_of_a_duel_or_steal_does_not_matter(string name, int type)
    {
        await using var w = new ImportWorld();
        foreach (var saved in new decimal?[] { 0, null, 7.5m })
        {
            var f = Fields(type);
            (f["Name"], f["Triggers"]) = ($"Game {saved}", new JsonArray("play" + saved?.ToString("0", CultureInfo.InvariantCulture)));
            foreach (var rate in f["SuccessfulOutcome"]!["UserRoleProbabilityPayouts"]!.AsObject()) rate.Value!["Payout"] = saved;
            w.Source.AddCommand(name + "GameCommandModel", 5, f);
        }
        var plan = (await w.ImportAsync()).Plan;
        Assert.Equal(3, w.Host.Profile.Snapshot.ChatGames.Count);
        Assert.All(w.Host.Profile.Snapshot.ChatGames, g => Assert.Equal(2, g.Outcomes[0].Rates[ChatPermission.Vip].Return));
        Assert.All(plan.Items.Where(i => i.Group == MoveGroup.Games), i => Assert.Empty(i.KeptOff));
    }

    [Fact]
    public async Task An_imported_duel_plays_with_the_same_stakes_and_names_both_players()
    {
        await using var w = new ImportWorld();
        var f = Fields(3);
        f["Requirements"]!["Requirements"]!.AsArray().RemoveAt(3);
        foreach (var rate in f["SuccessfulOutcome"]!["UserRoleProbabilityPayouts"]!.AsObject()) rate.Value!["Probability"] = 100;
        f["SuccessfulOutcome"]!["Command"]!["Actions"] = new JsonArray(SourceFixture.Step("SpecialIdentifierActionModel", 12, new()
        {
            ["SpecialIdentifierName"] = "output", ["ReplacementText"] = "$username beat $targetusername for $gamepayout", ["MakeGloballyUsable"] = true,
        }));
        w.Source.AddCommand("DuelGameCommandModel", 5, f);
        await w.ImportAsync();
        w.Host.Edit(p =>
        {
            p.ChatGames!.Single().Enabled = true;
            foreach (var a in p.Actions)
            {
                a.Enabled = true;
                StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
            }
        });
        var coins = w.Host.Points.Currencies.Single(c => c.Imported is not null).Name;
        foreach (var id in new[] { "11", "22" }) w.Host.Points.Set("twitch", id, "viewer" + id, 100, currency: coins);
        w.Host.Get<RoundCoordinator>();
        Type("hello", "22");
        Type("!play @viewer22 20", "11");
        Assert.Equal(80, w.Host.Points.Get("twitch", "11", coins));
        Type("!play", "22");
        Assert.Equal((120, 80), (w.Host.Points.Get("twitch", "11", coins), w.Host.Points.Get("twitch", "22", coins)));
        for (var i = 0; i < 500 && w.Host.Globals.Get("output") is null; i++) await Task.Yield();
        Assert.Equal("viewer11 beat viewer22 for 20", w.Host.Globals.Get("output"));

        void Type(string text, string id) => w.Host.Bus.Publish(new BotEvent(ChatHub.MessageEvent, Commands.Chat.Message(text, "viewer" + id, id, "twitch").Args)
            { ChatSource = ChatMessage.Create("twitch", Guid.NewGuid().ToString(), "viewer" + id, id, text, DateTimeOffset.UtcNow) });
    }

    [Fact]
    public async Task Words_that_something_else_answers_are_named_on_both_sides()
    {
        await using var w = new ImportWorld();
        var chat = w.Host.Get<PointsChatCommands>();
        chat.UpdateSettings(s => s.Commands.Single(c => c.WordList().Contains("!duel")).Enabled = true);
        w.Host.Commands.Save(new() { Name = "Mine", Commands = ["!mine"] });
        w.Host.Edit(p => (p.ChatGames ??= []).Add(ChatGame.Template(ChatGameKind.Spin)));
        foreach (var word in new[] { "duel", "mine", "spin", "same", "same", "alias", "free" })
        {
            var f = Fields(12);
            (f["Name"], f["Triggers"]) = ("Game " + word, new JsonArray(word));
            w.Source.AddCommand("SpinGameCommandModel", 5, f);
        }
        w.AddChat("Chat", "hello alias");
        w.AddChat("Spinner", "spin");
        var plan = w.Host.Import.Planner.Plan(await w.ReadAsync());
        foreach (var item in plan.Items.Where(i => i.Group == MoveGroup.Games))
            Assert.Equal((item.Name, item.Name != "Game free"), (item.Name, item.KeptOff.Any(k => k.Contains("uses these words", StringComparison.Ordinal))));
        Assert.Contains(plan.Items.Single(i => i.Name == "Spinner").KeptOff, k => k.Contains("Your chat game 'Spin' uses !spin", StringComparison.Ordinal));
        Assert.DoesNotContain(plan.Items.Single(i => i.Name == "Chat").KeptOff, k => k.Contains("chat game", StringComparison.Ordinal));
        await w.Host.Import.ApplyAsync(plan);
        Assert.False(w.Host.Import.Planner.Plan(plan.Profile).HasChanges);
    }

    [Fact]
    public async Task Incomplete_numbers_and_inconsistent_settings_never_turn_into_other_bets()
    {
        await using var w = new ImportWorld();
        Action<JsonObject>[] edits =
        [
            f => f["GameType"] = 99, f => f["Type"] = 1, f => f["GameType"] = 5, f => f["Triggers"] = new JsonArray("no way", "oh yes"),
            f => f["Triggers"] = new JsonArray("two words"), f => f["Wildcards"] = true, f => f["IncludeExclamation"] = false,
            f => f["Requirements"] = null, f => f["Requirements"]!["Requirements"]!.AsArray().RemoveAt(0),
            f => CostOf(f)["CurrencyID"] = Guid.NewGuid().ToString(), f => CostOf(f)["MinAmount"] = 0, f => CostOf(f)["MaxAmount"] = 3,
            f => CostOf(f)["RequirementType"] = 99, f => CostOf(f)["MinAmount"] = 1.5,
            f => Base(f)["Probability"] = 20.1, f => Base(f)["Probability"] = 101, f => Base(f)["Probability"] = null, f => Base(f)["Probability"] = 38,
            f => Base(f)["Payout"] = null, f => Base(f)["Payout"] = -1, f => Base(f)["Payout"] = "2,3", f => Base(f)["UserRole"] = 800,
        ];
        foreach (var edit in edits)
        {
            var f = Fields(12);
            edit(f);
            w.Source.AddCommand("SpinGameCommandModel", 5, f);
        }
        var duel = Fields(3);
        duel["PlayerSelectionType"] = 0;
        duel["TimeLimit"] = 3601;
        w.Source.AddCommand("DuelGameCommandModel", 5, duel);
        var heist = Fields(5);
        heist["MinimumParticipants"] = 501;
        w.Source.AddCommand("HeistGameCommandModel", 5, heist);
        var slots = Fields(11);
        slots["Outcomes"]![0]!["Symbols"]![1] = "absent";
        w.Source.AddCommand("SlotMachineGameCommandModel", 5, slots);
        var plan = (await w.ImportAsync()).Plan;
        Assert.Empty(w.Host.Profile.Snapshot.ChatGames);
        Assert.All(plan.Items.Where(i => i.Group == MoveGroup.Games), i =>
        {
            Assert.Equal(ProfileImportStatus.Skipped, i.Status);
            Assert.NotEmpty(i.KeptOff);
            Assert.Contains(i.Reasons, r => r.Text == GameImport.Skipped);
        });

        static JsonNode Base(JsonObject f) => f["Outcomes"]![0]!["UserRoleProbabilityPayouts"]!["100"]!;
        static JsonNode CostOf(JsonObject f) => f["Requirements"]!["Requirements"]![0]!;
    }

    [Fact]
    public async Task Formulas_cooldown_groups_and_other_unmapped_settings_get_review_tasks()
    {
        await using var w = new ImportWorld();
        var f = Fields(5);
        f["GroupName"] = "Group";
        f["IsEmbedded"] = true;
        f["Unlocked"] = true;
        f["Triggers"] = new JsonArray("bet");
        var rates = f["UserSuccessOutcome"]!["UserRoleProbabilityPayouts"]!;
        rates["100"]!["ProbabilityExpression"] = "$math(40 + 5)$";
        rates["Follower"] = Rate(300, 42, 3);
        var requirements = f["Requirements"]!["Requirements"]!.AsArray();
        requirements.Add(Rule("CooldownRequirementModel", new() { ["Type"] = 0, ["IndividualAmount"] = 20 }));
        requirements.Add(Rule("CooldownRequirementModel", new() { ["Type"] = 2, ["GroupName"] = "shared" }));
        requirements.Add(Rule("InventoryRequirementModel"));
        w.Source.AddCommand("HeistGameCommandModel", 5, f, [Say("unbound")]);
        var plan = (await w.ImportAsync()).Plan;
        var game = Assert.Single(w.Host.Profile.Snapshot.ChatGames);
        Assert.False(game.Enabled);
        Assert.Equal("", game.Outcomes[0].Rates[ChatPermission.Everyone].ChanceVariable);
        Assert.Equal(41, game.Outcomes[0].Rates[ChatPermission.Everyone].Chance);
        Assert.DoesNotContain("$math", ImportJson.Write(game));
        foreach (var part in new[] { "formula", "cooldown", "Inventory", "group", "embedded", "unlocked", "extra steps", "!bet", "role 300" })
            Assert.Contains(plan.Tasks, t => t.Text.Contains(part, StringComparison.OrdinalIgnoreCase));
        w.Host.Edit(p => p.ChatGames!.Single().GameWait = 29);
        Assert.Contains(w.Host.Import.Planner.Plan(plan.Profile).Items, i => i.Group == MoveGroup.Games && i.Status == ProfileImportStatus.YouChanged);
        Assert.Contains((await w.Host.Import.UndoAsync())!.Kept, k => k.Kind == "chat games");
        Assert.Equal(29, w.Host.Profile.Snapshot.ChatGames.Single().GameWait);
    }

    [Fact]
    public async Task A_crash_during_the_move_or_undo_restores_games_welcomes_settings_and_strikes()
    {
        await using var w = new ImportWorld();
        w.Source.AddCommand("SpinGameCommandModel", 5, Fields(12));
        var welcome = w.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Welcome" }, [Say("hi")]);
        w.Source.AddViewer("123", "test", fields: new() { ["ModerationStrikes"] = 3, ["EntranceCommandID"] = welcome });
        w.Source.Json["ModerationResetStrikesOnLaunch"] = true;
        w.Host.Get<AutoModService>().SetStrikes([new() { Platform = "Twitch", UserId = "456", Count = 2 }]);
        string phase = "import";
        w.Host.Get<ImportedViewers>().Written = step => { if (step == "strikes") w.Copy(phase + step); };
        w.Host.Import.Transaction.Written = step => { if (step is GameStore.Id or ModerationStore.Id) w.Copy(phase + step); };
        await w.ImportAsync();
        phase = "undo";
        await w.Host.Import.UndoAsync();
        foreach (var takingBack in new[] { false, true })
            foreach (var step in new[] { "strikes", GameStore.Id, ModerationStore.Id })
            {
                var host = w.Open((takingBack ? "undo" : "import") + step);
                Assert.Empty(host.Import.Recover()!.Kept);
                var mod = host.Get<AutoModService>();
                Assert.Equal(2, mod.GetStrikes("Twitch", "456"));
                Assert.Equal(takingBack ? 3 : 0, mod.GetStrikes("Twitch", "123"));
                Assert.Equal(takingBack ? AutoModMode.WatchOnly : AutoModMode.Off, mod.Mode);
                Assert.Equal(takingBack, host.Profile.Snapshot.ChatGames.Any());
                Assert.Equal(takingBack, host.Profile.Snapshot.Actions.Any(a => a.Name == "Welcome"));
                Assert.Equal(takingBack, host.Get<ImportedViewers>().State.Welcomes?.Count > 0);
            }
    }

    [Fact]
    public async Task Open_bets_hold_back_both_writes()
    {
        await using var w = new ImportWorld();
        w.Source.AddCommand("SpinGameCommandModel", 5, Fields(12));
        var vars = w.Host.Get<UserVariables>();
        var plan = w.Host.Import.Planner.Plan(await w.ReadAsync());
        w.Host.Import.Backup = () => { Bet(true); return "backup"; };
        await Assert.ThrowsAsync<ImportFailedException>(() => w.Host.Import.ApplyAsync(plan));
        Assert.Empty(w.Host.Profile.Snapshot.ChatGames);
        Bet(false);
        await w.Host.Import.ApplyAsync(plan, continueWithoutBackup: true);
        Bet(true);
        await Assert.ThrowsAsync<ImportFailedException>(() => w.Host.Import.UndoAsync());
        Assert.Single(w.Host.Profile.Snapshot.ChatGames);
        Bet(false);
        await w.Host.Import.UndoAsync();

        void Bet(bool open) => vars.WithBetLock(() => vars.CommitBets(open ? [new(Guid.NewGuid(), "twitch", "1", "points", 5)] : [], []));
    }
}
