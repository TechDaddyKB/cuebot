using Cuebot.Core.Commands;

namespace Cuebot.Tests.Commands;

public class CommandCooldownTests
{
    [Theory]
    [InlineData(CommandCooldown.Command, true, false)]
    [InlineData(CommandCooldown.Person, false, false)]
    [InlineData(CommandCooldown.Group, true, true)]
    [InlineData(CommandCooldown.PersonInGroup, false, true)]
    public void Scope_controls_sharing_and_an_old_refund_cannot_clear_a_new_use(CommandCooldown scope,
        bool otherViewer, bool otherCommand)
    {
        var clock = new TestClock();
        var tracker = new CooldownTracker(clock);
        var id = Guid.NewGuid();
        var rule = new CommandRequirement { Cooldown = scope, Seconds = 10, Name = "games" };
        var first = CommandTimer.For(id, 0, rule, "a");
        var refund = tracker.Locked(() => tracker.StartChecked([first]));
        clock.Advance(1);
        Assert.Equal(9, tracker.Remaining(first).TotalSeconds);
        Assert.Equal(otherViewer, tracker.Remaining(CommandTimer.For(id, 0, rule, "b")) > TimeSpan.Zero);
        Assert.Equal(otherCommand, tracker.Remaining(CommandTimer.For(Guid.NewGuid(), 1, rule, "a")) > TimeSpan.Zero);
        Assert.Equal(otherCommand, tracker.Remaining(CommandTimer.For(id, 1, rule, "a")) > TimeSpan.Zero);
        clock.Advance(9);
        Assert.Equal(TimeSpan.Zero, tracker.Remaining(first));
        var latest = tracker.Locked(() => tracker.StartChecked([first, first with { Duration = TimeSpan.FromSeconds(2) }]));
        refund();
        Assert.Equal(10, tracker.Remaining(first).TotalSeconds);
        latest();
        Assert.Equal(TimeSpan.Zero, tracker.Remaining(first));
    }
}
