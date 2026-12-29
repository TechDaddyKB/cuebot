using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile.Import;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Timers, timer groups and counters.</summary>
public sealed class ImportTimerTests : IAsyncLifetime
{
    private readonly ImportWorld _w = new();

    public Task InitializeAsync() => Task.CompletedTask;
    public Task DisposeAsync() => _w.DisposeAsync().AsTask();

    private ImportHost H => _w.Host;
    private void Timer(string name, string? group = null, JsonObject? fields = null)
    {
        var all = new JsonObject { ["Name"] = name, ["GroupName"] = group };
        foreach (var (key, value) in fields ?? []) all[key] = value?.DeepClone();
        _w.Source.AddCommand("TimerCommandModel", 3, all, [Say("x")]);
    }

    private string[] Members(TimerGroupDefinition group) => [.. group.Members.Select(m => H.Profile.Snapshot.FindAction(m.ActionId!.Value)!.Name)];

    [Fact]
    public async Task Timers_take_turns_in_the_groups_they_had()
    {
        _w.Source.Json["CommandGroups"] = new JsonObject
        {
            ["own"] = new JsonObject { ["Name"] = "own", ["TimerInterval"] = 5 }, ["none"] = new JsonObject { ["Name"] = "none", ["TimerInterval"] = 0 },
        };
        (_w.Source.Json["TimerCommandsInterval"], _w.Source.Json["TimerCommandsMinimumMessages"], _w.Source.Json["RandomizeTimers"], _w.Source.Json["RunTimersOnlyWhenLive"]) = (15, 3, true, false);
        Timer("A");
        Timer("B", "none");
        Timer("C", "OWN");
        Timer("D", "own", new() { ["IsEnabled"] = false, ["Platform"] = 3 });
        Timer("E", "gone");
        Timer("F", fields: new() { ["Platform"] = 4 });

        var plan = (await _w.ImportAsync()).Plan;

        var groups = H.Profile.Snapshot.TimerGroups;
        Assert.Equal(["Timers", "own"], groups.Select(g => g.Name).Order(StringComparer.Ordinal));
        var (shared, own) = (groups.Single(g => g.Name == "Timers"), groups.Single(g => g.Name == "own"));
        Assert.Equal((900, 3, true, false, false), (shared.IntervalSeconds, shared.MinChatLines, shared.Shuffle, shared.OnlyWhileLive, shared.Enabled));
        Assert.Equal(["A", "B", "F"], Members(shared));
        Assert.Equal([true, true, false], shared.Members.Select(m => m.Enabled));
        Assert.Equal((300, 0, false), (own.IntervalSeconds, own.MinChatLines, own.Enabled));
        Assert.Equal(["C", "D"], Members(own));
        Assert.Equal([true, false], own.Members.Select(m => m.Enabled));
        Assert.Equal(["YouTube"], own.Members[1].Platforms);
        Assert.NotEmpty(plan.Items.Single(i => i.Name == "E").KeptOff);
        Assert.NotEmpty(plan.Items.Single(i => i.Name == "F").KeptOff);
    }

    [Fact]
    public async Task Switched_on_groups_stay_on_and_switched_off_members_stay_off_with_a_newer_backup()
    {
        Timer("A");
        Timer("B");
        await _w.ImportAsync();
        H.Edit(p => (p.TimerGroups![0].Enabled, p.TimerGroups[0].Members[1].Enabled) = (true, false));
        _w.Source.Json["TimerCommandsInterval"] = 42;
        await _w.ImportAsync();
        var group = H.Profile.Snapshot.TimerGroups.Single();
        Assert.Equal((2520, true, true, false), (group.IntervalSeconds, group.Enabled, group.Members[0].Enabled, group.Members[1].Enabled));
    }

    [Fact]
    public async Task Counters_come_over_and_those_without_a_usable_number_or_name_are_listed()
    {
        JsonObject Counter(string name, JsonNode? amount, bool reset = false) => new() { ["Name"] = name, ["Amount"] = amount, ["ResetOnLoad"] = reset };
        _w.Source.Json["Counters"] = new JsonObject
        {
            ["wins"] = Counter("wins", -3), ["my deaths"] = Counter("my deaths", 4.0), ["half"] = Counter("half", 2.5), ["huge"] = Counter("huge", 1e20),
            ["today"] = Counter("today", 9, reset: true), ["mydeaths"] = Counter("mydeaths", 1),
        };
        var plan = (await _w.ImportAsync()).Plan;
        Assert.Equal((-3L, 4L, 0L), (H.Globals.GetValue("wins"), H.Globals.GetValue("mydeaths"), H.Globals.GetValue("today")));
        Assert.Equal(2.5m, H.Globals.GetValue("half"));
        Assert.False(H.Globals.Contains("huge"));
        ProfileImportItem Item(string name) => plan.Items.Single(i => i.Name == name);
        Assert.Equal(ProfileImportStatus.Skipped, Item("huge").Status);
        Assert.Contains("too large", Item("huge").Why);
        Assert.True(H.Globals.GetCounterOptions("today").ResetOnStart);
        Assert.True(H.Globals.GetCounterOptions("half").Decimals);
        Assert.True(H.Globals.GetCounterOptions("wins").IsDefault);
        Assert.Equal(ProfileImportStatus.Skipped, Item("mydeaths").Status);
    }
}
