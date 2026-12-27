using System.Text.Json.Nodes;
using Avalonia;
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
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Tests.Transfer.Profile;
using Microsoft.Extensions.DependencyInjection;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.UiTests.Transfer;

/// <summary>The import in the real window: every state is saved to tests/Cuebot.UiTests/screenshots with the "import-" prefix, in both themes.</summary>
public sealed class MoveImportAppTests : IDisposable
{
    private static readonly string ScreenshotDir = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"));
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-ui-move-").FullName;
    private readonly SourceFixture _source = new();

    public MoveImportAppTests() => TestApp.BindingErrors.Clear();

    public void Dispose()
    {
        _source.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Saves both themes, and checks that no button is cut off.</summary>
    private static void Save(Window window, string name)
    {
        var app = Application.Current!;
        var original = app.RequestedThemeVariant;
        foreach (var (theme, suffix) in new[] { (ThemeVariant.Light, "-light"), (ThemeVariant.Dark, "") })
        {
            app.RequestedThemeVariant = theme;
            Pump();
            TestApp.SaveFrame(window, Path.Combine(ScreenshotDir, $"import-{name}{suffix}.png"));
        }
        app.RequestedThemeVariant = original;
        Pump();
        var view = window.GetVisualDescendants().OfType<MoveReportView>().Single();
        foreach (var control in view.GetVisualDescendants().OfType<Control>().Where(c => c is Button or ComboBox or TextBox && c.IsEffectivelyVisible && c.TemplatedParent is null))
        {
            var left = control.TranslatePoint(default, window)!.Value.X;
            Assert.True(left >= 0 && left + control.Bounds.Width <= window.Width, $"{name}: {control.Name} {(control as Button)?.Content} sticks out");
            Assert.False(control is Button b && b.Content is null or "", $"{name}: a button without words");
        }
    }

    private string Backup()
    {
        JsonObject Say(string text) => Step("ChatActionModel", 1, new() { ["ChatText"] = text });
        JsonObject Speak(int service, string voice) => Step("TextToSpeechActionModel", 10, new() { ["ProviderType"] = service, ["Voice"] = voice, ["Text"] = "Welcome in" });
        void Command(string name, params JsonObject[] steps) =>
            _source.AddCommand("ChatCommandModel", 1, new() { ["Name"] = name, ["IncludeExclamation"] = true, ["Triggers"] = new JsonArray(name) }, [.. steps]);
        _source.Json["Name"] = "Garden stream";
        _source.Json["Counters"] = new JsonObject { ["deaths"] = new JsonObject { ["Name"] = "deaths", ["Amount"] = 42, ["SaveToFile"] = true } };
        _source.Json["StreamlabsOAuthToken"] = new JsonObject { ["accessToken"] = "abcdefabcdefabcdef34" };
        Command("discord", Say("Join us!"));
        Command("lurk", Say("Thanks for the lurk, $username"));
        Command("horn", Say("Honk!"), Step("SoundActionModel", 6, new() { ["ActionType"] = 0, ["FilePath"] = "C:\\Sounds\\horn.mp3" }));
        Command("welcome", Speak(3, "Joanna"), Speak(6, ""));
        Command("future", Step("FutureActionModel", 901));
        _source.AddCommand("TimerCommandModel", 3, new() { ["Name"] = "Socials" }, [Say("Join our next stream!")]);
        _source.Quotes.Add((1, "I meant to do that", "Farming", "03/04/2024 10:00:00 +00:00"));
        for (var i = 0; i < 25; i++) _source.AddViewer((i + 100).ToString(System.Globalization.CultureInfo.InvariantCulture), "viewer" + i, i * 100, new() { ["Notes"] = i == 3 ? "Knows a lot about tomatoes" : null });
        for (var i = 0; i < 60; i++) _source.AddViewer("", "gardener" + i, 40 + i);
        for (var i = 0; i < 4; i++)
            _source.AddViewer("", "bean" + i, 500, new() { ["PlatformData"] = new JsonObject { ["YouTube"] = new JsonObject { ["Platform"] = 3, ["ID"] = "UCabcdefghijklmnopqrst0" + i, ["Username"] = "bean" + i, ["DisplayName"] = "bean" + i } } });
        _source.Write();
        return _source.Backup();
    }

    private AppHost Host()
    {
        var host = AppHost.Create(new AppPaths(_dir), overrides: s => s.AddSingleton(_source.Reader()).AddSingleton<IImportAudio>(new MovePage.Voices()));
        // As the app does: the pages read the open profile on the UI thread.
        host.Get<ProfileService>().EditDispatcher = edit => Dispatcher.UIThread.InvokeAsync(edit).GetTask();
        return host;
    }

    private static (MainWindow Window, MainWindowViewModel Main, MoveReportViewModel Vm) Show(AppHost host, int width, int height)
    {
        var main = new MainWindowViewModel(host);
        var window = new MainWindow { DataContext = main, Width = width, Height = height };
        window.Show();
        var page = main.Pages.OfType<ImportExportViewModel>().Single();
        main.SelectedPage = page;
        page.SelectedTab = ImportExportViewModel.OtherBotTab;
        Pump();
        return (window, main, page.OtherBot!);
    }

    private static T Find<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name && c.IsEffectivelyVisible);

    private static void Focused(Window window, string name) => Assert.Equal(name, (window.FocusManager?.GetFocusedElement() as Control)?.Name);

    private static void Bottom(Window window, string scroller)
    {
        Find<ScrollViewer>(window, scroller).ScrollToEnd();
        Pump();
    }

    [AvaloniaTheory]
    [InlineData(1280, 850, "")]
    [InlineData(960, 600, "-narrow")]
    public async Task From_the_backup_to_the_end_in_the_window(int width, int height, string suffix)
    {
        var backup = Backup();
        await using var host = Host();
        var (window, _, vm) = Show(host, width, height);
        var (import, after) = (vm.Import!, vm.After!);
        await vm.CheckAsync(backup);
        Pump();
        Assert.True(vm.IsResult, vm.Error);
        Save(window, "report" + suffix);
        Find<Button>(window, "NextStep").Command!.Execute(null);
        import.ChooseCounterFolder(Path.Combine(Path.GetTempPath(), "Cuebot counters"));
        await import.PlanAsync();
        Pump();
        Focused(window, "BackButton");
        Assert.Contains("each viewer row", import.AgainText);
        Save(window, "questions" + suffix);
        Find<ScrollViewer>(window, "ImportScroll").Offset = new Vector(0, 420);
        Pump();
        Save(window, "questions-middle" + suffix);
        import.Rows[0].ToggleCommand.Execute(null);
        Bottom(window, "ImportScroll");
        Save(window, "what-happens" + suffix);

        // No safety backup, then the import with its progress.
        var service = host.Get<ProfileImportService>();
        var makeBackup = service.Backup;
        service.Backup = () => throw new IOException("full");
        await import.ImportAsync();
        Pump();
        Focused(window, "ConfirmCancel");
        Save(window, "no-backup" + suffix);
        window.KeyPressQwerty(PhysicalKey.Escape, RawInputModifiers.None);
        Pump();
        Assert.False(import.HasConfirm);
        Assert.Contains(import.Rows, r => r.Title == "Comes in");

        service.Backup = makeBackup;
        using var gate = new ManualResetEventSlim();
        var reached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.Transaction.Written = step =>
        {
            if (step != ActionStore.Id) return;
            reached.TrySetResult();
            gate.Wait(TimeSpan.FromSeconds(20));
        };
        var running = import.ImportAsync();
        await reached.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken);
        Pump();
        Focused(window, "CancelWork");
        Save(window, "progress" + suffix);
        gate.Set();
        await running;
        service.Transaction.Written = null;
        await after.RefreshAsync();
        Pump();
        Assert.True(vm.IsAfter, import.Error + import.Notice);
        Focused(window, "NewBackup");
        // The status bar still counts the deliberately failed safety backup above.
        var error = Assert.Single(host.Get<Cuebot.Core.Logging.AppLog>().Recent(), e => e.Level == Cuebot.Core.Logging.LogLevel.Error);
        Assert.StartsWith("The backup before the import failed (IOException)", error.Message, StringComparison.Ordinal);
        Save(window, "result" + suffix);
        Find<ScrollViewer>(window, "OpenPanel").Offset = new Vector(0, 620);
        Pump();
        Save(window, "to-do" + suffix);
        Bottom(window, "OpenPanel");
        Save(window, "end" + suffix);

        await after.ShowWaitingCommand.ExecuteAsync(null);
        Pump();
        Focused(window, "WaitingSearch");
        Save(window, "waiting" + suffix);
        after.Waiting.Rows[0].LeaveOutCommand.Execute(null);
        Pump();
        Save(window, "leave-out" + suffix);
        after.Waiting.Confirm!.CancelCommand.Execute(null);
        host.Get<Cuebot.Core.Users.UserRegistry>().Handle(new Cuebot.Core.Events.BotEvent(Cuebot.Core.Chat.ChatHub.MessageEvent, new Dictionary<string, object?>
            { ["platform"] = "twitch", ["user"] = "gardenerlive", ["userId"] = "9000", ["message"] = "hi", ["rawInput"] = "hi" }));
        after.Waiting.Rows[0].GiveCommand.Execute(null);
        after.Waiting.ViewerSearch = "garden";
        for (var i = 0; i < 500 && after.Waiting.Matches.Count == 0; i++) await Task.Delay(10, TestContext.Current.CancellationToken);
        Pump();
        Focused(window, "ViewerSearch");
        Save(window, "give" + suffix);
        after.Waiting.StopGivingCommand.Execute(null);
        after.Waiting.CloseCommand.Execute(null);
        Pump();

        after.SwitchCommand.Execute(null);
        Pump();
        Save(window, "switch" + suffix);
        after.Confirm!.CancelCommand.Execute(null);
        await after.FinishCommand.ExecuteAsync(null);
        Pump();
        Save(window, "finish" + suffix);
        after.Confirm!.CancelCommand.Execute(null);
        after.NewBackupCommand.Execute(null);
        await vm.RefreshAsync();
        Pump();
        Focused(window, "ChooseFile");
        Save(window, "start-again" + suffix);
        vm.ShowAfterCommand.Execute(null);
        await after.RefreshAsync();
        await after.UndoCommand.ExecuteAsync(null);
        Pump();
        Save(window, "undo" + suffix);
        await MovePage.YesAsync(after.Confirm);
        Pump();
        Save(window, "undone" + suffix);
        Assert.StartsWith("The import was undone.", after.Message, StringComparison.Ordinal);
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join('\n', TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Every_place_of_the_to_do_list_and_every_action_can_be_opened()
    {
        await using var host = Host();
        var (window, main, vm) = Show(host, 1280, 850);
        foreach (var place in MovePlace.All.Distinct())
        {
            Assert.Contains(main.Pages, p => p.Title == place.Page);
            if (place.Card is { } card) Assert.True(main.ShowCard(card), card);
            Assert.Equal(place.Page, place.Card is null ? place.Page : main.SelectedPage.Title);
        }
        await vm.CheckAsync(Backup());
        vm.NextCommand.Execute(null);
        await vm.Import!.PlanAsync();
        await vm.Import.ImportAsync();
        await vm.After!.RefreshAsync();
        var row = vm.After.ToDo.First(t => t.HasPlace);
        row.OpenCommand.Execute(null);
        Assert.Equal(row.OpenText, "Open " + main.SelectedPage.Title);
        vm.After.ToApprove.Single(a => a.Name == "lurk").OpenCommand.Execute(null);
        Assert.Equal("Actions", main.SelectedPage.Title);

        // Approved there, it is gone from the list when the page is shown again.
        var lurk = host.Get<ProfileService>().Profile.Actions.Single(a => a.Name == "lurk");
        StepApproval.Approve(lurk, []);
        host.Get<ProfileService>().NotifyChanged();
        main.SelectedPage = main.Pages.OfType<ImportExportViewModel>().Single();
        Pump();
        for (var i = 0; i < 500 && vm.After.ToApprove.Any(a => a.Name == "lurk"); i++) await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.DoesNotContain(vm.After.ToApprove, a => a.Name == "lurk");
        window.Close();
    }

    [AvaloniaFact]
    public async Task Files_are_dropped_on_the_page_and_several_are_refused()
    {
        var path = Backup();
        await using var host = Host();
        var (window, _, vm) = Show(host, 1280, 850);
        var storage = window.StorageProvider;
        var file = await storage.TryGetFileFromPathAsync(new Uri(path));
        Assert.NotNull(file);
        var over = Find<Button>(window, "ChooseFile").TranslatePoint(new Point(400, 200), window)!.Value;

        DragDropEffects? effect = null;
        window.AddHandler(DragDrop.DragOverEvent, (_, e) => effect = e.DragEffects, Avalonia.Interactivity.RoutingStrategies.Bubble, handledEventsToo: true);
        Assert.Equal(DragDropEffects.Copy, Drop(file, file));
        Assert.Contains("one backup file or one folder", vm.Status);
        Drop(file);
        for (var i = 0; i < 1000 && !vm.IsResult; i++) await Task.Delay(10, TestContext.Current.CancellationToken);
        Assert.True(vm.IsResult, vm.Error);
        vm.NextCommand.Execute(null);
        Pump();
        Assert.Equal(DragDropEffects.None, Drop(file));
        Assert.True(vm.IsImport);
        window.Close();

        DragDropEffects Drop(params Avalonia.Platform.Storage.IStorageItem[] items)
        {
            var data = new DataTransfer();
            foreach (var item in items) data.Add(DataTransferItem.CreateFile(item));
            window.DragDrop(over, Avalonia.Input.Raw.RawDragEventType.DragEnter, data, DragDropEffects.Copy);
            window.DragDrop(over, Avalonia.Input.Raw.RawDragEventType.DragOver, data, DragDropEffects.Copy);
            window.DragDrop(over, Avalonia.Input.Raw.RawDragEventType.Drop, data, DragDropEffects.Copy);
            Pump();
            return effect!.Value;
        }
    }

    [AvaloniaFact]
    public async Task Keyboard_can_choose_a_counter_in_the_narrow_window()
    {
        var path = Backup();
        await using var host = Host();
        var (window, _, vm) = Show(host, 960, 600);
        await vm.CheckAsync(path);
        vm.NextCommand.Execute(null);
        await vm.Import!.PlanAsync();
        await vm.Import.ImportAsync();
        await vm.After!.RefreshAsync();
        host.Get<GlobalVariables>().SetValue("deaths", 51L, persist: true);
        vm.After.NewBackupCommand.Execute(null);
        await vm.CheckAsync(path);
        vm.NextCommand.Execute(null);
        await vm.Import.PlanAsync();
        Pump();
        var all = Find<CheckBox>(window, "ReplaceAll");
        Assert.True(all.Focus());
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        await vm.Import.PlanAsync();
        Pump();
        Assert.True(vm.Import.ReplaceAll, "Space did not tick all the changes.");
        var row = window.GetVisualDescendants().OfType<CheckBox>().Single(c => c.DataContext is MoveEditRow && c.IsEffectivelyVisible);
        Assert.Contains("deaths", Avalonia.Automation.AutomationProperties.GetName(row));
        Assert.True(row.Focus());
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        await vm.Import.PlanAsync();
        Pump();
        Assert.False(vm.Import.ReplaceAll);
        Assert.True(row.IsFocused, "Lost focus after choosing one item.");
        Save(window, "replacements-narrow");
        Assert.Empty(TestApp.BindingErrors.Errors);
        window.Close();
    }
}
