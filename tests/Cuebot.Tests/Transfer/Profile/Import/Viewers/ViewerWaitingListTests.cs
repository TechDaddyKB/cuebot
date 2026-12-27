using System.Diagnostics;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Users;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>What the page about waiting viewers needs: search, parts of the list, and what the streamer can do with one.</summary>
public sealed class ViewerWaitingListTests : IAsyncDisposable
{
    private static readonly string One = ViewerWorld.Channel(1), Two = ViewerWorld.Channel(2);
    private readonly ViewerWorld _w = new();

    public ValueTask DisposeAsync() => _w.DisposeAsync();

    [Fact]
    public async Task A_name_or_an_id_finds_them_a_part_at_a_time()
    {
        for (var i = 0; i < 5; i++) _w.Add("YouTube:" + ViewerWorld.Channel(i), i, name: "Bob" + i);
        _w.Add("Kick:", 9, name: "Ada");
        await _w.ImportAsync();
        var (viewers, total) = _w.Viewers.FindWaiting(" @bob ", 1, 2);
        Assert.Equal((2, 5), (viewers.Count, total));
        Assert.All(viewers, v => Assert.StartsWith("Bob", v.Accounts[0].UserName, StringComparison.Ordinal));
        Assert.Equal(1, _w.Viewers.FindWaiting(One, 0, 9).Total);
        Assert.Equal((6, 0), (_w.Viewers.FindWaiting("", 0, 9).Total, _w.Viewers.FindWaiting("nobody", 0, 9).Total));
        Assert.Empty(_w.Viewers.FindWaiting("bob", 100, 9).Viewers);
        Assert.Equal("Ada", Assert.Single(_w.Viewers.FindWaiting("ada", 0, 9).Viewers).Accounts[0].UserName);
    }

    [Fact]
    public async Task Whoever_is_left_out_is_deleted_and_no_import_or_undo_brings_them_back()
    {
        var gone = _w.Add("YouTube:" + One, 50, 5, note: ViewerWorld.Marker);
        _w.Add("YouTube:" + Two, 60, 6);
        await _w.ImportAsync();
        Assert.True(await _w.Viewers.LeaveOutAsync(Guid.Parse(gone)));
        Assert.False(await _w.Viewers.LeaveOutAsync(Guid.Parse(gone)));
        Assert.DoesNotContain(ViewerWorld.Marker, File.ReadAllText(Path.Combine(_w.Host.Folder, ViewerImportFiles.StateName)), StringComparison.Ordinal);
        await _w.World.RestartAsync();
        _w.Host.Get<UserRegistry>().Handle(Chat.Message("hi", "viewer", One, "youtube"));
        await _w.Viewers.Giving;
        Assert.Equal((1, 0), (_w.Viewers.WaitingCount, _w.Own("youtube", One)));

        _w.Change(gone, 500);
        var plan = await _w.PlanAsync();
        Assert.Contains(plan.Viewers!.LeftOut, l => l is { Viewers: 1, Why: "You left them out." });
        await _w.ImportAsync();
        Assert.Equal((1, 0), (_w.Viewers.WaitingCount, _w.Own("youtube", One)));
        await _w.Host.Import.UndoAsync();
        await _w.ImportAsync();
        Assert.Equal((1, 0), (_w.Viewers.WaitingCount, _w.Own("youtube", One)));
    }

    [Fact]
    public async Task One_waiting_balance_goes_to_one_account()
    {
        var id = Guid.Parse(_w.Add("Kick:", 50, 5, name: "bob"));
        _w.Add("Twitch:9", 1);
        await _w.ImportAsync();
        ViewerRef a = new("twitch", "77", "bob"), b = new("twitch", "78", "bobby");
        var both = await Task.WhenAll(_w.Viewers.GiveAsync(id, a), _w.Viewers.GiveAsync(id, b));
        Assert.Equal([false, true], both.Order());
        Assert.Equal(50, _w.Own("twitch", "77") + _w.Own("twitch", "78"));
        Assert.False(await _w.Viewers.LeaveOutAsync(id));
    }

    [Fact]
    public async Task YouTube_can_be_asked_again_after_an_hour_and_not_before()
    {
        _w.Add("YouTube:" + One, 50, 5);
        _w.YouTube.Gone.Add(One);
        var source = await _w.World.ReadAsync();
        await _w.Viewers.CheckYouTubeAsync(source);
        await _w.Host.ImportAsync(source);
        var calls = _w.YouTube.Calls.Count;
        _w.YouTube.Gone.Clear();
        Assert.Equal(new ViewerCheckResult(0, 0, 0, null), await _w.Viewers.CheckWaitingAsync());
        Assert.Equal(calls, _w.YouTube.Calls.Count);

        var state = _w.Viewers.State;
        state.Waiting[0].Asked = DateTimeOffset.UtcNow.AddHours(-2);
        Assert.Equal(1, (await _w.Viewers.CheckWaitingAsync()).Confirmed);
        Assert.Equal((50, 0), (_w.Own("youtube", One), _w.Viewers.WaitingCount));
    }

    [Fact]
    public async Task Signed_out_it_says_why_nobody_was_checked()
    {
        _w.Add("YouTube:" + One, 50, 5);
        _w.YouTube.IsSignedIn = false;
        await _w.ImportAsync();
        var result = await _w.Viewers.CheckWaitingAsync();
        Assert.Equal((0, 1), (result.Confirmed, result.Left));
        Assert.NotNull(result.Problem);
    }

    [Fact]
    public async Task A_hundred_thousand_waiting_viewers_are_searched_at_once()
    {
        var waiting = Enumerable.Range(0, 100_000).Select(i => new WaitingEntry { Id = Guid.NewGuid(), Accounts = [new("youtube", "UC" + i, "viewer" + i)] }).ToList();
        _w.Viewers.State.Waiting = waiting;
        var clock = Stopwatch.StartNew();
        Assert.Equal((50, 100_000), (_w.Viewers.FindWaiting("viewer", 99_950, 50).Viewers.Count, _w.Viewers.FindWaiting("VIEWER", 0, 50).Total));
        Assert.Equal("UC99999", Assert.Single(_w.Viewers.FindWaiting("viewer99999", 0, 50).Viewers).Accounts[0].UserId);
        Assert.True(clock.ElapsedMilliseconds < 3000, $"{clock.ElapsedMilliseconds} ms");
        await Task.CompletedTask;
    }

    [Fact]
    public async Task Undoing_a_repeat_does_not_restore_a_viewer_left_out_since()
    {
        var id = _w.Add("Kick:", 50, name: "bob");
        await _w.ImportAsync();
        _w.Change(id, 75);
        await _w.ImportAsync();
        Assert.True(await _w.Viewers.LeaveOutAsync(Guid.Parse(id)));
        await _w.Host.Import.UndoAsync();
        await _w.World.RestartAsync();
        Assert.Empty(_w.Viewers.Waiting());
        Assert.False(await _w.Viewers.GiveAsync(Guid.Parse(id), new("twitch", "77", "bob")));
    }

    [Fact]
    public async Task A_confirmation_for_fifty_points_cannot_give_or_remove_a_hundred()
    {
        var id = _w.Add("Kick:", 50, name: "bob");
        await _w.ImportAsync();
        var shown = Assert.Single(_w.Viewers.Waiting());
        _w.Change(id, 100);
        await _w.ImportAsync();
        await Assert.ThrowsAsync<ImportStaleException>(() => _w.Viewers.GiveAsync(shown, new("twitch", "77", "bob")));
        await Assert.ThrowsAsync<ImportStaleException>(() => _w.Viewers.LeaveOutAsync(shown));
        Assert.Equal(100, Assert.Single(Assert.Single(_w.Viewers.Waiting()).Points).Value);
    }
}
