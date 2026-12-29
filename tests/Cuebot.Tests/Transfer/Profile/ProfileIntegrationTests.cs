using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Cuebot.Core.Transfer.Profile;
using Xunit.Abstractions;

namespace Cuebot.Tests.Transfer.Profile;

public sealed class ProfileIntegrationTests(ITestOutputHelper output)
{
    [Theory]
    [InlineData("normal")]
    [InlineData("old")]
    [InlineData("empty")]
    [InlineData("wal")]
    [InlineData("journal")]
    [InlineData("incomplete")]
    [InlineData("damaged")]
    public async Task Folder_and_backup_agree_with_the_source(string variant)
    {
        using var f = new SourceFixture();
        var options = new ProfileOptions(Version: variant == "old" ? 7 : 8, ViewerCount: variant == "empty" ? 0 : 8,
            Companions: variant == "wal", HotJournal: variant == "journal", MissingQuotes: variant == "incomplete",
            HistoryCount: 2, Unknowns: variant == "damaged", DamagedRow: variant == "damaged");
        var source = ProfileMaker.Write(f.Folder, options);
        var before = Snapshot(f.Folder);
        SourceId[]? ids = null;
        foreach (var path in new[] { f.Folder, source.BackupPath })
        {
            using (var profile = await f.Reader().ReadAsync(path))
            {
                CheckCounts(source, profile);
                Assert.Equal(options.MissingQuotes ? SourceSectionState.Missing : SourceSectionState.Read, profile.Report[SourceSection.Quotes].State);
                var current = profile.Commands.Select(c => c.Id).ToArray();
                Assert.Equal(ids ??= current, current);
                Assert.Equal(options.Unknowns ? 1 : 0, profile.Commands.SelectMany(c => c.AllSteps()).Count(a => !a.IsKnown));
                Assert.All(profile.Commands, c => Assert.True(c.IsKnown));
                Assert.All(profile.Commands.SelectMany(c => c.Requirements), r => Assert.True(r.IsKnown));
                if (options.Unknowns) Assert.Contains(profile.Report.Unknown, u => u.Section == SourceSection.Commands);
                CheckPrivacy(f, profile, source.Secrets, source.PrivateMarkers);
            }
            f.AssertNothingLeft();
            Assert.Equal(before, Snapshot(f.Folder));
        }
    }

    private static string[] Snapshot(string folder) => Directory.GetFiles(folder).Order().Select(path =>
        Path.GetFileName(path) + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)))).ToArray();

    private static void CheckCounts(ProfileMaker source, SourceProfile p)
    {
        var counts = source.Counts;
        void Count(SourceSection section, string name, int actual, int skipped = 0)
        {
            var report = p.Report[section];
            Assert.Equal(counts[name], report.Found);
            Assert.Equal(skipped, report.Skipped);
            Assert.Equal(report.Read, actual);
        }
        Count(SourceSection.Commands, "Commands", p.Commands.Count, counts["DamagedCommands"]);
        Count(SourceSection.Viewers, "Users", p.Viewers.Count());
        Count(SourceSection.PendingViewers, "ImportedUsers", p.PendingViewers.Count());
        Count(SourceSection.Quotes, "Quotes", p.Quotes.Count);
        Count(SourceSection.CommandGroups, "CommandGroups", p.CommandGroups.Count);
        Count(SourceSection.Currencies, "Currency", p.Currencies.Count);
        Count(SourceSection.StreamPasses, "StreamPass", p.StreamPasses.Count);
        Count(SourceSection.Inventories, "Inventory", p.Inventories.Count);
        Count(SourceSection.OverlayPages, "OverlayEndpointsV3", p.OverlayPages.Count);
        Count(SourceSection.Widgets, "OverlayWidgetsV3", p.Widgets.Count);
        Count(SourceSection.Counters, "Counters", p.Counters.Count);
        Assert.Equal(counts["Statistics"], p.Report[SourceSection.Statistics].Found);
        Assert.Equal(counts["Actions"], p.Commands.Sum(c => c.AllSteps().Count()));
        Assert.Equal(counts["Requirements"], p.Commands.Sum(c => c.Requirements.Count));
        Assert.Equal(counts["Ranks"], p.Currencies.Sum(c => c.Ranks.Count));
        Assert.Equal(counts["InventoryItems"], p.Inventories.Sum(i => i.Items.Count));
        Assert.Equal(Enumerable.Range(1, 57).Except([15, 16]).Select(n => (long)n),
            p.Commands.SelectMany(c => c.AllSteps()).Where(a => a.IsKnown).Select(a => a.Type!.Number).Distinct().Order());
        foreach (var command in p.Commands.GroupBy(c => c.Kind)) Assert.Equal(counts[command.Key], command.Count());
        var sums = p.Report.Sums.Where(s => s.Section == SourceSection.Currencies).ToArray();
        Assert.Equal(source.CurrencySums.Count, sums.Length);
        foreach (var (key, amount) in source.CurrencySums)
        {
            var sum = sums.Single(s => s.Id == Guid.Parse(key));
            Assert.True(sum.IsKnown);
            Assert.Equal(amount, sum.Viewers);
            Assert.Equal(source.PendingSums[key], sum.Pending);
            Assert.Equal(checked(amount + source.PendingSums[key]), sum.Total);
            Assert.Equal(amount, p.Viewers.Sum(v => v.Currencies[sum.Id]));
            Assert.Equal(sum.Pending, p.PendingViewers.Sum(v => v.Currencies[sum.Id]));
        }
    }

    internal static void CheckPrivacy(SourceFixture f, SourceProfile profile, Dictionary<string, string> secrets, List<string> names)
    {
        var visible = Contents(profile.Report) + string.Join('\n', f.Log.Recent());
        Assert.DoesNotContain(names, name => visible.Contains(name, StringComparison.OrdinalIgnoreCase));
        var all = Contents(profile) + visible + string.Concat(Directory.GetFiles(f.WorkRoot, "*.bin", SearchOption.AllDirectories)
            .Select(file => Encoding.UTF8.GetString(File.ReadAllBytes(file))));
        var leaked = secrets.Where(s => all.Contains(s.Value, StringComparison.OrdinalIgnoreCase)).Select(s => s.Key);
        Assert.True(!leaked.Any(), "Unclean fields: " + string.Join(", ", leaked));
    }

    private static string Contents(object root)
    {
        var seen = new HashSet<object>(ReferenceEqualityComparer.Instance);
        var result = new StringBuilder();
        void Visit(object? value)
        {
            if (value is null || !seen.Add(value)) return;
            result.AppendLine(value.ToString());
            if (value is string) return;
            if (value is IEnumerable items)
                foreach (var item in items) Visit(item);
            var type = value.GetType();
            if (type.Namespace != typeof(SourceProfile).Namespace && !(type.IsGenericType && type.GetGenericTypeDefinition() == typeof(KeyValuePair<,>))) return;
            foreach (var property in type.GetProperties(BindingFlags.Instance | BindingFlags.Public))
                if (property.GetIndexParameters().Length == 0) Visit(property.GetValue(value));
        }
        Visit(root);
        return result.ToString();
    }

    [ViewerBenchmark]
    public async Task Full_viewer_rows_stream_with_exact_totals()
    {
        using var f = new SourceFixture();
        var source = ProfileMaker.Write(f.Folder, new(ViewerCount: 100_000));
        var baseline = GC.GetTotalMemory(true);
        long peak = 0;
        var watch = Stopwatch.StartNew();
        var progress = new ProgressSink(p =>
        {
            if (p.Stage != SourceReadStage.Viewers || p.Done % 10_000 != 0) return;
            watch.Stop();
            peak = Math.Max(peak, GC.GetTotalMemory(true) - baseline);
            watch.Start();
        });
        using var profile = await f.Reader().ReadAsync(f.Folder, progress);
        watch.Stop();
        output.WriteLine(FormattableString.Invariant($"100,000 viewers in {watch.Elapsed.TotalSeconds:F2} seconds, peak sampled live heap growth {peak / 1048576.0:F1} MiB"));
        CheckCounts(source, profile);
        Assert.True(peak < 50 * 1024 * 1024);
    }

    internal sealed class ProgressSink(Action<SourceReadProgress> callback) : IProgress<SourceReadProgress>
    {
        public void Report(SourceReadProgress value) => callback(value);
    }
}
