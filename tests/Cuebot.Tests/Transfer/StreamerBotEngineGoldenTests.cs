using Cuebot.Core.Actions;
using Cuebot.Core.Events;
using Cuebot.Core.Transfer.StreamerBot;
using Cuebot.Tests.Engine;
using Cuebot.Tests.Golden;

namespace Cuebot.Tests.Transfer;

/// <summary>
/// Pins how imported actions run today (TestData/StreamerBotGolden/running.input.json), so engine options added later
/// stay off for them: order, Break, failures, disabled steps and actions, random picks. Each step that ran wrote a log line.
/// </summary>
public sealed class StreamerBotEngineGoldenTests
{
    private static EngineHarness Load(IRandomSource? random = null)
    {
        var h = new EngineHarness(random);
        var bundle = new StreamerBotImporter().Convert(GoldenFile.ReadInput("StreamerBotGolden", "running.input.json")).Bundle;
        foreach (var action in bundle.Actions) h.Profile.Profile.Actions.Add(action);
        h.Profile.NotifyChanged();
        return h;
    }

    private static string[] Steps(EngineHarness h) =>
        [.. h.Log.Recent().Where(e => h.Profile.Snapshot.FindAction(e.Source) is not null).Select(e => e.Message)];

    private static async Task<(bool Success, string[] Steps)> Run(string name, IRandomSource? random = null)
    {
        using var h = Load(random);
        var success = await h.Run(h.Profile.Snapshot.FindAction(name)!);
        return (success, Steps(h));
    }

    [Theory]
    [InlineData("Order", true, "1|2|3|4 yes|5")]
    [InlineData("Exit", true, "before")]
    [InlineData("Parent of exit", true, "p1|before|p2")] // Break ends only the action it is in
    [InlineData("Fails", false, "f1")]
    [InlineData("Parent of failure", false, "p1|f1")] // a failure also ends the caller, all the way up
    [InlineData("Grandparent of failure", false, "g1|p1|f1")]
    [InlineData("Disabled", true, "runs anyway")]
    [InlineData("Calls disabled", true, "runs anyway|back")] // Run action does not check whether the action is on
    [InlineData("Switch and while", true, "round 1|round 2|round 3|three|nobody is not set|n is set")]
    public async Task Imported_actions_run_in_this_order(string action, bool success, string steps)
    {
        var (ok, ran) = await Run(action);
        Assert.Equal(steps.Split('|'), ran);
        Assert.Equal(success, ok);
    }

    [Theory]
    [InlineData("Random", 0.0, "one")]
    [InlineData("Random", 0.24, "one")]
    [InlineData("Random", 0.26, "two")]
    [InlineData("Random", 0.99, "two")]
    [InlineData("Random group", 0.0, "a|after")]
    [InlineData("Random group", 0.6, "b|after")]
    public async Task Random_picks_one_enabled_step_by_weight(string action, double roll, string steps)
    {
        var (ok, ran) = await Run(action, new SequenceRandom(roll));
        Assert.True(ok);
        Assert.Equal(steps.Split('|'), ran);
    }

    [Fact]
    public async Task A_caller_that_does_not_wait_goes_on_when_the_called_action_fails()
    {
        using var h = Load();
        Assert.True(await h.Run(h.Profile.Snapshot.FindAction("Does not wait")!));
        await EngineHarness.Until(() => h.Completed.Count == 2 && Steps(h).Contains("f1")
                                        && h.Log.Recent().Any(e => e.Message.Contains("(started by 'Does not wait') failed")), "the called action to fail");
        Assert.Equal(["f1", "p1", "p2"], Steps(h).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task Events_start_only_enabled_actions_and_triggers()
    {
        using var h = Load();
        IReadOnlyList<Task<bool>> Dispatch(string name) =>
            h.Engine.Dispatch(new BotEvent("custom.codeEvent", new Dictionary<string, object?> { ["eventName"] = name }));

        Assert.Empty(Dispatch("disabled"));
        Assert.Empty(Dispatch("trigger off"));
        Assert.True(await Assert.Single(Dispatch("order")));
        Assert.Equal("Order", Assert.Single(h.Completed).ActionName);
    }
}
