using Cuebot.Core.Commands;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Users;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ViewerRepeatTests : IAsyncDisposable
{
    private readonly ViewerWorld _w = new();

    [Fact]
    public async Task Ambiguous_channels_expire_even_when_there_is_no_automatic_match()
    {
        _w.Add("Twitch:1 YouTube:" + ViewerWorld.Channel(3), 10, active: 90);
        _w.Add("Twitch:1 YouTube:" + ViewerWorld.Channel(4), 5, active: 90);
        await _w.ImportAsync();
        Assert.Equal(3, Assert.Single(_w.Viewers.Waiting()).Accounts.Count);
        await _w.World.RestartAsync();   // change the limit before the waiting list starts listening
        _w.Host.Get<Cuebot.Core.Users.YouTube.YouTubeViewerKeeper>().UpdateSettings(true, 1);
        await _w.Viewers.ContinueAsync();
        var waiting = Assert.Single(_w.Viewers.Waiting());
        Assert.Equal("twitch", Assert.Single(waiting.Accounts).Platform);
        Assert.Equal(15, waiting.Points["Coins"]);
        Assert.Empty(_w.YouTube.Calls);
    }

    [Fact]
    public async Task Very_long_titles_and_notes_are_counted_and_fit_the_editor()
    {
        const string codes = "$username %userName% <b>~secret~</b>";
        _w.Add("Twitch:5", 7, title: codes + new string('Y', 300), note: codes + new string('X', 21_000));
        var result = await _w.ImportAsync();
        var saved = _w.Notes.Get("twitch", "5")!;
        Assert.StartsWith(codes, saved.Title);
        Assert.StartsWith(codes, saved.Note);
        Assert.Equal(ViewerNotes.LongestTitle, saved.Title.Length);
        Assert.Equal(ViewerNotes.LongestNote, saved.Note.Length);
        Assert.Contains(result.Plan.Report.Notes, line => line.Contains("1 viewer with a long title or note"));
    }

    [Fact]
    public async Task Two_old_channels_do_not_escape_the_age_limit_by_sharing_an_account()
    {
        _w.Add("Twitch:1 YouTube:" + ViewerWorld.Channel(3), 10, active: 400);
        _w.Add("Twitch:1 YouTube:" + ViewerWorld.Channel(4), 5, active: 400);
        await _w.ImportAsync();
        Assert.Equal(15, _w.Own("twitch", "1"));
        Assert.Empty(_w.Viewers.Waiting());
        Assert.Empty(_w.Links.Groups);
        Assert.Empty(_w.YouTube.Calls);
    }

    [Fact]
    public async Task An_imported_link_cannot_pass_a_command_requirement_on_another_account()
    {
        _w.Watch.UpdateSettings(s => s.RegularHours = 1);
        _w.Source.Json["Currency"]![SourceFixture.Coins]!["Ranks"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["Name"] = "Gold", ["Amount"] = 50 });
        _w.Add("Twitch:1 Kick:9", 100, 70);
        await _w.ImportAsync();
        await _w.World.RestartAsync();
        Assert.Equal(100, _w.Wallet("kick", "9"));
        Assert.Equal(70, _w.Watch.Get("kick", "9").Minutes);
        var ranks = (ICommandRanks)_w.Host.Points;
        Assert.True(ranks.Meets("twitch", "1", _w.Coins.Name, "Gold", RankComparison.AtLeast));
        Assert.False(ranks.Meets("kick", "9", _w.Coins.Name, "Gold", RankComparison.AtLeast));
        var groups = _w.Host.Get<GroupStore>();
        Assert.True(_w.Watch.IsInRegularsGroup(groups, "@Regulars", "twitch", "1", "viewer"));
        Assert.False(_w.Watch.IsInRegularsGroup(groups, "@Regulars", "kick", "9", "viewer"));
        await _w.Host.Import.UndoAsync();
        Assert.Empty(_w.Links.Groups);
    }

    [Fact]
    public async Task The_report_counts_viewer_details_that_have_no_destination()
    {
        _w.Add("Twitch:1 Trovo:8", 7, name: ViewerWorld.MarkerName);
        var row = _w.Source.Viewers[0];
        var json = System.Text.Json.Nodes.JsonNode.Parse((string)row.Data!)!;
        json["TotalChatMessageSent"] = 16;
        json["EntranceCommandID"] = Guid.NewGuid().ToString();
        _w.Source.Viewers[0] = row with { Data = json.ToJsonString() };
        var report = MoveReportBuilder.Build(await _w.World.ReadAsync());
        Assert.Contains(report.Notes, line => line.Contains("1 viewer with old statistics"));
        Assert.Contains(report.Notes, line => line.Contains("1 viewer with personal commands"));
        Assert.Contains(report.Notes, line => line.Contains("1 extra account"));
        Assert.DoesNotContain(report.Notes, line => line.Contains(ViewerWorld.MarkerName));
    }

    [Fact]
    public async Task A_changed_platform_id_cannot_restore_an_erased_source_row()
    {
        var id = _w.Add("Twitch:1", 25, note: ViewerWorld.Marker);
        await _w.ImportAsync();
        _w.Host.Get<ViewerData>().Forget("twitch", "1", "viewer");
        _w.Source.Viewers.Clear();
        _w.Add("Kick:77", 25, note: ViewerWorld.Marker, id: id);
        await _w.ImportAsync();
        Assert.Empty(_w.Notes.List());
        Assert.Equal(0, _w.Own("kick", "77"));
    }

    [Fact]
    public async Task A_canceled_request_uses_its_share_of_the_daily_limit()
    {
        var service = _w.Host.Get<Cuebot.Core.Users.YouTube.YouTubeViewerKeeper>();
        _w.YouTube.Answer = (_, _) => throw new OperationCanceledException();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.CheckNewAsync([(ViewerWorld.Channel(1), null)], 1));
        _w.YouTube.Answer = null;
        var result = await service.CheckNewAsync(Enumerable.Range(1, 3000).Select(i => (ViewerWorld.Channel(i), (DateTimeOffset?)null)).ToArray(), 60);
        Assert.Equal(59, result.Units);
    }

    [Fact]
    public async Task When_a_match_becomes_unclear_the_old_credit_cannot_be_claimed_twice()
    {
        _w.Add("Twitch:1 Kick:9", 40, 4);
        await _w.ImportAsync();
        _w.Earn("twitch", "1", 7);
        _w.Add("Twitch:2 Kick:9", 20, 2);
        await _w.ImportAsync();
        var waiting = Assert.Single(_w.Viewers.Waiting());
        Assert.Equal((0, 0), (_w.Own("twitch", "1"), _w.Minutes("twitch", "1")));
        Assert.True(await _w.Viewers.GiveAsync(waiting.Id, new("twitch", "2", "viewer")));
        Assert.Equal((60, 6), (_w.Own("twitch", "2"), _w.Minutes("twitch", "2")));
        await _w.World.RestartAsync();
        await _w.Host.Import.UndoAsync();
        Assert.Equal((47, 4), (_w.Own("twitch", "1"), _w.Minutes("twitch", "1")));
        Assert.Equal(0, _w.Own("twitch", "2"));
    }

    [Fact]
    public async Task Two_processes_cannot_give_the_same_waiting_balance_to_different_accounts()
    {
        _w.Add("Twitch:", 43);
        await _w.ImportAsync();
        var second = _w.World.Open("cuebot").Get<ImportedViewers>();
        var claim = Assert.Single(second.Waiting()).Id;
        Assert.True(await _w.Viewers.GiveAsync(claim, new("twitch", "1", "a")));
        Assert.False(await second.GiveAsync(claim, new("twitch", "2", "b")));
        await _w.World.RestartAsync();
        Assert.Equal((43, 0), (_w.Own("twitch", "1"), _w.Own("twitch", "2")));
    }

    [Fact]
    public async Task A_confirmed_match_stays_forgotten_even_when_the_source_only_has_a_name()
    {
        _w.Add("Twitch:", 43, note: ViewerWorld.Marker);
        await _w.ImportAsync();
        var claim = Assert.Single(_w.Viewers.Waiting()).Id;
        Assert.True(await _w.Viewers.GiveAsync(claim, new("twitch", "1", "viewer")));
        Assert.False(_w.Host.Get<ViewerData>().Forget("twitch", "1", "viewer").Incomplete);
        await _w.World.RestartAsync();
        _w.Add("Kick:72", 1);   // a newer backup changes the viewer list
        await _w.ImportAsync();
        Assert.Empty(_w.Viewers.Waiting());
        Assert.False(await _w.Viewers.GiveAsync(claim, new("twitch", "2", "b")));
    }

    [Fact]
    public async Task Forget_before_the_first_move_blocks_later_imports()
    {
        _w.Add("Twitch:1 Kick:2", 43, 5, note: ViewerWorld.Marker);
        _w.Host.Get<ViewerData>().Forget("twitch", "1", "viewer");
        await _w.World.RestartAsync();
        await _w.ImportAsync();
        Assert.Empty(_w.Links.Groups);
        Assert.Empty(_w.Notes.List());
        Assert.Equal((0, 0), (_w.Own("twitch", "1"), _w.Own("kick", "2")));
    }

    [Fact]
    public async Task A_manual_match_cannot_bypass_a_channel_check_or_accept_a_path()
    {
        _w.Add("Twitch:", 43);
        await _w.ImportAsync();
        var claim = Assert.Single(_w.Viewers.Waiting()).Id;
        Assert.False(await _w.Viewers.GiveAsync(claim, new("twitch", "../4", "a")));
        Assert.False(await _w.Viewers.GiveAsync(claim, new("youtube", ViewerWorld.Channel(1), "a")));
        Assert.NotEmpty(_w.Viewers.Waiting());
    }

    [Fact]
    public async Task Reverting_the_source_number_is_an_import_not_an_undo()
    {
        var id = _w.Add("Twitch:1", 40);
        await _w.ImportAsync();
        _w.Earn("twitch", "1", 7);
        _w.Change(id, 20);
        await _w.ImportAsync();
        _w.Change(id, 40);
        await _w.ImportAsync();
        Assert.Equal(40, _w.Own("twitch", "1"));
    }

    [Fact]
    public async Task New_backups_keep_one_credit_per_person_in_any_row_order()
    {
        var random = new Random(2381);
        var rows = Enumerable.Range(1, 18).Select(i => _w.Add($"Twitch:{i} Kick:{i + 50}", i, i, name: "same")).ToArray();
        for (var round = 0; round < 5; round++)
        {
            var expected = new long[rows.Length];
            for (var i = 0; i < rows.Length; i++)
            {
                _w.Change(rows[i], expected[i] = random.Next(100), i);
                if (round != 0) _w.Earn("kick", (i + 51).ToString(), random.Next(1, 10));
            }
            random.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_w.Source.Viewers));
            var plan = await _w.PlanAsync();
            await _w.Host.Import.ApplyAsync(plan);
            await _w.World.RestartAsync();
            Assert.Equal(expected.Sum(), plan.Viewers!.Points.Single().Written);
            for (var i = 0; i < rows.Length; i++)
            {
                Assert.Equal(expected[i], _w.Own("twitch", (i + 1).ToString()));
                Assert.Equal(0, _w.Own("kick", (i + 51).ToString()));
            }
            Assert.False((await _w.PlanAsync()).HasChanges);
        }
    }

    [Fact]
    public async Task Damaged_rows_with_the_same_source_id_have_separate_claims()
    {
        _w.Add("Twitch:", 12, name: "first");
        _w.Source.Viewers.Add((Guid.NewGuid().ToString(), null, ((string)_w.Source.Viewers[0].Data!).Replace("first", "second")));
        await _w.ImportAsync();
        var waiting = _w.Viewers.Waiting();
        Assert.Equal(2, waiting.Count);
        Assert.NotEqual(waiting[0].Id, waiting[1].Id);
        Assert.True(await _w.Viewers.GiveAsync(waiting[0].Id, new("kick", "5", "first")));
        Assert.True(await _w.Viewers.GiveAsync(waiting[1].Id, new("kick", "6", "second")));
        await _w.ImportAsync();
        Assert.Equal((12, 12), (_w.Own("kick", "5"), _w.Own("kick", "6")));
    }

    [Fact]
    public async Task A_profile_switch_at_the_viewer_write_rolls_the_import_back()
    {
        _w.Add("Twitch:12", 55);
        var profile = "original";
        _w.Host.Import.ActiveProfile = () => (profile, false);
        _w.Viewers.Written = step => { if (step == "points") profile = "second"; };
        await Assert.ThrowsAsync<ImportProfileChangedException>(() => _w.ImportAsync());
        Assert.Empty(_w.Host.Points.Currencies.Where(c => c.Imported is not null).ToArray());
        Assert.Empty(_w.Variables.ValuesOf("coins"));
    }

    [Fact]
    public async Task A_later_setup_import_after_switching_does_not_turn_earning_on_for_excluded_people()
    {
        _w.Add("Twitch:1", 20, 30, excluded: true);
        await _w.ImportAsync();
        _w.Viewers.SetSwitched(true);
        _w.Source.Json["Currency"]![SourceFixture.Coins]!["OnFollowBonus"] = 17;
        await _w.ImportAsync();
        Assert.Equal(["Excluded"], _w.Coins.IgnoredGroups);
        Assert.Empty(_w.Watch.Leaderboard(5));
    }

    [Fact]
    public async Task An_export_includes_the_saved_credit_for_this_account_only()
    {
        _w.Add("Twitch:1", 43, 18, note: "private A");
        _w.Add("Kick:1", 75, 6, note: "private B");
        await _w.ImportAsync();
        var data = _w.Host.Get<ViewerData>().Export("twitch", "1", "viewer");
        var account = data["viewers from another bot"]!["beforeTheImport"]![0]!;
        Assert.Equal(43L, account["pointsAtLastImport"]!["Coins"]!.GetValue<long>());
        Assert.Equal(18L, account["minutesAtLastImport"]!.GetValue<long>());
        Assert.Contains("private A", data.ToJsonString());
        Assert.DoesNotContain("private B", data.ToJsonString());
    }

    [Fact]
    public async Task When_the_same_source_row_moves_the_old_account_keeps_only_its_start()
    {
        var id = _w.Add("Twitch:1", 90, 14);
        _w.Watch.SetMany([new("twitch", "1", "first", 7)]);
        await _w.ImportAsync();
        _w.Source.Viewers.Clear();
        _w.Add("Kick:7", 95, 21, id: id);
        await _w.ImportAsync();
        await _w.World.RestartAsync();
        Assert.Equal((0, 7), (_w.Own("twitch", "1"), _w.Minutes("twitch", "1")));
        Assert.Equal((95, 21), (_w.Own("kick", "7"), _w.Minutes("kick", "7")));
        await _w.Host.Import.UndoAsync();
        Assert.Equal((90, 21), (_w.Own("twitch", "1"), _w.Minutes("twitch", "1")));
    }

    public ValueTask DisposeAsync() => _w.DisposeAsync();
}
