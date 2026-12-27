using Cuebot.Core.Actions;
using Cuebot.Core.Logging;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Tests.Variables;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>How long a marked action may wait for its codes, how fresh the answers are, and what the log says.</summary>
public sealed class SourceTextWaitTests : IDisposable
{
    private readonly SourceTextBench _bench = new();
    public void Dispose() => _bench.Dispose();

    /// <summary>A step in the middle of the action that pays, adds a quote and takes a minute while the stream ends.</summary>
    private void ChangeEverything()
    {
        _bench.Points.Set("Twitch", "11", "ada", 5, "Coins");
        _bench.Quotes.Add("second");
        ((FixedClock)_bench.Globals.Text.Clock).Now += TimeSpan.FromMinutes(1);
        _bench.Twitch.Data[SourceTextQuery.Stream] = new() { ["isLive"] = false, ["viewerCount"] = 0 };
    }

    private int Warnings => _bench.Log.Recent().Count(e => e.Level == LogLevel.Warning && e.Source == "Variables");

    private Task<bool> Run(CancellationToken ct, params SubActionDefinition[] steps) =>
        _bench.Engine.RunAsync(new ActionDefinition { Name = "Imported", SourceText = true, SubActions = [.. steps] }, _bench.Args, ct: ct);

    [Fact]
    public async Task What_a_step_changed_shows_in_the_next_step()
    {
        _bench.Do = ChangeEverything;
        _bench.Points.Set("Twitch", "11", "ada", 1, "Coins");
        _bench.Quotes.Add("first", game: "Go");
        var text = "$top1coins $usercoinsposition $quotelatest";
        Assert.True(await Run(default, SourceTextBench.Set("a", text), SourceTextBench.Step("test.do"), SourceTextBench.Set("b", text)));
        Assert.Equal("#1) ada - 1 1 Quote #1: \"first\" [Go] [03/04/2026]", _bench.Final["a"]);
        Assert.StartsWith("#1) ada - 5 1 Quote #2: \"second\"", (string)_bench.Final["b"]!);
    }

    [Fact]
    public async Task A_loop_looks_again_before_each_round()
    {
        _bench.Do = ChangeEverything;
        _bench.Twitch.Data[SourceTextQuery.Stream] = new() { ["isLive"] = true, ["viewerCount"] = 3 };
        var loop = SourceTextBench.Step("core.while", ("left", "$streamislive"), ("operator", "equals"), ("right", "True"), ("maxIterations", "5"));
        loop.Branches["Body"] = [SourceTextBench.Set("rounds", "%loopIteration%"), SourceTextBench.Step("test.do")];
        Assert.True(await Run(default, loop));
        Assert.Equal("0", _bench.Final["rounds"]);
        Assert.Equal(2, _bench.Twitch.Calls.Count);
    }

    [Fact]
    public async Task An_answer_that_gets_old_does_not_take_a_newer_one_along()
    {
        _bench.Do = () => ((FixedClock)_bench.Globals.Text.Clock).Now += TimeSpan.FromSeconds(20);
        _bench.Twitch.Data[SourceTextQuery.Channel] = new() { ["channelTitle"] = "Chess" };
        _bench.Twitch.Data[SourceTextQuery.Followers] = new() { ["followerCount"] = 7 };
        Assert.True(await Run(default, SourceTextBench.Set("a", "$streamtitle"), SourceTextBench.Step("test.do"),
            SourceTextBench.Set("b", "$streamfollowercount"), SourceTextBench.Step("test.do"), SourceTextBench.Set("c", "$streamfollowercount $streamtitle")));
        Assert.Equal("7 Chess", _bench.Final["c"]);
    }

    [Fact]
    public async Task A_platform_that_hangs_is_asked_once_and_logged_once()
    {
        _bench.Limit = TimeSpan.FromMilliseconds(40);
        _bench.Twitch.Before = (_, _) => Task.Delay(Timeout.Infinite, CancellationToken.None);
        var text = "$streamtitle/$streamislive/$streamfollowercount/$userfollowage/$usercolor";
        Assert.Equal("$streamtitle/$streamislive/$streamfollowercount/$userfollowage/#000000", await _bench.Text(text));
        Assert.Single(_bench.Twitch.Calls);
        Assert.Equal(1, Warnings);
        await _bench.Text(text);
        Assert.Equal(1, Warnings);
    }

    [Fact]
    public async Task A_failed_or_empty_answer_is_logged_once_without_the_viewer()
    {
        _bench.Twitch.Before = (query, _) => query == SourceTextQuery.Follow ? throw new InvalidOperationException("no scope for ada 11") : Task.CompletedTask;
        for (var i = 0; i < 3; i++) Assert.Equal("$userfollowage $streamtitle", await _bench.Text("$userfollowage $streamtitle"));
        var lines = _bench.Log.Recent().Where(e => e.Source == "Variables").Select(e => e.Message).ToArray();
        Assert.Equal(2, lines.Length);
        Assert.DoesNotContain(lines, l => l.Contains("ada", StringComparison.OrdinalIgnoreCase) || l.Contains("11", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Stopping_the_action_stops_the_wait_and_nothing_is_reported()
    {
        using var stop = new CancellationTokenSource();
        var asked = new TaskCompletionSource();
        _bench.Twitch.Before = (_, _) => { asked.SetResult(); return Task.Delay(Timeout.Infinite, CancellationToken.None); };
        var run = Run(stop.Token, SourceTextBench.Set("a", "$streamtitle"));
        await asked.Task;
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(async () => { if (!await run) throw new OperationCanceledException(); });
    }

    [Fact]
    public async Task An_action_reads_at_most_sixteen_things()
    {
        for (var i = 0; i < 30; i++) _bench.Args["input" + i] = "viewer" + i;
        _bench.Args["inputCount"] = 30;
        await _bench.Text(string.Join(' ', Enumerable.Range(1, 30).Select(i => $"$arg{i}username")));
        Assert.Equal(16, _bench.Twitch.Calls.Count);
    }
}
