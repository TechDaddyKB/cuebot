using Cuebot.Core.Quotes;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Tests.Transfer.Profile.Import.Community;

public sealed class QuoteImportTests : IAsyncLifetime
{
    private readonly ImportWorld _w = new();
    private ImportHost Host => _w.Host;
    private QuoteStore Quotes => Host.Get<QuoteStore>();
    private List<(object Id, object? Quote, string? Game, string? Date)> Source => _w.Source.Quotes;

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => _w.DisposeAsync().AsTask();

    private static long Count(ProfileImportPlan plan, ProfileImportStatus status) =>
        plan.Items.Where(i => i.Group == MoveGroup.Quotes && i.Count > 0 && i.Kind == "Quotes" && i.Status == status).Sum(i => i.Count);

    private string File() => ImportJson.Write(Quotes.State()) + Quotes.TrySave() + System.IO.File.ReadAllText(Path.Combine(Host.Folder, "quotes.json"));

    [Fact]
    public async Task A_quote_is_plain_text_even_after_an_undo_and_a_restart()
    {
        const string text = "<b>$username</b> %userName% ~var~ $math(1+1)$";
        Source.Add((7, text + new string('x', 4000), "$game", null));
        await _w.ImportAsync();
        await _w.RestartAsync();
        var saved = Quotes.Get(7)!;
        Assert.Equal(text + new string('x', 4000), saved.Text);
        Assert.Equal("$game", saved.Game);
        Assert.Empty(saved.UserId);
        await Host.Import.UndoAsync();
        Assert.Null(Quotes.Get(7));
    }

    [Fact]
    public async Task Numbers_gaps_games_and_missing_dates_are_kept_after_a_restart_too()
    {
        Source.Add((3, " \"Never again\" - Ada ", "Chess", "2024-05-06 07:08:09 +02:00"));
        Source.Add((9, "No date", null, null));
        var events = new List<string>();
        using var _ = Host.Bus.Subscribe(e => events.Add(e.Type));
        await _w.ImportAsync();
        Assert.Empty(events);
        await _w.RestartAsync();

        Assert.Equal([3, 9], Quotes.All().Select(q => q.Id));
        var (first, second) = (Quotes.Get(3)!, Quotes.Get(9)!);
        Assert.Equal(("\"Never again\" - Ada", "Chess", "", new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.FromHours(2))), (first.Text, first.Game, first.User, first.CreatedAt));
        Assert.Equal((true, ""), (second.DateUnknown, second.Game));
        Assert.False((await _w.ImportAsync()).Plan.HasChanges);
        Assert.Equal(10, Quotes.Add("New").Id);
    }

    [Fact]
    public async Task A_number_in_use_stays_and_is_counted()
    {
        Quotes.Add("Mine");
        Quotes.Add("Same", game: "Chess", createdAt: new DateTimeOffset(2024, 5, 6, 7, 8, 9, TimeSpan.Zero));
        Source.AddRange([(1, "Theirs", null, null), (2, "Same", "Chess", "2024-05-06 07:08:09 +00:00"), (4, "Free", null, null)]);
        var plan = (await _w.ImportAsync()).Plan;
        Assert.Equal(["Mine", "Same", "Free"], Quotes.All().Select(q => q.Text));
        Assert.Equal((1, 1, 1), (Count(plan, ProfileImportStatus.Clash), Count(plan, ProfileImportStatus.New), Count(plan, ProfileImportStatus.Unchanged)));
        Assert.False((await _w.ImportAsync()).Plan.HasChanges);
    }

    [Fact]
    public async Task Every_quote_is_counted_once_in_the_report_and_in_the_import()
    {
        Source.AddRange([(0, "Zero", null, null), (-4, "Minus", null, null), (int.MaxValue, "Big", null, null), (99999999999, "Huge", null, null), (5, "  ", null, null),
            (6, "Good", null, null), (7, "Bad date", null, "yesterday"), (8, "Which day", null, "01/02/2024 10:00:00 +01:00"), (10, null, null, null)]);
        var plan = Host.Import.Planner.Plan(await _w.ReadAsync());
        long Sum(Func<MoveOutcome, bool> of) => plan.Items.Where(i => i.Kind == "Quotes" && of(i.Outcome)).Sum(i => i.Count);
        Assert.Equal((3, 5, 1), (Count(plan, ProfileImportStatus.New), Sum(o => o == MoveOutcome.StaysOff), Sum(o => o == MoveOutcome.NotRead)));
        foreach (var outcome in Enum.GetValues<MoveOutcome>()) Assert.Equal(plan.Report.Count(MoveGroup.Quotes, outcome), Sum(o => o == outcome));
        Assert.Equal(9, plan.Report.Count(MoveGroup.Quotes));
        await Host.Import.ApplyAsync(plan);
        Assert.Equal([6, 7, 8], Quotes.All().Select(q => q.Id));
    }

    [Fact]
    public async Task An_unclear_date_waits_for_the_answer()
    {
        Source.Add((1, "Which day", null, "01/02/2024 10:00:00 +01:00"));
        var first = await _w.ImportAsync();
        Assert.True(Quotes.Get(1)!.DateUnknown);
        Assert.Contains(first.Plan.Tasks, t => t.Kind == MoveTaskKind.Question);
        var second = await _w.ImportAsync(new() { QuoteDates = SourceDateOrder.DayFirst });
        Assert.Equal((1, 1), (Count(second.Plan, ProfileImportStatus.Changed), Quotes.Count));
        Assert.Equal(new DateTimeOffset(2024, 2, 1, 10, 0, 0, TimeSpan.FromHours(1)), Quotes.Get(1)!.CreatedAt);
        Assert.DoesNotContain(second.Plan.Tasks, t => t.Kind == MoveTaskKind.Question);
    }

    [Fact]
    public async Task Edited_and_deleted_quotes_stay_as_the_streamer_left_them()
    {
        Source.AddRange([(1, "A", null, null), (2, "B", null, null), (3, "C", null, null)]);
        await _w.ImportAsync();
        Quotes.Update(1, text: "A!");
        Quotes.Delete(2);
        Quotes.Update(3, user: "secret-viewer");
        Source[0] = (1, "A newer", null, null);
        Source[2] = (3, "C newer", null, null);
        var plan = (await _w.ImportAsync()).Plan;
        Assert.Equal(["A!", "C"], Quotes.All().Select(q => q.Text));
        Assert.Equal((2, 1), (Count(plan, ProfileImportStatus.YouChanged), Count(plan, ProfileImportStatus.YouDeleted)));

        var taken = await _w.ImportAsync(new() { TakeBackupVersion = plan.Profile.Quotes.Select(q => q.Id).ToHashSet() });
        Assert.Equal(["A newer", "B", "C newer"], Quotes.All().Select(q => q.Text));
        Assert.Equal("secret-viewer", Quotes.Get(3)!.User);
        Assert.Equal(2, Count(taken.Plan, ProfileImportStatus.Changed));
        Assert.DoesNotContain("secret-viewer", System.IO.File.ReadAllText(Path.Combine(Host.Folder, ImportJournal.UndoName)), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Undo_and_a_crash_give_the_exact_quotes_and_the_next_number_back()
    {
        for (var i = 0; i < 4; i++) Quotes.Add("Mine");
        Quotes.Delete(4);
        Quotes.Delete(3);   // the next one is 5
        var before = File();
        Source.AddRange([(20, "A", null, null), (30, "B", null, null)]);
        string? cut = null;
        Host.Import.Transaction.Written = step => cut = step == QuoteImportStore.Id ? _w.Copy("cut") : cut;
        await _w.ImportAsync();
        var crashed = _w.Open(cut!);
        crashed.Import.Recover();
        Assert.Equal(before, ImportJson.Write(crashed.Get<QuoteStore>().State()) + System.IO.File.ReadAllText(Path.Combine(crashed.Folder, "quotes.json")));

        Host.Import.Transaction.Written = null;
        var undo = (await Host.Import.UndoAsync())!;
        Assert.Equal(before, File());
        Assert.Equal(2 + 2, undo.Removed);   // and the counter and currency every test has
        Assert.Equal(5, Quotes.Add("Next").Id);
    }

    [Fact]
    public void Quotes_without_an_import_are_saved_as_before()
    {
        Quotes.Add("Mine");
        Assert.DoesNotContain("BeforeImport", File(), StringComparison.OrdinalIgnoreCase);
    }
}
