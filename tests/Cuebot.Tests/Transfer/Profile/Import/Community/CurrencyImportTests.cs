using System.Text.Json.Nodes;
using Cuebot.Core.Commands;
using Cuebot.Core.Points;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Variables;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import.Community;

public sealed class CurrencyImportTests : IAsyncLifetime
{
    private const string Levels = "c0000000-0000-4000-8000-000000000002";
    private readonly ImportWorld _w = new();
    private ImportHost Host => _w.Host;
    private JsonObject Currency => _w.Source.Json["Currency"]![Coins]!.AsObject();

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => _w.DisposeAsync().AsTask();

    private PointsCurrency Imported(string name = "Coins") => Host.Points.GetCurrency(name) ?? throw new InvalidOperationException("Not there");
    private static ProfileImportItem Line(ProfileImportPlan plan, string name = "Coins") => plan.Items.Single(i => i.Source.Section == SourceSection.Currencies && i.Name == name);

    private void Fill()
    {
        foreach (var (name, value) in new JsonObject
                 {
                     ["AcquireAmount"] = 5, ["AcquireInterval"] = 10, ["MinimumActiveRate"] = 15, ["MaxAmount"] = 9000, ["FollowerBonus"] = 1, ["RegularBonus"] = 2,
                     ["SubscriberBonus"] = 3, ["ModeratorBonus"] = 4, ["OnFollowBonus"] = 50, ["OnSubscribeBonus"] = 60, ["OnHostBonus"] = 70, ["ResetInterval"] = 2,
                     ["ResetStartCadence"] = "2025-01-31T00:00:00", ["IsPrimary"] = true,
                 }) Currency[name] = value?.DeepClone();
        _w.Source.Json["Currency"]![Levels] = new JsonObject
        {
            ["ID"] = Levels, ["Name"] = "Levels", ["SpecialIdentifier"] = "levels", ["AcquireAmount"] = 1, ["AcquireInterval"] = 1, ["MaxAmount"] = int.MaxValue,
            ["Ranks"] = new JsonArray(new JsonObject { ["Name"] = "Pro", ["Amount"] = 100 }, new JsonObject { ["Name"] = "New", ["Amount"] = 0 }),
        };
    }

    [Fact]
    public async Task Every_rule_of_a_currency_comes_over_and_nothing_earns_or_resets_yet()
    {
        Fill();
        var result = await _w.ImportAsync();

        var coins = Imported();
        Assert.False(coins.Enabled);
        Assert.Equal((5, 10, 15, 9000), (coins.PresentAmount, coins.PresentIntervalMinutes, coins.ActiveMinutes, coins.MaxBalance));
        Assert.Equal((50, 60, 70, 0, 0), (coins.FollowBonus, coins.SubscriptionBonus, coins.RaidBonus, coins.GiftBonusPerSub, coins.MessageAmount));
        Assert.Equal(new Dictionary<string, long> { ["@Followers"] = 1, ["@Regulars"] = 2, ["@Subscribers"] = 3, ["@Moderators"] = 4 }, coins.GroupExtras);
        Assert.Equal((PointsResetEvery.Month, new DateOnly(2025, 1, 31), false), (coins.Reset!.Every, coins.Reset.First!.Value, coins.Reset.Confirmed));
        Assert.Null(coins.Reset.Next);
        Assert.Equal(["New", "Pro"], Imported("Levels").Ranks!.Select(r => r.Name));
        Assert.Equal(0, Imported("Levels").MaxBalance);
        Assert.Contains(result.Plan.Tasks, t => t.Text.Contains("turn on earning", StringComparison.Ordinal) && t.Items.Count == 2);
        Assert.Contains(result.Plan.Tasks, t => t.Text.Contains("automatic reset", StringComparison.Ordinal) && t.Items is ["Coins"]);
        Assert.Equal("points", Host.Points.CurrencyName);
    }

    [Fact]
    public async Task The_report_gives_the_same_notes_as_the_import()
    {
        Fill();
        var plan = Host.Import.Planner.Plan(await _w.ReadAsync());
        foreach (var name in new[] { "Coins", "Levels" })
            Assert.Equal(Line(plan, name).Notes, plan.Report.Items.Single(i => i.Section == SourceSection.Currencies && i.Name == name).Reasons.Select(r => r.Text));
        Assert.NotEmpty(Line(plan).Notes);
        Assert.Contains(Line(plan).Notes, n => n.Contains("was paid for raids", StringComparison.Ordinal));
        Assert.DoesNotContain(Line(plan, "Levels").Notes, n => n.Contains("was paid for raids", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_currency_the_streamer_made_is_never_touched()
    {
        Host.Points.CreateCurrency(PointsCurrency.Blank("coins"));
        Host.Points.Add("twitch", "1", "ann", 7, currency: "coins");
        var plan = (await _w.ImportAsync()).Plan;

        Assert.Equal("Coins (2)", Host.Points.Currencies.Single(c => c.Imported is not null).Name);
        Assert.Contains(Line(plan).Notes, n => n.Contains("Coins (2)", StringComparison.Ordinal));
        Assert.Equal(7, Host.Points.Get("twitch", "1", "coins"));
        Assert.Equal(0, Host.Points.Get("twitch", "1", "Coins (2)"));
        Assert.False((await _w.ImportAsync()).Plan.HasChanges);
    }

    [Fact]
    public async Task A_variable_that_holds_something_else_is_not_used()
    {
        Host.Get<UserVariables>().Set("twitch", "1", "ann", "coins", 12L, persist: true);
        await _w.ImportAsync();
        Assert.Equal(("Coins", "coins_2"), (Imported().Name, Imported().VariableName));
        Assert.Equal(12L, Host.Get<UserVariables>().Get("twitch", "1", "coins"));
    }

    [Fact]
    public async Task Commands_find_their_currency_and_rank_in_the_first_and_in_later_imports()
    {
        Fill();
        _w.AddChat("Buy", "buy", [Say("Sold")],
        [
            Rule("CurrencyRequirementModel", new() { ["CurrencyID"] = Coins, ["RequirementType"] = 1, ["MinAmount"] = 25, ["MaxAmount"] = 0 }),
            Rule("RankRequirementModel", new() { ["RankSystemID"] = Levels, ["RankName"] = "Pro", ["MatchType"] = 0 }),
        ]);
        await _w.ImportAsync();
        Assert.Equal(["Coins", "Levels"], Used());

        Host.Points.UpdateCurrency("Coins", c => c.Name = "Gold");
        Assert.True((await _w.ImportAsync()).Plan.HasChanges);
        Assert.Equal(["Gold", "Levels"], Used());
        Assert.False((await _w.ImportAsync()).Plan.HasChanges);

        IEnumerable<string?> Used() => Host.Command("Buy").ExtraRules!.Requirements!.Select(r => r.Currency ?? "?").Order();
    }

    [Fact]
    public async Task Turning_it_on_is_no_edit_and_a_newer_backup_keeps_it_on()
    {
        Fill();
        await _w.ImportAsync();
        Host.Points.UpdateCurrency("Coins", c => c.Enabled = true);
        Host.Points.ScheduleReset("Coins", PointsResetEvery.Month, new DateOnly(2025, 1, 31));
        Host.Points.SetUserMultiplier("twitch", "1", 2, "Coins");
        Assert.False((await _w.ImportAsync()).Plan.HasChanges);

        Currency["AcquireAmount"] = 8;
        Assert.Equal(ProfileImportStatus.Changed, Line((await _w.ImportAsync()).Plan).Status);
        Assert.Equal((8, true, true), (Imported().PresentAmount, Imported().Enabled, Imported().Reset!.Confirmed));
        Assert.Equal(2, Host.Points.GetUserMultiplier("twitch", "1", "Coins"));
    }

    [Fact]
    public async Task An_edited_or_deleted_currency_stays_as_the_streamer_left_it()
    {
        await _w.ImportAsync();
        Host.Points.UpdateCurrency("Coins", c => c.FollowBonus = 3);
        Currency["OnFollowBonus"] = 9;
        Assert.Equal(ProfileImportStatus.YouChanged, Line((await _w.ImportAsync()).Plan).Status);
        Assert.Equal(3, Imported().FollowBonus);
        Host.Points.RemoveCurrency("Coins");
        Assert.Equal(ProfileImportStatus.YouDeleted, Line((await _w.ImportAsync()).Plan).Status);
        Assert.Null(Host.Points.GetCurrency("Coins"));
    }

    [Fact]
    public async Task Ranks_that_cannot_be_told_apart_are_left_out_and_counted()
    {
        Currency["Ranks"] = new JsonArray(new JsonObject { ["Name"] = "A", ["Amount"] = 1 }, new JsonObject { ["Name"] = "a ", ["Amount"] = 2 },
            new JsonObject { ["Name"] = "B", ["Amount"] = 1 }, new JsonObject { ["Name"] = "", ["Amount"] = 5 }, new JsonObject { ["Name"] = "C", ["Amount"] = 9 });
        var plan = (await _w.ImportAsync()).Plan;
        Assert.Equal(["A", "C"], Imported().Ranks!.Select(r => r.Name));
        Assert.Contains(Line(plan).Notes, n => n.StartsWith("3 ranks were left out", StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_old_text_code_finds_the_imported_currency_under_its_new_name()
    {
        using var bench = new SourceTextBench();
        var made = PointsCurrency.Blank("Gold");
        made.Imported = new(Guid.NewGuid(), "coins");
        bench.Points.CreateCurrency(made);
        bench.Points.Add("Twitch", "11", "ada", 4, currency: "Coins");
        bench.Points.Add("Twitch", "11", "ada", 9, currency: "Gold");
        Assert.Equal("9", await bench.Text("$usercoins"));
    }

    [Theory]
    [InlineData(0, 12, 12)]
    [InlineData(30, 12, 30)]
    public async Task Hours_of_a_regular_are_only_set_when_the_streamer_has_none(int own, int theirs, int expected)
    {
        var watch = Host.Get<WatchTimeService>();
        if (own > 0) watch.UpdateSettings(s => s.RegularHours = own);
        _w.Source.Json["RegularUserMinimumHours"] = theirs;
        var plan = (await _w.ImportAsync()).Plan;
        Assert.Equal(expected, watch.Settings.RegularHours);
        Assert.Equal(own > 0 ? ProfileImportStatus.Clash : ProfileImportStatus.New, plan.Items.Single(i => i.Source.Key == "RegularUserMinimumHours").Status);
        await Host.Import.UndoAsync();
        Assert.Equal(own, watch.Settings.RegularHours);
    }

    [Fact]
    public async Task Undo_and_a_crash_give_the_exact_points_back()
    {
        Fill();
        var before = Points(Host);
        var cuts = new List<string>();
        Host.Import.Transaction.Written = step =>
        {
            if (step is not ("ledger" or "complete")) cuts.Add(_w.Copy(step));
        };
        await _w.ImportAsync();
        Assert.NotEqual(before, Points(Host));
        Assert.Contains("currency", cuts);
        foreach (var cut in cuts)
        {
            var again = _w.Open(cut);
            again.Import.Recover();
            Assert.Equal(before, Points(again));
        }
        Host.Import.Transaction.Written = null;
        await Host.Import.UndoAsync();
        Assert.Equal(before, Points(Host));

        static string Points(ImportHost host) => ImportJson.Write(host.Points.Settings);
    }

    [Fact]
    public void A_currency_made_in_Cuebot_is_saved_as_before() =>
        Assert.DoesNotContain("imported", ImportJson.Write(PointsCurrency.Blank("Gold")), StringComparison.OrdinalIgnoreCase);
}
