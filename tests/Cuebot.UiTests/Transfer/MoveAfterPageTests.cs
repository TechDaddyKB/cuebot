using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Cuebot.App.ViewModels.Transfer;
using Cuebot.Core.Actions;
using Cuebot.Core.Points;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Users.YouTube;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.UiTests.Transfer;

/// <summary>After an import: to do, to approve, switching, undo, finish, and the viewers who wait.</summary>
public sealed class MoveAfterPageTests : IAsyncDisposable
{
    private readonly FakeYouTube _youTube = new();
    private readonly MovePage _p;

    public MoveAfterPageTests() => _p = new(s => s.AddSingleton<IYouTubeChannelLookup>(_youTube));
    public ValueTask DisposeAsync() => _p.DisposeAsync();

    private sealed class FakeYouTube : IYouTubeChannelLookup
    {
        public string AccountId => "UCowner";
        public bool IsSignedIn { get; set; } = true;
        public DateTimeOffset QuotaResetsAt => DateTimeOffset.UtcNow.AddHours(1);
        public string? WhyNot() => IsSignedIn ? null : "Cuebot is not signed in to YouTube.";
        public Task<YouTubeChannelAnswer> AskAsync(IReadOnlyList<string> channelIds, CancellationToken ct) => throw new InvalidOperationException("private-marker");
    }

    private sealed class Clock(TimeSpan ahead) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + ahead;
    }

    private long Coins(string id) => _p.Get<PointsService>().Get("twitch", id, _p.Get<PointsService>().Currencies.Single(c => c.Imported?.Code == "coins").Name);

    [AvaloniaFact]
    public async Task Ticks_and_the_whole_page_are_still_there_after_a_restart()
    {
        _p.Chat("horn", "", null, Cuebot.Tests.Transfer.Profile.SourceFixture.Step("SoundActionModel", 6, new() { ["ActionType"] = 0, ["FilePath"] = "C:\\Sounds\\horn.mp3" }));
        await _p.ImportAsync();
        var task = _p.After.ToDo[0];
        var open = _p.After.ToDo.Count(t => !t.Done);
        task.Done = true;
        Assert.Equal(open - 1 == 0 ? "All done" : open == 2 ? "1 thing left" : $"{open - 1} things left", _p.After.ToDoText);

        await _p.RestartAsync();
        await _p.Vm.RefreshAsync();
        Assert.True(_p.After.HasImport);
        Assert.Contains("Imported on ", _p.After.Summary);
        await _p.Vm.ShowAfterCommand.ExecuteAsync(null);
        Assert.True(_p.Vm.IsAfter);
        Assert.False(_p.After.HasResult);
        Assert.True(_p.After.ToDo.Single(t => t.Text == task.Text).Done);
        _p.After.NewBackupCommand.Execute(null);
        Assert.True(_p.Vm.IsStart);
    }

    [AvaloniaFact]
    public async Task Without_an_import_there_is_nothing_to_look_after()
    {
        await _p.Vm.RefreshAsync();
        Assert.False(_p.After.HasImport);
        Assert.False(_p.After.HasEnd);
        Assert.False(_p.After.ShowsSwitch);
    }

    [AvaloniaFact]
    public async Task Imported_actions_are_opened_approved_and_then_switched_on()
    {
        _p.Chat("hello");
        _p.Chat("other");
        await _p.ImportAsync();
        Assert.Equal(["hello", "other"], _p.After.ToApprove.Select(a => a.Name));
        Assert.False(_p.After.HasReady);
        Guid? opened = null;
        _p.After.ActionRequested += id => opened = id;
        _p.After.ToApprove[0].OpenCommand.Execute(null);
        var action = _p.Profile.Profile.Actions.Single(a => a.Name == "hello");
        Assert.Equal(action.Id, opened);

        StepApproval.Approve(action, []);
        _p.Profile.NotifyChanged();
        await _p.Vm.RefreshAsync();
        Assert.Equal("other", Assert.Single(_p.After.ToApprove).Name);
        Assert.True(_p.After.HasReady);
        await _p.RestartAsync();
        await _p.Vm.RefreshAsync();
        Assert.Equal(2, _p.After.ReadyCount);
        await _p.After.SwitchOnCommand.ExecuteAsync(null);
        Assert.False(_p.After.HasReady);
        Assert.True(_p.Commands.Snapshot.Single(c => c.Name == "hello").Enabled);
        Assert.False(_p.Commands.Snapshot.Single(c => c.Name == "other").Enabled);
    }

    [AvaloniaFact]
    public async Task Switching_asks_first_and_can_be_taken_back()
    {
        _p.Source.AddViewer("12", "ada", 50);
        await _p.ImportAsync();
        Assert.True(_p.After.CanSwitch);
        _p.After.SwitchCommand.Execute(null);
        Assert.Null(_p.Viewers.Switched);
        _p.After.Confirm!.CancelCommand.Execute(null);
        Assert.Null(_p.Viewers.Switched);
        _p.After.SwitchCommand.Execute(null);
        await MovePage.YesAsync(_p.After.Confirm);
        Assert.NotNull(_p.Viewers.Switched);
        Assert.Equal("You have switched to Cuebot", _p.After.SwitchTitle);

        _p.Source.Viewers.Clear();
        _p.Source.AddViewer("12", "ada", 90);
        _p.Chat("hello");
        await _p.OpenAsync();
        Assert.Contains("you have switched", _p.Import.AgainText);
        Assert.False(_p.Import.HasViewers);
        await _p.Import.ImportAsync();
        Assert.Equal(50, Coins("12"));

        await _p.After.RefreshAsync();
        _p.After.SwitchCommand.Execute(null);
        Assert.Contains("replaced", string.Join(' ', _p.After.Confirm!.Lines));
        await MovePage.YesAsync(_p.After.Confirm);
        Assert.Null(_p.Viewers.Switched);
        await _p.ImportAsync();
        Assert.Equal(90, Coins("12"));
    }

    [AvaloniaFact]
    public async Task Undo_first_says_what_goes_and_what_stays()
    {
        _p.Chat("hello");
        _p.Chat("mine");
        _p.Source.AddViewer("12", "ada", 50);
        await _p.ImportAsync();
        _p.Profile.Profile.Actions.Single(a => a.Name == "mine").Group = "Edited";
        _p.Profile.NotifyChanged();
        await _p.After.UndoCommand.ExecuteAsync(null);
        var asked = _p.After.Confirm!;
        Assert.Contains(asked.Lines, l => l.Contains("removed", StringComparison.Ordinal));
        Assert.Contains(asked.Lines, l => l.Contains("counted separately", StringComparison.Ordinal));
        Assert.Contains(asked.Lines, l => l.StartsWith("This stays, because you changed it since: ", StringComparison.Ordinal) && l.Contains("mine", StringComparison.Ordinal));
        Assert.Contains(asked.Lines, l => l.StartsWith("Points, watch time, notes and strikes", StringComparison.Ordinal));
        Assert.Contains(_p.Profile.Snapshot.Actions, a => a.Name == "hello");

        await MovePage.YesAsync(asked);
        Assert.DoesNotContain(_p.Profile.Snapshot.Actions, a => a.Name == "hello");
        Assert.Contains(_p.Profile.Snapshot.Actions, a => a.Name == "mine");
        Assert.StartsWith("The import was undone.", _p.After.Message, StringComparison.Ordinal);
        Assert.False(_p.After.HasResult);
        Assert.False(_p.After.CanUndo);
    }

    [AvaloniaFact]
    public async Task A_windows_file_lock_does_not_take_away_undo()
    {
        if (!OperatingSystem.IsWindows()) return;
        _p.Chat("hello");
        await _p.ImportAsync();
        await _p.After.UndoCommand.ExecuteAsync(null);

        using (File.Open(Path.Combine(_p.Folder, "actions.json"), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            await MovePage.YesAsync(_p.After.Confirm);
            Assert.Contains("stopped while saving", _p.After.Error);
            Assert.Contains(_p.Profile.Snapshot.Actions, a => a.Name == "hello");
            Assert.True(_p.After.CanUndo);
            Assert.Contains("try again", _p.After.UndoText);
        }

        await _p.After.UndoCommand.ExecuteAsync(null);
        await MovePage.YesAsync(_p.After.Confirm);
        Assert.DoesNotContain(_p.Profile.Snapshot.Actions, a => a.Name == "hello");
        Assert.StartsWith("The import was undone.", _p.After.Message, StringComparison.Ordinal);
    }

    [AvaloniaFact]
    public async Task Finish_says_what_is_deleted_and_keeps_the_rest()
    {
        _p.Chat("hello");
        _p.Source.AddViewer("12", "ada", 50);
        _p.AddWaiting("bob", 7);
        await _p.ImportAsync();
        Assert.True(_p.After.HasWaiting);
        Assert.Contains(_p.After.ToDo, task => task.OpenText == "Open the list");
        await _p.After.FinishCommand.ExecuteAsync(null);
        var asked = string.Join(' ', _p.After.Confirm!.Lines);
        Assert.Contains("no longer undo", asked);
        Assert.Contains("1 viewer still waits", asked);
        Assert.Contains("Settings > Settings > Backups", asked);
        Assert.Contains("starting balances", asked);
        Assert.Equal(1, _p.Viewers.WaitingCount);
        await MovePage.YesAsync(_p.After.Confirm);
        Assert.Equal("The import is finished. Everything you imported stays.", _p.After.Message);
        Assert.False(_p.After.HasEnd);
        Assert.False(_p.After.HasWaiting);
        Assert.DoesNotContain(_p.After.ToDo, task => task.OpenText == "Open the list");
        Assert.False(_p.After.CanSwitch);
        Assert.True(_p.After.HasSwitched);
        Assert.Contains("cannot be changed", _p.After.SwitchText);
        Assert.Equal(50, Coins("12"));
        Assert.Contains(_p.Profile.Snapshot.Actions, a => a.Name == "hello");

        await _p.RestartAsync();
        await _p.Vm.RefreshAsync();
        Assert.DoesNotContain(_p.After.ToDo, task => task.OpenText == "Open the list");
    }

    [AvaloniaFact]
    public async Task The_end_of_the_undo_is_said_before_it_comes()
    {
        _p.Chat("hello");
        await _p.ImportAsync();
        Assert.False(_p.After.HasNotice);
        Assert.Contains("You can undo it until ", _p.After.UndoText);
        _p.Service.Time = new Clock(TimeSpan.FromDays(ProfileImportService.UndoDays - 3));
        await _p.Vm.RefreshAsync();
        Assert.True(_p.After.HasNotice);
        Assert.True(_p.After.CanUndo);
        _p.Service.Time = new Clock(TimeSpan.FromDays(ProfileImportService.UndoDays + 5));   // a week after it was said
        await _p.Vm.RefreshAsync();
        Assert.False(_p.After.HasNotice);
        Assert.False(_p.After.CanUndo);
        Assert.Equal("The last import can no longer be undone.", _p.After.UndoText);
        Assert.Contains(_p.Profile.Snapshot.Actions, a => a.Name == "hello");
    }

    [AvaloniaFact]
    public async Task Open_bets_stop_an_undo_with_a_sentence_of_their_own()
    {
        _p.Source.AddViewer("12", "ada", 50);
        await _p.ImportAsync();
        await _p.After.UndoCommand.ExecuteAsync(null);
        _p.OpenBet();
        await MovePage.YesAsync(_p.After.Confirm);
        Assert.StartsWith("A chat game has open bets.", _p.After.Error, StringComparison.Ordinal);
        Assert.Equal("", _p.After.Message);
        Assert.Equal(50, Coins("12"));
    }

    [Fact]
    public async Task Strikes_and_own_welcomes_show_before_the_import_and_in_the_waiting_list()
    {
        var hello = _p.Source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Hello" }, [MovePage.Say("Hi")]);
        _p.Source.AddViewer("88", "kim", fields: new() { ["ModerationStrikes"] = 1 });
        _p.Source.AddViewer("88", "kim", fields: new() { ["ModerationStrikes"] = 1 });
        _p.AddWaiting("ada", 9, new() { ["ModerationStrikes"] = 3, ["EntranceCommandID"] = hello });
        await _p.OpenAsync();
        Assert.Contains("1 viewer gets their strikes in Auto-moderation.", _p.Import.ViewerLines);
        Assert.Contains("1 viewer with strikes waits.", _p.Import.ViewerLines);
        Assert.Contains("Strikes: 1 of 5 come in, 3 wait, 1 stay out.", _p.Import.ViewerLines);
        Assert.Contains(_p.Import.ViewerLines, l => l.StartsWith("Strikes: 1 stay out. The same viewer was saved more than once.", StringComparison.Ordinal));
        Assert.Contains("1 more entry belongs to one of them. Its points and watch time are added.", _p.Import.ViewerLines);
        await _p.Import.ImportAsync();
        await _p.After.RefreshAsync();
        await _p.After.ShowWaitingCommand.ExecuteAsync(null);
        var ada = Assert.Single(_p.Waiting.Rows);
        Assert.Contains("3 strikes", ada.Owns);
        Assert.Contains("own welcome", ada.Owns);
    }

    [AvaloniaFact]
    public async Task Waiting_viewers_are_searched_and_shown_in_parts()
    {
        for (var i = 0; i < 60; i++) _p.AddWaiting($"bob{i:00}", i);
        _p.AddWaiting("ada", 9);
        await _p.ImportAsync();
        _p.After.ToDo.Single(t => t.OpenText == "Open the list").OpenCommand.Execute(null);
        await _p.After.ShowWaitingCommand.ExecutionTask!;
        var list = _p.Waiting;
        Assert.True(list.ShowsList);
        Assert.False(_p.After.IsOpen);
        Assert.Equal((MoveWaitingViewModel.PageSize, "1–50 of 61 viewers"), (list.Rows.Count, list.PageText));
        Assert.False(list.PreviousCommand.CanExecute(null));
        await list.NextCommand.ExecuteAsync(null);
        Assert.Equal((11, "51–61 of 61 viewers"), (list.Rows.Count, list.PageText));
        Assert.False(list.NextCommand.CanExecute(null));
        list.Search = "ada";
        await list.RefreshAsync();
        var ada = Assert.Single(list.Rows);
        Assert.Equal("ada (Twitch)", ada.Name);
        Assert.Contains("9 Coins", ada.Owns);
        Assert.NotEmpty(ada.Why);
        list.Search = "nobody";
        await list.RefreshAsync();
        Assert.Equal("Nobody here fits your search.", list.PageText);
        list.CloseCommand.Execute(null);
        Assert.True(_p.After.IsOpen);
    }

    [AvaloniaFact]
    public async Task What_a_waiting_viewer_has_is_given_once_to_a_chosen_viewer()
    {
        _p.AddWaiting("bob", 70);
        await _p.ImportAsync();
        _p.Seen("77", "bobby");
        _p.Seen("78", "ann");
        await _p.After.ShowWaitingCommand.ExecuteAsync(null);
        var list = _p.Waiting;
        list.Rows[0].GiveCommand.Execute(null);
        Assert.True(list.IsGiving);
        list.ViewerSearch = "zzz";
        await Task.Yield();
        list.ViewerSearch = "@BOB";
        await UntilAsync(() => list.Matches.Count == 1);
        list.Matches[0].ChooseCommand.Execute(null);
        Assert.Contains("70 Coins", list.Confirm!.Lines[0]);
        Assert.Equal(0, Coins("77"));
        await MovePage.YesAsync(list.Confirm);
        Assert.Equal((70, 0), (Coins("77"), _p.Viewers.WaitingCount));
        Assert.Equal("bobby (Twitch) has it now.", list.Message);
        Assert.Empty(list.Rows);
        Assert.True(list.ShowsList);
    }

    [AvaloniaFact]
    public async Task Leaving_a_viewer_out_asks_first()
    {
        _p.AddWaiting("bob", 70);
        await _p.ImportAsync();
        await _p.After.ShowWaitingCommand.ExecuteAsync(null);
        _p.Waiting.Rows[0].LeaveOutCommand.Execute(null);
        Assert.Contains("cannot be undone", string.Join(' ', _p.Waiting.Confirm!.Lines));
        Assert.Equal(1, _p.Viewers.WaitingCount);
        await MovePage.YesAsync(_p.Waiting.Confirm);
        Assert.Equal((0, "Nobody waits. Everybody has their points."), (_p.Viewers.WaitingCount, _p.Waiting.PageText));
    }

    [AvaloniaFact]
    public async Task Asking_YouTube_again_without_a_login_says_why()
    {
        _youTube.IsSignedIn = false;
        _p.Source.AddViewer("", "bob", 5, new() { ["PlatformData"] = new JsonObject { ["YouTube"] = new JsonObject { ["Platform"] = 3, ["ID"] = "UCabcdefghijklmnopqrst01", ["Username"] = "bob", ["DisplayName"] = "bob" } } });
        await _p.ImportAsync();
        await _p.After.ShowWaitingCommand.ExecuteAsync(null);
        await _p.Waiting.CheckCommand.ExecuteAsync(null);
        Assert.Contains("not signed in", _p.Waiting.Message);
        _youTube.IsSignedIn = true;
        await _p.Waiting.CheckCommand.ExecuteAsync(null);
        Assert.DoesNotContain("private-marker", _p.Waiting.Message);
        Assert.Equal(1, _p.Viewers.WaitingCount);
    }

    [AvaloniaFact]
    public async Task A_hundred_thousand_waiting_viewers_make_one_short_page()
    {
        _p.Viewers.State.Waiting = [.. Enumerable.Range(0, 100_000).Select(i => new WaitingEntry { Id = Guid.NewGuid(), Accounts = [new("youtube", "UC" + i, "viewer" + i)] })];
        await _p.Waiting.OpenAsync();
        Assert.Equal(50, _p.Waiting.Rows.Count);
        Assert.Equal($"1–50 of {100_000:N0} viewers", _p.Waiting.PageText);
        _p.Waiting.Search = "viewer99999";
        await _p.Waiting.RefreshAsync();
        Assert.Single(_p.Waiting.Rows);
    }

    private static async Task UntilAsync(Func<bool> done)
    {
        for (var i = 0; i < 500 && !done(); i++) await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.True(done());
    }

    [AvaloniaFact]
    public async Task Dismissal_survives_a_restart_and_does_not_prevent_undo()
    {
        _p.Chat("hello");
        await _p.ImportAsync();
        StepApproval.Approve(_p.Profile.Profile.Actions.Single(a => a.Name == "hello"), []);
        _p.Profile.NotifyChanged();
        await _p.Vm.RefreshAsync();
        var command = _p.After.ReadyRows.Single(r => r.Name.StartsWith("Command", StringComparison.Ordinal));
        await command.DismissCommand.ExecuteAsync(null);
        await _p.RestartAsync();
        await _p.Vm.RefreshAsync();
        Assert.StartsWith("Action", Assert.Single(_p.After.ReadyRows).Name);
        await _p.After.UndoCommand.ExecuteAsync(null);
        await MovePage.YesAsync(_p.After.Confirm);
        Assert.Empty(_p.After.ReadyRows);
        Assert.DoesNotContain(_p.Commands.Snapshot, c => c.Name == "hello");
    }

    [AvaloniaTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_old_confirmation_cannot_undo_or_finish_a_newer_import(bool finish)
    {
        _p.Chat("first");
        await _p.ImportAsync();
        await (finish ? _p.After.FinishCommand : _p.After.UndoCommand).ExecuteAsync(null);
        var old = _p.After.Confirm;
        _p.Chat("second");
        await _p.ImportAsync();
        await MovePage.YesAsync(old);
        Assert.Contains("changed meanwhile", _p.After.Error);
        Assert.NotNull(_p.Service.PreviewUndo());
        Assert.Contains(_p.Profile.Snapshot.Actions, a => a.Name == "second");
    }
}
