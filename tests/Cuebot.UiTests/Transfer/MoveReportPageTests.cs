using System.Security.Cryptography;
using System.Text.Json.Nodes;
using Avalonia;
using Microsoft.Extensions.DependencyInjection;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Transfer;
using Cuebot.App.Views;
using Cuebot.App.Views.Transfer;
using Cuebot.Core.Desktop.Clipboard;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Transfer.Profile.Voices;
using Cuebot.Tests.Transfer.Profile;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.UiTests.Transfer;

/// <summary>
/// "Import from another bot": choosing, reading, the report and its errors, over made-up profiles. Screenshots are saved
/// to tests/Cuebot.UiTests/screenshots with the "move-" prefix.
/// </summary>
public sealed class MoveReportPageTests : IDisposable
{
    private static readonly string ScreenshotDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"));
    private readonly SourceFixture _f = new();
    private readonly FakeClipboard _clipboard = new();

    public MoveReportPageTests()
    {
        Directory.CreateDirectory(ScreenshotDir);
        TestApp.BindingErrors.Clear();
    }

    public void Dispose() => _f.Dispose();

    private sealed class FakeClipboard : IClipboardService
    {
        public string? Text { get; private set; }
        public bool IsAvailable => true;
        public bool Fail { get; set; }
        public Task SetTextAsync(string text, CancellationToken ct = default)
        {
            if (Fail) throw new IOException("private-marker");
            Text = text;
            return Task.CompletedTask;
        }

        public Task<string?> GetTextAsync(CancellationToken ct = default) => Task.FromResult(Text);
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Save(Window window, string name)
    {
        var app = Application.Current!;
        var original = app.RequestedThemeVariant;
        try
        {
            foreach (var (theme, suffix) in new[] { (ThemeVariant.Dark, ""), (ThemeVariant.Light, "-light") })
            {
                app.RequestedThemeVariant = theme;
                Pump();
                TestApp.SaveFrame(window, Path.Combine(ScreenshotDir, $"move-{name}{suffix}.png"));
            }
        }
        finally
        {
            app.RequestedThemeVariant = original;
            Pump();
        }
    }

    private static (Window Window, MoveReportView View) Show(MoveReportViewModel vm, int width = 1100, int height = 760)
    {
        var view = new MoveReportView { DataContext = vm, Margin = new Thickness(24) };
        var window = new Window { Content = view, Width = width, Height = height };
        window.Show();
        Pump();
        return (window, view);
    }

    /// <summary>A small stream: commands, a timer, points, quotes and viewers, with something of every answer.</summary>
    private string Garden()
    {
        _f.Json["Name"] = "Garden stream";
        _f.Json["Counters"] = new JsonObject { ["deaths"] = new JsonObject { ["Name"] = "deaths", ["Amount"] = 42 } };
        _f.Json["StreamlabsOAuthToken"] = new JsonObject { ["accessToken"] = "abcdefabcdefabcdef34" };
        _f.Json["StreamingPlatformAuthentications"] = new JsonObject { ["Twitch"] = new JsonObject { ["UserID"] = "1", ["UserOAuthToken"] = new JsonObject { ["accessToken"] = "abcdefabcdefabcdef12" } } };
        _f.Json["OBSStudioServerPassword"] = "gardenpassword";
        void Command(string name, params JsonObject[] steps) => _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = name, ["IncludeExclamation"] = true, ["Triggers"] = new JsonArray(name) }, new JsonArray([.. steps]));
        JsonObject Chat(string text) => Step("ChatActionModel", 1, new() { ["ChatText"] = text });
        JsonObject Sound(string file) => Step("SoundActionModel", 6, new() { ["ActionType"] = 0, ["FilePath"] = file });
        Command("discord", Chat("Join us!"));
        Command("lurk", Chat("Thanks for the lurk, $username"));
        Command("horn", Chat("Honk!"), Sound("C:\\Sounds\\horn.mp3"));
        Command("bell", Sound("C:\\Sounds\\bell.mp3"));
        Command("score", Chat("The score is $gibberishword"));
        Command("lens", Step("StreamfogActionModel", 54, new() { ["ActionType"] = 0 }));
        Command("future", Step("FutureActionModel", 901));
        _f.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Socials" }, [Chat("Join our next stream!")]);
        _f.Quotes.Add((1, "I meant to do that", "Farming", null));
        for (var i = 0; i < 25; i++) _f.AddViewer((i + 100).ToString(System.Globalization.CultureInfo.InvariantCulture), "viewer" + i, i);
        _f.Write();
        return _f.Backup();
    }

    private sealed class FakeVoices : IImportAudio
    {
        public List<ImportedVoice> Heard { get; } = [];
        public ImportVoiceList Voices() => new() { Local = [new("espeak", "en-gb+f3", "eSpeak NG British (woman)", "en-gb", "Female")] };
        public IReadOnlyList<(string Id, string Name)> Devices() => [];
        public void AddVoice(ProfileImportDraft item, string name, ImportedVoice voice) { }
        public Task ListenAsync(ImportedVoice voice, CancellationToken cancel)
        {
            Heard.Add(voice);
            return Task.CompletedTask;
        }
    }

    [AvaloniaFact]
    public async Task Each_old_voice_is_listed_with_its_new_one_and_can_be_heard()
    {
        _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "welcome", ["IncludeExclamation"] = true, ["Triggers"] = new JsonArray("welcome") },
            [Step("TextToSpeechActionModel", 10, new() { ["ProviderType"] = 1, ["Voice"] = "UK English Female", ["Text"] = "Welcome in" })]);
        _f.Write();
        var voices = new FakeVoices();
        await using var vm = new MoveReportViewModel(_f.Reader(), _clipboard, audio: voices);
        var (window, _) = Show(vm, 700, 900);

        await vm.CheckAsync(_f.Backup());
        Pump();
        var row = Assert.Single(vm.Rows.OfType<MoveVoiceRow>());
        Assert.Contains("UK English Female", row.Text);
        Assert.Contains("eSpeak NG British (woman)", row.Text);
        var listen = Assert.Single(window.GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && Equals(b.Content, "Listen"));
        Save(window, "voices");

        listen.Command!.Execute(null);
        Pump();
        Assert.Equal("en-gb+f3", Assert.Single(voices.Heard).Voice);
        Assert.Empty(TestApp.BindingErrors.Errors);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Start_result_search_and_the_anonymous_summary()
    {
        var backup = Garden();
        var vm = new MoveReportViewModel(_f.Reader(), _clipboard);
        var (window, view) = Show(vm);
        Assert.True(view.FindControl<Button>("ChooseFile")!.IsEffectivelyVisible);
        var folder = Snapshot();

        await vm.CheckAsync(backup);
        Pump();
        Assert.Equal("", vm.Error);
        Assert.True(vm.IsResult);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), t => t.IsEffectivelyVisible && t.Text == "This shows what will move. Nothing in your Cuebot has been changed.");
        Assert.Equal(0, vm.Report!.NotAccountedFor);
        Assert.Contains(vm.Report.Tasks, t => t.Kind == MoveTaskKind.PickFile && t.Items.Count == 2);
        var html = vm.FileContent(html: true)!;
        var plain = vm.FileContent(html: false);
        File.WriteAllText(Path.Combine(ScreenshotDir, "move-report.html"), html);
        var total = vm.Rows.OfType<MoveTopRow>().Single().Numbers.Single(n => n.Title == "Will work");
        total.ShowCommand.Execute(null);
        Pump();
        Assert.Equal(total.Count, vm.Rows.OfType<MoveItemRow>().Sum(i => i.Item.Count).ToString(System.Globalization.CultureInfo.CurrentCulture));
        Assert.All(vm.Rows.OfType<MoveItemRow>(), i => Assert.True(MoveReport.IsCommand(i.Item.Group)));
        vm.ShowAllCommand.Execute(null);
        Pump();

        // A section opens under its line, by mouse or keyboard, and an item shows why.
        var list = view.FindControl<ListBox>("ReportRows")!;
        var commands = vm.Rows.OfType<MoveGroupRow>().First(r => r.Group == MoveGroup.ChatCommands);
        list.ScrollIntoView(commands);
        Pump();
        var container = (ListBoxItem)list.ContainerFromItem(commands)!;
        Assert.StartsWith("Chat commands: 7.", AutomationProperties.GetName(container));
        container.Focus();
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        Pump();
        Assert.True(commands.IsOpen);
        var horn = vm.Rows.OfType<MoveItemRow>().Single(r => r.Name == "horn");
        list.ScrollIntoView(horn);
        Pump();
        var at = ((Control)list.ContainerFromItem(horn)!).TranslatePoint(new Point(60, 8), window)!.Value;
        window.MouseDown(at, MouseButton.Left);
        window.MouseUp(at, MouseButton.Left);
        Pump();
        Assert.True(horn.IsOpen);
        Assert.Contains("Step 2 (Sound)", horn.Spoken);
        list.ScrollIntoView(vm.Rows.Count - 1);
        Pump();
        vm.Toggle(commands);
        Assert.DoesNotContain(vm.Rows, r => r is MoveItemRow);

        vm.Search = "horn";
        Pump();
        Assert.Equal(["horn"], vm.Rows.OfType<MoveItemRow>().Select(r => r.Name));
        vm.Search = "";
        vm.Filter = vm.Filters.Single(x => x.Outcome == MoveOutcome.NeedsYou);
        Pump();
        Assert.All(vm.Rows.OfType<MoveItemRow>(), r => Assert.Equal(MoveOutcome.NeedsYou, r.Item.Outcome));
        vm.Search = "horn";
        Assert.Equal(["horn"], vm.Rows.OfType<MoveItemRow>().Select(r => r.Name));
        Assert.Equal(plain, vm.FileContent(html: false));
        Assert.Equal(html, vm.FileContent(html: true));
        vm.ShowAnonymousCommand.Execute(null);
        Assert.Equal(MoveReportText.Anonymous(vm.Report), vm.AnonymousSummary);
        vm.CloseAnonymousCommand.Execute(null);
        vm.ShowAllCommand.Execute(null);

        // The summary is on the screen in full before anything is copied.
        vm.ShowAnonymousCommand.Execute(null);
        Pump();
        Assert.True(view.FindControl<TextBox>("AnonymousText")!.IsFocused);
        Assert.Null(_clipboard.Text);
        Assert.Equal(vm.AnonymousSummary, view.FindControl<TextBox>("AnonymousText")!.Text);
        Assert.DoesNotContain("horn", vm.AnonymousSummary, StringComparison.OrdinalIgnoreCase);
        await vm.CopyAnonymousCommand.ExecuteAsync(null);
        Assert.Equal(vm.AnonymousSummary, _clipboard.Text);

        Assert.StartsWith("<!DOCTYPE html>", vm.FileContent(html: true));
        vm.CloseCommand.Execute(null);
        Assert.True(vm.IsStart);
        Assert.Null(vm.FileContent(html: false));
        Assert.Equal(folder, Snapshot());
        _f.AssertNothingLeft();
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Reading_shows_progress_and_can_be_cancelled()
    {
        Garden();
        using var gate = new ManualResetEventSlim();
        using var reached = new ManualResetEventSlim();
        var vm = new MoveReportViewModel(_f.Reader(running: _ =>
        {
            reached.Set();
            gate.Wait(TimeSpan.FromSeconds(10));
            return false;
        }));
        var (window, view) = Show(vm);
        var check = vm.CheckAsync(_f.Folder);
        Assert.True(await Task.Run(() => reached.Wait(TimeSpan.FromSeconds(10))));
        Pump();
        Assert.True(vm.IsBusy);
        Assert.True(view.FindControl<Button>("CancelRead")!.IsEffectivelyVisible);
        Assert.True(view.FindControl<Button>("CancelRead")!.IsFocused);
        vm.CancelCommand.Execute(null);
        gate.Set();
        await check;
        Pump();
        Assert.True(vm.IsStart);
        Assert.StartsWith("Stopped.", vm.Status);
        Assert.False(vm.HasError);
        _f.AssertNothingLeft();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Errors_say_what_to_do_and_several_profiles_can_be_chosen()
    {
        var backup = Garden();
        var broken = Path.Combine(_f.Folder, "..", "broken.miubackup");
        File.WriteAllBytes(broken, File.ReadAllBytes(backup)[..2000]);
        var vm = new MoveReportViewModel(_f.Reader());
        var (window, view) = Show(vm);
        await vm.CheckAsync(broken);
        Pump();
        Assert.True(vm.HasError);
        Assert.Contains("Nothing in your Cuebot has been changed.", vm.Advice);
        Assert.True(view.FindControl<Button>("ChooseFile")!.IsEffectivelyVisible);

        _f.Json["Name"] = "Weekend stream";
        File.WriteAllText(Path.Combine(_f.Folder, "a1a1a1a1-0000-4000-8000-000000000002.miu3"), _f.Json.ToJsonString());
        File.Copy(_f.DatabasePath, Path.Combine(_f.Folder, "a1a1a1a1-0000-4000-8000-000000000002.db3"));
        await vm.CheckAsync(_f.Folder);
        Pump();
        Assert.Equal(2, vm.Choices.Count);
        Assert.Contains(vm.Choices, c => c.Spoken.Contains("Weekend stream", StringComparison.Ordinal));
        Assert.Contains(vm.Choices, c => c.Spoken.Contains("Garden stream", StringComparison.Ordinal));
        await vm.Choices.Single(c => c.FileName == Path.GetFileName(_f.SettingsPath)).CheckCommand.ExecuteAsync(null);
        Assert.True(vm.IsResult, vm.Error);
        window.Close();
    }

    [AvaloniaFact]
    public async Task Profile_choices_do_not_echo_a_password_or_an_unreadable_name()
    {
        Garden();
        _f.Json["Name"] = "gardenpassword";
        File.WriteAllText(_f.SettingsPath, _f.Json.ToJsonString());
        File.WriteAllText(Path.Combine(_f.Folder, "other.miu3"), "{");
        var vm = new MoveReportViewModel(_f.Reader());
        await vm.CheckAsync(_f.Folder);
        Assert.Equal(2, vm.Choices.Count);
        Assert.All(vm.Choices, choice =>
        {
            Assert.DoesNotContain("gardenpassword", choice.Spoken);
            Assert.DoesNotContain(_f.Folder, choice.Spoken);
        });
        _f.AssertNothingLeft();
    }

    [AvaloniaFact]
    public async Task A_second_file_wins_even_if_the_first_read_finishes_last()
    {
        Garden();
        using var second = new SourceFixture();
        second.Json["Name"] = "Another stream";
        second.Write();
        using var gate = new ManualResetEventSlim();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var vm = new MoveReportViewModel(_f.Reader(running: _ =>
        {
            reached.TrySetResult();
            gate.Wait(TimeSpan.FromSeconds(10));
            return false;
        }));
        var first = vm.CheckAsync(_f.Folder);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        var next = vm.CheckAsync(second.Backup());
        gate.Set();
        await Task.WhenAll(first, next);
        Assert.Equal("Another stream", vm.Report?.ProfileName);
        _f.AssertNothingLeft();
    }

    [AvaloniaTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Leaving_the_tab_or_exiting_stops_a_read(bool exit)
    {
        Garden();
        using var gate = new ManualResetEventSlim();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = _f.Reader(running: _ =>
        {
            reached.TrySetResult();
            gate.Wait(TimeSpan.FromSeconds(10));
            return false;
        });
        await using var host = AppHost.Create(_f.Paths, overrides: s => s.AddSingleton(reader));
        var page = new MainWindowViewModel(host).Pages.OfType<ImportExportViewModel>().Single();
        page.SelectedTab = ImportExportViewModel.OtherBotTab;
        var check = page.OtherBot!.CheckAsync(_f.Folder);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        using var release = page.OtherBot.Stopping.Register(gate.Set);
        if (exit) await host.DisposeAsync();
        else page.SelectedTab = ImportExportViewModel.ImportTab;
        gate.Set();
        await check;
        Assert.True(page.OtherBot.IsStart);
        _f.AssertNothingLeft();
    }

    [AvaloniaFact]
    public async Task Only_the_private_report_has_command_names_and_neither_output_has_logins_or_viewer_data()
    {
        var source = ProfileMaker.Write(_f.Folder, new(HistoryCount: 2, Unknowns: true, DamagedRow: true));
        var vm = new MoveReportViewModel(_f.Reader(), _clipboard);
        var (window, _) = Show(vm);
        await vm.CheckAsync(source.BackupPath);
        Assert.True(vm.IsResult, vm.Error);
        foreach (var group in vm.Rows.OfType<MoveGroupRow>().ToArray()) vm.Toggle(group);
        foreach (var row in vm.Rows.OfType<MoveFoldRow>().Where(r => r is not MoveGroupRow)) vm.Toggle(row);
        var visible = string.Join("\n", vm.Rows.Select(r => r.Spoken)) + window.Title + vm.Error + vm.Advice + vm.Status;
        vm.ShowAnonymousCommand.Execute(null);
        await vm.CopyAnonymousCommand.ExecuteAsync(null);
        var outputs = visible + vm.FileContent(true) + vm.FileContent(false) + _clipboard.Text + string.Join("\n", _f.Log.Recent());
        foreach (var marker in source.Secrets.Values.Concat(source.PrivateMarkers))
            Assert.False(outputs.Contains(marker, StringComparison.OrdinalIgnoreCase));
        window.Close();
        _f.AssertNothingLeft();
    }

    [AvaloniaFact]
    public async Task Empty_locked_and_too_new_files_have_safe_messages_and_leave_no_copy()
    {
        Garden();
        var empty = Path.Combine(_f.Folder, "private-marker.miubackup");
        File.WriteAllBytes(empty, []);
        var vm = new MoveReportViewModel(_f.Reader());
        await Bad(empty);
        using (File.Open(_f.SettingsPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None)) await Bad(_f.SettingsPath);
        _f.Json["Version"] = 99;
        _f.Write();
        await Bad(_f.SettingsPath);
        Assert.Contains("newer", vm.Error);

        async Task Bad(string path)
        {
            await vm.CheckAsync(path);
            Assert.True(vm.HasError);
            Assert.DoesNotContain(Path.GetFileName(path), vm.Error + vm.Advice + string.Join("\n", _f.Log.Recent()));
            _f.AssertNothingLeft();
        }
    }

    [AvaloniaFact]
    public async Task Saving_and_copying_never_echo_private_errors_or_leave_old_text()
    {
        var vm = new MoveReportViewModel(_f.Reader(), _clipboard);
        await vm.CheckAsync(Garden());
        await vm.SaveAsync("report.html", () => throw new UnauthorizedAccessException("private-marker"));
        Assert.Contains("Could not save", vm.Status);
        Assert.DoesNotContain("private-marker", vm.Status);
        var stream = new MemoryStream();
        stream.Write(new byte[100_000]);
        stream.Position = 0;
        await vm.SaveAsync("report.html", () => Task.FromResult<Stream>(stream));
        Assert.Equal(vm.FileContent(true), System.Text.Encoding.UTF8.GetString(stream.ToArray()));
        vm.ShowAnonymousCommand.Execute(null);
        _clipboard.Fail = true;
        await vm.CopyAnonymousCommand.ExecuteAsync(null);
        Assert.DoesNotContain("private-marker", vm.Status);
        Assert.Null(_clipboard.Text);
    }

    [AvaloniaTheory]
    [InlineData("NUL.html")]
    [InlineData("aux.backup.txt")]
    [InlineData("LPT².txt")]
    public async Task Saving_rejects_reserved_windows_names_before_opening_the_file(string fileName)
    {
        if (!OperatingSystem.IsWindows()) return;
        await using var vm = new MoveReportViewModel(_f.Reader());
        await vm.CheckAsync(Garden());
        Assert.True(vm.IsResult);

        var opened = false;
        await vm.SaveAsync(fileName, () =>
        {
            opened = true;
            return Task.FromResult<Stream>(new MemoryStream());
        });

        Assert.False(opened);
        Assert.Contains("reserved by Windows", vm.Status);
    }

    [AvaloniaFact]
    public async Task Viewer_rows_are_bounded_and_the_window_keeps_processing_input()
    {
        var count = Environment.GetEnvironmentVariable("CUEBOT_VIEWER_BENCHMARK") == "1" ? 100_000 : 100;
        var source = await Task.Run(() => ProfileMaker.Write(_f.Folder, new(ViewerCount: count)), TestContext.Current.CancellationToken);
        using var release = new ManualResetEventSlim();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var vm = new MoveReportViewModel(_f.Reader(running: _ =>
        {
            reached.TrySetResult();
            release.Wait(TimeSpan.FromSeconds(10));
            return false;
        }));
        var (window, _) = Show(vm);
        var check = vm.CheckAsync(source.SettingsPath);
        try
        {
            await reached.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            await Dispatcher.UIThread.InvokeAsync(() => Assert.True(vm.IsBusy), DispatcherPriority.Input);
        }
        finally
        {
            release.Set();
            await check;
        }
        Pump();
        Assert.Equal(count, vm.Report!.Count(MoveGroup.Viewers));
        var viewers = vm.Rows.OfType<MoveGroupRow>().Single(r => r.Group == MoveGroup.Viewers);
        Assert.InRange(viewers.Items.Count, 1, 7);
        _f.AssertNothingLeft();
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_long_report_makes_only_the_lines_on_the_screen()
    {
        for (var i = 0; i < 3000; i++) _f.AddCommand("ChatCommandModel", 1, new() { ["Name"] = "command " + i });
        _f.Write();
        var vm = new MoveReportViewModel(_f.Reader());
        var (window, view) = Show(vm);
        await vm.CheckAsync(_f.SettingsPath);
        Pump();
        vm.Toggle(vm.Rows.OfType<MoveGroupRow>().First());
        Pump();
        Assert.True(vm.Rows.Count > 3000);
        Assert.InRange(view.FindControl<ListBox>("ReportRows")!.GetRealizedContainers().Count(), 1, 80);
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(1280, 850, "")]
    [InlineData(960, 600, "-960")]
    public async Task The_page_fits_the_smallest_window_and_the_old_import_points_to_it(int width, int height, string suffix)
    {
        var backup = Garden();
        using var gate = new ManualResetEventSlim();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var reader = _f.Reader(running: _ =>
        {
            reached.TrySetResult();
            gate.Wait(TimeSpan.FromSeconds(10));
            return false;
        });
        await using var host = AppHost.Create(_f.Paths, overrides: s => s.AddSingleton(reader));
        var main = new MainWindowViewModel(host);
        var window = new MainWindow { DataContext = main, Width = width, Height = height };
        window.Show();
        var page = main.Pages.OfType<ImportExportViewModel>().Single();
        main.SelectedPage = page;
        page.ImportText = File.ReadAllText(_f.SettingsPath);
        page.PreviewCommand.Execute(null);
        Assert.Contains("\"Import from another bot\"", page.ImportStatus);
        page.SelectedTab = ImportExportViewModel.OtherBotTab;
        Pump();
        Save(window, "start" + suffix);
        var vm = page.OtherBot!;
        var check = vm.CheckAsync(_f.Folder);
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        Save(window, "progress" + suffix);
        vm.CancelCommand.Execute(null);
        gate.Set();
        await check;
        await page.OtherBot!.CheckAsync(backup);
        Pump();
        Assert.True(page.OtherBot.IsResult, page.OtherBot.Error);
        Save(window, "result" + suffix);
        var view = window.GetVisualDescendants().OfType<MoveReportView>().Single();
        foreach (var button in view.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.TemplatedParent is null))
        {
            var left = button.TranslatePoint(default, window)!.Value.X;
            Assert.True(left >= 0 && left + button.Bounds.Width <= width, $"{button.Name} sticks out");
        }
        var list = view.FindControl<ListBox>("ReportRows")!;
        Assert.True(list.Bounds.Height > 200);
        var commands = vm.Rows.OfType<MoveGroupRow>().First(r => r.Group == MoveGroup.ChatCommands);
        vm.Toggle(commands);
        var horn = vm.Rows.OfType<MoveItemRow>().Single(r => r.Name == "horn");
        vm.Toggle(horn);
        Pump();
        list.ScrollIntoView(vm.Rows.Count - 1);
        Pump();
        Save(window, "totals" + suffix);
        list.ScrollIntoView(commands);
        Pump();
        Save(window, "opened" + suffix);
        vm.Filter = vm.Filters.Single(f => f.Outcome == MoveOutcome.NeedsYou);
        Pump();
        Save(window, "filtered" + suffix);
        vm.ShowAllCommand.Execute(null);
        vm.ShowAnonymousCommand.Execute(null);
        Pump();
        Save(window, "anonymous" + suffix);
        vm.CloseCommand.Execute(null);
        await vm.CheckAsync(Path.Combine(_f.Folder, "missing.miubackup"));
        Pump();
        Save(window, "error" + suffix);
        _f.Json["Name"] = "Weekend stream";
        File.WriteAllText(Path.Combine(_f.Folder, "a1a1a1a1-0000-4000-8000-000000000002.miu3"), _f.Json.ToJsonString());
        await vm.CheckAsync(_f.Folder);
        Pump();
        Save(window, "choose" + suffix);
        Assert.True(vm.HasChoices);
        _f.AssertNothingLeft();
        window.Close();
    }

    private string[] Snapshot() => !Directory.Exists(_f.Paths.Shared) ? [] : [.. Directory.GetFiles(_f.Paths.Shared, "*", SearchOption.AllDirectories).Order(StringComparer.Ordinal)
        .Select(path => path + Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))))];
}
