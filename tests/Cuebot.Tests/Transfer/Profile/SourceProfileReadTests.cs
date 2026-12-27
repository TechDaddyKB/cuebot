using System.Globalization;
using System.Text.Json.Nodes;
using Cuebot.Core.Transfer.Profile;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile;

public sealed class SourceProfileReadTests : IDisposable
{
    private readonly SourceFixture _f = new();

    public void Dispose() => _f.Dispose();

    [Fact]
    public async Task Reads_a_folder_a_settings_file_a_database_file_and_a_backup_alike()
    {
        _f.AddCommand("ChatCommandModel", 1, new() { ["Triggers"] = new JsonArray("hello") });
        _f.AddViewer("100", "anna", 5);
        _f.Write();
        var backup = _f.Backup();
        var renamed = Path.ChangeExtension(backup, ".bin");
        File.Copy(backup, renamed);
        foreach (var path in new[] { _f.Folder, Path.GetDirectoryName(_f.Folder)!, _f.SettingsPath, _f.DatabasePath, backup, renamed })
        {
            using var p = await _f.Reader().ReadAsync(path);
            Assert.Equal(Guid.Parse(ProfileId), p.Info.Id);
            Assert.Equal("Test streamer", p.Info.Name);
            Assert.Equal(path == backup || path == renamed ? SourceProfileFormat.Backup : SourceProfileFormat.Folder, p.Info.Format);
            Assert.Equal(["hello"], Assert.Single(p.Commands).Triggers);
            Assert.Equal("anna", Assert.Single(Assert.Single(p.Viewers).Accounts).Username);
        }
        _f.AssertNothingLeft();
    }

    [Theory]
    [InlineData("tr-TR")]
    [InlineData("de-DE")]
    [InlineData("ar-SA")]
    public async Task Gives_the_same_on_every_regional_setting(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(culture);
            _f.Json["Counters"] = new JsonObject { ["INDIGO"] = new JsonObject { ["Name"] = "INDIGO", ["Amount"] = 1.5 } };
            _f.Quotes.Add((12, "Hi", "Game", "3/25/2024 8:05:00 PM -05:00"));
            _f.AddCommand("ChatCommandModel", 1, steps: [Step("WaitActionModel", 7, new() { ["Amount"] = "2.5" })]);
            _f.AddViewer("100", "INDIGO", 1234567);
            using var p = await _f.ReadAsync();
            Assert.Equal(1.5, Assert.Single(p.Counters).Amount);
            var quote = Assert.Single(p.Quotes);
            Assert.Equal("12", quote.Id.Key);
            Assert.Equal(new DateTimeOffset(2024, 3, 25, 20, 5, 0, TimeSpan.FromHours(-5)), quote.Date);
            Assert.Equal("2.5", p.Commands[0].Steps[0].Fields.Text("Amount"));
            Assert.Equal(1234567, p.Report.Sums.Single(s => s.Section == SourceSection.Currencies).Total);
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public async Task Reads_commands_with_conditions_nested_steps_and_inner_commands()
    {
        var inner = Step("ChatActionModel", 1, new() { ["ChatText"] = "deep" });
        var group = Step("GroupActionModel", 39, new() { ["Actions"] = new JsonArray(Step("ConditionalActionModel", 17, new()
        {
            ["Clauses"] = new JsonArray(new JsonObject { ["ComparisionType"] = 0, ["Value1"] = "a", ["Value2"] = "b" }), ["Actions"] = new JsonArray(inner),
        })) });
        var id = _f.AddCommand("ChatCommandModel", 1, new()
        {
            ["Triggers"] = new JsonArray("one", "two"), ["GroupName"] = "Fun", ["IncludeExclamation"] = true,
            ["Requirements"] = new JsonObject { ["Requirements"] = new JsonArray(new JsonObject { ["$type"] = Space + "CurrencyRequirementModel, Other", ["CurrencyID"] = Coins, ["MinAmount"] = 25 }) },
        }, [group]);
        _f.AddCommand("SpinGameCommandModel", 5, new()
        {
            ["GameType"] = 1,
            ["Outcomes"] = new JsonArray(new JsonObject { ["Name"] = "Win", ["Command"] = new JsonObject { ["$type"] = Space + "CustomCommandModel, Other", ["ID"] = Guid.NewGuid().ToString(), ["Actions"] = new JsonArray(Step("ScriptActionModel", 38, new() { ["Script"] = "1+1" })) } }),
        });
        using var p = await _f.ReadAsync();

        var chat = p.Commands[0];
        Assert.Equal(id, chat.Id.Key);
        Assert.Equal(("ChatCommandModel", "Chat", "Fun", true), (chat.Kind, chat.Type!.Name, chat.Group, chat.NeedsExclamation));
        Assert.Equal(25, Assert.Single(chat.Requirements).Fields.Integer("MinAmount"));
        Assert.Equal(["GroupActionModel", "ConditionalActionModel", "ChatActionModel"], chat.AllSteps().Select(s => s.Kind));
        var deep = chat.AllSteps().Last();
        Assert.Equal($"{id}/a0/c0/c0", deep.Id.Key);
        Assert.Equal("deep", deep.Fields.Text("ChatText"));
        Assert.False(chat.HasUnknownParts);

        var game = p.Commands[1];
        Assert.True(game.IsGame);
        Assert.Equal("CustomCommandModel", Assert.Single(game.Inner()).Kind);
        Assert.Equal(SourceRisk.Script, game.Risk);
        Assert.Empty(p.Report.Unknown);
        Assert.Empty(p.Report.Problems);
    }

    [Fact]
    public async Task Source_ids_are_unique_and_the_same_on_every_read()
    {
        _f.AddCommand("ChatCommandModel", 1, steps: [Step("ChatActionModel", 1), Step("ChatActionModel", 1)]);
        _f.AddCommand("SpinGameCommandModel", 5, new() { ["Outcomes"] = new JsonArray(Outcome(), Outcome()) });
        _f.AddCommand("WebhookCommandModel", 10);
        using var first = await _f.ReadAsync();
        using var second = await _f.Reader().ReadAsync(_f.SettingsPath);
        var ids = Ids(first).ToList();
        Assert.Equal(ids, Ids(second));
        Assert.Equal(ids.Count, ids.Distinct().Count());

        static JsonObject Outcome() => new() { ["Command"] = new JsonObject { ["Actions"] = new JsonArray(Step("ChatActionModel", 1)) } };
        static IEnumerable<SourceId> Ids(SourceProfile p) => p.Commands.SelectMany(c => c.Inner().Append(c)).Select(c => c.Id).Concat(p.Commands.SelectMany(c => c.AllSteps()).Select(s => s.Id));
    }

    [Fact]
    public async Task Unknown_types_and_fields_are_counted_without_names_and_never_make_a_command_look_complete()
    {
        _f.Json["BrandNewSetting"] = "private value";
        _f.AddCommand("ChatCommandModel", 1, new() { ["Requirements"] = new JsonObject { ["Requirements"] = new JsonArray(new JsonObject { ["$type"] = Space + "MoonRequirementModel, Other" }) } });
        _f.AddCommand("ChatCommandModel", 1, steps: [Step("System.Diagnostics.Process", 1, new() { ["StartInfo"] = "x" })]);
        _f.AddCommand("ChatCommandModel", 1, new() { ["Requirements"] = "broken" });
        _f.AddCommand("ChatCommandModel", 1, new() { ["zk39dk2jf93kd02mf9a1"] = 1 });
        using var p = await _f.ReadAsync();
        Assert.All(p.Commands.Take(3), c => Assert.True(c.HasUnknownParts));
        Assert.False(p.Commands[3].HasUnknownParts);
        Assert.Contains(p.Report.Unknown, u => u is { Type: "SettingsV3Model", Field: "(other)", Count: 1 });
        Assert.Contains(p.Report.Unknown, u => u is { Type: "(other)", Field: null, Count: 2 });
        Assert.Contains(p.Report.Unknown, u => u is { Type: "ChatCommandModel", Field: "(other)" });
        Assert.Null(p.Settings["BrandNewSetting"]);
    }

    [Fact]
    public async Task Numbers_keep_their_value_and_name_and_moved_ones_are_uncertain()
    {
        _f.AddCommand("ChatCommandModel", 1, steps:
        [
            Step("VoicemodActionModel", 28, new() { ["ActionType"] = 3 }), Step("SoundActionModel", 6, new() { ["ActionType"] = 0 }), Step("SoundActionModel", 6, new() { ["ActionType"] = 987 }),
        ]);
        using var p = await _f.ReadAsync();
        var types = p.Commands[0].Steps.Select(s => s.Fields.Choice("ActionType")!).ToList();
        Assert.Equal((3, null, true), (types[0].Number, types[0].Name, types[0].IsUncertain));
        Assert.Equal(2, types[0].Meanings.Count);
        Assert.NotNull(types[1].Name);
        Assert.Equal((987, null, false), (types[2].Number, types[2].Name, types[2].IsUncertain));
        Assert.Contains(p.Report.Problems, x => x is { Code: SourceProblemCode.NumberMayHaveMoved, Field: "ActionType", Count: 1 });
    }

    [Fact]
    public async Task Bad_rows_are_skipped_and_counted()
    {
        _f.AddCommand("ChatCommandModel", 1);
        _f.Commands.Add(("11111111-0000-4000-8000-000000000001", 1, "{ not json"));
        _f.Commands.Add(("11111111-0000-4000-8000-000000000002", 1, null));
        _f.Commands.Add(("no id", 1, "{}"));
        _f.AddViewer("1", "anna");
        _f.Viewers.Add(("11111111-0000-4000-8000-000000000003", "2", "[]"));
        _f.Viewers.Add(("11111111-0000-4000-8000-000000000004", "2", new string(' ', 5000) + "{}"));
        _f.Quotes.Add((1, "fine", null, null));
        _f.Quotes.Add((2, null, null, null));
        using var p = await _f.ReadAsync(new SourceProfileLimits { RowBytes = 4000 });
        Assert.Equal((4, 1, 3), Counts(SourceSection.Commands));
        Assert.Equal((3, 1, 2), Counts(SourceSection.Viewers));
        Assert.Equal((2, 1, 1), Counts(SourceSection.Quotes));
        Assert.Contains(p.Report.Problems, x => x is { Code: SourceProblemCode.TooLarge, Section: SourceSection.Viewers, Count: 1 });
        Assert.Contains(p.Report.Problems, x => x is { Code: SourceProblemCode.NoId, Section: SourceSection.Commands });
        Assert.Single(p.Viewers);

        (long, long, long) Counts(SourceSection s) => (p.Report[s].Found, p.Report[s].Read, p.Report[s].Skipped);
    }

    [Fact]
    public async Task Missing_tables_are_not_reported_as_empty()
    {
        _f.Write();
        using (var db = _f.Connect()) Run(db, "DROP TABLE Quotes; DROP TABLE ImportedUsers; DROP TABLE Commands; CREATE VIEW Commands AS SELECT 1 AS ID, 1 AS TypeID, '{}' AS Data");
        using var p = await _f.Reader().ReadAsync(_f.SettingsPath);
        Assert.Equal(SourceSectionState.Missing, p.Report[SourceSection.Quotes].State);
        Assert.Equal(SourceSectionState.Missing, p.Report[SourceSection.Commands].State);   // a view is not the table
        Assert.Equal(SourceSectionState.NotPresent, p.Report[SourceSection.PendingViewers].State);
        Assert.Equal(SourceSectionState.Read, p.Report[SourceSection.Viewers].State);
    }

    [Fact]
    public async Task Adds_up_amounts_exactly_and_says_when_it_cannot()
    {
        const string gone = "c0000000-0000-4000-8000-0000000000ff";
        _f.AddViewer("1", "a", 100, new() { ["InventoryAmounts"] = new JsonObject { [Bag] = new JsonObject { [Apple] = 3 } }, ["StreamPassAmounts"] = new JsonObject { [Pass] = 7 } });
        _f.AddViewer("2", "b", -30, new() { ["CurrencyAmounts"] = new JsonObject { [Coins] = -30, [gone] = long.MaxValue } });
        _f.AddViewer("3", "c", 0, new() { ["CurrencyAmounts"] = new JsonObject { [Coins] = 1.5, [gone] = long.MaxValue } });
        _f.Pending.Add(("e0000000-0000-4000-8000-000000000001", $$$"""{"ID":"e0000000-0000-4000-8000-000000000001","Platform":3,"PlatformUsername":"later","OnlineViewingMinutes":10,"CurrencyAmounts":{"{{{Coins}}}":5}}"""));
        using var p = await _f.ReadAsync();
        var coins = p.Report.Sums.Single(s => s.Id == Guid.Parse(Coins));
        Assert.Equal((70L, 5L, 75L, 2, 1, 1, true), (coins.Viewers, coins.Pending, coins.Total, coins.ViewerRows, coins.PendingRows, coins.NegativeRows, coins.IsKnown));
        var unknown = p.Report.Sums.Single(s => s.Id == Guid.Parse(gone));
        Assert.False(unknown.IsKnown);
        Assert.Null(unknown.Total);
        Assert.Contains(p.Report.Problems, x => x.Code == SourceProblemCode.SumTooLarge);
        Assert.Contains(p.Report.Problems, x => x is { Code: SourceProblemCode.BadNumber, Field: "CurrencyAmounts", Count: 1 });
        Assert.Equal(3, p.Report.Sums.Single(s => s.ItemId == Guid.Parse(Apple)).Total);
        Assert.Equal(7, p.Report.Sums.Single(s => s.Section == SourceSection.StreamPasses).Total);
        Assert.Equal((180L, 10L), (p.Report.MinutesWatched, p.Report.PendingMinutesWatched));
        var waiting = Assert.Single(p.PendingViewers);
        Assert.Equal(("YouTube", null, "later"), (waiting.Accounts[0].Platform.Name, waiting.Accounts[0].PlatformId, waiting.Accounts[0].Username));
    }

    [Fact]
    public async Task Rows_with_the_same_account_stay_apart_and_are_grouped()
    {
        var a = _f.AddViewer("77", "same");
        var b = _f.AddViewer("77", "same_new");
        _f.AddViewer("78", "other");
        using var p = await _f.ReadAsync();
        Assert.Equal(3, p.Viewers.Count);
        Assert.Equal([a, b], Assert.Single(p.Viewers.SharedAccounts).Viewers.Select(v => v.Key));
        Assert.Contains(p.Report.Problems, x => x is { Code: SourceProblemCode.DuplicateAccount, Count: 1 });
    }

    [Fact]
    public async Task Keeps_every_viewer_field_through_the_private_copy()
    {
        var command = Guid.NewGuid().ToString();
        _f.AddViewer("5", "dora", 9, new()
        {
            ["CustomTitle"] = "Boss", ["Notes"] = "nice", ["IsSpecialtyExcluded"] = true, ["EntranceCommandID"] = command, ["CustomCommandIDs"] = new JsonArray(command),
            ["ModerationStrikes"] = 2, ["TotalStreamsWatched"] = 3, ["TotalAmountDonated"] = 4.25, ["TotalSubsGifted"] = 5, ["TotalSubsReceived"] = 6, ["TotalChatMessageSent"] = 7,
            ["TotalTimesTagged"] = 8, ["TotalCommandsRun"] = 9, ["TotalMonthsSubbed"] = 10, ["LastActivity"] = "2024-05-06T07:08:09+02:00", ["LastUpdated"] = "0001-01-01T00:00:00+00:00", ["PatreonUserID"] = "12345",
            ["PlatformData"] = new JsonObject { ["Twitch"] = new JsonObject { ["ID"] = "5", ["Username"] = "dora", ["DisplayName"] = "Dora", ["Roles"] = new JsonArray(0), ["SubscriberTier"] = 2, ["TotalBitsCheered"] = 11, ["FollowDate"] = "2020-01-02T00:00:00+00:00", ["AvatarLink"] = "https://example.test/a.png" } },
        });
        using var p = await _f.ReadAsync();
        var v = Assert.Single(p.Viewers);
        Assert.Equal(("Boss", "nice", true, Guid.Parse(command)), (v.CustomTitle, v.Notes, v.IsSpecialtyExcluded, v.EntranceCommandId));
        Assert.Equal([2, 3, 5, 6, 7, 8, 9, 10, 11], new[] { v.ModerationStrikes, v.StreamsWatched, v.SubsGifted, v.SubsReceived, v.MessagesSent, v.TimesTagged, v.CommandsRun, v.MonthsSubscribed, v.BitsCheered });
        Assert.Equal((4.25, 60, 9), (v.AmountDonated, v.MinutesWatched, v.Currencies[Guid.Parse(Coins)]));
        Assert.Equal(DateTimeOffset.Parse("2024-05-06T07:08:09+02:00", CultureInfo.InvariantCulture), v.LastActivity);
        Assert.Equal(TimeSpan.FromHours(2), v.LastActivity!.Value.Offset);
        Assert.Null(v.LastUpdated);
        Assert.Equal((2, 2020, 1), (v.Accounts[0].SubscriberTier, v.Accounts[0].FollowDate!.Value.Year, v.Accounts[0].Roles.Count));
        Assert.Contains(p.Report.LeftOut, l => l.Field == "PatreonUserID");
        Assert.Contains(p.Report.LeftOut, l => l.Field == "AvatarLink");
        Assert.Empty(p.Report.Problems);
    }

    [Fact]
    public async Task Reads_the_lists_of_the_settings()
    {
        var page = "00000000-0000-0000-0000-000000000000";
        var widget = Guid.NewGuid().ToString();
        _f.Json["Currency"]![Coins]!["Ranks"] = new JsonArray(new JsonObject { ["Name"] = "Pro", ["Amount"] = 100 });
        _f.Json["Counters"] = new JsonObject { ["deaths"] = new JsonObject { ["Name"] = "deaths", ["Amount"] = 4, ["ResetOnLoad"] = true } };
        _f.Json["CommandGroups"] = new JsonObject { ["Fun"] = new JsonObject { ["Name"] = "Fun", ["TimerInterval"] = 15 } };
        _f.Json["CooldownGroupAmounts"] = new JsonObject { ["slow"] = 30, ["bad"] = "x" };
        _f.Json["OverlayEndpointsV3"] = new JsonArray(new JsonObject { ["ID"] = page, ["Name"] = "Default" });
        _f.Json["OverlayWidgetsV3"] = new JsonArray(new JsonObject { ["Name"] = "Text", ["IsEnabled"] = true, ["Item"] = new JsonObject { ["$type"] = Space + "OverlayTextV3Model, Other", ["ID"] = widget, ["OverlayEndpointID"] = page, ["HTML"] = "<b>\r\n</b>", ["Text"] = "Hi" } });
        _f.Json["TimerCommandsInterval"] = 12;
        using var p = await _f.ReadAsync();
        Assert.Equal(("Pro", 100L, true), (p.Currencies[0].Ranks[0].Name, p.Currencies[0].Ranks[0].Amount, p.Currencies[0].IsRankSystem));
        Assert.Equal("Apple", Assert.Single(Assert.Single(p.Inventories).Items).Name);
        Assert.Equal(10, Assert.Single(p.StreamPasses).MaxLevel);
        Assert.Equal((4d, true), (p.Counters[0].Amount, p.Counters[0].ResetOnStart));
        Assert.Equal(15, Assert.Single(p.CommandGroups).TimerInterval);
        Assert.Equal(("slow", 30L), (Assert.Single(p.CooldownGroups).Name, p.CooldownGroups[0].Seconds));
        Assert.Equal(1, p.Report[SourceSection.CooldownGroups].Skipped);
        Assert.Equal(Guid.Empty, Assert.Single(p.OverlayPages).OwnId);
        var w = Assert.Single(p.Widgets);
        Assert.Equal(("OverlayTextV3Model", widget, Guid.Empty, "Hi"), (w.Kind, w.Id.Key, w.PageId, w.Fields.Map("Item").Text("Text")));
        Assert.Equal(Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("<b>\n</b>"u8)), w.CodeHashes["HTML"]);
        Assert.Equal(12, p.Settings.Integer("TimerCommandsInterval"));
        Assert.Null(p.Settings["Currency"]);
    }

    [Theory]
    [InlineData("25/03/2024 20:05:00 +01:00", "04/03/2024 10:00:00 +01:00", "2024-03-04")]
    [InlineData("3/25/2024 8:05:00 PM +01:00", "4/3/2024 10:00:00 AM +01:00", "2024-04-03")]
    [InlineData("4/5/2024 8:05:00 PM +01:00", "4/3/2024 10:00:00 AM +01:00", null)]
    public async Task One_clear_quote_date_settles_the_others(string first, string second, string? expected)
    {
        _f.Quotes.Add((1, "a", null, first));
        _f.Quotes.Add((5, "b", null, second));
        using var p = await _f.ReadAsync();
        var quote = p.Quotes[1];
        Assert.Equal((5, second), (quote.Number, quote.DateText));
        Assert.Equal(expected, quote.Date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Assert.Equal(expected is null ? SourceDateStatus.Unclear : SourceDateStatus.Certain, quote.DateStatus);
    }

    [Theory]
    [InlineData("25.03.2024 20:05:00 +0100", "04/03/2024 10:00:00 +01:00", "2024-03-04")]
    [InlineData("2024年3月25日 午後8:05:00 +09:00", "2024年3月4日 午前10:00:00 +09:00", "2024-03-04")]
    [InlineData("25/03/2024 20:05:00 +00:99", "04/03/2024 10:00:00 +01:00", null)]
    [InlineData("31/02/2024 20:05:00 +01:00", "04/03/2024 10:00:00 +01:00", null)]
    public void Quote_date_order_uses_only_valid_evidence(string first, string second, string? expected)
    {
        var order = SourceQuoteDates.Order([first, second]);
        var (date, status) = SourceQuoteDates.Read(second, order);
        Assert.Equal(expected, date?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
        Assert.Equal(expected is null ? SourceDateStatus.Unclear : SourceDateStatus.Certain, status);
    }

    [Fact]
    public async Task Reads_a_database_in_the_wide_encoding()
    {
        _f.Quotes.Add((1, "Grüße 🎉", null, null));
        _f.AddCommand("ChatCommandModel", 1, new() { ["Triggers"] = new JsonArray("größe") });
        _f.Write("PRAGMA encoding='UTF-16le';");
        using var p = await _f.Reader().ReadAsync(_f.SettingsPath);
        Assert.Equal("Grüße 🎉", p.Quotes[0].Text);
        Assert.Equal(["größe"], p.Commands[0].Triggers);
    }

    [Fact]
    public async Task Reports_its_progress()
    {
        for (var i = 0; i < 1200; i++) _f.AddViewer(i.ToString(CultureInfo.InvariantCulture), "v" + i);
        _f.Write();
        var seen = new List<SourceReadProgress>();
        using var p = await _f.Reader().ReadAsync(_f.SettingsPath, new Now(seen.Add));
        Assert.Equal(seen.Select(s => s.Stage).Order(), seen.Select(s => s.Stage));
        Assert.Contains(new SourceReadProgress(SourceReadStage.Viewers, 1000, 1200), seen);
        Assert.Contains(new SourceReadProgress(SourceReadStage.Viewers, 1200, 1200), seen);
    }

    private sealed class Now(Action<SourceReadProgress> tell) : IProgress<SourceReadProgress>
    {
        public void Report(SourceReadProgress value) => tell(value);
    }
}

[CollectionDefinition(nameof(SourceProfileBulkTests), DisableParallelization = true)]
public sealed class SourceProfileBulkCollection;

/// <summary>Alone, because the memory of tests running next to it would count too.</summary>
[Collection(nameof(SourceProfileBulkTests))]
public sealed class SourceProfileBulkTests : IDisposable
{
    private readonly SourceFixture _f = new();

    public void Dispose() => _f.Dispose();

    /// <summary>100,000 viewers: opt-in (CUEBOT_BULK_TESTS=1), because it takes some seconds and measures this computer.</summary>
    [Fact]
    public async Task Many_viewers_need_little_memory_and_time()
    {
        var bulk = Environment.GetEnvironmentVariable("CUEBOT_BULK_TESTS") == "1";
        var count = bulk ? 100_000 : 2_000;
        for (var i = 0; i < count; i++) _f.AddViewer((1000 + i).ToString(CultureInfo.InvariantCulture), "viewer" + i, i, new() { ["Notes"] = "Seen in the stream about gardens" });
        _f.Write();
        _f.Viewers.Clear();
        var before = GC.GetTotalMemory(true);
        var most = 0L;
        var watch = new System.Diagnostics.Stopwatch();
        // What is in use, looked at ten times: how much garbage waits to be collected is up to the runtime and the computer.
        var look = new Now(s =>
        {
            if (!bulk || s.Stage != SourceReadStage.Viewers || s.Done % (count / 10) != 0) return;
            watch.Stop();
            most = Math.Max(most, GC.GetTotalMemory(true));
            watch.Start();
        });
        watch.Start();
        var allocated = GC.GetTotalAllocatedBytes();
        using var p = await _f.Reader().ReadAsync(_f.SettingsPath, look);
        watch.Stop();
        allocated = GC.GetTotalAllocatedBytes() - allocated;
        Assert.Equal(count, p.Viewers.Count());
        Assert.Equal(count * (count - 1L) / 2, p.Report.Sums.Single(s => s.Section == SourceSection.Currencies).Total);
        if (!bulk) return;
        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"{watch.Elapsed.TotalSeconds:0.0} s");
        Assert.True(most - before < 50 * 1024 * 1024, $"{(most - before) / 1048576} MB");
        Console.WriteLine(FormattableString.Invariant($"{count} viewers: {watch.Elapsed.TotalSeconds:0.0} s, {(most - before) / 1048576} MB in use, {allocated / count} bytes made per viewer"));
    }

    private sealed class Now(Action<SourceReadProgress> tell) : IProgress<SourceReadProgress>
    {
        public void Report(SourceReadProgress value) => tell(value);
    }
}
