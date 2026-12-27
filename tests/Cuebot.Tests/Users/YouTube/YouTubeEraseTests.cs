using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core;
using Cuebot.Core.Chat;
using Cuebot.Core.Chat.Moderation;
using Cuebot.Core.Credits;
using Cuebot.Core.Events;
using Cuebot.Core.Giveaways;
using Cuebot.Core.Media;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Events;
using Cuebot.Core.Overlays.Session;
using Cuebot.Core.Points;
using Cuebot.Core.Polls;
using Cuebot.Core.Spending;
using Cuebot.Core.Store;
using Cuebot.Core.Storage;
using Cuebot.Core.Subathon;
using Cuebot.Core.Users;
using static Cuebot.Tests.Users.YouTube.KeeperHarness;
using GiveawayService = Cuebot.Core.Giveaways.Giveaways;

namespace Cuebot.Tests.Users.YouTube;

/// <summary>Erasing reaches every store, and a shared balance stays with the linked account.</summary>
public sealed class YouTubeEraseTests : IDisposable
{
    private const string Name = "Quietviewer";
    private static readonly string Channel = Id(1);
    private readonly KeeperHarness _h = new();
    private readonly List<IDisposable> _open = [];

    public void Dispose()
    {
        foreach (var o in _open) o.Dispose();
        _h.Dispose();
    }

    private T Open<T>(T store) where T : IViewerDataStore
    {
        _h.More.Add(store);
        if (store is IDisposable d) _open.Add(d);
        _h.Rebuild();
        return store;
    }

    private sealed class NoVideos : IMediaLookup
    {
        public Task<(string Title, string Author)?> FindAsync(string videoId, CancellationToken ct) => Task.FromResult<(string, string)?>(("Song", "Band"));
    }

    private sealed class NoRates : IExchangeRateSource
    {
        public Task<ExchangeRateTable?> FetchAsync(string baseCurrency, CancellationToken ct) => Task.FromResult<ExchangeRateTable?>(null);
    }

    private OverlayFeed Feed => new(_h.Log);

    /// <summary>Puts one YouTube viewer and a Twitch viewer of the same name everywhere.</summary>
    private async Task<(PointsStore Store, GiveawayService Giveaway, ChatPolls Polls, MediaRequests Media, SpendingLedger Spending, CreditsCollector Credits,
        SessionDataStore Session, SubathonService Subathon)> FillAll()
    {
        var store = Open(new PointsStore(_h.Paths, _h.Log, _h.Bus, _h.Points, Feed, _h.Clock));
        var giveaway = Open(new GiveawayService(_h.Paths, _h.Log, _h.Bus, Feed, _h.Points, null, _h.Clock));
        var polls = Open(new ChatPolls(_h.Paths, _h.Log, _h.Bus, new PollTracker(_h.Bus, Feed, [], _h.Log), _h.Points, _h.Clock));
        var media = Open(new MediaRequests(_h.Paths, _h.Log, _h.Bus, Feed, new NoVideos(), _h.Points, time: _h.Clock));
        var spending = Open(new SpendingLedger(_h.Paths, null, _h.Bus, _h.Log, new NoRates(), _h.Clock));
        var credits = Open(new CreditsCollector(_h.Paths, _h.Bus, _h.Log, _h.Clock));
        var session = Open(new SessionDataStore(_h.Paths, _h.Log, _h.Bus, Feed, null, _h.Clock));
        var subathon = Open(new SubathonService(_h.Paths, null, _h.Bus, _h.Log, _h.Clock));

        _h.See(Channel, Name);
        _h.See("7", Name, "twitch");
        _h.Give(Channel, 1000, name: Name);
        _h.Give("7", 1000, "twitch", Name);
        _h.Groups.AddUser("regulars", "youtube", Channel, Name, createGroup: true);
        _h.Points.SetUserMultiplier("youtube", Channel, 2);
        store.Add(new StoreItem { Name = "Hat", Cost = 10, NeedsApproval = true });
        giveaway.Open(new GiveawayOptions { Title = "Game", TicketCost = 5, MaxTickets = 9 });
        polls.StartPoll("Best?", ["a", "b"], 0);
        polls.StartPrediction("Win?", ["yes", "no"], 0);
        media.UpdateSettings(s => (s.Open, s.Cost) = (true, 3));
        subathon.AddTimer("Marathon");
        foreach (var (platform, id) in new[] { ("youtube", Channel), ("twitch", "7") })
        {
            store.Redeem("Hat", platform, id, Name, "for my cat");
            _h.Bus.Publish(Commands.Chat.Message("!join 2", Name, id, platform));
            _h.Bus.Publish(Commands.Chat.Message("!vote 1", Name, id, platform));
            _h.Bus.Publish(Commands.Chat.Message("!bet yes 20", Name, id, platform));
            await media.RequestAsync("https://youtu.be/" + (platform == "twitch" ? "aaaaaaaaaaa" : "bbbbbbbbbbb"), platform, id, Name);
            spending.AddManual(platform, Name, 5);
            session.Record(new OverlayAlert("superchat-latest", new JsonObject { ["name"] = Name, ["amount"] = 5, ["message"] = "hello" }), platform, _h.Clock.Now);
            session.Record(new OverlayAlert("tip-latest", new JsonObject { ["name"] = Name, ["amount"] = 7 }), platform, _h.Clock.Now);
        }
        await media.RequestAsync("https://youtu.be/ccccccccccc", "youtube", Channel, Name);
        return (store, giveaway, polls, media, spending, credits, session, subathon);
    }

    [Theory]
    [InlineData("store")]
    [InlineData("giveaway")]
    [InlineData("media")]
    public async Task Pending_refunds_follow_a_moved_balance_and_hold_its_reset(string pending)
    {
        var s = await FillAll();
        _h.Points.UpdateSettings(p => p.Ranks = [new("Gold", 1500)]);
        _h.Links.Link(new LinkedAccount("youtube", Channel, Name), new LinkedAccount("twitch", "7", Name));
        var ranks = new List<string>();
        using var watch = _h.Bus.Subscribe(e => { if (e.Type is PointsEvents.RankUp or PointsEvents.RankDown) ranks.Add(e.Type); });
        _h.Viewers.Forget("youtube", Channel, Name);
        Assert.Equal("Gold", _h.Points.GetRank("twitch", "7").Rank!.Name);
        Assert.Empty(ranks);
        s.Polls.CancelPrediction();
        if (pending != "store") foreach (var r in s.Store.Pending) s.Store.Reject(r.Id);
        if (pending != "giveaway") s.Giveaway.Cancel();
        if (pending != "media") s.Media.Clear();
        _h.Points.BackupBeforeReset = () => "before.zip";
        _h.Points.ScheduleReset(null, PointsResetEvery.Day);
        _h.Clock.Now += TimeSpan.FromDays(1);
        _h.Points.Tick(_h.Clock.Now);
        await _h.Points.ResetDone;
        Assert.Equal("Gold", _h.Points.GetRank("twitch", "7").Rank!.Name);
        Assert.Empty(ranks);
    }

    [Fact]
    public async Task Forget_reaches_every_store_and_leaves_the_totals_and_the_twitch_viewer_alone()
    {
        var s = await FillAll();
        _h.Links.Link(new LinkedAccount("youtube", Channel, Name), new LinkedAccount("kick", "k", "Kicker"));
        var top = s.Spending.Top(SpendingPeriod.AllTime);
        var session = s.Session.Snapshot();
        Assert.Contains(s.Credits.Snapshot().Sections.SelectMany(x => x.Entries), e => e is { Platform: "youtube", User: Name });

        _h.Viewers.Forget("youtube", Channel, Name);

        // Nothing on YouTube carries the id or the name any more, in memory or on disk.
        Assert.Equal("", string.Join(", ", _h.Viewers.Holdings("youtube")));
        foreach (var o in _open) o.Dispose();
        _h.Restart();
        foreach (var file in Directory.GetFiles(Path.GetDirectoryName(_h.PathOf("x"))!, "*.json"))
        {
            var text = File.ReadAllText(file);
            Assert.False(text.Contains(Channel, StringComparison.OrdinalIgnoreCase), Path.GetFileName(file));
            Assert.False(YouTubeNodes(JsonNode.Parse(text)).Any(n => n.Contains(Name, StringComparison.Ordinal)), Path.GetFileName(file));
        }

        // Everybody else's numbers are as before.
        Assert.Equal(top.Total, s.Spending.Top(SpendingPeriod.AllTime).Total);
        Assert.Equal(["twitch"], s.Spending.Top(SpendingPeriod.AllTime).Spenders.Select(x => x.Platform));
        var after = s.Session.Snapshot();
        foreach (var key in new[] { "superchat-total", "superchat-session", "tip-total", "tip-week", "tip-month" })
            Assert.Equal(session[key]!.ToJsonString(), after[key]!.ToJsonString());
        Assert.Equal("7", after["tip-alltime-top-donator"]!["amount"]!.ToString());
    }

    /// <summary>Objects that say they are about YouTube.</summary>
    private static IEnumerable<string> YouTubeNodes(JsonNode? node) => node switch
    {
        JsonObject o when o.Any(p => p.Key is "platform" or "service" or "source" && p.Value?.ToString().ToLowerInvariant() == "youtube") => [o.ToJsonString()],
        JsonObject o => o.SelectMany(p => YouTubeNodes(p.Value)),
        JsonArray a => a.SelectMany(YouTubeNodes),
        _ => [],
    };

    [Fact]
    public async Task Refunds_for_an_erased_viewer_are_dropped_and_do_not_bring_them_back()
    {
        var s = await FillAll();
        _h.Viewers.Forget("youtube", Channel, Name);
        foreach (var r in s.Store.Pending) s.Store.Reject(r.Id);
        s.Giveaway.Cancel();
        s.Polls.CancelPrediction();
        s.Media.Clear();
        Assert.Empty(_h.Variables.GetAll("youtube", Channel));
        Assert.DoesNotContain(_h.Variables.Snapshot(), v => v.UserId.Length == 0);
    }

    [Theory]
    [InlineData("gone")]
    [InlineData("inactive")]
    [InlineData("asked")]
    public async Task A_linked_viewer_keeps_the_whole_balance_on_the_other_account(string why)
    {
        var s = await FillAll();
        _h.Points.AddCurrency("gems");
        _h.Points.Add("youtube", Channel, Name, 30, currency: "gems");
        _h.Points.UpdateSettings(p => p.MaxBalance = 1500);   // less than both together: the sum must not shrink
        _h.Links.Link(new LinkedAccount("youtube", Channel, Name), new LinkedAccount("twitch", "7", Name));
        var (before, gems) = (_h.Points.Get("twitch", "7"), _h.Points.Get("twitch", "7", "gems"));
        Assert.True(before > 1500 && gems == 30);
        await _h.Run();

        if (why == "asked") _h.Viewers.Forget("youtube", Channel, Name);
        else
        {
            if (why == "gone") _h.YouTube.Gone.Add(Channel);
            await _h.Days(why == "gone" ? 30 : 367);
        }

        Assert.Empty(_h.Variables.GetAll("youtube", Channel));
        Assert.False(_h.Links.IsLinked("twitch", "7"));
        Assert.Equal((before, gems), (_h.Points.Get("twitch", "7"), _h.Points.Get("twitch", "7", "gems")));
        Assert.NotNull(_h.Users.Get("twitch", "7"));

        // What was still owed goes to the other account too.
        _h.Points.UpdateSettings(p => p.MaxBalance = 0);
        foreach (var r in s.Store.Pending) s.Store.Reject(r.Id);
        s.Giveaway.Cancel();
        s.Polls.CancelPrediction();
        s.Media.Clear();
        Assert.Equal(2000 - 3, _h.Points.Get("twitch", "7"));   // all but the request that already plays
        Assert.Empty(_h.Variables.GetAll("youtube", Channel));

        _h.Restart();
        Assert.Equal(2000 - 3, _h.Points.Get("twitch", "7"));
    }

    [Fact]
    public async Task Outstanding_refunds_are_saved_before_removing_the_link_without_the_viewers_private_input()
    {
        var s = await FillAll();
        _h.Links.Link(new LinkedAccount("youtube", Channel, Name), new LinkedAccount("twitch", "7", "Other"));
        _h.Viewers.Forget("youtube", Channel, Name);
        Assert.Empty(s.Store.Pending.Single(r => r.UserName == "Other").Input);
        foreach (var file in new[] { "store.json", "giveaways.json", "media-requests.json", "chat-polls.json" })
        {
            var text = File.ReadAllText(_h.PathOf(file));
            Assert.Contains("twitch", text);
            if (file == "media-requests.json") Assert.Contains("Other", text);
            else if (file == "chat-polls.json") Assert.DoesNotContain(Channel, JsonNode.Parse(text)!["prediction"]!.ToJsonString());
            else Assert.DoesNotContain(Channel, text);
        }
    }

    [Fact]
    public async Task A_pending_link_and_a_verification_code_cannot_bring_back_a_forgotten_viewer()
    {
        using var log = new ModLog(_h.PathOf("modlog.db"), _h.Clock);
        var settings = new ModerationSettings { IdentityLinksEnabled = true };
        using var links = new IdentityLinks(log, () => settings, users: _h.Users, time: _h.Clock, youTube: _h.Keeper);
        _h.Persons.Add(links);
        _h.Rebuild();
        _h.See(Channel, Name);
        _h.Links.Request(new LinkedAccount("twitch", "7", "Other"), "youtube", Name);
        var code = await links.StartVerificationAsync(new ViewerRef("YouTube", Channel, Name), ModActor.Streamer);
        Assert.NotNull(code.Verification);
        _h.Viewers.Forget("youtube", Channel, Name);
        Assert.Empty(links.OpenVerifications);
        Assert.Empty(_h.Links.Pending);
    }

    [Fact]
    public void When_the_points_cannot_be_moved_the_viewer_is_not_erased()
    {
        _h.Give(Channel, long.MaxValue);
        _h.Give("7", 10, "twitch");
        _h.Links.Link(new LinkedAccount("youtube", Channel, Name), new LinkedAccount("twitch", "7", Name));
        _h.Viewers.Forget("youtube", Channel, Name);   // the sum does not fit in a number
        Assert.Equal(long.MaxValue, _h.PointsOf(Channel));
        Assert.True(_h.Links.IsLinked("youtube", Channel));
    }

    [Fact]
    public void Forgetting_the_twitch_account_does_not_touch_the_youtube_balance()
    {
        _h.Give(Channel, 40);
        _h.Give("7", 10, "twitch");
        _h.Links.Link(new LinkedAccount("youtube", Channel, Name), new LinkedAccount("twitch", "7", Name));
        _h.Viewers.Forget("twitch", "7", Name);
        Assert.Equal((40, 0), (_h.PointsOf(Channel), _h.PointsOf("7", "twitch")));
        Assert.Null(_h.Links.GroupOf("youtube", Channel));
    }

    [Fact]
    public async Task Notes_and_identity_links_are_kept_checked_and_erased_with_the_viewer()
    {
        using var log = new ModLog(_h.PathOf("modlog.db"), _h.Clock);
        var settings = new ModerationSettings { IdentityLinksEnabled = true };
        using var links = new IdentityLinks(log, () => settings, users: _h.Users, appLog: _h.Log, time: _h.Clock, youTube: _h.Keeper);
        _h.Persons.Add(links);
        _h.Rebuild();
        _h.See(Channel, Name);
        links.AddNote(new ViewerRef("YouTube", Channel, Name), "kind person", ModActor.Streamer);
        _h.YouTube.Titles[Channel] = "Renamed";
        await _h.Run();
        for (var i = 0; i < 60; i++)
        {
            await _h.Days(1);
            await links.RunRetentionAsync();
        }
        Assert.Single(links.NotesFor("YouTube", Channel));
        Assert.Equal("Renamed", _h.Users.Get("youtube", Channel)!.UserName);

        _h.YouTube.Gone.Add(Channel);
        await _h.Days(30);
        Assert.Empty(links.NotesFor("YouTube", Channel));
    }
}
