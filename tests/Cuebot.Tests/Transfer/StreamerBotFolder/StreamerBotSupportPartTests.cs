using System.Diagnostics;
using System.Text.Json.Nodes;
using Cuebot.Core;
using Cuebot.Core.Chat;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Spending;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Cuebot.Core.Users;
using Cuebot.Core.Users.YouTube;

namespace Cuebot.Tests.Transfer.StreamerBotFolder;

/// <summary>The support history of a made-up Streamer.bot folder in the top spenders.</summary>
public sealed class StreamerBotSupportPartTests : IDisposable
{
    private const string Twitch = StreamerBotSource.TwitchDb, YouTube = StreamerBotSource.YouTubeDb, Kick = StreamerBotSource.KickDb;
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 12, 0, 0, TimeSpan.Zero);

    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-sbsupport-").FullName;
    private readonly AppLog _log = new();
    private readonly EventBus _bus;
    private readonly Clock _clock = new();
    private readonly Rates _rates = new();
    private readonly UserRegistry _users;
    private readonly YouTubeViewerKeeper _keeper;
    private readonly List<BotEvent> _events = [];
    private readonly Dictionary<(string, string), IReadOnlyList<SbRow>> _tables = [];
    private readonly JsonArray _viewers = [];
    private SpendingLedger _ledger;
    private int _rowId;

    public StreamerBotSupportPartTests()
    {
        _bus = new EventBus(_log);
        _bus.Subscribe(e => { lock (_events) _events.Add(e); });
        _users = new UserRegistry(null, _bus, _log, _clock);
        _keeper = new YouTubeViewerKeeper(null, () => null, _log, _clock);
        _ledger = Open();
        Viewer("twitch", "1", "Ann");
        Viewer("twitch", "2", "Bo");
        Viewer("twitch", "9", "Boss", role: 4);
        Viewer("youtube", "UCaaaaaaaaaaaaaaaaaaaaaa", "Yan");
        Viewer("kick", "7", "Kim");
    }

    public void Dispose()
    {
        _ledger.Dispose();
        _users.Dispose();
        _log.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private SpendingLedger Open() => new(new AppPaths(_dir), null, _bus, _log, _rates, _clock);

    private void Viewer(string platform, string id, string name, string lastActive = "2026-11-20T10:00:00Z", int role = 1) =>
        _viewers.Add(new JsonObject { ["id"] = id, ["name"] = name.ToLowerInvariant(), ["display"] = name, ["type"] = platform, ["role"] = role, ["lastActive"] = lastActive });

    private void Row(string db, string table, params (string Key, object? Value)[] values)
    {
        if (!_tables.TryGetValue((db, table), out var rows)) _tables[(db, table)] = rows = new List<SbRow>();
        var all = values.Select(v => new KeyValuePair<string, object?>(v.Key, v.Value is int i ? (long)i : v.Value)).ToList();
        if (!values.Any(v => v.Key == "_id")) all.Add(new("_id", "row" + _rowId++));
        ((List<SbRow>)rows).Add(new SbRow(all));
    }

    private static DateTimeOffset At(int day, int hour = 10, int minute = 0, int second = 0) => new(2026, 10, day, hour, minute, second, TimeSpan.Zero);

    private void Bits(string user, int amount, DateTimeOffset? at) => Row(Twitch, "bits", ("userId", user), ("amount", amount), ("timestamp", at));

    private void Sub(string user, DateTimeOffset at, string? gifter = null, string tier = "1000") => Row(Twitch, "subscriptionHistory", ("userId", user), ("userName", "Viewer" + user),
        ("subscribedAt", at), ("tier", tier), ("isGift", false), ("gifterUserId", gifter), ("gifterUserName", gifter is null ? null : "Gifter" + gifter));

    private void Bomb(string user, int gifts, DateTimeOffset at, int bonus = 0, string tier = "1000") => Row(Twitch, "giftBombHistory", ("userId", user), ("userName", "Gifter" + user),
        ("numberOfGifts", gifts), ("numberOfBonus", bonus), ("tier", tier), ("timestamp", at), ("totalSubsGifted", 500));

    private StreamerBotPartPlan? Plan() => new StreamerBotSupportPart(_ledger, _users, _keeper, _clock).Plan(
        StreamerBotSource.Of(new Dictionary<string, JsonObject> { [StreamerBotSource.Users] = new() { ["users"] = _viewers.DeepClone() } }, _tables));

    private static Task<StreamerBotPartDone> Write(StreamerBotPartPlan plan) =>
        plan.Write(new StreamerBotWrite { Replace = false, Ids = new Dictionary<Guid, Guid>(), Actions = [] });

    private (string User, string Platform, double Total)[] Top() => [.. _ledger.Top(SpendingPeriod.AllTime, count: 100).Spenders.Select(s => (s.User, s.Platform, s.Total))];

    private double Quantity(string platform, string user, string label) => _ledger.Tally(platform, user).Items.SingleOrDefault(i => i.Label == label)?.Quantity ?? 0;

    [Fact]
    public async Task Everything_paid_is_written_as_live_and_nothing_starts()
    {
        Bits("1", 500, At(1));
        Sub("1", At(2), tier: "3000");
        Row(YouTube, "superChat", ("userId", "UCaaaaaaaaaaaaaaaaaaaaaa"), ("amount", 5.5m), ("currencyCode", "USD"), ("redeemedAt", At(3)), ("message", "hello %user%"));
        Row(YouTube, "superSticker", ("userId", "UCaaaaaaaaaaaaaaaaaaaaaa"), ("amount", 2m), ("currencyCode", "USD"), ("redeemedAt", At(3, 11)));
        Row(YouTube, "jewelsGifted", ("userId", "UCaaaaaaaaaaaaaaaaaaaaaa"), ("amount", 100), ("redeemedAt", At(4)));
        Row(Kick, "subscriptionHistory", ("userId", "7"), ("userName", "Kim"), ("subscribedAt", At(5)));
        Row(Kick, "subscriptionHistory", ("userId", "8"), ("userName", "Other"), ("gifterUserId", "7"), ("gifterUserName", "Kim"), ("subscribedAt", At(6)));
        Row(Kick, "kicksHistory", ("userId", "7"), ("amount", 200), ("timestamp", At(7)));
        Row(Twitch, "customPowerUpRedemptions", ("userId", "2"), ("cost", 300), ("redeemedAt", At(8)));

        var plan = Plan()!;
        Assert.StartsWith("1 cheer, 1 power-up, 1 subscription, 1 Super Chat,", plan.Text);
        var done = await Write(plan);

        Assert.Empty(_events);
        Assert.Null(_ledger.CurrentSession);
        Assert.Empty(_ledger.Top(SpendingPeriod.Stream).Spenders);
        Assert.Equal([("Ann", "Twitch", 29.99), ("Kim", "Kick", 11.98), ("Yan", "YouTube", 8.5), ("Bo", "Twitch", 3.0)], Top());
        Assert.Equal(500, Quantity("Twitch", "Ann", "Cheer"));
        Assert.Equal(1, Quantity("Kick", "Kim", "Gift subs"));
        Assert.Equal(300, Quantity("Twitch", "Bo", "Power-up"));
        Assert.Contains("9 purchases added", done.Lines[0]);

        // On disk too, and without anything that says who a record without a name was.
        _ledger.Dispose();
        _ledger = Open();
        Assert.Equal(4, Top().Length);
        Assert.DoesNotContain("UCaaaa", File.ReadAllText(Path.Combine(_dir, "spending.json")));
    }

    [Fact]
    public async Task A_second_import_adds_only_what_is_new_and_undo_takes_only_its_own()
    {
        Bits("1", 500, At(1));
        Bits("1", 500, At(1));   // two equal cheers at the same time are two
        await Write(Plan()!);
        var first = File.ReadAllText(Path.Combine(_dir, "spending.json"));
        Bits("2", 100, At(2));

        var plan = Plan()!;
        Assert.Contains(plan.Notes, n => n.StartsWith("2 purchases are already in Cuebot", StringComparison.Ordinal));
        var done = await Write(plan);
        Assert.Equal([("Ann", "Twitch", 10.0), ("Bo", "Twitch", 1.0)], Top());
        await done.Undo();
        Assert.Equal(first, File.ReadAllText(Path.Combine(_dir, "spending.json")));
    }

    [Fact]
    public async Task What_Cuebot_saw_itself_is_not_counted_again_and_its_own_stream_stays()
    {
        _clock.Now = At(1);
        _ledger.Record(new FeedItem("Twitch", FeedKind.StreamOnline, "", "", At(1)));
        await _ledger.RatesTask;
        _ledger.Record(new FeedItem("Twitch", FeedKind.Tip, "Ann", "", At(1, 10, 5)) { Spend = FeedSpend.Units(SpendUnit.Bits, 500, "Cheer") });
        _ledger.Record(new FeedItem("Twitch", FeedKind.GiftSubscription, "Bo", "", At(1, 10, 6)) { Spend = FeedSpend.Units(SpendUnit.GiftSubscription, 3, "Gift subs", "1") });
        _clock.Now = Now;
        lock (_events) _events.Clear();
        Bits("1", 500, At(1, 10, 4, 59));
        Bits("1", 500, At(1, 10, 30));
        Bomb("2", 3, At(1, 10, 6, 2));
        for (var i = 0; i < 3; i++) Sub("5" + i, At(1, 10, 6, 3), gifter: "2");

        await Write(Plan()!);

        Assert.Equal([("Bo", "Twitch", 14.97), ("Ann", "Twitch", 10.0)], Top());
        Assert.Equal(["Bo", "Ann"], _ledger.Top(SpendingPeriod.Stream).Spenders.Select(s => s.User));
        Assert.Equal(5, _ledger.Top(SpendingPeriod.Stream).Spenders[1].Total);
        Assert.Empty(_events);
    }

    [Fact]
    public async Task A_gift_is_counted_once()
    {
        Bomb("1", 5, At(1, 10, 0, 2), bonus: 1);
        for (var i = 0; i < 6; i++) Sub("5" + i, At(1, 10, 0, i), gifter: "1");   // five paid, one free
        Sub("60", At(1, 15), gifter: "1");                                        // a single one, later
        Bomb("2", 4, At(2));                                                      // one of its subs was missed
        for (var i = 0; i < 3; i++) Sub("7" + i, At(2), gifter: "2");
        Bomb("3", 2, At(3, 10));                                                  // hours apart: the clocks differ
        for (var i = 0; i < 2; i++) Sub("8" + i, At(3, 16), gifter: "3");
        Sub("90", At(3, 10), gifter: "3", tier: "2000");                          // another tier is another gift
        Bomb("274598607", 2, At(4));

        await Write(Plan()!);

        Assert.Equal(6, Quantity("Twitch", "Ann", "Gift subs"));
        Assert.Equal(4, Quantity("Twitch", "Bo", "Gift subs"));
        Assert.Equal(3, Quantity("Twitch", "Gifter3", "Gift subs"));
        Assert.Equal(2, Quantity("Twitch", "Anonymous", "Gift subs"));
        Assert.DoesNotContain(Top(), t => t.User == "Anonymous" || t.User.StartsWith("Viewer", StringComparison.Ordinal));
    }

    [Fact]
    public async Task The_bits_of_a_power_up_count_once_and_the_streamers_own_cost_nothing()
    {
        Bits("1", 500, At(1));
        Row(Twitch, "customPowerUpRedemptions", ("userId", "1"), ("cost", 500), ("redeemedAt", At(1, 10, 0, 1)));
        Row(Twitch, "customPowerUpRedemptions", ("userId", "9"), ("cost", 500), ("redeemedAt", At(1)));
        Row(Twitch, "powerUpsRedemptionCollection", ("userId", "2"), ("cost", 0), ("redeemedAt", At(1)));
        var plan = Plan()!;
        Assert.Contains(plan.Notes, n => n.StartsWith("1 power-up you used yourself", StringComparison.Ordinal));
        await Write(plan);
        Assert.Equal([("Ann", "Twitch", 5.0)], Top());
    }

    [Fact]
    public async Task Other_currencies_use_the_newest_rates_or_wait_for_the_next_stream_without_any_event()
    {
        _rates.Table = null;
        Row(YouTube, "superChat", ("userId", "UCaaaaaaaaaaaaaaaaaaaaaa"), ("amount", 9m), ("currencyCode", "EUR"), ("redeemedAt", At(3)));
        Row(YouTube, "superChat", ("userId", "UCaaaaaaaaaaaaaaaaaaaaaa"), ("amount", 50000m), ("currencyCode", "VND"), ("redeemedAt", At(3)));
        var done = await Write(Plan()!);
        Assert.Contains("2 of them get their value", done.Lines[1]);
        Assert.Equal(2, _ledger.Top(SpendingPeriod.AllTime).Pending);

        _rates.Table = new ExchangeRateTable("USD", "2026-12-01", "Test", new Dictionary<string, double> { ["USD"] = 1, ["EUR"] = 0.9 });
        _ledger.StartSession();
        await _ledger.RatesTask;
        Assert.Equal([("Yan", "YouTube", 10.0)], Top());
        Assert.Equal(1, _ledger.Top(SpendingPeriod.AllTime).Pending);   // never $50,000
        Assert.Empty(_events);

        // With rates at hand they are used straight away.
        await done.Undo();
        Assert.Empty(Top());
        await Write(Plan()!);
        Assert.Equal([("Yan", "YouTube", 10.0)], Top());
    }

    [Fact]
    public async Task YouTube_viewers_away_for_a_year_count_without_a_name_and_do_not_come_back()
    {
        Viewer("youtube", "UCbbbbbbbbbbbbbbbbbbbbbb", "Gone", "2025-10-01T00:00:00Z");
        Viewer("youtube", "UCcccccccccccccccccccccc", "Back", "2026-11-01T00:00:00Z");
        foreach (var id in (string[])["UCbbbbbbbbbbbbbbbbbbbbbb", "UCcccccccccccccccccccccc"])
            Row(YouTube, "superChat", ("userId", id), ("amount", 5m), ("currencyCode", "USD"), ("redeemedAt", new DateTimeOffset(2025, 9, 1, 0, 0, 0, TimeSpan.Zero)));

        var plan = Plan()!;
        Assert.Contains(plan.Notes, n => n.Contains("not active for 12 months", StringComparison.Ordinal));
        await Write(plan);
        Assert.Equal([("Back", "YouTube", 5.0)], Top());
        Assert.Equal(10, _ledger.Top(SpendingPeriod.AllTime).Total);

        // Somebody forgotten in Cuebot stays forgotten when the folder is read again.
        ((IViewerDataStore)_ledger).Forget(v => v.UserName == "back");
        ((IViewerDataStore)_ledger).Forget(v => v.UserName == "Back");
        await Write(Plan()!);
        Assert.Empty(Top());
        Assert.Equal(10, _ledger.Top(SpendingPeriod.AllTime).Total);
    }

    [Fact]
    public async Task Bad_records_are_counted_and_the_rest_comes_over()
    {
        Bits("1", 500, At(1));
        Bits("1", 500, null);
        Bits("1", -5, At(1));
        Bits("1", 5, Now.AddYears(3));
        Bits("404", 100, At(1));
        Row(Twitch, "bits", ("userId", "1"), ("amount", "many"), ("timestamp", "yesterday"));
        Row(Twitch, "giftBombHistory", ("userId", "1"));
        Row(YouTube, "superChat", ("userId", "1"), ("amount", 5m), ("redeemedAt", At(1)));   // no currency
        var plan = Plan()!;
        Assert.Contains("6 records without a usable date or amount stay out.", plan.Notes);
        Assert.Contains(plan.Notes, n => n.StartsWith("1 purchase has no name", StringComparison.Ordinal));
        await Write(plan);
        Assert.Equal([("Ann", "Twitch", 5.0)], Top());
        Assert.Equal(6, _ledger.Top(SpendingPeriod.AllTime).Total);
    }

    [Fact]
    public void A_folder_without_support_has_no_line() => Assert.Null(Plan());

    [Fact]
    public async Task What_cannot_be_saved_leaves_nothing_behind()
    {
        Bits("1", 500, At(1));
        Directory.CreateDirectory(Path.Combine(_dir, "spending.json.tmp"));   // the file cannot be written
        await Assert.ThrowsAsync<IOException>(() => Write(Plan()!));
        Assert.Empty(Top());
        Directory.Delete(Path.Combine(_dir, "spending.json.tmp"));
    }

    [Fact]
    public async Task Twenty_thousand_records_take_seconds()
    {
        for (var i = 0; i < 8000; i++) Bits((i % 3000).ToString(), 100, At(1).AddMinutes(i));
        for (var i = 0; i < 1000; i++)
        {
            Bomb("2", 10, At(1).AddMinutes(i * 20));
            for (var n = 0; n < 11; n++) Sub($"{i}-{n}", At(1).AddMinutes(i * 20).AddSeconds(n), gifter: "2");
        }
        var clock = Stopwatch.StartNew();
        await Write(Plan()!);
        await Write(Plan()!);
        clock.Stop();
        // Of the 11 subs of a bomb one is a gift of its own.
        Assert.Equal(8000 + 1000 + 1000, JsonNode.Parse(File.ReadAllText(Path.Combine(_dir, "spending.json")))!["entries"]!.AsArray().Count);
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(10), $"It took {clock.Elapsed}.");
    }

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = StreamerBotSupportPartTests.Now;
        public override DateTimeOffset GetUtcNow() => Now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }

    private sealed class Rates : IExchangeRateSource
    {
        public ExchangeRateTable? Table { get; set; } = new("USD", "2026-11-01", "Test", new Dictionary<string, double> { ["USD"] = 1, ["EUR"] = 0.9 });
        public Task<ExchangeRateTable?> FetchAsync(string baseCurrency, CancellationToken ct) => Task.FromResult(Table);
    }
}
