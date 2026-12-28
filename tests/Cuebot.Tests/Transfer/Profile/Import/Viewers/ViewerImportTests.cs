using System.Text.Json.Nodes;
using Cuebot.Core.Points;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Users;

namespace Cuebot.Tests.Transfer.Profile.Import;

public sealed class ViewerImportTests : IAsyncDisposable
{
    private readonly ViewerWorld _w = new();

    [Fact]
    public async Task Balances_and_minutes_come_over_and_stay_after_a_restart()
    {
        _w.Add("Twitch:1", 500, 90);
        _w.Add("Kick:2", 7, 5);
        await _w.ImportAsync();
        await _w.World.RestartAsync();
        Assert.Equal((500, 90), (_w.Own("twitch", "1"), _w.Minutes("twitch", "1")));
        Assert.Equal((7, 5), (_w.Own("kick", "2"), _w.Minutes("kick", "2")));
    }

    [Fact]
    public async Task All_entries_of_a_person_are_added_up_and_written_to_one_account()
    {
        _w.Add("Twitch:1 Kick:9", 100, 10);
        _w.Add("Twitch:1", 20, 2);
        _w.Add("Kick:9", 3, 1);
        await _w.ImportAsync();
        Assert.Equal((123, 0), (_w.Own("twitch", "1"), _w.Own("kick", "9")));
        Assert.Equal(123, _w.Wallet("kick", "9"));
        Assert.Equal((13, 0), (_w.Minutes("twitch", "1"), _w.Minutes("kick", "9")));
    }

    [Fact]
    public async Task Importing_twice_changes_nothing()
    {
        _w.Add("Twitch:1 Kick:9", 100, 10, note: "nice", title: "Knight", excluded: true);
        _w.Add("YouTube:" + ViewerWorld.Channel(1), 5, 5);
        _w.Add("Twitch:", 4, 4);
        await _w.ImportAsync();
        var before = _w.State();
        var again = await _w.ImportAsync();
        Assert.False(again.Plan.HasChanges);
        Assert.Equal(before, _w.State());
        await _w.World.RestartAsync();
        Assert.False((await _w.PlanAsync()).HasChanges);
    }

    [Fact]
    public async Task A_newer_backup_gives_the_number_before_the_first_import_plus_its_own()
    {
        var id = _w.Add("Twitch:1", 100, 60);
        var other = _w.Add("Twitch:2", 40, 0);
        // The viewer has minutes, live and offline, in Cuebot already.
        _w.Watch.SetMany([new("twitch", "1", "viewer", 30, 8)]);
        await _w.ImportAsync();
        Assert.Equal((100, 90), (_w.Own("twitch", "1"), _w.Minutes("twitch", "1")));

        _w.Earn("twitch", "1", 25);
        _w.Earn("twitch", "2", -15);
        _w.Watch.Add("twitch", "1", "viewer", 5);
        _w.Change(id, 70, 61);   // spent some there, watched one more minute
        _w.Change(other, 45);
        var plan = await _w.PlanAsync();
        Assert.Equal(2, plan.Viewers!.ChangedInCuebot);
        await _w.ImportAsync();
        Assert.Equal((70, 91), (_w.Own("twitch", "1"), _w.Minutes("twitch", "1")));
        Assert.Equal(45, _w.Own("twitch", "2"));
        Assert.Equal(8, _w.Watch.SavedFor("twitch", "1")!.OfflineMinutes);
    }

    [Fact]
    public async Task Points_the_viewer_had_before_the_first_import_of_viewers_stay()
    {
        var id = _w.Add("Twitch:1", 100);
        await _w.ImportAsync(new() { Leave = new HashSet<SourceId> { ViewerImport.All } });
        _w.Earn("twitch", "1", 11);
        await _w.ImportAsync();
        Assert.Equal(111, _w.Own("twitch", "1"));
        _w.Change(id, 50);
        await _w.ImportAsync();
        Assert.Equal(61, _w.Own("twitch", "1"));
    }

    [Fact]
    public async Task The_same_backup_puts_numbers_back_that_changed_in_Cuebot()
    {
        _w.Add("Twitch:1", 100);
        await _w.ImportAsync();
        _w.Earn("twitch", "1", 5);
        var plan = await _w.PlanAsync();
        Assert.Equal((true, 1), (plan.HasChanges, plan.Viewers!.ChangedInCuebot));
        await _w.ImportAsync();
        Assert.Equal(100, _w.Own("twitch", "1"));
        Assert.False((await _w.PlanAsync()).HasChanges);
    }

    [Fact]
    public async Task After_switching_the_numbers_stay_and_undo_still_works()
    {
        var id = _w.Add("Twitch:1", 100);
        await _w.ImportAsync();
        _w.Viewers.SetSwitched(true);
        _w.Earn("twitch", "1", 5);
        _w.Change(id, 900);
        var plan = await _w.PlanAsync();
        Assert.False(plan.HasChanges);
        Assert.Contains(plan.Items, i => i.Group == MoveGroup.Viewers && i.Status == ProfileImportStatus.Skipped && i.Why.Contains("switched", StringComparison.Ordinal));
        await _w.World.RestartAsync();
        Assert.NotNull(_w.Viewers.Switched);
        Assert.Contains("1 viewer earned", Assert.Single(_w.Host.Import.PreviewUndo()!.Lost), StringComparison.Ordinal);
        var variable = _w.Coins.VariableName;
        await _w.Host.Import.UndoAsync();
        Assert.Null(_w.Variables.Get("twitch", "1", variable));
        Assert.Null(_w.Viewers.Switched);
    }

    [Fact]
    public async Task Import_and_undo_wait_while_a_chat_game_holds_points()
    {
        _w.Add("Twitch:1", 100);
        await _w.ImportAsync();
        var coins = _w.Coins.VariableName;
        var points = _w.Host.Get<PointsService>();
        points.WithGameLock(() => _w.Variables.CommitBets([new(Guid.NewGuid(), "twitch", "1", coins, 40)], [("twitch", "1", null, coins, 60)]));
        var undo = await Assert.ThrowsAsync<ImportFailedException>(() => _w.Host.Import.UndoAsync());
        Assert.True(undo.RolledBack);
        _w.Add("Twitch:2", 5);
        await Assert.ThrowsAsync<ImportFailedException>(() => _w.ImportAsync());
        points.WithGameLock(() => _w.Variables.CommitBets([], [("twitch", "1", null, coins, 100)]));
        await _w.Host.Import.UndoAsync();
        Assert.Null(_w.Variables.Get("twitch", "1", coins));
    }

    [Fact]
    public async Task Undo_restores_the_exact_start()
    {
        _w.Watch.SetMany([new("twitch", "1", "viewer", 30, 8)]);
        _w.Links.Link(new("twitch", "50", "a"), new("kick", "51", "b"));
        _w.Notes.Set("twitch", "7", "viewer", "", "mine");
        _w.Host.Get<GroupStore>().Add("Excluded");
        var before = _w.State();
        var id = _w.Add("Twitch:1 Kick:9", 100, 10, note: "nice", excluded: true);
        _w.Add("Twitch:50", 1, 1);
        _w.Add("Twitch:7", 0, 0, note: "theirs");
        await _w.ImportAsync();
        Assert.Contains(_w.Host.Get<GroupStore>().UsersIn("Excluded (2)"), u => u.UserId == "9");
        Assert.Equal("mine", _w.Notes.Get("twitch", "7")!.Note);
        Assert.Equal("nice", _w.Notes.Get("kick", "9")!.Note);
        await _w.World.RestartAsync();
        Assert.NotNull(await _w.Host.Import.UndoAsync());
        Assert.Equal(before, _w.State());
        await _w.World.RestartAsync();
        Assert.Equal(before, _w.State());
        Assert.Equal(["import-viewers.json"], _w.Files);

        // And it can come again.
        await _w.ImportAsync();
        Assert.Equal((100, 40), (_w.Own("twitch", "1"), _w.Minutes("twitch", "1")));
        Assert.NotNull(id);
    }

    [Fact]
    public async Task Undo_takes_back_only_the_last_import()
    {
        var id = _w.Add("Twitch:1", 100);
        await _w.ImportAsync();
        _w.Earn("twitch", "1", 5);
        _w.Change(id, 300);
        await _w.ImportAsync();
        await _w.Host.Import.UndoAsync();
        Assert.Equal(105, _w.Own("twitch", "1"));
        await _w.ImportAsync();
        Assert.Equal(300, _w.Own("twitch", "1"));
    }

    [Fact]
    public async Task An_older_file_and_one_without_a_date_ask_first()
    {
        var id = _w.Add("Twitch:1", 100);
        await _w.ImportAsync();
        _w.Change(id, 50);
        File.SetLastWriteTimeUtc(_w.Source.SettingsPath, DateTime.UtcNow.AddDays(-3));
        _w.Source.Write();
        File.SetLastWriteTimeUtc(_w.Source.SettingsPath, DateTime.UtcNow.AddDays(-3));
        File.SetLastWriteTimeUtc(_w.Source.DatabasePath, DateTime.UtcNow.AddDays(-3));
        using var older = await _w.Source.Reader().ReadAsync(_w.Source.SettingsPath);
        var plan = _w.Host.Import.Planner.Plan(older);
        Assert.False(plan.HasChanges);
        Assert.Contains(plan.Items, i => i.Group == MoveGroup.Viewers && i.Why.Contains("older", StringComparison.Ordinal));
        await _w.Host.ImportAsync(older, new() { TakeBackupVersion = new HashSet<SourceId> { ViewerImport.All } });
        Assert.Equal(50, _w.Own("twitch", "1"));
    }

    [Fact]
    public async Task Links_come_from_one_entry_with_two_accounts_and_are_made_once()
    {
        _w.Add("Twitch:1 Kick:9", 100);
        _w.Links.Link(new("twitch", "3", "c"), new("kick", "4", "d"));
        _w.Add("Twitch:3 Kick:5", 10);   // the streamer linked this one to somebody else
        var plan = await _w.PlanAsync();
        Assert.Equal((1, 1), (plan.Viewers!.Links, plan.Viewers.LinksKept));
        await _w.ImportAsync();
        Assert.True(_w.Links.IsLinked("kick", "9"));
        Assert.False(_w.Links.IsLinked("kick", "5"));
        Assert.Equal((10, 10), (_w.Wallet("twitch", "3"), _w.Wallet("kick", "4")));
        // Only points and watch time are shared. Nobody becomes "the same person" for bans, notes of moderators or roles.
        Assert.False(File.Exists(Path.Combine(_w.Host.Folder, "identity-links.json")));

        _w.Links.Unlink("kick", "9");
        await _w.ImportAsync();
        Assert.False(_w.Links.IsLinked("kick", "9"));
    }

    [Fact]
    public async Task Notes_the_streamer_changed_stay_and_others_follow_the_backup()
    {
        var id = _w.Add("Twitch:1", note: "one");
        var second = _w.Add("Twitch:2", note: "two");
        await _w.ImportAsync();
        _w.Notes.Set("twitch", "1", "viewer", "", "my own");
        foreach (var viewer in new[] { id, second })
        {
            var at = _w.Source.Viewers.FindIndex(v => v.Id == viewer);
            _w.Source.Viewers[at] = _w.Source.Viewers[at] with { Data = ((string)_w.Source.Viewers[at].Data!).Replace("\"Notes\":\"", "\"Notes\":\"new ", StringComparison.Ordinal) };
        }
        await _w.ImportAsync();
        Assert.Equal(("my own", "new two"), (_w.Notes.Get("twitch", "1")!.Note, _w.Notes.Get("twitch", "2")!.Note));
    }

    [Fact]
    public async Task Notes_can_be_left_out()
    {
        _w.Add("Twitch:1", 5, note: "one");
        _w.Add("Twitch:", 5, note: ViewerWorld.Marker);
        var plan = (await _w.ImportAsync(new() { LeaveViewerNotes = true })).Plan;
        Assert.DoesNotContain(plan.Items.SelectMany(i => i.Reasons), r => r.Text.Contains("notes and linked accounts come over", StringComparison.Ordinal));
        Assert.Contains(plan.Report.Notes, n => n.Contains("left out viewer notes and titles", StringComparison.Ordinal));
        Assert.Null(_w.Notes.Get("twitch", "1"));
        Assert.DoesNotContain(ViewerWorld.Marker, await File.ReadAllTextAsync(Path.Combine(_w.Host.Folder, "import-viewers.json")), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Excluded_viewers_earn_nothing_in_Cuebot_either()
    {
        _w.Add("Twitch:1", 5, excluded: true);
        await _w.ImportAsync();
        Assert.Equal(["Excluded"], _w.Coins.IgnoredGroups!);
        Assert.Contains("Excluded", _w.Watch.Settings.IgnoredGroups);
        Assert.Equal(5, _w.Own("twitch", "1"));
        // Taken out by the streamer, they stay out.
        _w.Host.Get<GroupStore>().RemoveUser("Excluded", "twitch", "1", "viewer");
        await _w.ImportAsync();
        Assert.Empty(_w.Host.Get<GroupStore>().UsersIn("Excluded"));
    }

    [Fact]
    public async Task Nothing_fires_ranks_up_or_earns_because_of_an_import()
    {
        _w.Watch.UpdateSettings(s => s.RegularHours = 1);
        _w.Source.Json["Currency"]![SourceFixture.Coins]!["Ranks"] = new System.Text.Json.Nodes.JsonArray(new System.Text.Json.Nodes.JsonObject { ["Name"] = "Gold", ["Amount"] = 50 });
        _w.Add("Twitch:1", 500, 9000);
        var events = new List<string>();
        using var _ = _w.Host.Bus.Subscribe(e => { lock (events) events.Add(e.Type); });
        var changes = 0;
        _w.Host.Points.Changed += _ => changes++;
        await _w.ImportAsync();
        Assert.Empty(events);
        Assert.Equal(0, changes);
        Assert.True(_w.Watch.IsRegular("twitch", "1"));
    }

    [Fact]
    public async Task The_plan_explains_every_point_and_minute()
    {
        const string gone = "c0000000-0000-4000-8000-0000000000ff";
        _w.Add("Twitch:1 Kick:9", 100, 10);
        _w.Add("Twitch:1", 20, 2);
        _w.Add("Twitch:", 3, 3);
        _w.Add("Trovo:77", 4, 4);
        _w.Add("YouTube:" + ViewerWorld.Channel(1), 5, 5);
        _w.Add("YouTube:" + ViewerWorld.Channel(2), 6, 6, active: 800);
        _w.Add("", 7, 7);
        _w.Add("Twitch:20", -8, 1);
        _w.Add("Twitch:21", ViewerPeople.MostPoints + 1, ViewerPeople.MostMinutes + 1);
        _w.Add("Twitch:22", 9, 9);
        var stray = _w.Source.Viewers.Count - 1;
        _w.Source.Viewers[stray] = _w.Source.Viewers[stray] with { Data = ((string)_w.Source.Viewers[stray].Data!).Replace("\"CurrencyAmounts\":{", $"\"CurrencyAmounts\":{{\"{gone}\":12,", StringComparison.Ordinal) };

        var source = await _w.World.ReadAsync();
        var plan = _w.Host.Import.Planner.Plan(source);
        var preview = plan.Viewers!;
        var coins = preview.Points.Single(p => p.Name == "Coins");
        Assert.Equal(source.Report.Sums.Single(s => s.Id.ToString() == SourceFixture.Coins).Total, (long)coins.Source);
        foreach (var sum in preview.Points.Append(preview.Minutes)) Assert.Equal(sum.Source, sum.Written + sum.Waiting + sum.LeftOut.Sum(l => l.Sum));
        Assert.Equal((129, 19), ((long)coins.Written, (long)coins.Waiting));
        Assert.Equal([-8m, 6m, ViewerPeople.MostPoints + 1], coins.LeftOut.Select(l => l.Sum).Order());
        Assert.Equal(12, preview.Points.Single(p => p.Name != "Coins").Source);
        Assert.Equal(source.Viewers.Count, preview.Entries);
        Assert.Equal(preview.Entries, preview.Written + preview.Merged + preview.Waiting.Sum(w => w.Viewers) + preview.LeftOut.Sum(l => l.Viewers));
        Assert.Equal((4, 1), (preview.Written, preview.Merged));

        await _w.Host.ImportAsync(source);
        await _w.World.RestartAsync();
        Assert.Equal(coins.Written, _w.Variables.ExactValues(_w.Coins.VariableName).Values.Sum(v => (decimal)(long)v.Value!));
        Assert.Equal(preview.Minutes.Written, _w.Watch.ExactMinutes().Values.Sum(m => (decimal)m.Minutes));
        Assert.Equal(coins.Waiting, _w.Viewers.Waiting().Sum(w => (decimal)w.Points.GetValueOrDefault("Coins")));
        Assert.Equal(preview.Minutes.Waiting, _w.Viewers.Waiting().Sum(w => (decimal)w.Minutes));
        // Report and import count the same.
        var viewers = plan.Items.Where(i => i.Group == MoveGroup.Viewers).GroupBy(i => (i.Name, i.Outcome)).ToDictionary(g => g.Key, g => g.Sum(i => i.Count));
        Assert.Equal(plan.Report.Items.Where(i => i.Group == MoveGroup.Viewers).ToDictionary(i => (i.Name, i.Outcome), i => i.Count).OrderBy(i => i.Key.Name), viewers.OrderBy(i => i.Key.Name));
    }

    [Fact]
    public async Task An_account_without_id_and_name_is_told_and_given_to_nobody()
    {
        _w.Add("Twitch:1", 100, 10);
        var data = JsonNode.Parse((string)_w.Source.Viewers[0].Data!)!;
        data["PlatformData"]!["Kick"] = new JsonObject { ["Platform"] = 7, ["DisplayName"] = ViewerWorld.MarkerName, ["Roles"] = new JsonArray(800), ["FollowDate"] = ViewerWorld.Ago(30) };
        _w.Source.Viewers[0] = _w.Source.Viewers[0] with { Data = data.ToJsonString() };

        var plan = (await _w.ImportAsync()).Plan;

        const string note = "1 account without ID or name could not be used.";
        Assert.Contains(note, MoveReportText.Text(plan.Report), StringComparison.Ordinal);
        Assert.Contains(note, MoveReportText.Html(plan.Report), StringComparison.Ordinal);
        foreach (var text in new[] { MoveReportText.Text(plan.Report), MoveReportText.Html(plan.Report), MoveReportText.Anonymous(plan.Report), _w.State(), string.Join('\n', _w.Files.Select(f => ImportWorld.ReadShared(Path.Combine(_w.Host.Folder, f)))) })
            Assert.DoesNotContain(ViewerWorld.MarkerName, text, StringComparison.Ordinal);
        Assert.Equal((100, 10), (_w.Own("twitch", "1"), _w.Minutes("twitch", "1")));
        Assert.Equal((0, 0), (_w.Links.Groups.Count, _w.Viewers.Waiting().Count));
        Assert.Equal(1, plan.Viewers!.Written);
        Assert.False((await _w.PlanAsync()).HasChanges);
    }

    public ValueTask DisposeAsync() => _w.DisposeAsync();
}
