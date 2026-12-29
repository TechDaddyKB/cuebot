using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Reports;
using Xunit.Abstractions;

namespace Cuebot.Tests.Transfer.Profile.Reports;

/// <summary>The report over whole made-up profiles: everything is accounted for, nothing private leaks, nothing changes.</summary>
public sealed class MoveReportProfileTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("normal")]
    [InlineData("old")]
    [InlineData("empty")]
    [InlineData("wal")]
    [InlineData("journal")]
    [InlineData("incomplete")]
    [InlineData("damaged")]
    public async Task Every_row_is_in_exactly_one_outcome(string variant)
    {
        using var f = new SourceFixture();
        var source = ProfileMaker.Write(f.Folder, new ProfileOptions(Version: variant == "old" ? 7 : 8, ViewerCount: variant == "empty" ? 0 : 8,
            Companions: variant == "wal", HotJournal: variant == "journal", MissingQuotes: variant == "incomplete",
            HistoryCount: 2, Unknowns: variant == "damaged", DamagedRow: variant == "damaged"));
        // Something in Cuebot's own folder that must stay as it is.
        Directory.CreateDirectory(f.Paths.Shared);
        foreach (var file in new[] { "actions.json", "settings.json", "points.json", "users.json" })
            File.WriteAllText(f.Paths.File(file), "{\"mine\":1}");
        var backup = File.ReadAllBytes(source.BackupPath);
        var before = Snapshot(f.Folder, f.Paths.Shared);
        MoveReport report;
        using (var profile = await f.Reader().ReadAsync(source.BackupPath))
        {
            report = MoveReportBuilder.Build(profile);
            foreach (var section in profile.Report.Sections.Where(s => s.Section != SourceSection.Settings))
                Assert.Equal((section.Section, section.Found), (section.Section, report.Items.Where(i => i.Section == section.Section).Sum(i => i.Count)));
        }
        Assert.Equal(0, report.NotAccountedFor);
        Assert.Equal(source.Counts["Commands"], report.Commands());
        Assert.Equal(report.Commands(), Enum.GetValues<MoveOutcome>().Sum(o => report.Commands(o)));
        Assert.Equal(source.Counts["DamagedCommands"], report.Items.Where(i => i.Section == SourceSection.Commands && i.Outcome == MoveOutcome.NotRead).Sum(i => i.Count));
        Assert.Equal(source.Counts["Users"], report.Count(MoveGroup.Viewers));
        Assert.Equal(variant == "incomplete", report.Warnings.Any(w => w.StartsWith("Quotes: this part is missing", StringComparison.Ordinal)));
        Assert.Equal(variant == "damaged", report.UnknownCount > 0);
        Assert.Equal(variant == "damaged", report.Unknown.Count > 0);
        Assert.Equal(report.Tasks.Count, report.Tasks.Select(t => (t.Kind, t.Text)).Distinct().Count());
        Assert.All(report.Items, i => Assert.True(i.Outcome is MoveOutcome.Ready || i.Reasons.Count > 0, $"{i.Name} has no reason for {i.Outcome}"));

        string text = MoveReportText.Text(report), html = MoveReportText.Html(report), anonymous = MoveReportText.Anonymous(report);
        foreach (var (place, secret) in source.Secrets)
            Assert.False(text.Contains(secret, StringComparison.OrdinalIgnoreCase) || html.Contains(secret, StringComparison.OrdinalIgnoreCase) || anonymous.Contains(secret, StringComparison.OrdinalIgnoreCase), place);
        foreach (var marker in source.PrivateMarkers) Assert.DoesNotContain(marker, text + html + anonymous, StringComparison.OrdinalIgnoreCase);
        AssertAnonymous(report, anonymous);
        Assert.Equal(before, Snapshot(f.Folder, f.Paths.Shared));
        Assert.Equal(backup, File.ReadAllBytes(source.BackupPath));
        f.AssertNothingLeft();
        if (variant is "normal" or "damaged") output.WriteLine(text + anonymous);
    }

    [Fact]
    public async Task The_anonymous_summary_has_no_word_of_the_profile()
    {
        using var f = new SourceFixture();
        const string mark = "Zebrafish";
        f.Json["Name"] = mark + " channel";
        f.Json["Currency"]!.AsObject().First().Value!["Name"] = mark + " coins";
        f.Json["Counters"] = new JsonObject { [mark] = new JsonObject { ["Name"] = mark, ["Amount"] = 7654321 } };
        f.Json[mark + "Future"] = mark;
        f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = mark, ["Triggers"] = new JsonArray(mark), [mark + "Field"] = 1 },
            [SourceFixture.Step("ChatActionModel", 1, new() { ["ChatText"] = $"${mark} says hi" }), SourceFixture.Step(mark + "ActionModel", 5123, new() { ["Text"] = mark })]);
        f.Quotes.Add((1, mark, mark, null));
        f.AddViewer("42", mark);
        using var p = await f.ReadAsync();
        var report = MoveReportBuilder.Build(p);
        var anonymous = MoveReportText.Anonymous(report);
        Assert.Contains(mark, MoveReportText.Text(report), StringComparison.Ordinal);
        Assert.DoesNotContain(mark, anonymous, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("7,654,321", anonymous, StringComparison.Ordinal);
        Assert.DoesNotContain("7654321", anonymous, StringComparison.Ordinal);
        Assert.Contains("Not recognised:", anonymous, StringComparison.Ordinal);
        AssertAnonymous(report, anonymous);
    }

    [Fact]
    public async Task Text_of_the_profile_is_escaped_in_the_web_page()
    {
        using var f = new SourceFixture();
        const string bad = "<script>alert('x')</script><img src=x onerror=\"y\">";
        f.Json["Name"] = bad;
        f.Json["Counters"] = new JsonObject { ["a"] = new JsonObject { ["Name"] = bad + "\u202e\n</li>", ["Amount"] = 1 } };
        f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = bad, ["Triggers"] = new JsonArray(bad) }, [SourceFixture.Step("SoundActionModel", 4, new() { ["FilePath"] = "a.mp3" })]);
        using var p = await f.ReadAsync();
        var html = MoveReportText.Html(MoveReportBuilder.Build(p));
        Assert.Contains("&lt;script&gt;", html, StringComparison.Ordinal);
        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain('\u202e', html);
        Assert.Contains(MoveTexts.Headline, html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_words_do_not_depend_on_the_language_of_the_computer()
    {
        using var f = new SourceFixture();
        ProfileMaker.Write(f.Folder, new ProfileOptions(HistoryCount: 2));
        using var p = await f.Reader().ReadAsync(f.Folder);
        var before = CultureInfo.CurrentCulture;
        try
        {
            string? first = null;
            foreach (var name in new[] { "en-US", "de-DE", "tr-TR", "ar-SA" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(name);
                var report = MoveReportBuilder.Build(p);
                var all = MoveReportText.Text(report) + MoveReportText.Html(report) + MoveReportText.Anonymous(report);
                Assert.Equal(first ??= all, all);
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = before;
        }
    }

    [Fact]
    public async Task Making_the_report_can_be_cancelled()
    {
        using var f = new SourceFixture();
        f.AddCommand("ChatCommandModel", 1);
        using var p = await f.ReadAsync();
        Assert.Throws<OperationCanceledException>(() => MoveReportBuilder.Build(p, cancel: new CancellationToken(canceled: true)));
    }

    [ViewerBenchmark]
    public async Task A_report_over_many_viewers_stays_quick_and_small()
    {
        using var f = new SourceFixture();
        ProfileMaker.Write(f.Folder, new(ViewerCount: 100_000));
        using var p = await f.Reader().ReadAsync(f.Folder);
        var baseline = GC.GetTotalMemory(true);
        long peak = 0;
        var watch = Stopwatch.StartNew();
        var report = MoveReportBuilder.Build(p, new Sink(done =>
        {
            if (done % 10_000 != 0) return;
            watch.Stop();
            peak = Math.Max(peak, GC.GetTotalMemory(true) - baseline);
            watch.Start();
        }));
        watch.Stop();
        output.WriteLine(FormattableString.Invariant($"100,000 viewers: {watch.Elapsed.TotalSeconds:F2} seconds, live heap growth {peak / 1048576.0:F1} MiB, {report.Items.Count} items"));
        Assert.Equal(0, report.NotAccountedFor);
        Assert.Equal(100_000, report.Count(MoveGroup.Viewers));
        Assert.True(peak < 50 * 1024 * 1024);
    }

    /// <summary>Every line is one of ours with a count; a line from anywhere else fails.</summary>
    private static void AssertAnonymous(MoveReport report, string summary)
    {
        var groups = Enum.GetValues<MoveGroup>().Select(MoveTexts.Title).Concat(Enum.GetValues<MoveOutcome>().Select(MoveTexts.Title)).Concat(Enum.GetNames<TextCodeStatus>())
            .Concat(["Not recognised", "Not accounted for", "Not moved", "Details that do not come over"]).ToHashSet(StringComparer.Ordinal);
        var catalog = Cuebot.Core.Transfer.Profile.Destinations.ProfileDestinationCatalog.Default;
        var keys = catalog.ByArea.Values.SelectMany(e => e).Select(e => $"{e.Area} {e.Key}").ToHashSet(StringComparer.Ordinal);
        var fixedLines = new[] { "Cuebot: anonymous summary of a report about another bot", $"Cuebot version: {report.CuebotVersion}", "Only counts. No names, texts, IDs or file paths.", "Kinds found:", "Text codes (items that use one):", "" };
        foreach (var line in summary.Split('\n').Select(l => l.Trim()).Except(fixedLines))
        {
            var cut = line.LastIndexOf(": ", StringComparison.Ordinal);
            Assert.True(cut > 0, line);
            Assert.True(groups.Contains(line[..cut]) || keys.Contains(line[..cut]) || line[..cut].EndsWith(" (not known)", StringComparison.Ordinal), line);
            Assert.True(long.TryParse(line[(cut + 2)..], NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out _), line);
        }
    }

    private static string[] Snapshot(params string[] folders) => [.. folders.SelectMany(folder => Directory.GetFiles(folder, "*", SearchOption.AllDirectories)).Order(StringComparer.Ordinal)
        .Select(path => path + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))))];

    private sealed class Sink(Action<long> callback) : IProgress<long>
    {
        public void Report(long value) => callback(value);
    }
}
