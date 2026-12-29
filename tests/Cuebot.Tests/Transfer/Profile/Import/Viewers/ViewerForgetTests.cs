using System.Text;
using Cuebot.Core.Users;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ViewerForgetTests : IAsyncDisposable
{
    private readonly ViewerWorld _w = new();

    private ViewerData Data => _w.Host.Get<ViewerData>();

    private void AssertNowhere(params string[] texts)
    {
        foreach (var file in Directory.GetFiles(_w.Host.Folder, "import-viewers*"))
            foreach (var text in texts) Assert.DoesNotContain(text, File.ReadAllText(file), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Forgetting_only_one_account_also_applies_to_the_first_import()
    {
        var id = ViewerWorld.Channel(19);
        _w.Add("YouTube:" + id + " Twitch:1234", 23);
        var plan = Data.PreviewForget(new("youtube", id, "viewer"), includeLinked: false);
        Assert.False(Data.Forget(plan).Incomplete);
        await _w.World.RestartAsync();
        await _w.ImportAsync();
        Assert.Empty(_w.Viewers.Waiting());
        Assert.Empty(_w.Links.Groups);
        Assert.Equal(23, _w.Own("twitch", "1234"));
        AssertNowhere(id);
    }

    [Fact]
    public async Task A_forgotten_viewer_comes_back_neither_by_undo_nor_by_a_new_import()
    {
        _w.Watch.SetMany([new("twitch", "123456", ViewerWorld.MarkerName, 30)]);
        var id = _w.Add("Twitch:123456 Kick:654321", 100, 10, note: ViewerWorld.Marker, excluded: true, name: ViewerWorld.MarkerName);
        _w.Add("Twitch:2", 5);
        await _w.ImportAsync();
        _w.Change(id, 200);
        await _w.ImportAsync();   // so the undo data holds an earlier state too

        var result = Data.Forget("twitch", "123456", ViewerWorld.MarkerName);
        Data.Forget("kick", "654321", ViewerWorld.MarkerName);
        Assert.False(result.Incomplete);
        AssertNowhere("123456", "654321", ViewerWorld.MarkerName, ViewerWorld.Marker);

        _w.Change(id, 300);
        var plan = await _w.PlanAsync();
        Assert.Contains(plan.Viewers!.LeftOut, l => l.Viewers == 1 && l.Why.Contains("erased", StringComparison.Ordinal));
        await _w.World.RestartAsync();
        await _w.Host.Import.UndoAsync();
        Assert.Equal((0, 0, 5), (_w.Own("twitch", "123456"), _w.Minutes("twitch", "123456"), _w.Own("twitch", "2")));
        await _w.ImportAsync();
        Assert.Equal((0, 0), (_w.Own("twitch", "123456"), _w.Own("kick", "654321")));
        Assert.Empty(_w.Links.Groups);
        AssertNowhere("123456", "654321", ViewerWorld.MarkerName, ViewerWorld.Marker);
    }

    [Fact]
    public async Task A_forgotten_viewer_leaves_the_waiting_list_and_gets_nothing_later()
    {
        var channel = ViewerWorld.Channel(1);
        _w.Add("YouTube:" + channel, 100, note: ViewerWorld.Marker, name: ViewerWorld.MarkerName);
        await _w.ImportAsync();
        Data.Forget("youtube", channel, "");
        Assert.Equal(0, _w.Viewers.WaitingCount);
        AssertNowhere(channel, ViewerWorld.MarkerName, ViewerWorld.Marker);
        await _w.ImportAsync();
        _w.Host.Get<UserRegistry>().Handle(Chat.Message("hi", "viewer", channel, "youtube"));
        await _w.Viewers.Giving;
        Assert.Equal((0, 0), (_w.Viewers.WaitingCount, _w.Own("youtube", channel)));
        Assert.False(await _w.Viewers.GiveAsync(Guid.NewGuid(), new("youtube", channel, "")));
    }

    [Fact]
    public async Task Undo_and_a_later_import_know_that_a_linked_account_took_the_points_over()
    {
        var channel = ViewerWorld.Channel(1);
        var id = _w.Add("YouTube:" + channel, 100, 10);
        _w.Watch.SetMany([new("youtube", channel, "viewer", 7), new("twitch", "5", "viewer", 3)]);
        await _w.Viewers.CheckYouTubeAsync(await _w.World.ReadAsync());
        await _w.ImportAsync();
        _w.Links.Link(new("twitch", "5", "viewer"), new("youtube", channel, "viewer"));
        _w.Earn("twitch", "5", 4);
        Assert.False(Data.Forget(Data.PreviewForget(new("youtube", channel, "viewer"), includeLinked: false)).Incomplete);
        Assert.Equal((104, 20), (_w.Own("twitch", "5"), _w.Minutes("twitch", "5")));
        AssertNowhere(channel);
        var variable = _w.Coins.VariableName;
        await _w.Host.Import.UndoAsync();
        Assert.Equal((4L, 10L), (_w.Variables.Get("twitch", "5", variable), _w.Minutes("twitch", "5")));
        Assert.NotEmpty(id);
    }

    [Fact]
    public async Task Before_the_first_import_only_a_protected_mark_is_kept()
    {
        _w.Watch.SetMany([new("twitch", "1", "viewer", 30)]);
        Data.Forget("twitch", "1", "viewer");
        var state = await File.ReadAllTextAsync(Path.Combine(_w.Host.Folder, Assert.Single(_w.Files)));
        Assert.DoesNotContain("twitch:", state);
        Assert.DoesNotContain("viewer", state);
        Assert.DoesNotContain(Convert.ToHexString(_w.Viewers.State.ErasureKey!), state, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_viewer_can_have_what_is_kept_about_them_and_nobody_else()
    {
        _w.Add("YouTube:" + ViewerWorld.Channel(1), 100, 9, note: ViewerWorld.Marker);
        _w.Add("YouTube:" + ViewerWorld.Channel(2), 77, note: "of somebody else");
        await _w.ImportAsync();
        var text = Data.Export("youtube", ViewerWorld.Channel(1), "").ToJsonString();
        Assert.Contains(ViewerWorld.Marker, text, StringComparison.Ordinal);
        Assert.DoesNotContain("somebody else", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task No_name_id_or_note_reaches_a_log_a_report_or_the_other_import_files()
    {
        _w.Add("Twitch:987654321 Kick:123454321", 100, 9, note: ViewerWorld.Marker, title: ViewerWorld.Marker, excluded: true, name: ViewerWorld.MarkerName);
        _w.Add("YouTube:" + ViewerWorld.Channel(1), 100, 9, note: ViewerWorld.Marker, name: ViewerWorld.MarkerName);
        var result = await _w.ImportAsync();
        _w.Host.Get<UserRegistry>().Handle(Chat.Message("hi", "x", ViewerWorld.Channel(1), "youtube"));
        await _w.Viewers.Giving;
        _w.Viewers.Written = step => { if (step == "minutes") throw new IOException(ViewerWorld.Marker); };
        _w.Change(_w.Source.Viewers[0].Id, 7);
        var error = await Record.ExceptionAsync(() => _w.ImportAsync());
        _w.Viewers.Written = null;
        await _w.Host.Import.UndoAsync();

        var said = new StringBuilder(error!.ToString());
        foreach (var entry in _w.Host.Log.Recent()) said.AppendLine(entry.Message).AppendLine(entry.ToString());
        said.Append(Cuebot.Core.Transfer.Profile.Reports.MoveReportText.Text(result.Plan.Report)).AppendJoin('\n', result.Plan.Items.Select(i => i.Name + i.Why + string.Join(' ', i.Notes)))
            .AppendJoin('\n', result.Plan.Tasks.Select(t => t.Text)).Append(result.Plan.Viewers).AppendJoin('\n', _w.Viewers.Waiting());
        foreach (var file in Directory.GetFiles(_w.Host.Folder, "import-*.json").Where(f => !Path.GetFileName(f).StartsWith("import-viewers", StringComparison.Ordinal))) said.Append(File.ReadAllText(file));
        foreach (var secret in new[] { ViewerWorld.Marker, ViewerWorld.MarkerName, "987654321", "123454321", ViewerWorld.Channel(1) }) Assert.DoesNotContain(secret, said.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Only_the_owner_of_the_computer_account_can_read_the_files()
    {
        if (OperatingSystem.IsWindows()) return;
        _w.Add("Twitch:1", 100);
        await _w.ImportAsync();
        Assert.Equal(2, _w.Files.Length);
        foreach (var file in _w.Files) Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(Path.Combine(_w.Host.Folder, file)));
    }

    public ValueTask DisposeAsync() => _w.DisposeAsync();
}
