using System.Net;
using Cuebot.Core.Events;
using Cuebot.Core.Users.YouTube;
using Cuebot.YouTube.Auth;
using Cuebot.YouTube.Tests.Support;
using static Cuebot.YouTube.Tests.Support.ChatJson;

namespace Cuebot.YouTube.Tests;

/// <summary>"Lookup before write" against a fake YouTube: who exists, who is gone, and who could not be checked.</summary>
public sealed class ChannelLookupTests : IAsyncLifetime
{
    private TestApi _api = null!;
    private YouTubeService _youtube = null!;
    private YouTubeChannelChecker _checker = null!;
    private readonly HashSet<string> _deleted = [];
    private Func<RecordedRequest, HttpResponseMessage?> _override = _ => null;

    public Task InitializeAsync()
    {
        _api = new TestApi(r => _override(r) ?? Answer(r));
        _youtube = new YouTubeService(_api.Settings, new HttpClient(_api.Http), new EventBus(_api.Log), _api.Log, TestApi.Endpoints, _api.Time, TestApi.Fast);
        var lookup = new YouTubeChannelLookup(_youtube);
        _checker = new YouTubeChannelChecker(() => lookup);
        return Task.CompletedTask;
    }

    public async Task DisposeAsync()
    {
        await _youtube.DisposeAsync();
        _api.Dispose();
    }

    private static string Id(int n) => "UC" + n.ToString("D22", System.Globalization.CultureInfo.InvariantCulture);

    private static string[] Ids(int count) => Enumerable.Range(1, count).Select(Id).ToArray();

    private HttpResponseMessage Answer(RecordedRequest r)
    {
        var there = r.Query("id").Split(',').Where(id => !_deleted.Contains(id)).ToArray();
        return Body(there, there.Length);
    }

    private static HttpResponseMessage Body(IEnumerable<string> ids, int total, string more = "") => FakeHttpHandler.Json(
        "{\"kind\":\"youtube#channelListResponse\"," + more + "\"pageInfo\":{\"totalResults\":" + total + ",\"resultsPerPage\":50},\"items\":["
        + string.Join(',', ids.Select(id => $$$"""{"id":"{{{id}}}","snippet":{"title":"Title {{{id[^2..]}}}","customUrl":"@h{{{id[^2..]}}}"}}""")) + "]}");

    [Fact]
    public async Task Asks_fifty_at_a_time_as_the_broadcaster_and_counts_one_unit_per_call()
    {
        var ids = Ids(120);
        var result = await _checker.CheckAsync(ids);

        var calls = _api.Http.To("/channels");
        Assert.Equal([50, 50, 20], calls.Select(c => c.Query("id").Split(',').Length));
        Assert.All(calls, c => Assert.Equal(("BROADCASTER-TOKEN", "snippet"), (c.Bearer, c.Query("part"))));
        Assert.Equal((3, 3), (result.Units, _youtube.QuotaUsedToday));
        Assert.Equal(120, result.Exists.Count);
        Assert.Equal(("Title 07", "@h07"), (result.Exists[Id(7)].Title, result.Exists[Id(7)].Handle));
        Assert.Empty(result.Gone);
        Assert.Empty(result.NotChecked);
        Assert.Null(result.Problem);
    }

    [Fact]
    public async Task A_channel_missing_from_two_whole_answers_is_gone_and_the_second_question_holds_the_own_channel()
    {
        _deleted.UnionWith([Id(3), Id(60)]);
        var result = await _checker.CheckAsync(Ids(60));

        Assert.Equal([Id(3), Id(60)], result.Gone.Order(StringComparer.Ordinal));
        Assert.Equal((58, 3), (result.Exists.Count, result.Units));
        Assert.Empty(result.NotChecked);
        Assert.DoesNotContain(Owner, result.Exists.Keys);   // nobody asked for it
        Assert.Contains(Owner, _api.Http.To("/channels")[^1].Query("id"));
    }

    public static TheoryData<string> BadAnswers => new() { "empty", "object", "no-items", "partial", "next-page", "strangers", "error", "html" };

    [Theory]
    [MemberData(nameof(BadAnswers))]
    public async Task An_answer_that_is_not_whole_never_makes_anyone_gone(string kind)
    {
        _override = _ => kind switch
        {
            "empty" => FakeHttpHandler.Json(""),
            "object" => FakeHttpHandler.Json("{}"),
            "no-items" => Body([], 0),   // looks whole, but the own channel is missing from the second answer too
            "partial" => Body([Id(1)], 3),
            "next-page" => Body([Id(1)], 1, "\"nextPageToken\":\"N\","),
            "strangers" => Body([Id(900)], 1),
            "html" => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>sign in to the hotel wifi</html>") },
            _ => FakeHttpHandler.Error(HttpStatusCode.InternalServerError, "backendError"),
        };
        var result = await _checker.CheckAsync(Ids(3));

        Assert.Empty(result.Gone);
        var seen = kind is "partial" or "next-page" ? 1 : 0;
        Assert.Equal((seen, 3 - seen), (result.Exists.Count, result.NotChecked.Count));
        Assert.DoesNotContain(Id(900), result.Exists.Keys);
    }

    [Fact]
    public async Task Quota_used_up_half_way_keeps_the_first_half_and_asks_no_more()
    {
        _override = _ => _api.Http.To("/channels").Count > 1 ? FakeHttpHandler.Error(HttpStatusCode.Forbidden, "quotaExceeded") : null;
        var result = await _checker.CheckAsync(Ids(150));

        Assert.Equal((50, 100, 2), (result.Exists.Count, result.NotChecked.Count, _api.Http.To("/channels").Count));
        Assert.NotNull(result.Problem);
        Assert.Empty(result.Gone);

        var again = await _checker.CheckAsync(Ids(50));   // quota is known to be gone: no call at all
        Assert.Equal((0, 50, 2), (again.Units, again.NotChecked.Count, _api.Http.To("/channels").Count));
        Assert.NotNull(again.Problem);
    }

    [Fact]
    public async Task The_quota_kept_for_reading_chat_is_left_alone()
    {
        _api.Settings.Value.DailyQuota = 2_002;
        _api.Settings.Value.ModerationQuotaReserve = 2_000;
        var result = await _checker.CheckAsync(Ids(500));

        Assert.Equal((2, 100, 400), (result.Units, result.Exists.Count, result.NotChecked.Count));
        Assert.Contains("kept for reading chat", result.Problem);
    }

    [Fact]
    public async Task Without_a_sign_in_nothing_is_asked()
    {
        _api.Settings.Value.Broadcaster.Clear();
        var result = await _checker.CheckAsync(Ids(2));

        Assert.Empty(_api.Http.Requests);
        Assert.Equal(2, result.NotChecked.Count);
        Assert.Contains("not signed in", result.Problem);
    }

    [Fact]
    public async Task Another_channel_signing_in_half_way_makes_nobody_gone()
    {
        _deleted.Add(Id(1));
        _override = r =>
        {
            _api.SignIn(_api.Settings.Value.Broadcaster, "OTHER", Bob, "Bob");
            return null;
        };
        var result = await _checker.CheckAsync(Ids(2));

        Assert.Empty(result.Gone);
        Assert.Equal([Id(1)], result.NotChecked);
    }

    [Fact]
    public async Task Things_that_are_not_channel_ids_are_not_asked_and_the_limit_holds()
    {
        var result = await _checker.CheckAsync(["", "@handle", "UCshort", "UC,,,,,,,,,,,,,,,,,,,,,,", .. Ids(100)], maxUnits: 1);

        Assert.Equal((1, 50, 54), (result.Units, result.Exists.Count, result.NotChecked.Count));
        Assert.Null(result.Problem);
    }
}
