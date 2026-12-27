using System.Diagnostics;
using System.Globalization;
using Cuebot.Core;
using Cuebot.Core.Chat;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Tests.ChatExtras;
using Xunit.Abstractions;

namespace Cuebot.Tests.Transfer.Profile;

public sealed class ViewerBenchmarkAttribute : FactAttribute
{
    public ViewerBenchmarkAttribute()
    {
        if (Environment.GetEnvironmentVariable("CUEBOT_VIEWER_BENCHMARK") != "1")
            Skip = "Set CUEBOT_VIEWER_BENCHMARK=1 and run the selected test alone with detailed console output.";
    }
}

public sealed class ViewerStorageTests(ITestOutputHelper output)
{
    [Fact]
    public void RoundTripPreservesViewersAndBalances() => Run(2_000, measureMemory: false);

    [ViewerBenchmark]
    public void MeasureViewerStores()
    {
        Run(500, measureMemory: true); // Warm up serializers and the points paths.
        foreach (var count in new[] { 1_000, 10_000, 100_000 })
        {
            var samples = Enumerable.Range(0, 5).Select(_ => Run(count, measureMemory: true)).ToArray();
            foreach (var key in samples[0].Keys)
            {
                var values = samples.Select(s => s[key]).Order().ToArray();
                output.WriteLine(FormattableString.Invariant($"{count} {key} median {values[2]:F4} worst {values[^1]:F4}"));
            }
        }
    }

    private static Dictionary<string, double> Run(int count, bool measureMemory)
    {
        using var dir = new TempDir();
        var paths = new AppPaths(dir.Path);
        var log = new AppLog();
        var clock = new ManualClock();
        Seed(paths, log, clock, count);

        var bus = new EventBus(log);
        var before = measureMemory ? GC.GetTotalMemory(true) : 0;
        var timer = Stopwatch.StartNew();
        using var users = new UserRegistry(paths, bus, log, clock);
        using var vars = new UserVariables(paths, log, clock);
        using var points = new PointsService(vars, null, bus, log, users, time: clock);
        var results = new Dictionary<string, double> { ["load ms"] = timer.Elapsed.TotalMilliseconds };
        if (measureMemory) results["retained managed MiB"] = (GC.GetTotalMemory(true) - before) / 1048576d;

        Assert.Equal(count, users.Count);
        var last = count.ToString(CultureInfo.InvariantCulture);
        Assert.Equal("viewer" + last, users.Get("twitch", last)?.UserName);
        Assert.Equal(count, points.Get("twitch", last));
        Assert.Equal(last, vars.GetText("twitch", last, "minutes"));
        Assert.Equal("blue", vars.Get("twitch", last, "team"));
        Assert.Equal(true, vars.Get("twitch", last, "joined"));
        Assert.Equal("3", vars.GetText("twitch", last, "wins"));
        // Every viewer, not only the ends: a store that drops or mixes up rows in the middle must fail.
        var wrong = Enumerable.Range(1, count).Select(i => i.ToString(CultureInfo.InvariantCulture)).Where(id =>
            points.Get("twitch", id).ToString(CultureInfo.InvariantCulture) != id
            || vars.GetText("twitch", id, "minutes") != id
            || vars.GetAll("twitch", id).Count != 5
            || users.Get("twitch", id) is not { MessageCount: 1 } record || record.UserName != "viewer" + id);
        if (!measureMemory) Assert.Equal("", string.Join(", ", wrong.Take(5)));

        timer.Restart();
        var balance = points.Add("twitch", "1", "viewer1", count);
        results["add ms"] = timer.Elapsed.TotalMilliseconds;
        Assert.Equal(count + 1, balance);

        // Flush immediately, before the quiet-period timer. The variables lock spans the whole save.
        timer.Restart();
        vars.Flush();
        results["variables flush ms"] = timer.Elapsed.TotalMilliseconds;
        users.Handle(Message("1"));
        timer.Restart();
        users.Flush();
        results["registry flush ms"] = timer.Elapsed.TotalMilliseconds;

        timer.Restart();
        var leaders = points.Leaderboard();
        results["top ten ms"] = timer.Elapsed.TotalMilliseconds;
        Assert.Equal(10, leaders.Count);
        Assert.Equal("1", leaders[0].UserId);
        Assert.Equal(last, leaders[1].UserId);
        using var saved = new UserVariables(paths, log, clock);
        Assert.Equal(balance.ToString(CultureInfo.InvariantCulture), saved.GetText("twitch", "1", "points"));
        using var savedUsers = new UserRegistry(paths, bus, log, clock);
        Assert.Equal(count, savedUsers.Count);
        Assert.Equal(2, savedUsers.Get("twitch", "1")?.MessageCount);
        return results;
    }

    private static void Seed(AppPaths paths, AppLog log, ManualClock clock, int count)
    {
        var bus = new EventBus(log);
        using var users = new UserRegistry(paths, bus, log, clock);
        using var vars = new UserVariables(paths, log, clock);
        using var points = new PointsService(vars, null, bus, log, users, time: clock);
        for (int i = 1; i <= count; i++)
        {
            var id = i.ToString(CultureInfo.InvariantCulture);
            users.Handle(Message(id));
            points.Set("twitch", id, "viewer" + id, i);
            vars.Set("twitch", id, null, "minutes", i, true);
            vars.Set("twitch", id, null, "team", "blue", true);
            vars.Set("twitch", id, null, "joined", true, true);
            vars.Set("twitch", id, null, "wins", 3, true);
        }
        vars.Flush();
        users.Flush();
    }

    private static BotEvent Message(string id) => new(ChatHub.MessageEvent, new Dictionary<string, object?>
    {
        ["platform"] = "twitch", ["userId"] = id, ["userName"] = "viewer" + id,
    });
}
