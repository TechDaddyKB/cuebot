using Cuebot.Core.Users;
using Cuebot.Core.Users.YouTube;
using static Cuebot.Tests.Users.YouTube.KeeperHarness;

namespace Cuebot.Tests.Users.YouTube;

public sealed class YouTubeUpgradeTests : IDisposable
{
    private readonly KeeperHarness _h = new();
    private string Dates => _h.PathOf("youtube-viewers.json");
    public void Dispose() => _h.Dispose();

    [Theory]
    [InlineData(null)]
    [InlineData("{")]
    [InlineData("""{"version":1,"viewers":{"UC0000000000000000000001":null}}""")]
    public async Task Upgrade_handles_missing_or_damaged_dates_and_respects_offsets(string? data)
    {
        if (data is not null) File.WriteAllText(Dates, data);
        File.WriteAllText(_h.PathOf("users.json"), $$$"""
            {"version":1,"settings":{},"users":[
              {"platform":"youtube","userId":"{{{Id(1)}}}","lastSeen":"2026-01-31T06:00:00-06:00"},
              {"platform":"youtube","userId":"{{{Id(2)}}}","lastSeen":"2026-01-29T22:00:00+10:00"},
              {"platform":"youtube","userId":"{{{Id(3)}}}","lastSeen":"2025-01-25T12:00:00Z"},
              {"platform":"youtube","userId":"{{{Id(4)}}}","firstSeen":"2026-02-28T12:00:00Z"},
              {"platform":"youtube","userId":"{{{Id(5)}}}"}]}
            """);
        _h.Restart();
        for (var i = 1; i <= 5; i++) _h.Give(Id(i));
        await _h.Run();
        Assert.Equal([Id(2), Id(1)], _h.YouTube.Calls.SelectMany(c => c));
        Assert.All(Enumerable.Range(1, 5), i => Assert.Equal(100, _h.PointsOf(Id(i))));
        await _h.Days(3);
        Assert.Equal(0, _h.PointsOf(Id(3)));
        Assert.All(new[] { 1, 2, 4, 5 }, i => Assert.Equal(100, _h.PointsOf(Id(i))));
    }

    [Fact]
    public async Task A_newer_dates_file_is_left_intact_and_cannot_trigger_an_erase()
    {
        const string future = """{"version":2,"months":1,"future":true,"keepInactive":false}""";
        File.WriteAllText(Dates, future);
        _h.Restart();
        _h.See(Id(1));
        _h.Give(Id(1));
        _h.Clock.Now = Start.AddDays(40);
        await _h.Run();
        Assert.NotNull(_h.Keeper.Status.Problem);
        _h.Restart();
        Assert.Equal(future, File.ReadAllText(Dates));
        Assert.Equal(100, _h.PointsOf(Id(1)));
    }

    [Fact]
    public async Task Future_dates_do_not_overflow_or_keep_someone_forever()
    {
        File.WriteAllText(Dates, $$$"""
            {"version":1,"viewers":{"{{{Id(1)}}}":{"active":"9999-12-31T00:00:00Z","checked":"9999-12-31T00:00:00Z"} } }
            """);
        _h.Restart();
        _h.Give(Id(1));
        _h.Clock.Now = Start;
        await _h.Run();
        await _h.Days(366);
        Assert.Equal(0, _h.PointsOf(Id(1)));
    }

    [Fact]
    public async Task Turning_checks_off_also_stops_the_older_identity_lookup()
    {
        using var identity = new Moderation.LinkHarness();
        await identity.LinkAsync(new("YouTube", Id(1), "Viewer"), new("Twitch", "7", "Other"));
        _h.Keeper.UpdateSettings(false, 12);
        using var links = new IdentityLinks(identity.Log, () => identity.Settings, users: identity.Users,
            lookups: [identity.Lookup], time: identity.Time, youTube: _h.Keeper);
        identity.Time.Advance(TimeSpan.FromDays(26));
        await links.RefreshYouTubeAsync(identity.Time.GetUtcNow());
        Assert.Equal(0, identity.Lookup.Calls);
        Assert.NotNull(links.PersonOf("YouTube", Id(1)));
    }

    [Fact]
    public async Task A_profile_without_YouTube_does_not_create_a_dates_file_or_ask_for_a_connection()
    {
        _h.See("1", platform: "twitch");
        _h.Give("2", platform: "kick");
        var keeper = new YouTubeViewerKeeper(null, () => throw new InvalidOperationException(), _h.Log, _h.Clock);
        await keeper.RunAsync(_h.Viewers);
        await _h.Run();
        _h.Restart();
        Assert.False(File.Exists(Dates));
    }

    [Fact]
    public async Task Short_daily_starts_cannot_extend_the_first_three_days()
    {
        _h.Give(Id(1));
        await _h.Run();
        _h.YouTube.IsSignedIn = false;
        _h.Clock.Now = Start.AddDays(45);
        for (var i = 0; i <= 3; i++)
        {
            _h.Restart();
            await _h.Run();
            Assert.Equal(i < 3 ? 100 : 0, _h.PointsOf(Id(1)));
            _h.Clock.Now = _h.Clock.Now.AddDays(1);
        }
    }

    [Fact]
    public async Task A_large_jump_in_the_middle_of_a_request_cannot_erase_everyone()
    {
        _h.Give(Id(1));
        await _h.Run();
        _h.YouTube.OnCall = _ => _h.Clock.Now = Start.AddYears(2);
        await _h.Days(25);
        Assert.Equal(100, _h.PointsOf(Id(1)));
    }

    [Fact]
    public async Task A_viewer_added_after_the_last_snapshot_is_never_a_deletion_candidate()
    {
        _h.More.Add(new NewBalance(_h));
        _h.Rebuild();
        _h.Give(Id(1));
        await _h.Run();
        Assert.Equal(100, _h.PointsOf(Id(2)));
    }

    private sealed class NewBalance(KeeperHarness h) : IViewerDataStore
    {
        private int _reads;
        public string Name => "late balance";
        public int Forget(Func<ViewerRef, bool> match) => 0;
        public IEnumerable<ViewerHolding> Holdings(string platform)
        {
            if (++_reads == 2) h.Give(Id(2));
            return [];
        }
    }
}
