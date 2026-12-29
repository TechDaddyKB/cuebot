using System.Text.Json.Nodes;
using Avalonia.Headless.XUnit;
using Cuebot.App.ViewModels.Transfer;
using Cuebot.Core.Actions;
using Cuebot.Core.Points;
using Cuebot.Core.Quotes;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.UiTests.Transfer;

/// <summary>Reading, the questions, the import itself, and everything that can come between.</summary>
public sealed class MoveImportPageTests : IAsyncDisposable
{
    private MovePage _p = new();
    public ValueTask DisposeAsync() => _p.DisposeAsync();

    private bool Has(string action) => _p.Profile.Snapshot.Actions.Any(a => a.Name == action);

    private async Task WithAsync(Action<IServiceCollection> services)
    {
        await _p.DisposeAsync();
        _p = new(services);
    }

    [AvaloniaFact]
    public async Task An_open_summary_and_newly_saved_files_follow_a_changed_answer()
    {
        _p.Source.Quotes.Add((1, "private-quote", null, "03/04/2024 10:00:00 +00:00"));
        var page = _p.Vm;
        await page.CheckAsync(_p.Backup());
        page.ShowAnonymousCommand.Execute(null);
        var before = page.AnonymousSummary;
        using var file = new MemoryStream();
        await page.SaveAsync("before.txt", () => Task.FromResult<Stream>(file));
        var saved = System.Text.Encoding.UTF8.GetString(file.ToArray());
        Assert.Contains(QuoteRules.Question, saved, StringComparison.Ordinal);

        page.NextCommand.Execute(null);
        await _p.Import.PlanAsync();
        _p.Import.QuoteDates = _p.Import.DateChoices[1];
        await _p.Import.PlanAsync();
        _p.Import.BackCommand.Execute(null);

        Assert.True(page.IsResult);
        Assert.DoesNotContain(QuoteRules.Question, page.FileContent(false)!, StringComparison.Ordinal);
        Assert.DoesNotContain("private-quote", saved + page.FileContent(true) + page.AnonymousSummary, StringComparison.Ordinal);
        Assert.NotEqual(before, page.AnonymousSummary);
        Assert.Equal(MoveReportText.Anonymous(_p.Import.Plan!.Report), page.AnonymousSummary);
        Assert.Empty(page.Status);
        using var updated = new MemoryStream();
        await page.SaveAsync("after.html", () => Task.FromResult<Stream>(updated));
        Assert.Equal(MoveReportText.Html(_p.Import.Plan.Report), System.Text.Encoding.UTF8.GetString(updated.ToArray()));
    }

    [AvaloniaFact]
    public async Task What_is_shown_is_imported_and_the_result_follows()
    {
        _p.Chat("hello");
        _p.Source.AddViewer("12", "ada", 50);
        await _p.OpenAsync();
        Assert.False(Has("hello"));
        Assert.False(_p.Import.HasQuestions);
        Assert.True(_p.Import.CanImport);
        Assert.StartsWith("Ready to import ", _p.Import.Headline, StringComparison.Ordinal);
        Assert.Contains(_p.Import.Rows, r => r.Title == "Comes in" && r.Items.Any(i => i.Name == "hello"));
        Assert.Contains(_p.Import.ViewerLines, l => l.StartsWith("Coins: 50 of 50 come in", StringComparison.Ordinal));

        await _p.Import.ImportAsync();
        await _p.After.RefreshAsync();
        Assert.True(Has("hello"));
        Assert.True(_p.Vm.IsAfter);
        Assert.Contains("The import is done.", _p.After.Message);
        Assert.Contains(_p.After.ResultRows, r => r.Title == "Came in" && r.Items.Any(i => i.Name == "hello"));
        _p.Source.AssertNothingLeft();
    }

    [AvaloniaFact]
    public async Task A_group_that_comes_with_its_commands_is_not_said_to_be_left_out()
    {
        _p.Chat("hello", fields: new() { ["GroupName"] = "Fun" });
        _p.Source.Json["CommandGroups"] = new JsonObject { ["Fun"] = new JsonObject { ["Name"] = "Fun", ["TimerInterval"] = 0 }, ["Lonely"] = new JsonObject { ["Name"] = "Lonely", ["TimerInterval"] = 0 } };
        await _p.OpenAsync();
        Assert.Contains(_p.Import.Rows, r => r.Title == "Part of other items" && r.Items.Any(i => i.Name == "Fun"));
        Assert.Contains(_p.Import.Rows, r => r.Title == "Does not come in" && r.Items.Any(i => i.Name == "Lonely"));

        await _p.Import.ImportAsync();
        await _p.After.RefreshAsync();
        Assert.DoesNotContain(_p.After.ResultRows, r => r.Items.Any(i => i.Name == "Fun"));
        Assert.Contains(_p.After.ResultRows, r => r.Title == "Did not come in" && r.Items.Any(i => i.Name == "Lonely"));
        _p.Source.AssertNothingLeft();
    }

    [AvaloniaFact]
    public async Task Pressing_Import_twice_imports_once()
    {
        _p.Chat("hello");
        await _p.OpenAsync();
        using var gate = new ManualResetEventSlim();
        var backups = 0;
        _p.Service.Backup = () =>
        {
            backups++;
            gate.Wait(TimeSpan.FromSeconds(10));
            return null;
        };
        var results = 0;
        _p.Import.Imported += _ => results++;
        var first = _p.Import.ImportAsync();
        Assert.False(_p.Import.ImportCommand.CanExecute(null));
        Assert.False(_p.Import.BackCommand.CanExecute(null));
        await _p.Import.ImportAsync();
        await _p.Vm.CheckAsync("nothing.miubackup");   // the page stays with the import
        Assert.True(_p.Vm.IsImport);
        gate.Set();
        await first;
        Assert.Equal((1, 1), (backups, results));
    }

    [AvaloniaFact]
    public async Task Cancel_stops_an_import_and_puts_everything_back()
    {
        _p.Chat("hello");
        _p.Source.AddViewer("12", "ada", 50);
        await _p.OpenAsync();
        _p.Service.Transaction.Written = step =>
        {
            if (step == ActionStore.Id) _p.Import.Work.CancelCommand.Execute(null);
        };
        await _p.Import.ImportAsync();
        Assert.False(Has("hello"));
        Assert.True(_p.Vm.IsImport);
        Assert.Equal("Stopped. Nothing in your Cuebot has been changed.", _p.Import.Notice);
        Assert.True(_p.Import.CanImport);

        _p.Service.Transaction.Written = null;
        await _p.Import.ImportAsync();
        Assert.True(Has("hello"));
    }

    [AvaloniaFact]
    public async Task A_change_in_Cuebot_makes_it_look_again_instead_of_importing()
    {
        _p.Chat("hello");
        _p.Chat("other");
        await _p.ImportAsync();
        _p.Vm.BackToStartCommand.Execute(null);
        _p.Source.Commands.Clear();
        _p.Chat("hello", "Changed");
        _p.Chat("new");
        await _p.OpenAsync();
        var plan = _p.Import.Plan;
        _p.Profile.Profile.Actions.Add(new ActionDefinition { Name = "new" });
        _p.Profile.NotifyChanged();

        await _p.Import.ImportAsync();
        Assert.True(_p.Vm.IsImport);
        Assert.Contains("nothing was imported yet", _p.Import.Notice);
        Assert.NotSame(plan, _p.Import.Plan);
        await _p.Import.ImportAsync();
        Assert.True(_p.Vm.IsAfter);
    }

    [AvaloniaFact]
    public async Task A_backup_that_changed_is_read_again_first()
    {
        _p.Chat("hello");
        var path = await _p.OpenAsync();
        _p.Chat("second");
        var newer = _p.Backup();
        if (newer != path) File.Copy(newer, path, overwrite: true);
        File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddSeconds(5));

        await _p.Import.ImportAsync();
        Assert.False(Has("hello"));
        Assert.True(_p.Vm.IsImport);
        Assert.Contains("The backup changed", _p.Import.Notice);
        Assert.Contains(_p.Import.Rows.SelectMany(r => r.Items), i => i.Name == "second");
        await _p.Import.ImportAsync();
        Assert.True(Has("second"));
    }

    [AvaloniaFact]
    public async Task A_backup_that_was_taken_out_meanwhile_can_still_be_imported()
    {
        _p.Chat("hello");
        File.Delete(await _p.OpenAsync());
        await _p.Import.ImportAsync();
        Assert.True(Has("hello"));
    }

    [AvaloniaFact]
    public async Task Without_a_safety_backup_it_asks_first()
    {
        _p.Chat("hello");
        await _p.OpenAsync();
        _p.Service.Backup = () => throw new IOException("full");
        await _p.Import.ImportAsync();
        Assert.False(Has("hello"));
        Assert.Equal("Import without a safety backup?", _p.Import.Confirm?.Title);
        Assert.False(_p.Import.CanImport);
        _p.Import.Confirm!.CancelCommand.Execute(null);
        Assert.True(_p.Import.CanImport);

        await _p.Import.ImportAsync();
        await MovePage.YesAsync(_p.Import.Confirm);
        Assert.True(Has("hello"));
        Assert.True(_p.Vm.IsAfter);
    }

    [AvaloniaFact]
    public async Task Open_bets_stop_the_import_with_a_sentence_of_their_own()
    {
        _p.Chat("hello");
        await _p.OpenAsync();
        _p.OpenBet();
        await _p.Import.ImportAsync();
        Assert.False(Has("hello"));
        Assert.StartsWith("A chat game has open bets.", _p.Import.Error, StringComparison.Ordinal);
        Assert.Equal("", _p.Import.Advice);
        Assert.True(_p.Import.CanImport);
    }

    [AvaloniaFact]
    public async Task While_Cuebot_changes_the_profile_nothing_is_imported()
    {
        _p.Chat("hello");
        _p.Service.ActiveProfile = () => ("one", false);
        await _p.OpenAsync();
        _p.Service.ActiveProfile = () => ("one", true);
        await _p.Import.ImportAsync();
        Assert.False(Has("hello"));
        Assert.Contains("another profile", _p.Import.Error);
    }

    [AvaloniaFact]
    public async Task A_full_disk_changes_nothing_and_says_what_to_do()
    {
        _p.Chat("hello");
        _p.Source.AddViewer("12", "ada", 50);
        await _p.OpenAsync();
        _p.Viewers.Written = _ => throw new IOException("private-marker");
        await _p.Import.ImportAsync();
        Assert.False(Has("hello"));
        Assert.NotEmpty(_p.Import.Error);
        Assert.DoesNotContain("private-marker", _p.Import.Error + _p.Import.Advice);
        Assert.Contains("free space", _p.Import.Advice);
    }

    [AvaloniaFact]
    public async Task The_questions_are_there_only_when_needed_and_every_answer_plans_again()
    {
        await WithAsync(s => s.AddSingleton<IImportAudio>(new MovePage.Voices()));
        JsonObject Speak(int service, string voice) => Step("TextToSpeechActionModel", 10, new() { ["ProviderType"] = service, ["Voice"] = voice, ["Text"] = "hello" });
        _p.Chat("say", "", null, Speak(3, "Joanna"), Speak(6, ""));
        _p.Source.Json["Counters"] = new JsonObject { ["deaths"] = new JsonObject { ["Name"] = "deaths", ["Amount"] = 1, ["SaveToFile"] = true } };
        _p.Source.Quotes.Add((1, "Never again", null, "03/04/2024 10:00:00 +00:00"));
        _p.Source.AddViewer("1", "ada", 5, new() { ["Notes"] = "nice" });
        await _p.OpenAsync();
        var vm = _p.Import;
        Assert.True(vm.HasQuestions);
        Assert.Equal((true, true, true, true, false), (vm.AsksVoices, vm.AsksNotes, vm.AsksDates, vm.AsksCounterFiles, vm.AsksOlder));
        // The safe answers: nothing speaks with another voice, nothing is guessed.
        Assert.Equal((false, true, SourceDateOrder.Unclear), (vm.UseLocalVoices, vm.BringNotes, vm.QuoteDates!.Value));
        var speech = Assert.Single(vm.SpeechQuestions);
        Assert.Equal("", speech.Selected.Value);
        Assert.Equal(new DateTime(2024, 4, 3).ToString("d MMMM yyyy", System.Globalization.CultureInfo.CurrentCulture), vm.DateChoices[1].Title);

        var before = vm.Plan!.Signature;
        vm.UseLocalVoices = true;
        Assert.False(vm.CanImport);   // until the list fits the answer
        speech.Selected = speech.Choices[1];
        vm.QuoteDates = vm.DateChoices[1];
        vm.BringNotes = false;
        var folder = Path.Combine(_p.Folder, "numbers");
        vm.ChooseCounterFolder(folder);
        await vm.PlanAsync();
        Assert.True(vm.CanImport);
        Assert.NotEqual(before, vm.Plan!.Signature);
        Assert.Equal((true, true, folder), (vm.Plan.Options.Speech.LocalUntilKey, vm.Plan.Options.LeaveViewerNotes, vm.CounterFolder));
        Assert.Same(speech, Assert.Single(vm.SpeechQuestions));
        await vm.ImportAsync();
        Assert.Equal(new DateTime(2024, 4, 3), _p.Get<QuoteStore>().Get(1)!.CreatedAt.Date);

        // The next backup starts with the same answers, also after a restart.
        Assert.Null(_p.Get<JsonFile<MoveAnswers>>().TrySave());
        await _p.RestartAsync();
        await _p.OpenAsync();
        Assert.Equal((true, false, SourceDateOrder.DayFirst, true), (_p.Import.UseLocalVoices, _p.Import.BringNotes, _p.Import.QuoteDates!.Value, _p.Import.HasOwnCounterFolder));
        Assert.Equal(speech.Selected.Value, Assert.Single(_p.Import.SpeechQuestions).Selected.Value);
    }

    [AvaloniaFact]
    public async Task An_older_backup_has_to_be_confirmed()
    {
        var id = _p.Chat("hello", "New");
        var path = _p.Backup();
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 20, 0, 0, 0, DateTimeKind.Utc));
        await _p.Vm.CheckAsync(path);
        await _p.Import.ImportAsync();
        _p.Source.Commands.Clear();
        _p.Source.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "hello", ["Triggers"] = new JsonArray("hello"), ["IncludeExclamation"] = true }, [MovePage.Say("Old")], id);
        path = _p.Backup();
        File.SetLastWriteTimeUtc(path, new DateTime(2026, 1, 10, 0, 0, 0, DateTimeKind.Utc));
        await _p.Vm.CheckAsync(path);
        Assert.True(_p.Import.AsksOlder);
        Assert.False(_p.Import.UseOlder);
        Assert.False(_p.Import.CanImport);
        _p.Import.UseOlder = true;
        await _p.Import.PlanAsync();
        Assert.True(_p.Import.CanImport);
        // Asked each time: this answer is not kept.
        await _p.Vm.CheckAsync(path);
        Assert.False(_p.Import.UseOlder);
    }

    [AvaloniaFact]
    public async Task A_newer_backup_says_that_points_earned_meanwhile_are_replaced()
    {
        _p.Source.AddViewer("12", "ada", 50);
        await _p.ImportAsync();
        var points = _p.Get<PointsService>();
        var coins = points.Currencies.Single(c => c.Imported?.Code == "coins").Name;
        points.Add("twitch", "12", "ada", 7, currency: coins);
        _p.Source.Viewers.Clear();
        _p.Source.AddViewer("12", "ada", 80);
        await _p.OpenAsync();
        Assert.StartsWith("You imported before.", _p.Import.AgainText, StringComparison.Ordinal);
        Assert.Contains("1 viewer earned, spent or watched in Cuebot since then is replaced", _p.Import.AgainText);
        await _p.Import.ImportAsync();
        Assert.Equal(80, points.Get("twitch", "12", coins));
    }

    [AvaloniaFact]
    public async Task A_backup_with_nothing_new_cannot_be_imported()
    {
        _p.Chat("hello");
        await _p.ImportAsync();
        await _p.OpenAsync();
        Assert.False(_p.Import.CanImport);
        Assert.Equal("There is nothing to import", _p.Import.Headline);
        _p.Import.BackCommand.Execute(null);
        Assert.True(_p.Vm.IsResult);
    }

    [AvaloniaFact]
    public async Task Only_one_file_or_folder_can_be_dropped()
    {
        _p.Chat("hello");
        var backup = _p.Backup();
        await _p.Vm.DropAsync([backup, backup]);
        Assert.True(_p.Vm.IsStart);
        Assert.Contains("one backup file or one folder", _p.Vm.Status);
        await _p.Vm.DropAsync([null]);
        Assert.Contains("Copy the file to this computer", _p.Vm.Status);
        await _p.Vm.DropAsync([backup]);
        Assert.True(_p.Vm.IsResult, _p.Vm.Error);
        await _p.Vm.DropAsync([_p.Source.Folder]);
        Assert.True(_p.Vm.IsResult, _p.Vm.Error);
        _p.Vm.NextCommand.Execute(null);
        Assert.False(_p.Vm.CanDrop);
        await _p.Vm.DropAsync([backup]);
        Assert.True(_p.Vm.IsImport);
    }

    [AvaloniaFact]
    public async Task Closing_Cuebot_during_an_import_waits_for_it_and_leaves_nothing_half_done()
    {
        _p.Chat("hello");
        _p.Source.AddViewer("12", "ada", 50);
        await _p.OpenAsync();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var gate = new ManualResetEventSlim();
        _p.Service.Transaction.Written = step =>
        {
            if (step != ActionStore.Id) return;
            reached.TrySetResult();
            gate.Wait(TimeSpan.FromSeconds(10));
        };
        var import = _p.Import.ImportAsync();
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var restart = _p.RestartAsync();
        gate.Set();
        await restart;
        await import;
        Assert.False(Has("hello"));
        Assert.False(File.Exists(Path.Combine(_p.Folder, ImportJournal.RunningName)));
        await _p.ImportAsync();
        Assert.True(Has("hello"));
    }

    [AvaloniaFact]
    public async Task The_progress_names_what_is_saved()
    {
        _p.Chat("hello");
        await _p.OpenAsync();
        var texts = new List<string>();
        _p.Import.Work.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MoveWork.Text)) texts.Add(_p.Import.Work.Text); };
        // Each step waits until the page has shown it.
        _p.Service.Transaction.Written = _ => Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { }, Avalonia.Threading.DispatcherPriority.Background).GetTask().Wait(TimeSpan.FromSeconds(10));
        await _p.Import.ImportAsync();
        Assert.Contains(texts, t => t.StartsWith("Saving your ", StringComparison.Ordinal));
        Assert.False(_p.Import.Work.IsOn);
    }

    /// <summary>Slow, so only with CUEBOT_IMPORT_BENCHMARK=1: the longest time the window could not answer, and how long a cancel takes.</summary>
    [AvaloniaFact]
    public async Task A_hundred_thousand_viewers_leave_the_window_usable()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("CUEBOT_IMPORT_BENCHMARK") == "1", "Set CUEBOT_IMPORT_BENCHMARK=1 to run it.");
        for (var i = 0; i < 100_000; i++) _p.Source.AddViewer(i % 3 == 0 ? "" : (i + 1000).ToString(System.Globalization.CultureInfo.InvariantCulture), "viewer" + i, i);
        var path = _p.Backup();
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var (last, longest, phase, gaps) = (0L, 0L, "", new Dictionary<string, long>());
        var beat = new Avalonia.Threading.DispatcherTimer(TimeSpan.FromMilliseconds(10), Avalonia.Threading.DispatcherPriority.Input, (_, _) =>
        {
            longest = clock.ElapsedMilliseconds - last;
            last = clock.ElapsedMilliseconds;
            gaps[phase] = Math.Max(gaps.GetValueOrDefault(phase), longest);
        });
        beat.Start();
        var times = new List<string>();
        await Phase("read", () => _p.Vm.CheckAsync(path));
        await Phase("plan", () => _p.Import.PlanAsync(), () => _p.Vm.NextCommand.Execute(null));
        await Phase("cancel", () => _p.Import.ImportAsync(), () => _p.Service.Transaction.Written = _ => _p.Import.Work.CancelCommand.Execute(null));
        Assert.True(_p.Vm.IsImport);
        _p.Service.Transaction.Written = null;
        await Phase("import", () => _p.Import.ImportAsync());
        await Phase("result", () => _p.After.RefreshAsync());
        await Phase("waiting", () => _p.Waiting.OpenAsync());
        _p.Waiting.Close();
        await Phase("ask undo", () => _p.After.UndoCommand.ExecuteAsync(null));
        await Phase("undo", () => MovePage.YesAsync(_p.After.Confirm));
        beat.Stop();
        TestContext.Current.TestOutputHelper?.WriteLine(string.Join('\n', times));
        Assert.True(gaps.Values.Max() < 500, string.Join('\n', times));

        async Task Phase(string name, Func<Task> work, Action? before = null)
        {
            before?.Invoke();
            (phase, last) = (name, clock.ElapsedMilliseconds);
            var start = last;
            await work();
            await Task.Delay(30, TestContext.Current.CancellationToken);
            times.Add($"{name}: {clock.ElapsedMilliseconds - start} ms, longest pause {gaps.GetValueOrDefault(name)} ms");
        }
    }

    [AvaloniaFact]
    public async Task A_source_edit_with_the_same_length_and_date_still_invalidates_the_plan()
    {
        _p.Chat("hello");
        var path = await _p.OpenAsync();
        var date = File.GetLastWriteTimeUtc(path);
        using (var file = File.OpenWrite(path)) file.WriteByte(0);
        File.SetLastWriteTimeUtc(path, date);
        await _p.Import.ImportAsync();
        Assert.False(Has("hello"));
        Assert.NotEmpty(_p.Vm.Error);
    }

    [AvaloniaFact]
    public async Task A_source_change_while_making_the_safety_backup_stops_the_import()
    {
        _p.Chat("hello");
        var path = await _p.OpenAsync();
        _p.Service.Backup = () =>
        {
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddMinutes(1));
            return "backup.zip";
        };
        await _p.Import.ImportAsync();
        Assert.False(Has("hello"));
        Assert.Contains("The backup changed", _p.Import.Notice);
    }

    [AvaloniaFact]
    public async Task Only_chosen_edits_are_replaced_and_the_choices_do_not_carry_over()
    {
        _p.Source.Json["Counters"] = new JsonObject
        {
            ["wins"] = new JsonObject { ["Name"] = "wins", ["Amount"] = 7 },
            ["losses"] = new JsonObject { ["Name"] = "losses", ["Amount"] = 3 },
        };
        await _p.OpenAsync();
        var vm = _p.Import;
        Assert.False(vm.HasEdits);
        await vm.ImportAsync();
        await _p.After.RefreshAsync();
        var globals = _p.Get<GlobalVariables>();
        globals.SetValue("wins", 11L, persist: true);
        globals.SetValue("losses", 10L, persist: true);
        await _p.OpenAsync();
        Assert.Equal(2, vm.Edits.Count);
        Assert.Equal("Keep your changes or use the backup", vm.Headline);
        Assert.All(vm.Edits, e => Assert.False(e.Replace));
        vm.ReplaceAll = true;
        await vm.PlanAsync();
        Assert.Equal(2, vm.Plan!.Options.TakeBackupVersion.Count);
        Assert.True(vm.ReplaceAll);
        vm.Edits.Single(e => e.Label.Contains("losses", StringComparison.Ordinal)).Replace = false;
        await vm.PlanAsync();
        Assert.False(vm.ReplaceAll);
        Assert.Single(vm.Plan!.Options.TakeBackupVersion);
        Assert.Contains("backup value 7", vm.Edits.Single(e => e.Replace).Label);
        await vm.ImportAsync();
        await _p.After.RefreshAsync();
        Assert.Equal(7L, globals.GetValue("wins"));
        Assert.Equal(10L, globals.GetValue("losses"));
        globals.SetValue("wins", 12L, persist: true);
        await _p.OpenAsync();
        Assert.All(vm.Edits, e => Assert.False(e.Replace));
    }

    [AvaloniaFact]
    public async Task Another_source_never_offers_to_replace_the_waiting_list()
    {
        _p.AddWaiting("bob", 20);
        await _p.ImportAsync();
        _p.Source.Json["ID"] = Guid.NewGuid().ToString("D");
        _p.Source.Viewers.Clear();
        _p.Source.AddViewer("12", "ada", 60);
        await _p.OpenAsync();
        Assert.Contains("different source profile", _p.Import.AgainText);
        Assert.False(_p.Import.HasEdits);
        Assert.False(_p.Import.HasViewers);
        await _p.Import.ImportAsync();
        Assert.Equal(1, _p.Viewers.WaitingCount);
    }

    private sealed class FailingPart : IProfileImportPart
    {
        public int Order => 99;
        public bool Fail { get; set; }
        public void Plan(ProfileImportBuilder builder)
        {
            if (Fail) throw new IOException("unavailable");
        }
    }

    [AvaloniaFact]
    public async Task An_answer_that_could_not_be_planned_never_uses_the_previous_plan()
    {
        var part = new FailingPart();
        await WithAsync(s => s.AddSingleton<IProfileImportPart>(part));
        _p.Chat("hello");
        await _p.OpenAsync();
        Assert.True(_p.Import.CanImport);
        part.Fail = true;
        await _p.Import.PlanAsync();
        Assert.NotEmpty(_p.Import.Error);
        Assert.False(_p.Import.CanImport);
        part.Fail = false;
        await _p.Import.ImportAsync();
        Assert.False(Has("hello"));
    }
}
