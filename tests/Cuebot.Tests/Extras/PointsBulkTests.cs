using Cuebot.Core.Chat;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Extras;

public sealed class PointsBulkTests : IDisposable
{
    private readonly AppLog _log = new();
    private readonly EventBus _bus;
    private readonly TestClock _clock = new();
    private readonly UserVariables _vars;
    private readonly UserRegistry _users;
    private readonly PointsService _points;
    private int _perValue, _bulk, _points_changes;

    public PointsBulkTests()
    {
        _bus = new EventBus(_log);
        _vars = new UserVariables(null, _log, _clock);
        _users = new UserRegistry(null, _bus, _log, _clock);
        _points = new PointsService(_vars, null, _bus, _log, _users, [], _clock);
        Chat("alice", "1", "isSubscriber");
        Chat("bob", "2", "isVip");
        Chat("Nightbot", "3");
        _vars.Set("twitch", "9", "gone", "points", 40L, persist: true);
        _vars.Changed += _ => _perValue++;
        _vars.BulkChanged += () => _bulk++;
        _points.Changed += _ => _points_changes++;
    }

    public void Dispose()
    {
        _points.Dispose();
        _users.Dispose();
        _vars.Dispose();
        _log.Dispose();
    }

    private void Chat(string user, string id, string? role = null)
    {
        var args = new Dictionary<string, object?> { ["platform"] = "Twitch", ["user"] = user, ["userId"] = id, ["message"] = "hi" };
        if (role is not null) args[role] = true;
        _bus.Publish(new BotEvent(ChatHub.MessageEvent, args));
    }

    private long[] Balances() => [.. new[] { "1", "2", "3", "9" }.Select(id => _points.Get("twitch", id))];

    [Fact]
    public void Everyone_here_gets_points_in_one_operation_without_bots()
    {
        Assert.Equal(2, _points.ChangeMany(PointsBulkChange.Add, 10, presentOnly: true));
        Assert.Equal([10L, 10, 0, 40], Balances());
        Assert.Equal((0, 1, 1), (_perValue, _bulk, _points_changes));
    }

    [Fact]
    public void Roles_everyone_seen_remove_set_and_the_maximum()
    {
        _points.UpdateSettings(s => { s.MaxBalance = 100; s.IgnoredUsers = ["bob"]; });
        Assert.Equal(1, _points.ChangeMany(PointsBulkChange.Add, 500, true, ChatRoles.Subscriber));
        Assert.Equal([100L, 0, 0, 40], Balances());

        Assert.Equal(2, _points.ChangeMany(PointsBulkChange.Remove, 60, presentOnly: false));
        Assert.Equal([40L, 0, 0, 0], Balances());

        Assert.Equal(2, _points.ChangeMany(PointsBulkChange.Set, 7, presentOnly: false));
        Assert.Equal([7L, 0, 0, 7], Balances());
    }

    [Fact]
    public void An_unknown_group_or_a_negative_amount_changes_nothing()
    {
        Assert.Throws<InvalidOperationException>(() => _points.ChangeMany(PointsBulkChange.Add, 5, false, group: "nobody"));
        Assert.Throws<InvalidOperationException>(() => _points.ChangeMany(PointsBulkChange.Add, -5, false));
        Assert.Equal([0L, 0, 0, 40], Balances());
    }

    [Fact]
    public void Present_is_only_who_chatted_recently()
    {
        Assert.True(_points.IsPresent("Twitch", "1"));
        Assert.False(_points.IsPresent("Twitch", "9"));
    }
}
