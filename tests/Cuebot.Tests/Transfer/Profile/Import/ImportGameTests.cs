using System.Globalization;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.ChatGames;
using Cuebot.Core.Commands;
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

    private static JsonObject Fields(int type, int bet = 2)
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
            Assert.Equal(game.Currency, win.Rates[ChatPermission.Everyone].ChanceVariable);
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

    [Fact]
    public async Task Incomplete_numbers_and_inconsistent_settings_never_turn_into_other_bets()
    {
        await using var w = new ImportWorld();
        Action<JsonObject>[] edits =
        [
            f => f["GameType"] = 99, f => f["Type"] = 1, f => f["GameType"] = 5, f => f["Triggers"] = new JsonArray("no", "yes"),
            f => f["Triggers"] = new JsonArray("two words"), f => f["Wildcards"] = true, f => f["IncludeExclamation"] = false,
            f => f["Requirements"] = null, f => f["Requirements"]!["Requirements"]!.AsArray().Add(Cost()),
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
