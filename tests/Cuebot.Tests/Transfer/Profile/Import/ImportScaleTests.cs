using System.Diagnostics;
using Xunit.Abstractions;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ImportScaleTests(ITestOutputHelper output)
{
    [Fact]
    public async Task A_large_import_shares_one_list_of_actions()
    {
        if (Environment.GetEnvironmentVariable("CUEBOT_IMPORT_BENCHMARK") != "1") return;
        await using var w = new ImportWorld();
        for (var i = 0; i < 2000; i++) w.AddChat($"C{i}", $"w{i}", [ImportWorld.Say("Hello $username $wins $date")]);
        for (var i = 0; i < 100; i++) w.Source.AddCommand("TimerCommandModel", 3, new() { ["Name"] = $"T{i}" }, [ImportWorld.Say("Welcome")]);
        var source = await w.ReadAsync();
        var service = w.Host.Import;
        var watch = Stopwatch.StartNew();
        var plan = await service.Planner.PlanAsync(source);
        output.WriteLine($"Plan {watch.ElapsedMilliseconds} ms");
        watch.Restart();
        var task = service.ApplyAsync(plan);
        output.WriteLine($"Time before returning to the caller {watch.ElapsedMilliseconds} ms");
        var result = await task;
        output.WriteLine($"Apply {watch.ElapsedMilliseconds} ms");
        Assert.Equal(2100, w.Host.Profile.Snapshot.Actions.Count);
        Assert.Equal(2000, w.Host.Commands.Snapshot.Count);
        Assert.Same(result.SwitchedOff.First().ImportedActions, result.SwitchedOff.Last().ImportedActions);
        watch.Restart();
        Assert.False((await service.Planner.PlanAsync(source)).HasChanges);
        output.WriteLine($"Repeat plan {watch.ElapsedMilliseconds} ms");
        watch.Restart();
        Assert.NotNull(service.PreviewUndo());
        output.WriteLine($"Preview undo {watch.ElapsedMilliseconds} ms");
    }
}
