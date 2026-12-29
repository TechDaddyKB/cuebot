using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;

namespace Cuebot.Tests.Engine;

public sealed class RandomNoRepeatTests : IDisposable
{
    private readonly EngineHarness _engine = new(extra: new ReadRandomLineSubAction(new Random(3)));
    private readonly EngineTempDir _dir = new();

    public void Dispose()
    {
        _engine.Dispose();
        _dir.Dispose();
    }

    private static SubActionDefinition Picker(params SubActionDefinition[] children)
    {
        var group = EngineHarness.Group(true, children);
        group.Parameters["noRepeat"] = "true";
        return group;
    }

    [Fact]
    public async Task Every_step_runs_once_before_any_repeats_and_edits_join_the_round()
    {
        var group = Picker(EngineHarness.Record("a"), EngineHarness.Record("b"), EngineHarness.Record("c"));
        var action = _engine.Add("pick", group);

        for (var i = 0; i < 3; i++) await _engine.Run(action);
        Assert.Equal(["a", "b", "c"], _engine.Calls.Order());

        // The fake random always takes the first candidate; a new round must not start with the last pick.
        await _engine.Run(action);
        Assert.Equal("a", _engine.Calls[^1]);

        // A step added mid-round is part of it.
        _engine.Profile.Profile.Actions[0].SubActions[0].Branch(GroupSubAction.Steps).Add(EngineHarness.Record("d"));
        _engine.Profile.NotifyChanged();
        action = _engine.Profile.Snapshot.FindAction(action.Id)!;
        for (var i = 0; i < 3; i++) await _engine.Run(action);
        Assert.Equal(["a", "b", "c", "d"], _engine.Calls.Skip(3).Order());
    }

    [Fact]
    public async Task Without_the_option_a_step_may_repeat()
    {
        var action = _engine.Add("pick", EngineHarness.Group(true, EngineHarness.Record("a"), EngineHarness.Record("b")));
        await _engine.Run(action);
        await _engine.Run(action);
        Assert.Equal(["a", "a"], _engine.Calls);
    }

    [Fact]
    public async Task Every_line_is_read_once_before_any_repeats_even_equal_ones()
    {
        var file = Path.Combine(_dir.Path, "lines.txt");
        File.WriteAllLines(file, ["x", "y", "x", "z"]);
        var action = _engine.Add("read",
            EngineHarness.Step("core.readRandomLine", ("path", file), ("noRepeat", "true")),
            EngineHarness.Step(RecordSubAction.Id, ("text", "%randomLine%")));

        for (var i = 0; i < 8; i++) await _engine.Run(action);

        Assert.Equal(["x", "x", "y", "z"], _engine.Calls.Take(4).Order());
        Assert.Equal(["x", "x", "y", "z"], _engine.Calls.Skip(4).Order());
    }

    [Fact]
    public async Task Parallel_picks_share_a_round_and_a_new_profile_starts_fresh()
    {
        var memory = new RoundMemory();
        var items = new[] { "a", "b", "c", "d" };
        string? Pick(RoundMemory rounds, string[] choices) =>
            rounds.Pick("key", choices, x => x, _ => 1, new SequenceRandom(0));
        var picks = await Task.WhenAll(items.Select(_ => Task.Run(() => Pick(memory, items))));
        Assert.Equal(items, picks.Order());
        Assert.Equal("a", Pick(new RoundMemory(), items));
        Assert.Equal("a", Pick(memory, ["a"]));
        Assert.Equal("a", Pick(memory, ["a"]));
    }
}
