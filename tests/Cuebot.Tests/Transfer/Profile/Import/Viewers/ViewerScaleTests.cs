using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Variables;
using Xunit.Abstractions;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Very many viewers. Slow, so only with CUEBOT_IMPORT_BENCHMARK=1.</summary>
public sealed class ViewerScaleTests(ITestOutputHelper output)
{
    [Fact]
    public void A_normal_points_save_with_a_hundred_thousand_viewers()
    {
        if (Environment.GetEnvironmentVariable("CUEBOT_IMPORT_BENCHMARK") != "1") return;
        using var dir = new TempDir();
        using var values = new UserVariables(new(dir.Path), new());
        foreach (var name in new[] { "coins", "stars", "gems" })
            values.SetMany(name, [.. Enumerable.Range(1, 100_000).Select(i => ("twitch", i.ToString(CultureInfo.InvariantCulture), (string?)("viewer" + i), (object?)i))], true);
        values.FlushChecked();
        using var memory = new Peak();
        var bytes = GC.GetAllocatedBytesForCurrentThread();
        var watch = Stopwatch.StartNew();
        values.Increment("twitch", "1", "viewer1", "coins", 1, true);
        values.FlushChecked();
        var allocated = GC.GetAllocatedBytesForCurrentThread() - bytes;
        output.WriteLine($"One normal save: {watch.ElapsedMilliseconds} ms, {allocated >> 20} MB allocated, {memory.Take()}");
        Assert.True(allocated < 180L << 20);
    }

    [Fact]
    public async Task A_hundred_thousand_viewers_with_three_currencies()
    {
        if (Environment.GetEnvironmentVariable("CUEBOT_IMPORT_BENCHMARK") != "1") return;
        const int count = 100_000;
        await using var w = new ViewerWorld();
        var currencies = w.Source.Json["Currency"]!.AsObject();
        string[] ids = [SourceFixture.Coins, "c0000000-0000-4000-8000-000000000002", "c0000000-0000-4000-8000-000000000003"];
        foreach (var (id, name) in ids.Skip(1).Zip(["Gems", "Stars"]))
            currencies[id] = new JsonObject { ["ID"] = id, ["Name"] = name, ["SpecialIdentifier"] = name.ToLowerInvariant(), ["ResetInterval"] = 0, ["Ranks"] = new JsonArray() };
        var sums = new long[4];
        var waiting = new long[4];
        for (var i = 1; i <= count; i++)
        {
            var (platform, code) = (i % 10) switch { 0 => ("YouTube", 3), 1 or 2 => ("Kick", 7), _ => ("Twitch", 2) };
            var account = code == 3 ? ViewerWorld.Channel(i) : i.ToString(CultureInfo.InvariantCulture);
            long[] has = [i, i * 2L, i * 3L, i % 5000];
            for (var n = 0; n < 4; n++) (code == 3 ? waiting : sums)[n] += has[n];
            w.Source.AddViewer("", "viewer" + i, 0, new()
            {
                ["PlatformData"] = new JsonObject { [platform] = new JsonObject { ["Platform"] = code, ["ID"] = account, ["Username"] = "viewer" + i, ["DisplayName"] = "Viewer" + i } },
                ["CurrencyAmounts"] = new JsonObject { [ids[0]] = has[0], [ids[1]] = has[1], [ids[2]] = has[2] }, ["OnlineViewingMinutes"] = has[3],
                ["Notes"] = i % 20 == 0 ? "note " + i : null, ["LastActivity"] = ViewerWorld.Ago(3),
            });
        }
        var source = await w.World.ReadAsync();
        w.Source.Viewers.Clear();
        using var memory = new Peak();
        output.WriteLine($"Before: {memory.Start / 1024 / 1024} MB");
        var watch = Stopwatch.StartNew();
        void Say(string what)
        {
            output.WriteLine($"{what}: {watch.ElapsedMilliseconds} ms, {memory.Take()}");
            watch.Restart();
        }

        MoveReportBuilder.Build(source);
        Say("Report");
        var plan = await w.Host.Import.Planner.PlanAsync(source);
        Say("Preview");
        Assert.Equal((90_000L, 10_000), (plan.Viewers!.Written, plan.Viewers.YouTubeToCheck));

        using (var stop = new CancellationTokenSource())
        {
            w.Viewers.Written = step => { if (step == "points") stop.Cancel(); };
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => w.Host.Import.ApplyAsync(plan, cancel: stop.Token));
            w.Viewers.Written = null;
        }
        Say("Import cancelled after the points, everything put back");
        Assert.Empty(w.Watch.ExactMinutes());

        plan = await w.Host.Import.Planner.PlanAsync(source);
        watch.Restart();
        var task = w.Host.Import.ApplyAsync(plan);
        var returned = watch.ElapsedMilliseconds;
        await task;
        (plan, task) = (null!, null!);
        Say($"Import (back at the caller after {returned} ms)");
        foreach (var file in Directory.GetFiles(w.Host.Folder).Select(f => new FileInfo(f)).Where(f => f.Length > 100_000).OrderByDescending(f => f.Length))
            output.WriteLine($"  {file.Name}: {file.Length / 1024.0 / 1024.0:F1} MB");
        Assert.Equal(sums[..3], Sums(w));
        Assert.Equal(sums[3], w.Watch.ExactMinutes().Values.Sum(e => e.Minutes));
        Assert.Equal(10_000, w.Viewers.WaitingCount);

        watch.Restart();
        await w.World.RestartAsync();
        Say("Restart");
        Assert.Equal(sums[..3], Sums(w));
        Assert.False(await Changes());
        Say("The same backup again");
        Assert.NotNull(w.Host.Import.PreviewUndo());
        Say("Preview of the undo");
        await w.Host.Import.UndoAsync();
        Say("Undo");
        Assert.Empty(w.Watch.ExactMinutes().Values.Where(e => e.Minutes != 0).ToArray());
        Assert.Equal(0, w.Viewers.WaitingCount);

        async Task<bool> Changes() => (await w.Host.Import.Planner.PlanAsync(source)).HasChanges;
    }

    [Fact]
    public async Task A_hundred_thousand_strike_counts_use_one_viewer_transaction()
    {
        if (Environment.GetEnvironmentVariable("CUEBOT_IMPORT_BENCHMARK") != "1") return;
        const int count = 100_000;
        await using var w = new ViewerWorld();
        for (var i = 1; i <= count; i++)
            w.Source.AddViewer(i.ToString(CultureInfo.InvariantCulture), "same", fields: new() { ["ModerationStrikes"] = 1 + i % 3, ["OnlineViewingMinutes"] = 0 });
        var source = await w.World.ReadAsync();
        w.Source.Viewers.Clear();
        using var memory = new Peak();
        var watch = Stopwatch.StartNew();
        var plan = await w.Host.Import.Planner.PlanAsync(source);
        Assert.Equal(count, plan.Viewers!.StrikesWritten);
        Assert.True(plan.Items.Count < 100);
        await w.Host.Import.ApplyAsync(plan);
        output.WriteLine($"Preview and import: {watch.ElapsedMilliseconds} ms, {memory.Take()}");
        Assert.False((await w.Host.Import.Planner.PlanAsync(source)).HasChanges);
        await w.World.RestartAsync();
        var mod = w.Host.Get<AutoModService>();
        Assert.Equal(count, mod.AllStrikes().Count);
        Assert.Equal(2, mod.GetStrikes("Twitch", "100000"));
        Assert.False((await w.Host.Import.Planner.PlanAsync(source)).HasChanges);
        await w.Host.Import.UndoAsync();
        Assert.Empty(mod.AllStrikes());
        output.WriteLine($"Including two repeat previews, restart and undo: {watch.ElapsedMilliseconds} ms, {memory.Take()}");
    }

    private static long[] Sums(ViewerWorld w)
    {
        var values = w.Host.Get<UserVariables>();
        return [.. new[] { "coins", "gems", "stars" }.Select(code => values.ExactValues(w.Host.Points.Currencies.Single(c => c.Imported?.Code == code).VariableName).Values
            .Sum(v => Convert.ToInt64(v.Value, CultureInfo.InvariantCulture)))];
    }

    /// <summary>The most memory in use beyond the start, looked at every few milliseconds.</summary>
    private sealed class Peak : IDisposable
    {
        private readonly long _start = GC.GetTotalMemory(forceFullCollection: true);
        public long Start => _start;
        private readonly long _process = Resident();
        private readonly Timer _timer;
        private long _heap, _resident;

        public Peak() => _timer = new(_ => Look(), null, 0, 25);

        private static long Resident()
        {
            using var me = Process.GetCurrentProcess();
            return me.WorkingSet64;
        }

        private void Look()
        {
            _heap = Math.Max(_heap, GC.GetTotalMemory(false) - _start);
            _resident = Math.Max(_resident, Resident() - _process);
        }

        public string Take()
        {
            Look();
            var text = $"at most {_heap / 1024 / 1024} MB more managed memory with garbage, {_resident / 1024 / 1024} MB more in the process, {(GC.GetTotalMemory(true) - _start) / 1024 / 1024} MB kept";
            (_heap, _resident) = (0, 0);
            return text;
        }

        public void Dispose() => _timer.Dispose();
    }
}
