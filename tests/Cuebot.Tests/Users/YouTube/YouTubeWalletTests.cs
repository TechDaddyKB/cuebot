using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using static Cuebot.Tests.Users.YouTube.KeeperHarness;

namespace Cuebot.Tests.Users.YouTube;

public sealed class YouTubeWalletTests : IDisposable
{
    private readonly KeeperHarness _h = new();
    private readonly LinkedAccount _twitch = new("twitch", "7", "Other");
    private readonly LinkedAccount _channel = new("youtube", Id(1), "Viewer");
    public void Dispose() => _h.Dispose();

    private void Link()
    {
        _h.Links.Link(_channel, _twitch);
        _h.Give(Id(1), 40);
        _h.Give("7", 10, "twitch");
        _h.Restart();
    }

    [Fact]
    public async Task A_YouTube_only_confirmation_preserves_a_confirmed_Twitch_identity_and_its_wallet()
    {
        Link();
        using var identity = new Moderation.LinkHarness();
        _h.Persons.Add(identity.Links);
        _h.Rebuild();
        _h.See("7", "Other", "twitch");
        await identity.LinkAsync(new("YouTube", Id(1), "Viewer"), new("Twitch", "7", "Other"));
        var plan = _h.Viewers.PreviewForget(new("youtube", Id(1), "Viewer"), includeLinked: false);
        Assert.Single(plan.Accounts);
        Assert.Single(plan.Moves);
        Assert.False(_h.Viewers.Forget(plan).Incomplete);
        Assert.NotNull(_h.Users.Get("twitch", "7"));
        Assert.Equal(50, _h.PointsOf("7", "twitch"));
    }

    [Fact]
    public async Task Two_channel_ids_differing_in_case_cannot_erase_each_others_wallet()
    {
        var first = Id(1)[..^1] + "A";
        var second = Id(1)[..^1] + "a";
        _h.Give(first, 40);
        await _h.Run();
        _h.Clock.Now = Start.AddDays(29);
        _h.YouTube.IsSignedIn = false;
        _h.Give(second, 70);
        await _h.Run();
        _h.Restart();
        await _h.Days(1);
        Assert.Equal(0, _h.PointsOf(first));
        Assert.Equal(70, _h.PointsOf(second));
        _h.Give(first, 40);
        _h.Links.Link(new LinkedAccount("youtube", second, "Another"), _twitch);
        _h.Viewers.Forget("youtube", first, "Viewer");
        Assert.True(_h.Links.IsLinked("youtube", second));
        Assert.Equal(70, _h.PointsOf(second));
        Assert.Equal(0, _h.PointsOf("7", "twitch"));
    }

    [Fact]
    public void Unlinking_while_the_confirmation_is_open_cancels_the_erase()
    {
        Link();
        var plan = _h.Viewers.PreviewForget(new("youtube", Id(1), "Viewer"), includeLinked: false);
        _h.Links.Unlink("twitch", "7");
        Assert.True(_h.Viewers.Forget(plan).Incomplete);
        Assert.Equal(40, _h.PointsOf(Id(1)));
    }

    [Fact]
    public void A_second_YouTube_link_is_refused_but_a_saved_group_with_two_keeps_both_shares()
    {
        Link();
        var other = new LinkedAccount("youtube", Id(2), "Another");
        Assert.Equal(LinkOutcome.Conflict, _h.Links.Link(other, _twitch).Outcome);
        _h.Give(Id(2), 25);
        File.WriteAllText(_h.PathOf("account-links.json"), System.Text.Json.JsonSerializer.Serialize(
            new AccountLinksData { Groups = [new AccountLinkGroup { Accounts = [_channel, other, _twitch] }] }));
        _h.Restart();
        _h.Points.UpdateSettings(s => { s.IgnoredUsers.Add("Viewer"); s.MaxBalance = 10; });
        _h.Viewers.ForgetYouTube([new("youtube", Id(1), "Viewer"), new("youtube", Id(2), "Another")], _ => true);
        _h.Restart();
        Assert.Equal(75, _h.PointsOf("7", "twitch"));
        Assert.Equal(0, _h.PointsOf(Id(1)) + _h.PointsOf(Id(2)));
    }

    [Fact]
    public void A_failed_disk_write_keeps_the_link_and_retry_cannot_pay_twice()
    {
        Link();
        var blocked = _h.PathOf(UserVariables.FileName + ".tmp");
        Directory.CreateDirectory(blocked);
        try
        {
            _h.Viewers.Forget("youtube", Id(1), "Viewer");
            Assert.True(_h.Links.IsLinked("youtube", Id(1)));
        }
        finally { Directory.Delete(blocked); }
        _h.Viewers.Forget("youtube", Id(1), "Viewer");
        _h.Restart();
        Assert.Equal(50, _h.PointsOf("7", "twitch"));
        Assert.False(_h.Links.IsLinked("youtube", Id(1)));
    }

    [Fact]
    public void An_earning_during_the_move_is_not_wiped_by_the_later_erase()
    {
        Link();
        _h.Variables.Changed += Earn;
        _h.Viewers.Forget("youtube", Id(1), "Viewer");
        _h.Restart();
        Assert.Equal(57, _h.PointsOf("7", "twitch") + _h.PointsOf(Id(1)));

        void Earn(UserVariableChange change)
        {
            _h.Variables.Changed -= Earn;
            _h.Points.Add("youtube", Id(1), "Viewer", 7);
        }
    }

    [Fact]
    public void A_stale_move_cannot_credit_an_account_that_was_unlinked()
    {
        Link();
        var move = new ViewerMove(new("youtube", Id(1), "Viewer"), new("twitch", "7", "Other"));
        _h.Links.Unlink("twitch", "7");
        Assert.Throws<InvalidOperationException>(() => ((IViewerDataStore)_h.Points).MoveTo([move]));
        Assert.Equal((40, 10), (_h.PointsOf(Id(1)), _h.PointsOf("7", "twitch")));
    }

    [Fact]
    public void Restart_with_the_moved_balance_but_the_old_link_never_pays_twice()
    {
        Link();
        var oldLinks = File.ReadAllBytes(_h.PathOf("account-links.json"));
        _h.Viewers.Forget("youtube", Id(1), "Viewer");
        var afterMove = File.ReadAllBytes(_h.PathOf(UserVariables.FileName));
        _h.Restart();
        File.WriteAllBytes(_h.PathOf("account-links.json"), oldLinks);
        File.WriteAllBytes(_h.PathOf(UserVariables.FileName), afterMove);
        _h.Restart();
        _h.Viewers.Forget("youtube", Id(1), "Viewer");
        _h.Restart();
        Assert.Equal(50, _h.PointsOf("7", "twitch"));
        Assert.Equal(0, _h.PointsOf(Id(1)));
    }
}
