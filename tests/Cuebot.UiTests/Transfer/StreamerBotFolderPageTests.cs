using System.IO.Compression;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App.Shell;
using Cuebot.App.ViewModels.Transfer;
using Cuebot.App.Views.Transfer;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Desktop.Clipboard;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.StreamerBot.Folder;
using Cuebot.UiTests.Support;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.UiTests.Transfer;

/// <summary>"Bring everything from Streamer.bot" on the Import tab: choosing, reading, reviewing, importing and what is left to do. All data is made up.</summary>
public sealed class StreamerBotFolderPageTests : IAsyncDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot-ui-sbfolder-").FullName;
    private readonly ServiceProvider _services;
    private readonly List<IStreamerBotPart> _parts = [];
    private readonly FakeClipboard _clipboard = new();
    private readonly ImportExportViewModel _vm;
    private bool _running;
    private string? _found;

    public StreamerBotFolderPageTests()
    {
        _services = new ServiceCollection().AddCuebotCore(new AppPaths(Path.Combine(_dir, "cuebot"))).AddTransferFeatures()
            .AddSingleton(sp => new StreamerBotFolderImport(sp.GetRequiredService<TransferService>(), () => _parts, sp.GetRequiredService<Cuebot.Core.Logging.AppLog>()) { Backup = () => "cuebot-backup-test.zip" })
            .AddSingleton<IClipboardService>(_clipboard).AddSingleton<StreamerBotFolderViewModel>().BuildServiceProvider();
        Folder.Find = () => new StreamerBotProgram(_running, _found);
        _vm = new(Get<TransferService>(), Get<ProfileService>(), Get<CommandStore>(), Get<GlobalVariables>(), _clipboard, null, Folder);
        TestApp.BindingErrors.Clear();
    }

    private T Get<T>() where T : notnull => _services.GetRequiredService<T>();
    private StreamerBotFolderViewModel Folder => Get<StreamerBotFolderViewModel>();
    private string Sb => Path.Combine(_dir, "Streamer.bot");

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        Directory.Delete(_dir, recursive: true);
    }

    private string MakeFolder(bool withItems = true)
    {
        var data = Directory.CreateDirectory(Path.Combine(Sb, "data")).FullName;
        File.WriteAllText(Path.Combine(data, "settings.json"), """{"version":34,"t":"2026-03-04T12:00:00Z","timedActions":{"timers":[]}}""");
        if (!withItems) return Sb;
        File.WriteAllText(Path.Combine(data, "actions.json"), """
            {"version":24,"t":"2026-03-04T12:00:00Z","queues":[],"actions":[
            {"id":"11111111-1111-1111-1111-111111111111","enabled":true,"name":"Raid welcome","group":"Chat","triggers":[{"id":"33333333-3333-3333-3333-333333333333","type":107,"enabled":true,"min":-1,"max":-1}],"subActions":[]},
            {"id":"11111111-1111-1111-1111-111111111112","enabled":true,"name":"Hydrate","group":"Rewards","triggers":[],"subActions":[]}]}
            """);
        File.WriteAllText(Path.Combine(data, "commands.json"), """
            {"version":7,"commands":[{"id":"22222222-2222-2222-2222-222222222222","name":"Hi","enabled":true,"mode":0,"command":"!hi","sources":1025}]}
            """);
        return Sb;
    }

    private Window Open()
    {
        var window = new Window { Content = new ImportExportView { DataContext = _vm }, Width = 1280, Height = 860 };
        window.Show();
        Pump();
        return window;
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Named<T>(Window window, string name) where T : Control => window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    private static void Shoot(Window window, string name)
    {
        var dir = Directory.CreateDirectory(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"))).FullName;
        var app = Application.Current!;
        var original = app.RequestedThemeVariant;
        try
        {
            foreach (var (theme, suffix) in new[] { (ThemeVariant.Dark, ""), (ThemeVariant.Light, "-light") })
            {
                app.RequestedThemeVariant = theme;
                Pump();
                TestApp.SaveFrame(window, Path.Combine(dir, $"transfer-{name}{suffix}.png"));
            }
        }
        finally
        {
            app.RequestedThemeVariant = original;
            Pump();
        }
    }

    private static void Close(Window window)
    {
        Pump();
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        window.Close();
    }

    [AvaloniaFact]
    public async Task A_folder_is_reviewed_imported_and_leaves_a_list_to_copy()
    {
        StreamerBotWrite? got = null;
        _parts.Add(new FakePart("viewers", 20, "Viewers", "1,204 viewers: names, first and last message, roles.", clashes: 37,
            notes: ["3 records had no id and stay out.", "Who is in chat right now is not kept."], write: w => got = w));
        _parts.Add(new FakePart("obs", 70, "OBS connections", "2 connections, switched off.", toDo: ["Connect OBS on Connect > OBS & Stream Apps.", "Sign in to Twitch again."]));
        var left = new FakePart("files", 80, "File watchers", "1 watcher.");
        _parts.Add(left);
        var window = Open();
        Assert.True(Named<Border>(window, "FolderCard").IsEffectivelyVisible);
        Assert.NotEqual("ChooseFolder", (window.FocusManager!.GetFocusedElement() as Control)?.Name);   // opening the page leaves the keyboard alone
        Shoot(window, "sbfolder-start");

        await Folder.ChooseAsync(MakeFolder());
        Pump();
        Assert.True(_vm.IsFolder);
        Assert.Contains("4 March 2026", _vm.PreviewHeader);
        Assert.Equal("ImportSelected", (window.FocusManager!.GetFocusedElement() as Control)?.Name);
        Assert.Contains("3 item(s) ready", _vm.ImportStatus);
        Assert.False(Named<Border>(window, "FolderCard").IsEffectivelyVisible);
        Assert.False(Named<TextBox>(window, "ImportBox").IsEffectivelyVisible);
        Assert.Equal(["Viewers", "OBS connections", "File watchers"], Folder.Parts.Select(p => p.Title));
        Assert.All(Named<ItemsControl>(window, "PartList").GetVisualDescendants().OfType<CheckBox>(), c => Assert.NotEmpty(AutomationProperties.GetName(c)!));
        Assert.True(Named<RadioButton>(window, "KeepMine").IsChecked);
        Assert.Contains("37", Folder.ClashText);
        var notes = window.GetVisualDescendants().OfType<Expander>().Single(e => e.IsEffectivelyVisible);
        Assert.Equal("Viewers: 2 notes", AutomationProperties.GetName(notes));
        notes.IsExpanded = true;
        Shoot(window, "sbfolder-review");

        // The question is only there while a ticked part has clashes.
        Folder.Parts[0].Include = false;
        Pump();
        Assert.False(Named<StackPanel>(window, "ClashChoice").IsEffectivelyVisible);
        Folder.Parts[0].Include = true;
        Pump();
        Named<RadioButton>(window, "TakeTheirs").IsChecked = true;
        Folder.Parts[2].Include = false;

        await _vm.ImportCommand.ExecuteAsync(null);
        Pump();
        Assert.True(got!.Replace);
        Assert.False(left.Written);
        Assert.False(_vm.HasPlan);
        Assert.Equal(2, Get<ProfileService>().Snapshot.Actions.Count);
        Assert.Equal(["Twitch:Message", "YouTube:Message"], Assert.Single(Get<CommandStore>().Snapshot).Sources);
        Assert.Contains("Viewers done.", _vm.ResultLines);
        Assert.Contains(_vm.ResultLines, l => l.Contains("cuebot-backup-test.zip"));
        Assert.True(_vm.HasEnableItems);
        Assert.True(Named<Border>(window, "ToDoCard").IsEffectivelyVisible);
        Shoot(window, "sbfolder-result");

        await Folder.CopyToDoCommand.ExecuteAsync(null);
        Assert.Equal($"- Connect OBS on Connect > OBS & Stream Apps.{Environment.NewLine}- Sign in to Twitch again.", _clipboard.Text);
        Assert.Equal("Copied.", Folder.CopyStatus);
        _vm.ClearImportCommand.Execute(null);
        Pump();
        Assert.False(Folder.HasToDo);
        Assert.True(Named<Border>(window, "FolderCard").IsEffectivelyVisible);

        // The list comes back until each line is done.
        _vm.ShowWaiting();
        Pump();
        Assert.True(Named<Border>(window, "ToDoCard").IsEffectivelyVisible);
        Shoot(window, "sbfolder-later");
        Folder.DoneCommand.Execute("Sign in to Twitch again.");
        Assert.Equal(["Connect OBS on Connect > OBS & Stream Apps."], Folder.ToDo);
        _vm.ClearImportCommand.Execute(null);
        _vm.ShowWaiting();
        Folder.DoneCommand.Execute(Assert.Single(Folder.ToDo));
        _vm.ClearImportCommand.Execute(null);
        _vm.ShowWaiting();
        Assert.False(Folder.HasToDo);
        Close(window);
    }

    [AvaloniaFact]
    public async Task What_stays_off_is_offered_again_and_a_command_waits_for_its_action()
    {
        MakeFolder();
        // "Hi" starts an action that needs Twitch, "Bye" one that needs nothing.
        File.WriteAllText(Path.Combine(Sb, "data", "actions.json"), """
            {"version":24,"queues":[],"actions":[
            {"id":"11111111-1111-1111-1111-111111111111","enabled":true,"name":"Greet","triggers":[{"id":"33333333-3333-3333-3333-333333333331","type":401,"enabled":true,"commandId":"22222222-2222-2222-2222-222222222222"}],
             "subActions":[{"id":"33333333-3333-3333-3333-333333333341","type":10,"enabled":true,"index":0,"text":"hi","useBot":true,"fallback":true}]},
            {"id":"11111111-1111-1111-1111-111111111112","enabled":true,"name":"Wave","triggers":[{"id":"33333333-3333-3333-3333-333333333332","type":401,"enabled":true,"commandId":"22222222-2222-2222-2222-222222222223"}],"subActions":[]}]}
            """);
        File.WriteAllText(Path.Combine(Sb, "data", "commands.json"), """
            {"version":7,"commands":[{"id":"22222222-2222-2222-2222-222222222222","name":"Hi","enabled":true,"command":"!hi","sources":1},{"id":"22222222-2222-2222-2222-222222222223","name":"Bye","enabled":true,"command":"!bye","sources":1}]}
            """);
        await Folder.ChooseAsync(Sb);
        await _vm.ImportCommand.ExecuteAsync(null);
        EnableItemViewModel Row(string name) => _vm.EnableItems.Single(i => i.Item.Name == name);
        Assert.True(Row("Greet").HasNeeds);
        Assert.Equal(["Bye", "Wave"], _vm.EnableItems.Where(i => i.IsSelected).Select(i => i.Item.Name).Order(StringComparer.Ordinal));
        Assert.Contains("Greet", Row("Hi").Note);
        Row("Hi").IsSelected = true;   // alone it would only be silent in chat
        Assert.False(Row("Hi").IsSelected || Row("Hi").CanTick);

        Row("Greet").IsSelected = true;   // its command comes along
        Assert.True(Row("Hi").IsSelected);
        Assert.False(Row("Hi").HasNote);
        await _vm.EnableCommand.ExecuteAsync(null);
        Assert.True(_vm.HasEnableProblem);
        await _vm.EnableReadyCommand.ExecuteAsync(null);
        Assert.Equal(["Greet", "Hi"], _vm.EnableItems.Select(i => i.Item.Name).Order(StringComparer.Ordinal));
        Assert.False(Get<CommandStore>().Snapshot.Single(c => c.Name == "Hi").Enabled);

        // Again, over what is here: one press chooses for everything.
        await Folder.ChooseAsync(Sb);
        Assert.True(_vm.HasItemClashes);
        _vm.OverwriteAllCommand.Execute(null);
        Assert.All(_vm.Plan!.Items, i => Assert.Equal(ImportMode.Overwrite, i.Mode));
        _vm.SkipAllCommand.Execute(null);
        Assert.All(_vm.Plan!.Items, i => Assert.Equal(ImportMode.Skip, i.Mode));

        // Another day.
        _vm.ClearImportCommand.Execute(null);
        Assert.False(_vm.HasEnableItems);
        var later = new ImportExportViewModel(Get<TransferService>(), Get<ProfileService>(), Get<CommandStore>(), Get<GlobalVariables>(), _clipboard, null, Folder);
        later.ShowWaiting();
        Assert.Equal(["Greet", "Hi"], later.EnableItems.Select(i => i.Item.Name).Order(StringComparer.Ordinal));
        Assert.True(later.HasUnresolved);
        Assert.DoesNotContain(later.EnableItems, i => i.IsSelected);
        later.LeaveOffCommand.Execute(null);
        later.ClearImportCommand.Execute(null);
        later.ShowWaiting();
        Assert.False(later.HasEnableItems);
    }

    [AvaloniaFact]
    public async Task A_folder_with_only_other_data_and_one_without_it_both_work()
    {
        var part = new FakePart("viewers", 20, "Viewers", "2 viewers.");
        _parts.Add(part);
        var window = Open();
        await Folder.ChooseAsync(MakeFolder(withItems: false));
        Pump();
        Assert.Null(_vm.Plan);
        Assert.True(_vm.HasPlan);
        Assert.False(Named<StackPanel>(window, "NeedsPanel").IsEffectivelyVisible);
        Assert.True(Named<StackPanel>(window, "FolderParts").IsEffectivelyVisible);
        await _vm.ImportCommand.ExecuteAsync(null);
        Assert.True(part.Written);
        Assert.Equal("Imported your Streamer.bot data.", _vm.ImportStatus);
        _vm.ClearImportCommand.Execute(null);

        _parts.Clear();
        await Folder.ChooseAsync(Sb);
        Assert.False(_vm.HasPlan);
        Assert.Contains("nothing in it", _vm.ImportStatus);

        await Folder.ChooseAsync(MakeFolder());
        Pump();
        Assert.True(_vm.HasItems);
        Assert.False(Named<StackPanel>(window, "FolderParts").IsEffectivelyVisible);
        await _vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(2, Get<ProfileService>().Snapshot.Actions.Count);

        // A second time: what is there already stays out, so there are no copies.
        await Folder.ChooseAsync(Sb);
        await _vm.ImportCommand.ExecuteAsync(null);
        Assert.Equal(2, Get<ProfileService>().Snapshot.Actions.Count);
        Close(window);
    }

    [AvaloniaFact]
    public async Task While_Streamer_bot_runs_it_asks_to_close_it_first_but_a_zip_can_be_read()
    {
        _running = true;
        _found = MakeFolder();
        var window = Open();
        await Folder.LookAsync();
        Pump();
        Assert.True(Named<Button>(window, "UseFound").IsEffectivelyVisible);

        await Folder.UseFoundCommand.ExecuteAsync(null);
        Pump();
        Assert.False(_vm.HasPlan);
        Assert.True(Named<StackPanel>(window, "CloseFirst").IsEffectivelyVisible);
        Shoot(window, "sbfolder-running");
        await Folder.ClosedCommand.ExecuteAsync(null);
        Assert.False(_vm.HasPlan);
        Assert.Contains("still running", _vm.ImportStatus);

        (_running, _found) = (false, null);
        await Folder.LookAsync();
        Assert.Equal(Sb, Folder.FoundFolder);   // still offered after it was closed
        await Folder.ClosedCommand.ExecuteAsync(null);
        Assert.True(_vm.IsFolder);
        Assert.False(Folder.AsksToClose);
        _vm.ClearImportCommand.Execute(null);

        _running = true;
        await Folder.OpenAsync(Sb);
        await Folder.ReadAnywayCommand.ExecuteAsync(null);
        Assert.True(_vm.IsFolder);
        _vm.ClearImportCommand.Execute(null);

        var zip = Path.Combine(_dir, "backup.zip");
        ZipFile.CreateFromDirectory(Path.Combine(Sb, "data"), zip);
        await Folder.DropAsync([zip]);
        Assert.True(_vm.IsFolder);
        Assert.Contains("zip", _vm.PreviewHeader);
        await Folder.DropAsync([zip, Sb]);
        Assert.Contains("not several", _vm.ImportStatus);
        await Folder.DropAsync([null]);
        Assert.Contains("Copy it to this computer", _vm.ImportStatus);
        Close(window);
    }

    [AvaloniaFact]
    public async Task Reading_is_shown_and_can_be_stopped_and_problems_are_said_plainly()
    {
        using var reading = new ManualResetEventSlim();
        using var go = new ManualResetEventSlim();
        _parts.Add(new FakePart("viewers", 20, "Viewers", "2 viewers.", plan: () => { reading.Set(); go.Wait(TimeSpan.FromSeconds(20)); }));
        var window = Open();
        var opening = Folder.ChooseAsync(MakeFolder());
        for (var i = 0; i < 1000 && !reading.IsSet; i++) await Task.Delay(10, TestContext.Current.CancellationToken);
        Pump();
        Assert.True(_vm.IsWorking);
        Assert.True(Named<MoveWorkView>(window, "FolderWork").IsEffectivelyVisible);
        Assert.False(Named<TextBox>(window, "ImportBox").IsEffectivelyVisible);
        Assert.Equal("CancelWork", (window.FocusManager!.GetFocusedElement() as Control)?.Name);
        Shoot(window, "sbfolder-reading");
        Folder.Work.CancelCommand.Execute(null);
        go.Set();
        await opening;
        Assert.False(_vm.IsWorking);
        Assert.False(_vm.HasPlan);
        Assert.Equal("Stopped. Nothing was changed.", _vm.ImportStatus);

        _parts.Clear();
        _parts.Add(new FakePart("viewers", 20, "Viewers", "2 viewers.", plan: () => throw new FormatException("viewer_name_123")));
        await Folder.ChooseAsync(Sb);
        Assert.Contains("FormatException", _vm.ImportStatus);
        Assert.DoesNotContain("viewer_name_123", _vm.ImportStatus);

        await Folder.ChooseAsync(Directory.CreateDirectory(Path.Combine(_dir, "empty")).FullName);
        Assert.Contains("not a Streamer.bot folder", _vm.ImportStatus);
        Close(window);
    }

    [AvaloniaFact]
    public async Task A_failed_backup_asks_and_a_stopped_or_failed_import_leaves_nothing()
    {
        var part = new FakePart("viewers", 20, "Viewers", "2 viewers.", write: _ => throw new IOException("disk full"));
        _parts.Add(part);
        var backup = Get<StreamerBotFolderImport>();
        backup.Backup = () => throw new IOException("no room");
        await Folder.ChooseAsync(MakeFolder());
        await _vm.ImportCommand.ExecuteAsync(null);
        Assert.True(_vm.HasBackupProblem);
        Assert.Contains("no room", _vm.BackupProblem);
        Assert.True(_vm.IsFolder);

        await _vm.ImportWithoutBackupCommand.ExecuteAsync(null);
        Assert.Contains("disk full", _vm.ImportStatus);
        Assert.Contains("everything is as it was before", _vm.ImportStatus);
        Assert.Empty(Get<ProfileService>().Snapshot.Actions);
        Assert.True(_vm.IsFolder);   // to try again

        part.OnWrite = _ => Folder.Work.CancelCommand.Execute(null);
        _parts.Add(new FakePart("obs", 70, "OBS", "1 connection."));
        await Folder.ChooseAsync(Sb);
        await _vm.ImportWithoutBackupCommand.ExecuteAsync(null);
        Assert.Equal("Stopped. Nothing was imported; everything is as it was before.", _vm.ImportStatus);
        Assert.True(part.Undone);
        Assert.Empty(Get<ProfileService>().Snapshot.Actions);
        Assert.Empty(Get<CommandStore>().Snapshot);
    }

    private sealed class FakePart(string id, int order, string title, string text, int clashes = 0, IReadOnlyList<string>? notes = null,
        IReadOnlyList<string>? toDo = null, Action<StreamerBotWrite>? write = null, Action? plan = null) : IStreamerBotPart
    {
        public string Id => id;
        public int Order => order;
        public bool Written { get; private set; }
        public bool Undone { get; private set; }
        public Action<StreamerBotWrite>? OnWrite { get; set; } = write;

        public StreamerBotPartPlan Plan(StreamerBotSource source)
        {
            plan?.Invoke();
            return new StreamerBotPartPlan
            {
                Title = title, Text = text, Clashes = clashes, Notes = notes ?? [],
                Write = w =>
                {
                    OnWrite?.Invoke(w);
                    Written = true;
                    return Task.FromResult(new StreamerBotPartDone([title + " done."], () => { Undone = true; return Task.CompletedTask; }, toDo));
                },
            };
        }
    }
}
