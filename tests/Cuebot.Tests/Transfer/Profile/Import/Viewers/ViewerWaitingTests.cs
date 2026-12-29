using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users;
using Cuebot.Core.Users.YouTube;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ViewerWaitingTests : IAsyncDisposable
{
    private readonly ViewerWorld _w = new();
    private static readonly string One = ViewerWorld.Channel(1), Two = ViewerWorld.Channel(2);

    private async Task SeeAsync(string platform, string id)
    {
        _w.Host.Get<UserRegistry>().Handle(Chat.Message("hi", "viewer", id, platform));
        await _w.Viewers.Giving;
    }

    [Fact]
    public async Task A_YouTube_viewer_waits_until_YouTube_confirms_the_channel()
    {
        _w.Add("YouTube:" + One, 50, 5);
        _w.Add("YouTube:" + Two, 60, 6);
        _w.YouTube.Gone.Add(Two);
        var source = await _w.World.ReadAsync();
        Assert.Equal(2, _w.Host.Import.Planner.Plan(source).Viewers!.YouTubeToCheck);
        Assert.Empty(_w.YouTube.Calls);   // a plan asks nobody
        Assert.Equal(new ViewerCheckResult(1, 1, 0, null), await _w.Viewers.CheckYouTubeAsync(source));
        await _w.Host.ImportAsync(source);
        Assert.Equal((50, 5, 0), (_w.Own("youtube", One), _w.Minutes("youtube", One), _w.Own("youtube", Two)));
        var waiting = Assert.Single(_w.Viewers.Waiting());
        Assert.Equal((ViewerWaitReason.NotFound, 60, 6), (waiting.Reason, waiting.Points["Coins"], waiting.Minutes));
        // Asked once a week at most.
        await _w.Viewers.CheckYouTubeAsync(source);
        await _w.Viewers.ContinueAsync();
        Assert.Single(_w.YouTube.Calls);
        // The dates are kept, so the regular checks do not take them away at once.
        await _w.Host.Get<YouTubeViewerKeeper>().RunAsync(_w.Host.Get<ViewerData>());
        Assert.Equal(50, _w.Own("youtube", One));
    }

    [Theory]
    [InlineData("signed out")]
    [InlineData("quota")]
    [InlineData("failed")]
    public async Task Without_an_answer_from_YouTube_they_wait_and_nothing_is_lost(string why)
    {
        _w.Add("YouTube:" + One, 50, 5);
        if (why == "signed out") _w.YouTube.IsSignedIn = false;
        else if (why == "quota") _w.YouTube.QuotaLeft = 0;
        else _w.YouTube.Answer = (_, _) => YouTubeChannelAnswer.Failed("No answer.");
        var source = await _w.World.ReadAsync();
        var result = await _w.Viewers.CheckYouTubeAsync(source);
        Assert.Equal((0, 0, 1), (result.Confirmed, result.Gone, result.Left));
        Assert.NotNull(result.Problem);
        await _w.Host.ImportAsync(source);
        Assert.Equal(0, _w.Own("youtube", One));
        Assert.Equal(ViewerWaitReason.NotChecked, Assert.Single(_w.Viewers.Waiting()).Reason);

        // It goes on by itself, also after a restart, and only once.
        (_w.YouTube.IsSignedIn, _w.YouTube.QuotaLeft, _w.YouTube.Answer) = (true, 100, null);
        await _w.World.RestartAsync();
        await _w.Viewers.ContinueAsync();
        Assert.Equal((50, 5, 0), (_w.Own("youtube", One), _w.Minutes("youtube", One), _w.Viewers.WaitingCount));
        await _w.Viewers.ContinueAsync();
        await SeeAsync("youtube", One);
        Assert.Equal(50, _w.Own("youtube", One));
        Assert.False((await _w.PlanAsync()).Viewers!.ChangedInCuebot > 0);
    }

    [Fact]
    public async Task The_daily_limit_leaves_calls_for_the_viewers_Cuebot_has()
    {
        for (var i = 0; i < 60 * 50 + 1; i++) _w.Add("YouTube:" + ViewerWorld.Channel(i), 1);
        var source = await _w.World.ReadAsync();
        var result = await _w.Viewers.CheckYouTubeAsync(source);
        Assert.Equal((3000, 1), (result.Confirmed, result.Left));
        Assert.Equal(YouTubeViewerKeeper.ImportUnits, _w.YouTube.Calls.Count);
        Assert.NotNull((await _w.Viewers.CheckYouTubeAsync(source)).Problem);
        Assert.Equal(YouTubeViewerKeeper.ImportUnits, _w.YouTube.Calls.Count);
    }

    [Fact]
    public async Task YouTube_viewers_who_stayed_away_for_a_year_are_left_out_and_counted()
    {
        _w.Add("YouTube:" + One, 50, active: 400);
        _w.Add("YouTube:" + Two + " Twitch:2", 60, active: 400);
        var plan = await _w.PlanAsync();
        Assert.Equal(1, Assert.Single(plan.Viewers!.LeftOut).Viewers);
        await _w.ImportAsync();
        Assert.Equal((0, 60, 0), (_w.Viewers.WaitingCount, _w.Own("twitch", "2"), _w.Own("youtube", One)));
        Assert.False(_w.Links.IsLinked("twitch", "2"));
    }

    [Fact]
    public async Task Somebody_with_Twitch_too_gets_everything_there_and_only_the_link_waits()
    {
        _w.Add("YouTube:" + One + " Twitch:2", 60, 6);
        await _w.ImportAsync();
        Assert.Equal(60, _w.Own("twitch", "2"));
        Assert.True(Assert.Single(_w.Viewers.Waiting()).OnlyALink);
        _w.Earn("twitch", "2", 1);
        await SeeAsync("youtube", One);
        Assert.Equal((61, 61, 0), (_w.Wallet("youtube", One), _w.Own("twitch", "2"), _w.Viewers.WaitingCount));
        // A new import gives the same person the same number.
        await _w.ImportAsync();
        Assert.Equal(60, _w.Wallet("youtube", One));
    }

    [Fact]
    public async Task A_waiting_viewer_who_chats_gets_everything_once_on_top_of_what_they_have()
    {
        _w.Add("YouTube:" + One, 50, 5, note: "nice", excluded: true);
        await _w.ImportAsync();
        await _w.World.RestartAsync();
        _w.Earn("youtube", One, 8);
        await SeeAsync("youtube", One);
        await SeeAsync("youtube", One);
        await _w.World.RestartAsync();
        await SeeAsync("youtube", One);
        Assert.Equal((58, 5, 0), (_w.Own("youtube", One), _w.Minutes("youtube", One), _w.Viewers.WaitingCount));
        Assert.Equal("nice", _w.Notes.Get("youtube", One)!.Note);
        Assert.Single(_w.Host.Get<GroupStore>().UsersIn("Excluded"));

        // An undo takes back what they got, and leaves what they earned before.
        var variable = _w.Coins.VariableName;
        await _w.Host.Import.UndoAsync();
        Assert.Equal((8L, 0L), (_w.Variables.Get("youtube", One, variable), _w.Minutes("youtube", One)));
        Assert.Null(_w.Notes.Get("youtube", One));
    }

    [Fact]
    public async Task Names_are_never_matched_but_the_streamer_can_say_who_it_is()
    {
        var id = _w.Add("Twitch:", 50, 5, name: "bob");
        _w.Add("Trovo:7", 1);
        await _w.ImportAsync();
        _w.Host.Get<UserRegistry>().Handle(Chat.Message("hi", "bob", "77", "twitch"));
        await _w.Viewers.Giving;
        Assert.Equal((2, 0), (_w.Viewers.WaitingCount, _w.Own("twitch", "77")));
        _w.Earn("twitch", "77", 2);
        Assert.True(await _w.Viewers.GiveAsync(_w.Viewers.Waiting().Single(w => w.Reason == ViewerWaitReason.NameOnly).Id, new("Twitch", "77", "bob")));
        Assert.False(await _w.Viewers.GiveAsync(Guid.Parse(id), new("Twitch", "77", "bob")));
        Assert.Equal((52, 5), (_w.Own("twitch", "77"), _w.Minutes("twitch", "77")));
        // A later import knows who it is, and does not add it again.
        _w.Change(id, 70, 6);
        await _w.ImportAsync();
        Assert.Equal((70, 6, 1), (_w.Own("twitch", "77"), _w.Minutes("twitch", "77"), _w.Viewers.WaitingCount));
    }

    [Fact]
    public async Task Two_accounts_on_one_platform_wait_for_the_streamer()
    {
        // Entries that hang together: 1 and 2 are the same person by the Kick account.
        _w.Add("Twitch:1 Kick:9", 10);
        _w.Add("Twitch:2 Kick:9", 20);
        await _w.ImportAsync();
        await SeeAsync("twitch", "1");
        Assert.Equal((0, 0), (_w.Own("twitch", "1"), _w.Own("twitch", "2")));
        var waiting = Assert.Single(_w.Viewers.Waiting());
        Assert.Equal((ViewerWaitReason.Unclear, 30, 3), (waiting.Reason, waiting.Points["Coins"], waiting.Accounts.Count));
    }

    [Fact]
    public async Task Waiting_viewers_can_still_come_after_switching()
    {
        _w.Add("YouTube:" + One, 50);
        await _w.ImportAsync();
        _w.Viewers.SetSwitched(true);
        await SeeAsync("youtube", One);
        Assert.Equal(50, _w.Own("youtube", One));
    }

    [Fact]
    public async Task The_plan_says_who_waits_and_why()
    {
        _w.Add("YouTube:" + One, 50);
        _w.Add("Twitch:3", 1);
        var plan = await _w.PlanAsync();
        var item = plan.Items.Single(i => i.Group == MoveGroup.Viewers && i.Status == ProfileImportStatus.Waiting);
        Assert.Equal((1, ImportedViewers.WhyWaiting(ViewerWaitReason.NotChecked)), (item.Count, item.Why));
        Assert.Contains(plan.Tasks, t => t.Text.Contains("Sign in to YouTube", StringComparison.Ordinal));
    }

    public ValueTask DisposeAsync() => _w.DisposeAsync();
}
