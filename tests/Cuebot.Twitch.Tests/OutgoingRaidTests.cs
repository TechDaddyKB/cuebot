using Cuebot.Core.Chat;
using Cuebot.Core.Credits;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Points;
using Cuebot.Core.Subathon;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Twitch.Tests.Support;

namespace Cuebot.Twitch.Tests;

/// <summary>
/// A raid the streamer sends out ("twitch.raidSend", user = the raided channel) shows in the activity feed, but is not
/// a raider to reward: no points bonus, no credits entry, no subathon time. The incoming raid still counts.
/// </summary>
public sealed class OutgoingRaidTests : IDisposable
{
    private readonly AppLog _log = new();
    private readonly EventBus _bus;
    private readonly FakeTimeProvider _time = new();
    private readonly ChatHub _hub;
    private readonly PointsService _points;
    private readonly CreditsCollector _credits;
    private readonly SubathonService _subathon;

    public OutgoingRaidTests()
    {
        _bus = new EventBus(_log);
        var adapter = new TwitchChatAdapter();
        _hub = new ChatHub(_bus, _log, [adapter], []);
        _points = new PointsService(new UserVariables(null, _log, _time), null, _bus, _log,
            new UserRegistry(null, _bus, _log, _time), [adapter], _time);
        _points.UpdateSettings(s => s.RaidBonus = 500);
        _credits = new CreditsCollector(null, _bus, _log, _time);
        _subathon = new SubathonService(null, _hub, _bus, _log, _time);
        var timer = _subathon.AddTimer();
        _subathon.UpdateTimer(timer.Id, t =>
        {
            t.InitialSeconds = 600;
            t.Values.RaidEach = 60;
            t.Values.RaidPerViewer = 2;
        });
        _subathon.Start("");
    }

    public void Dispose()
    {
        _subathon.Dispose();
        _credits.Dispose();
        _points.Dispose();
        _hub.Dispose();
    }

    private void Raid(string type, string user, string userId, int viewers) =>
        _bus.Publish(new BotEvent(type, new Dictionary<string, object?>
        {
            ["user"] = user, ["userName"] = user.ToLowerInvariant(), ["userId"] = userId, ["viewers"] = viewers,
        }));

    private string[] Raiders() => _credits.Snapshot().Section(CreditsSections.Raids)?.Entries.Select(e => e.User).ToArray() ?? [];

    [Fact]
    public void A_raid_the_streamer_sends_gives_no_points_credits_or_subathon_time()
    {
        var before = _subathon.Timer("")!.RemainingSeconds;

        Raid(TwitchEventTypes.RaidSend, "Friend", "42", 12);

        var item = Assert.Single(_hub.RecentFeed());
        Assert.Equal((FeedKind.Raid, "Raided Friend with 12 viewers", true), (item.Kind, item.Title, item.IsOutgoing));
        Assert.Equal(0, _points.Get("twitch", "42"));
        Assert.Empty(Raiders());
        Assert.Equal(before, _subathon.Timer("")!.RemainingSeconds);
    }

    [Fact]
    public void An_incoming_raid_still_counts_everywhere()
    {
        var before = _subathon.Timer("")!.RemainingSeconds;

        Raid(TwitchEventTypes.Raid, "Visitor", "77", 25);

        Assert.False(Assert.Single(_hub.RecentFeed()).IsOutgoing);
        Assert.Equal(500, _points.Get("twitch", "77"));
        Assert.Equal(["Visitor"], Raiders());
        Assert.Equal(before + 60 + 25 * 2, _subathon.Timer("")!.RemainingSeconds);
    }
}
