using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ViewerSafetyTests : IAsyncDisposable
{
    private static readonly string[] Steps = ["record", "marker", "points", "minutes", "links", "groups", "notes", "state", "done"];
    private readonly ViewerWorld _w = new();

    private async Task<string> StartAsync()
    {
        _w.Watch.SetMany([new("twitch", "1", "viewer", 30, 8)]);
        _w.Add("Twitch:1 Kick:9", 100, 10, note: "nice", excluded: true);
        _w.Add("YouTube:" + ViewerWorld.Channel(1), 50, 5, note: "waits", excluded: true);
        await Task.CompletedTask;
        _w.Host.Get<Cuebot.Core.Users.WatchTime.WatchTimeService>().Flush();
        return _w.State();
    }

    [Fact]
    public async Task A_crash_at_every_step_of_an_import_is_repaired_at_the_next_start()
    {
        var before = await StartAsync();
        var folders = new List<(string Step, string Folder)>();
        _w.Viewers.Written = step => folders.Add((step, _w.World.Copy("crash-" + step)));
        _w.Host.Import.Transaction.Written = step => folders.Add(("all:" + step, _w.World.Copy("crash-all-" + step)));
        await _w.ImportAsync();
        var after = _w.State();
        Assert.Equal(Steps, folders.Where(f => !f.Step.StartsWith("all:", StringComparison.Ordinal)).Select(f => f.Step));
        foreach (var (step, folder) in folders)
        {
            var host = _w.World.Open(folder);
            host.Import.Recover();
            var complete = step is "all:ledger" or "all:complete";
            Assert.True((complete ? after : before) == _w.State(host), $"After a crash at \"{step}\": {_w.State(host)}");
            Assert.False(File.Exists(Path.Combine(host.Folder, ViewerImportFiles.MovingName)), step);
        }
    }

    [Fact]
    public async Task A_crash_at_every_step_of_an_undo_is_repaired_at_the_next_start()
    {
        var before = await StartAsync();
        await _w.ImportAsync();
        var after = _w.State();
        var folders = new List<(string Step, string Folder)>();
        _w.Viewers.Written = step => folders.Add((step, _w.World.Copy("crash-" + step)));
        _w.Host.Import.Transaction.Written = step => folders.Add(("all:" + step, _w.World.Copy("crash-all-" + step)));
        await _w.Host.Import.UndoAsync();
        Assert.Equal(before, _w.State());
        Assert.Equal(Steps, folders.Where(f => !f.Step.StartsWith("all:", StringComparison.Ordinal)).Select(f => f.Step));
        foreach (var (step, folder) in folders)
        {
            var host = _w.World.Open(folder);
            host.Import.Recover();
            Assert.True((step is "all:ledger" or "all:complete" ? before : after) == _w.State(host), $"After a crash at \"{step}\": {_w.State(host)}");
        }
    }

    [Fact]
    public async Task A_crash_while_a_waiting_viewer_gets_their_points_gives_them_once()
    {
        await StartAsync();
        await _w.ImportAsync();
        var before = _w.State();
        var folders = new List<(string Step, string Folder)>();
        _w.Viewers.Written = step => folders.Add((step, _w.World.Copy("crash-" + step)));
        var channel = ViewerWorld.Channel(1);
        await _w.Viewers.ContinueAsync();
        Assert.Equal(50, _w.Own("youtube", channel));
        var after = _w.State();
        Assert.Equal(Steps, folders.Select(f => f.Step));
        foreach (var (step, folder) in folders)
        {
            var host = _w.World.Open(folder);
            host.Import.Recover();
            Assert.True((step is "state" or "done" ? after : before) == _w.State(host), step);
            await host.Get<ImportedViewers>().ContinueAsync();
            Assert.Equal(50, host.Points.Get("youtube", channel, "Coins"));
        }
    }

    [Theory]
    [InlineData("record"), InlineData("marker"), InlineData("points"), InlineData("minutes"), InlineData("links"), InlineData("groups"), InlineData("notes"), InlineData("state")]
    public async Task A_failure_or_a_cancel_at_any_step_leaves_everything_as_it_was(string at)
    {
        var before = await StartAsync();
        _w.Viewers.Written = step => { if (step == at) throw new IOException("full"); };
        await Assert.ThrowsAsync<ImportFailedException>(() => _w.ImportAsync());
        Assert.Equal(before, _w.State());

        using var stop = new CancellationTokenSource();
        _w.Viewers.Written = step => { if (step == at) stop.Cancel(); };
        var plan = await _w.PlanAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _w.Host.Import.ApplyAsync(plan, cancel: stop.Token));
        _w.Viewers.Written = null;
        Assert.Equal(before, _w.State());
        Assert.DoesNotContain(_w.Host.Points.Currencies, c => c.Imported is not null);
        await _w.World.RestartAsync();
        Assert.Equal(before, _w.State());
        await _w.ImportAsync();
        Assert.Equal((100, 40), (_w.Own("twitch", "1"), _w.Minutes("twitch", "1")));
    }

    [Fact]
    public async Task Points_spent_while_the_import_writes_are_no_problem_and_nobody_earns_meanwhile()
    {
        var id = _w.Add("Twitch:1", 100);
        await _w.ImportAsync();
        var once = false;
        _w.Viewers.Written = step =>
        {
            if (step != "marker" || once) return;
            once = true;
            _w.Earn("twitch", "1", -30);
        };
        _w.Change(id, 150);
        await _w.ImportAsync();
        Assert.True(once);
        Assert.Equal(150, _w.Own("twitch", "1"));
    }

    [Fact]
    public async Task Hostile_rows_neither_stop_the_import_nor_come_in_silently()
    {
        // The same id twice, one person in a circle of links, and values that are no numbers.
        const string id = "11111111-0000-4000-8000-000000000001";
        _w.Add("Twitch:1", 10, id: id);
        _w.Source.Viewers.Add(("another", null, _w.Source.Viewers[0].Data));
        _w.Add("Twitch:2 Kick:3", 1);
        _w.Add("Kick:3 YouTube:" + ViewerWorld.Channel(4), 1);
        _w.Add("YouTube:" + ViewerWorld.Channel(4) + " Twitch:2", 1);
        void Raw(string twitch, string amounts, string minutes) => _w.Source.Viewers.Add((Guid.NewGuid().ToString(), null,
            "{\"ID\":\"" + Guid.NewGuid() + "\",\"OnlineViewingMinutes\":" + minutes + ",\"CurrencyAmounts\":" + amounts
            + ",\"PlatformData\":{\"Twitch\":{\"Platform\":2,\"ID\":\"" + twitch + "\",\"Username\":\"x\"}}}"));
        Raw("20", "{\"" + SourceFixture.Coins + "\":1.5}", "2");
        Raw("21", "{\"" + SourceFixture.Coins + "\":\"NaN\"}", "\"NaN\"");
        Raw("22", "{\"" + SourceFixture.Coins + "\":9223372036854775807}", "9223372036854775807");
        Raw("23", "{\"" + SourceFixture.Coins + "\":99999999999999999999999}", "null");
        Raw("24", "null", "[]");
        Raw("25", "[1,2]", "-5");
        Raw("../../26", "{\"" + SourceFixture.Coins + "\":3}", "0");
        Raw("0027", "{\"" + SourceFixture.Coins + "\":3}", "0");
        _w.Source.Viewers.Add((Guid.NewGuid().ToString(), null, "null"));
        _w.Source.Viewers.Add((Guid.NewGuid().ToString(), null, "{\"PlatformData\":{\"Twitch\":null,\"Kick\":5}}"));
        var plan = await _w.PlanAsync();
        var preview = plan.Viewers!;
        foreach (var sum in preview.Points.Append(preview.Minutes)) Assert.Equal(sum.Source, sum.Written + sum.Waiting + sum.LeftOut.Sum(l => l.Sum));
        Assert.True(preview.NotNumbers >= 4, preview.NotNumbers.ToString());
        await _w.ImportAsync();
        Assert.Equal(20, _w.Own("twitch", "1"));
        Assert.Equal((3, 0), (_w.Own("twitch", "2"), _w.Own("kick", "3")));
        Assert.Equal(0, _w.Own("twitch", "22"));
        Assert.Equal(2, _w.Viewers.Waiting().Count(w => w.Reason == ViewerWaitReason.NameOnly));
        await _w.World.RestartAsync();
        Assert.False((await _w.PlanAsync()).HasChanges);
    }

    [Fact]
    public async Task A_damaged_state_file_does_not_stop_Cuebot()
    {
        _w.Add("Twitch:1", 100);
        await _w.ImportAsync();
        await File.WriteAllTextAsync(Path.Combine(_w.Host.Folder, "import-viewers.json"), "{ \"" + ViewerWorld.Marker);
        await _w.World.RestartAsync();
        Assert.Equal(100, _w.Own("twitch", "1"));
        Assert.False((await _w.PlanAsync()).HasChanges);   // it asks before it writes over anything
        Assert.DoesNotContain(_w.Host.Log.Recent(), e => e.ToString().Contains(ViewerWorld.Marker, StringComparison.Ordinal));
    }

    public ValueTask DisposeAsync() => _w.DisposeAsync();
}
