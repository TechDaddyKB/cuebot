using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.ViewerQueues;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>What the old codes printed about the viewer queue.</summary>
public sealed class SourceTextQueueTests : IDisposable
{
    private readonly SourceTextBench _bench = new();
    public void Dispose() => _bench.Dispose();

    [Fact]
    public async Task Total_names_and_places()
    {
        const string text = "$gamequeuetotal|$gamequeueusers2|$usergamequeueposition";
        Assert.Equal("0|No users found|not in the queue", await _bench.Text(text));
        _bench.Queue.SetOpen(true);
        foreach (var (id, name) in new[] { ("5", "bo"), ("11", "ada"), ("6", "$username") })
            await _bench.Queue.JoinAsync(QueuedViewer.Of("twitch", id, name));
        _bench.Args["queuePosition"] = 2;
        Assert.Equal("3|@bo @ada|2|2", await _bench.Text(text + "|$queueposition"));
        Assert.Equal("@bo @ada @$username", await _bench.Text("$gamequeueusers99"));   // a name is never a code
        _bench.Saw("Twitch", "bo", "5");
        (_bench.Args["rawInput"], _bench.Args["input0"]) = ("bo", "bo");
        Assert.Equal("1", await _bench.Text("$arg1usergamequeueposition"));
    }

    [Theory]
    [InlineData("gamequeuetotal", TextCodeStatus.Answered)]
    [InlineData("gamequeueusers5", TextCodeStatus.Answered)]
    [InlineData("gamequeueusers99999999999", TextCodeStatus.NotYet)]
    [InlineData("usergamequeueposition", TextCodeStatus.Answered)]
    [InlineData("targetusergamequeueposition", TextCodeStatus.Answered)]
    [InlineData("randomfollowerusergamequeueposition", TextCodeStatus.NotYet)]
    public void The_report_says_which_ones_work(string code, TextCodeStatus status) =>
        Assert.Equal(new TextCode(code, status), TextCodes.Read(code, new TextCodeNames()));
}
