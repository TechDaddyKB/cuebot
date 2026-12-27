using System.Diagnostics;
using System.Globalization;
using Cuebot.Core;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Quotes;
using Cuebot.Tests.Commands;
using Xunit.Abstractions;

namespace Cuebot.Tests.Extras;

public sealed class QuoteBulkTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-quote-bulk-").FullName;
    private readonly AppLog _log = new();
    private readonly EventBus _bus;
    private readonly TestClock _clock = new();
    private readonly EventRecorder _events;
    private readonly ITestOutputHelper _output;

    public QuoteBulkTests(ITestOutputHelper output)
    {
        _output = output;
        _bus = new EventBus(_log);
        _events = new EventRecorder(_bus, QuoteEvents.Added);
    }

    private QuoteStore Store() => new(new AppPaths(_dir), _log, _bus, _clock, new Random(1));

    private static Quote Numbered(int id, string text = "said", DateTimeOffset at = default) => new() { Id = id, Text = text, CreatedAt = at };

    [Fact]
    public void Numbers_gaps_and_missing_details_are_kept()
    {
        var at = new DateTimeOffset(2024, 3, 4, 20, 15, 0, TimeSpan.FromHours(2));
        using (var store = Store())
        {
            store.CurrentGame = "Tetris";
            var changes = 0;
            store.Changed += () => changes++;
            var result = store.AddNumbered([Numbered(40, "later", at), Numbered(3, "  early  ")]);

            Assert.Equal((2, 0, 0), (result.Added.Count, result.Clashes.Count, result.Unusable.Count));
            Assert.Equal(1, changes);
            Assert.Empty(_events.Events);   // nothing fires while moving
            store.Flush();
        }

        using var reloaded = Store();
        Assert.Equal([3, 40], reloaded.All().Select(q => q.Id));
        var early = reloaded.Get(3)!;
        Assert.Equal(("early", "", "", "", true), (early.Text, early.User, early.Game, early.Platform, early.DateUnknown));
        Assert.Equal(at, reloaded.Get(40)!.CreatedAt);
        Assert.False(reloaded.Get(40)!.DateUnknown);
        Assert.Equal(41, reloaded.Add("next").Id);
    }

    [Fact]
    public void A_missing_date_is_empty_everywhere_and_never_becomes_today()
    {
        using var store = Store();
        store.AddNumbered([Numbered(1)]);
        var args = QuoteStore.ToArgs(store.Get(1)!);
        Assert.Equal(("", "", ""), (args["quoteDate"], args["quoteTimestamp"], args["quoteTime"]));

        foreach (var (text, read) in new (string, Func<string, List<Quote>>)[]
                 {
                     (QuoteTransfer.ToJson(store.All()), QuoteTransfer.FromJson), (QuoteTransfer.ToCsv(store.All()), QuoteTransfer.FromCsv),
                 })
        {
            Assert.DoesNotContain("0001-01-01", text);
            using var other = new QuoteStore(null, _log, time: _clock);
            other.Import(read(text), replace: true);
            Assert.True(other.Get(1)!.DateUnknown);
            Assert.Equal(default, other.Get(1)!.CreatedAt);
        }

        store.Update(1, createdAt: _clock.Now);
        Assert.False(store.Get(1)!.DateUnknown);
    }

    [Fact]
    public void Quotes_with_a_date_are_saved_and_exported_as_before()
    {
        using (var store = Store())
        {
            store.Add("hello", "Bob", game: "Tetris");
            Assert.Equal("id,text,user,userId,platform,game,createdAt\r\n1,hello,Bob,,,Tetris,2026-01-05T12:00:00.0000000+00:00\r\n",
                QuoteTransfer.ToCsv(store.All()));
            store.Flush();
        }
        var file = Path.Combine(_dir, "quotes.json");
        var before = File.ReadAllBytes(file);
        Assert.DoesNotContain("dateUnknown", File.ReadAllText(file));
        using (var reopened = Store())
        {
            Assert.Equal(_clock.Now, reopened.Get(1)!.CreatedAt);
            reopened.Flush();
        }
        Assert.Equal(before, File.ReadAllBytes(file));
    }

    [Fact]
    public void Taken_numbers_and_unusable_quotes_are_returned_not_added()
    {
        using var store = Store();
        store.Add("already here");
        var result = store.AddNumbered([Numbered(1, "clash"), Numbered(2, "first two"), Numbered(2, "second two"),
            Numbered(0, "no number"), Numbered(-1, "negative"), Numbered(int.MaxValue, "too big"), Numbered(5, "  ")]);

        Assert.Equal([2], result.Added);
        Assert.Equal(["clash", "second two"], result.Clashes.Select(q => q.Text));
        Assert.Equal(["no number", "negative", "too big", "  "], result.Unusable.Select(q => q.Text));
        Assert.Equal("already here", store.Get(1)!.Text);
        Assert.Equal(0, QuoteStore.ParseId("2147483648"));
        Assert.Equal(3, store.Add("next").Id);
    }

    [Fact]
    public void The_next_number_follows_the_highest_one_not_an_older_deleted_quote()
    {
        using var store = Store();
        for (var i = 0; i < 9; i++) store.Add("trial");
        for (var i = 1; i <= 9; i++) store.Delete(i);
        store.AddNumbered([Numbered(4)]);
        Assert.Equal(5, store.Add("next").Id);
    }

    [Fact]
    public void After_a_move_deleting_the_highest_quote_reuses_only_the_top_number()
    {
        using (var store = Store())
        {
            store.AddNumbered([Numbered(2), Numbered(9)]);
            Assert.Equal(10, store.Add("first").Id);
            store.Delete(10);
            store.Flush();
        }
        using var reopened = Store();
        Assert.Equal(10, reopened.Add("again").Id);
        Assert.Null(reopened.Get(3));
    }

    [Fact]
    public void Running_out_of_quote_numbers_leaves_existing_quotes_alone()
    {
        using var store = Store();
        store.AddNumbered([Numbered(int.MaxValue - 1)]);
        Assert.Equal(int.MaxValue, store.Add("last available number").Id);
        Assert.Throws<InvalidOperationException>(() => store.Add("no number left"));
        Assert.Equal(int.MaxValue, store.Last()!.Id);
        Assert.Equal(2, store.Count);
    }

    [Fact]
    public void Adding_nothing_changes_nothing()
    {
        using var store = Store();
        store.Add("one");
        store.Add("two");
        store.Delete(2);
        Assert.Empty(store.AddNumbered([Numbered(1)]).Added);
        Assert.Equal(3, store.Add("next").Id);
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("th-TH")]
    public void Ten_thousand_quotes_go_in_with_one_save_in_any_language(string culture)
    {
        var before = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo(culture);
        try
        {
            var at = new DateTimeOffset(2025, 12, 31, 23, 0, 0, TimeSpan.Zero);
            using (var store = Store())
            {
                var changes = 0;
                store.Changed += () => changes++;
                var start = Stopwatch.GetTimestamp();
                var result = store.AddNumbered(Enumerable.Range(1, 10_000).Select(i => Numbered(i * 2, "quote " + i, at)));
                Assert.Equal(10_000, result.Added.Count);
                Assert.Equal(1, changes);
                Assert.Null(store.TrySave());
                _output.WriteLine($"Bulk add and save: {Stopwatch.GetElapsedTime(start).TotalMilliseconds:F1} ms");
            }
            using var reloaded = Store();
            Assert.Equal(10_000, reloaded.Count);
            var searchStart = Stopwatch.GetTimestamp();
            var matches = reloaded.Search("quote 10000");
            _output.WriteLine($"Search 10,000 quotes: {Stopwatch.GetElapsedTime(searchStart).TotalMilliseconds:F2} ms");
            Assert.Equal(20_000, Assert.Single(matches).Id);
            Assert.Equal(20_000, reloaded.RandomQuote("quote 10000")!.Id);
            Assert.Equal(at, reloaded.Get(20_000)!.CreatedAt);
            Assert.StartsWith("2025-12-31T23:00:00", (string)QuoteStore.ToArgs(reloaded.Get(2)!)["quoteTimestamp"]!);
        }
        finally { CultureInfo.CurrentCulture = before; }
    }

    [Fact]
    public async Task A_quote_added_while_many_go_in_is_not_lost_or_doubled()
    {
        using var store = Store();
        var bulk = Task.Run(() => store.AddNumbered(Enumerable.Range(1, 5_000).Select(i => Numbered(i))));
        var single = Task.Run(() => Enumerable.Range(0, 100).Select(_ => store.Add("live").Id).ToArray());
        var result = await bulk;
        var live = await single;
        var all = store.All().Select(q => q.Id).ToArray();
        Assert.Equal(all.Length, all.Distinct().Count());
        Assert.Equal(result.Added.Count + live.Length, all.Length);
        Assert.Equal(5_000, result.Added.Count + result.Clashes.Count);
    }

    [Fact]
    public void A_save_that_dies_half_way_leaves_the_earlier_file()
    {
        using (var store = Store())
        {
            store.Add("kept");
            store.Flush();
        }
        File.WriteAllText(Path.Combine(_dir, "quotes.json.tmp"), "{\"quotes\":[{\"id\":");   // what a crash leaves
        using var reloaded = Store();
        Assert.Equal("kept", Assert.Single(reloaded.All()).Text);

        Directory.CreateDirectory(Path.Combine(_dir, "blocked"));
        File.Delete(Path.Combine(_dir, "quotes.json.tmp"));
        Directory.CreateDirectory(Path.Combine(_dir, "quotes.json.tmp"));
        reloaded.AddNumbered([Numbered(7)]);
        Assert.NotNull(reloaded.TrySave());
        Directory.Delete(Path.Combine(_dir, "quotes.json.tmp"));
        Assert.Null(reloaded.TrySave());
    }

    [Fact]
    public async Task The_last_quote_step_gives_the_highest_number()
    {
        using var store = Store();
        var none = await SubActionHarness.RunAsync(new GetLastQuoteSubAction(store), []);
        Assert.Equal((false, ""), (none.Args["quoteFound"], none.Args["quote"]));

        store.AddNumbered([Numbered(9, "newest"), Numbered(2, "older")]);
        var last = await SubActionHarness.RunAsync(new GetLastQuoteSubAction(store), []);
        Assert.Equal((true, 9, "newest", 2), (last.Args["quoteFound"], last.Args["quoteId"], last.Args["quote"], last.Args["quoteCount"]));
    }

    public void Dispose()
    {
        _log.Dispose();
        Directory.Delete(_dir, recursive: true);
    }
}
