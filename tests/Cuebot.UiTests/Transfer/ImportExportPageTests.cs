using System.IO.Compression;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App.ViewModels.Transfer;
using Cuebot.App.Views.Transfer;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Transfer;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.UiTests.Transfer;

/// <summary>
/// The Import / Export page: export builds a string from ticked items, import previews it as a tree with conflict
/// markers and imports the chosen items; a Streamer.bot string shows its report. Screenshots are saved to
/// tests/Cuebot.UiTests/screenshots with the "transfer-" prefix.
/// </summary>
public sealed class ImportExportPageTests : IAsyncDisposable
{
    private static readonly string ScreenshotDir =
        Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"));

    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-transfer-").FullName;
    private readonly ServiceProvider _services;

    public ImportExportPageTests()
    {
        _services = new ServiceCollection().AddCuebotCore(new AppPaths(_dataDir)).AddTransferFeatures().BuildServiceProvider();
        Directory.CreateDirectory(ScreenshotDir);
        TestApp.BindingErrors.Clear();
    }

    private T Get<T>() where T : notnull => _services.GetRequiredService<T>();

    private ImportExportViewModel NewViewModel() =>
        new(Get<TransferService>(), Get<ProfileService>(), Get<CommandStore>(), Get<GlobalVariables>());

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static void ExpandAll(Window window)
    {
        for (var pass = 0; pass < 3; pass++)
        {
            foreach (var item in window.GetVisualDescendants().OfType<TreeViewItem>()) item.IsExpanded = true;
            Pump();
        }
    }

    private static void SaveBothThemes(Window window, string name)
    {
        var app = Avalonia.Application.Current!;
        var original = app.RequestedThemeVariant;
        try
        {
            foreach (var (theme, suffix) in new[] { (ThemeVariant.Dark, ""), (ThemeVariant.Light, "-light") })
            {
                app.RequestedThemeVariant = theme;
                Pump();
                TestApp.SaveFrame(window, Path.Combine(ScreenshotDir, $"transfer-{name}{suffix}.png"));
            }
        }
        finally
        {
            app.RequestedThemeVariant = original;
            Pump();
        }
    }

    private static void AssertNoBindingErrors() =>
        Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));

    private void Seed()
    {
        var profile = Get<ProfileService>();
        profile.Profile.Queues.Add(new QueueDefinition { Name = "Alerts" });
        profile.Profile.Actions.Add(new ActionDefinition
        {
            Name = "Shoutout", Group = "Chat", Queue = "Alerts",
            Triggers = [new TriggerDefinition { Type = "command.triggered", Settings = { ["command"] = "Shoutout" } }],
            SubActions =
            [
                new SubActionDefinition { Type = "chat.send", Parameters = { ["message"] = "Go follow %input0%!" } },
                new SubActionDefinition { Type = "core.runAction", Parameters = { ["action"] = "Celebrate" } },
            ],
        });
        profile.Profile.Actions.Add(new ActionDefinition { Name = "Celebrate", SubActions = [new SubActionDefinition { Type = "core.delay" }] });
        profile.Profile.Timers.Add(new TimerDefinition { Name = "Socials" });
        profile.NotifyChanged();
        Get<CommandStore>().Save(new CommandDefinition { Name = "Shoutout", Commands = ["!so"] });
        Get<GlobalVariables>().SetValue("deaths", 3L, persist: true);
    }

    [AvaloniaFact]
    public async Task Export_then_import_shows_conflicts_and_imports_copies()
    {
        Seed();
        var vm = NewViewModel();
        var view = new ImportExportView { DataContext = vm };
        var window = new Window { Content = view, Width = 1280, Height = 860 };
        window.Show();
        Pump();

        Assert.Equal(2, vm.ExportActions.Count);
        Assert.Single(vm.ExportCommands);
        Assert.Single(vm.ExportGlobals);
        vm.ExportActions.Single(a => a.Name == "Shoutout").IsSelected = true;
        vm.ExportGlobals[0].IsSelected = true;
        vm.ExportName = "Shoutout pack";
        vm.ExportAuthor = "Kris";
        vm.BuildExportCommand.Execute(null);
        Assert.StartsWith(TransferCodec.StringPrefix, vm.ExportString);
        Assert.Contains("2 action(s)", vm.ExportStatus);
        Assert.Contains("\"name\": \"Shoutout pack\"", vm.ExportFileContent());

        view.FindControl<TabControl>("Tabs")!.SelectedIndex = 1;
        Pump();
        SaveBothThemes(window, "export");

        view.FindControl<TabControl>("Tabs")!.SelectedIndex = 0;
        vm.ImportText = vm.ExportString;
        vm.PreviewCommand.Execute(null);
        Pump();
        Assert.True(vm.HasPlan);
        Assert.Contains("Shoutout pack", vm.PreviewHeader);
        Assert.Contains("you already have", vm.ImportStatus);
        var actions = vm.PreviewGroups.Single(g => g.Title == "Actions");
        Assert.All(actions.Items, i => Assert.True(i.HasConflict));
        ExpandAll(window);
        Assert.True(window.GetVisualDescendants().OfType<TreeViewItem>().Count() >= 5);
        SaveBothThemes(window, "import-preview");

        foreach (var item in actions.Items) item.Mode = "Add as copy";
        vm.PreviewGroups.Single(g => g.Title == "Commands").IncludeAll = false;
        await vm.ImportAsync();
        Assert.False(vm.HasPlan);
        Assert.StartsWith("Imported", vm.ImportStatus);
        var snapshot = Get<ProfileService>().Snapshot;
        Assert.Equal(4, snapshot.Actions.Count);
        Assert.Equal("Celebrate (2)", snapshot.FindAction("Shoutout (2)")!.SubActions[1].Parameters["action"]);
        Assert.Single(Get<CommandStore>().Snapshot);
        Pump();
        Assert.Equal(4, vm.ExportActions.Count); // the export list follows profile changes
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public async Task An_import_that_overwrites_makes_a_backup_first_and_one_that_adds_does_not()
    {
        Seed();
        var backups = 0;
        var vm = NewViewModel();
        Get<TransferService>().BackupBeforeReplace = () => { backups++; return "cuebot-backup-test.zip"; };
        vm.ExportActions.Single(a => a.Name == "Celebrate").IsSelected = true;
        vm.BuildExportCommand.Execute(null);
        var exported = vm.ExportString;

        vm.ImportText = exported;
        vm.PreviewCommand.Execute(null);
        await vm.ImportAsync(); // conflicts default to a copy
        Assert.Equal(0, backups);
        Assert.DoesNotContain(vm.ResultLines, l => l.Contains("backup"));

        vm.ImportText = exported;
        vm.PreviewCommand.Execute(null);
        foreach (var item in vm.PreviewGroups.Single(g => g.Title == "Actions").Items) item.Mode = "Overwrite";
        await vm.ImportAsync();
        Assert.Equal(1, backups);
        Assert.Contains(vm.ResultLines, l => l.Contains("cuebot-backup-test.zip"));
    }

    [AvaloniaFact]
    public async Task A_failed_backup_asks_before_anything_is_imported()
    {
        Seed();
        var vm = NewViewModel();
        Get<TransferService>().BackupBeforeReplace = () => throw new IOException("disk full");
        var window = new Window { Content = new ImportExportView { DataContext = vm }, Width = 1280, Height = 860 };
        window.Show();
        vm.ExportActions.Single(a => a.Name == "Celebrate").IsSelected = true;
        vm.BuildExportCommand.Execute(null);
        await Get<ProfileService>().EditAsync(p => p.Actions.Single(a => a.Name == "Celebrate").Group = "Mine");
        vm.ImportText = vm.ExportString;
        vm.PreviewCommand.Execute(null);
        vm.PreviewGroups.Single(g => g.Title == "Actions").Items[0].Mode = "Overwrite";

        await vm.ImportAsync();
        Pump();
        Assert.True(vm.HasBackupProblem);
        Assert.Contains("disk full", vm.BackupProblem);
        Assert.True(vm.HasPlan);
        Assert.Equal("Mine", Get<ProfileService>().Snapshot.FindAction("Celebrate")!.Group);
        SaveBothThemes(window, "import-backup-failed");

        vm.CancelImportCommand.Execute(null);
        Assert.False(vm.HasBackupProblem);
        Assert.Equal("Mine", Get<ProfileService>().Snapshot.FindAction("Celebrate")!.Group);

        await vm.ImportAsync();
        await vm.ImportWithoutBackupCommand.ExecuteAsync(null);
        Assert.Equal("", Get<ProfileService>().Snapshot.FindAction("Celebrate")!.Group);
        Assert.Contains("No backup was made before this import.", vm.ResultLines);
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public async Task The_report_stays_and_imported_items_are_switched_on_by_choice()
    {
        var bundle = new TransferBundle
        {
            Actions =
            [
                new ActionDefinition { Name = "Greet", Triggers = [new TriggerDefinition { Type = "command.triggered" }], SubActions = [new SubActionDefinition { Type = "core.delay" }] },
                new ActionDefinition { Name = "Scripted", Triggers = [new TriggerDefinition { Type = "twitch.follow" }], SubActions = [new SubActionDefinition { Type = "code.csharp" }] },
            ],
            Timers = [new TimerDefinition { Name = "Tick" }, new TimerDefinition { Name = "Author's off", Enabled = false }],
            Commands = [new CommandDefinition { Name = "Hi", Commands = ["!hi"] }],
        };
        var vm = NewViewModel();
        var view = new ImportExportView { DataContext = vm };
        var window = new Window { Content = view, Width = 1280, Height = 860 };
        window.Show();
        vm.LoadText(TransferCodec.Encode(bundle), "test.cuebot");
        Pump();
        var warnings = vm.ReportWarnings.Count;
        await vm.ImportAsync();
        Pump();

        Assert.False(vm.HasPlan);
        Assert.True(vm.HasReport);
        Assert.NotEmpty(vm.ResultLines);
        Assert.Equal(warnings, vm.ReportWarnings.Count); // the report is still there
        Assert.True(view.FindControl<Border>("EnableCard")!.IsEffectivelyVisible);
        Assert.Equal(["Author's off", "Greet", "Hi", "Scripted", "Tick"], vm.EnableItems.Select(i => i.Item.Name).Order(StringComparer.Ordinal));
        Assert.Equal(["Greet", "Hi", "Tick"], vm.EnableItems.Where(i => i.IsSelected).Select(i => i.Item.Name).Order(StringComparer.Ordinal));
        Assert.True(vm.EnableItems.Single(i => i.Item.Name == "Scripted").NeedsReview);
        var profile = Get<ProfileService>();
        Assert.All(profile.Snapshot.Actions, a => Assert.False(a.Enabled));
        Assert.All(profile.Snapshot.Timers, t => Assert.False(t.Enabled));
        Assert.False(Get<CommandStore>().Snapshot[0].Enabled);
        SaveBothThemes(window, "import-enable");

        await vm.EnableCommand.ExecuteAsync(null);
        Assert.True(profile.Snapshot.FindAction("Greet")!.Enabled);
        Assert.False(profile.Snapshot.FindAction("Scripted")!.Enabled); // needs its own tick
        Assert.True(Get<CommandStore>().Snapshot[0].Enabled);
        Assert.Equal(2, vm.EnableItems.Count);
        vm.EnableItems.Single(i => i.NeedsReview).IsSelected = true;
        await vm.EnableCommand.ExecuteAsync(null);
        Assert.True(vm.HasEnableProblem); // this test's Cuebot has no scripting module
        await vm.EnableAnywayCommand.ExecuteAsync(null);
        Assert.True(profile.Snapshot.FindAction("Scripted")!.Enabled);
        vm.LeaveOffCommand.Execute(null);
        Assert.False(vm.HasEnableItems);
        Pump();
        AssertNoBindingErrors();
        window.Close();
    }

    private static TransferBundle NeedyBundle() => new()
    {
        Actions =
        [
            new ActionDefinition { Name = "Ready", Triggers = [new TriggerDefinition { Type = "command.triggered" }], SubActions = [new SubActionDefinition { Type = "core.delay" }] },
            new ActionDefinition { Name = "Waits", Queue = "Theirs", Triggers = [new TriggerDefinition { Type = "command.triggered" }], SubActions = [new SubActionDefinition { Type = "core.delay" }] },
            new ActionDefinition
            {
                Name = "Sound", Triggers = [new TriggerDefinition { Type = "command.triggered" }],
                SubActions = [new SubActionDefinition { Type = "core.readFile", Parameters = { ["path"] = OperatingSystem.IsWindows() ? @"C:\cuebot-none\a.txt" : "/cuebot-none/a.txt" } }],
            },
        ],
    };

    private static List<string?> Texts(Visual root) => root.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible).Select(t => t.Text).ToList();

    [AvaloniaFact]
    public async Task What_an_import_needs_is_listed_and_picked_and_survives_leaving_the_page()
    {
        await Get<ProfileService>().EditAsync(p => p.Queues.Add(new QueueDefinition { Name = "Mine" }));
        var vm = NewViewModel();
        var window = new Window { Content = new ImportExportView { DataContext = vm }, Width = 1280, Height = 860 };
        window.Show();
        vm.LoadText(TransferCodec.Encode(NeedyBundle()), "needs.cuebot");
        Pump();
        Assert.Contains("2 missing", vm.NeedsSummary);
        Assert.Contains("What it needs", vm.ImportStatus);
        Assert.Contains("Queue: Theirs", Texts(window));
        ExpandAll(window);
        Assert.Contains("needs 1", Texts(window));
        SaveBothThemes(window, "import-needs");

        // Picked with the list itself, as the user does.
        var combo = window.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "NeedsList").GetVisualDescendants().OfType<ComboBox>().Single(c => c.IsEffectivelyVisible);
        Assert.Equal([DependencyViewModel.Leave, "Default", "Mine"], combo.ItemsSource!.Cast<string>());
        combo.SelectedItem = "Mine";
        Pump();
        Assert.Equal("Mine", vm.Plan!.Mappings.Single().Value);
        Assert.Contains("1 missing", vm.NeedsSummary);
        Assert.True(vm.Needs.Single(n => n.Key.Value == "Theirs").IsMapped);   // still there, to take it back

        // Another page and back: a new view over the same review.
        window.Content = new TextBlock { Text = "another page" };
        Pump();
        window.Content = new ImportExportView { DataContext = vm };
        Pump();
        Assert.True(vm.HasPlan);
        Assert.Equal("Mine", vm.Plan!.Mappings.Single().Value);
        combo = window.GetVisualDescendants().OfType<ItemsControl>().Single(c => c.Name == "NeedsList").GetVisualDescendants().OfType<ComboBox>().Single(c => c.IsEffectivelyVisible);
        Assert.Equal("Mine", combo.SelectedItem);

        // A whole group out and in again asks what is needed once more.
        var actions = vm.PreviewGroups.Single(g => g.Title == "Actions");
        actions.IncludeAll = false;
        Assert.False(vm.HasNeeds);
        actions.IncludeAll = true;
        Assert.Equal(2, vm.Needs.Count);

        var file = vm.Needs.Single(n => n.CanBrowse);
        Assert.False(file.CanPick);
        Assert.False(file.Map("%x%.txt"));
        var here = Path.Combine(_dataDir, "here.txt");
        File.WriteAllText(here, "x");
        Assert.True(file.Map(here));
        Assert.DoesNotContain(vm.Needs, n => n.IsUnresolved);
        file.UndoCommand.Execute(null);
        Assert.Contains("1 missing", vm.NeedsSummary);
        await vm.ImportAsync();
        Assert.Equal("Mine", Get<ProfileService>().Snapshot.FindAction("Waits")!.Queue);
        Assert.StartsWith("Sound: File '", Assert.Single(vm.UnresolvedLines));
        Pump();
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Switching_on_what_still_needs_something_asks_and_the_review_stays_until_closed()
    {
        var vm = NewViewModel();
        var window = new Window { Content = new ImportExportView { DataContext = vm }, Width = 1280, Height = 860 };
        window.Show();
        vm.LoadText(TransferCodec.Encode(NeedyBundle()), "needs.cuebot");
        await vm.ImportAsync();
        Pump();
        Assert.Equal(2, vm.UnresolvedLines.Count);
        Assert.Equal(["Ready"], vm.EnableItems.Where(i => i.IsSelected).Select(i => i.Item.Name));   // the others need their own tick
        foreach (var item in vm.EnableItems) item.IsSelected = true;
        await vm.EnableCommand.ExecuteAsync(null);
        Pump();
        var profile = Get<ProfileService>();
        Assert.True(vm.HasEnableProblem);
        Assert.Contains("Queue 'Theirs' (missing)", vm.EnableProblem);
        Assert.All(profile.Snapshot.Actions, a => Assert.False(a.Enabled));
        SaveBothThemes(window, "import-enable-asks");

        // The question is about these ticks; other ticks, another question.
        vm.EnableItems[0].IsSelected = false;
        Assert.False(vm.HasEnableProblem);
        vm.EnableItems[0].IsSelected = true;
        await vm.EnableCommand.ExecuteAsync(null);
        await vm.EnableReadyCommand.ExecuteAsync(null);
        Assert.Equal(["Ready"], profile.Snapshot.Actions.Where(a => a.Enabled).Select(a => a.Name));
        Assert.Equal(2, vm.EnableItems.Count);

        // Settled meanwhile: no question any more.
        await profile.EditAsync(p => p.Queues.Add(new QueueDefinition { Name = "Theirs" }));
        vm.CheckAgainCommand.Execute(null);
        Assert.StartsWith("Sound", Assert.Single(vm.UnresolvedLines));
        Assert.False(vm.EnableItems.Single(i => i.Item.Name == "Waits").HasNeeds);

        // Something that is no import leaves the review alone; leaving the rest off keeps the report.
        vm.ImportText = "not an import";
        vm.PreviewCommand.Execute(null);
        Assert.True(vm.HasResult);
        Assert.Equal(2, vm.EnableItems.Count);
        await vm.EnableCommand.ExecuteAsync(null);
        Assert.True(vm.HasEnableProblem);
        await vm.EnableAnywayCommand.ExecuteAsync(null);
        Assert.All(profile.Snapshot.Actions, a => Assert.True(a.Enabled));
        Assert.True(vm.HasUnresolved);
        vm.CheckAgainCommand.Execute(null);
        Assert.True(vm.HasUnresolved);   // also what is on by now
        vm.ClearImportCommand.Execute(null);
        Assert.False(vm.HasReport);
        Assert.False(vm.HasUnresolved);
        Pump();
        AssertNoBindingErrors();
        window.Close();
    }

    [AvaloniaFact]
    public async Task Switching_profile_during_the_review_imports_nothing()
    {
        var vm = NewViewModel();
        vm.LoadText(TransferCodec.Encode(NeedyBundle()), "needs.cuebot");
        Get<TransferService>().ActiveProfile = () => (null, true);
        await vm.ImportAsync();
        Assert.Contains("another profile", vm.ImportStatus);
        Assert.True(vm.HasPlan);
        Assert.Empty(Get<ProfileService>().Snapshot.Actions);
    }

    [AvaloniaFact]
    public void Many_needs_are_listed_in_part()
    {
        var bundle = new TransferBundle
        {
            Actions = [.. Enumerable.Range(0, 300).Select(i => new ActionDefinition { Name = $"A{i}", Queue = $"Q{i}" })],
        };
        var vm = NewViewModel();
        vm.LoadText(TransferCodec.Encode(bundle), "big.cuebot");
        Assert.Equal(ImportExportViewModel.MaxNeeds, vm.Needs.Count);
        Assert.Contains("300 missing", vm.NeedsSummary);
        var first = vm.Needs[0];
        vm.PreviewGroups.Single(g => g.Title == "Actions").Items[0].Include = false;
        Assert.DoesNotContain(first, vm.Needs);
        Assert.Equal(ImportExportViewModel.MaxNeeds, vm.Needs.Count);
        Assert.Equal("Q1", vm.Needs[0].Key.Value);
    }

    [AvaloniaFact]
    public void Streamer_bot_string_shows_the_import_report()
    {
        var vm = NewViewModel();
        var window = new Window { Content = new ImportExportView { DataContext = vm }, Width = 1280, Height = 860 };
        window.Show();
        Pump();

        const string json = """
            { "meta": { "name": "SB pack", "author": "Someone" },
              "data": { "actions": [ { "id": "6f0c2a1e-8a3f-4b55-9c1e-0a7d9b3e2f10", "name": "Raid alert", "group": "Alerts",
                "triggers": [ { "type": "Raid", "min": 10 }, { "type": "Hypetrain" } ],
                "subActions": [
                  { "type": "SendMessage", "text": "Welcome raiders!", "useBot": true },
                  { "type": "ObsSetScene", "sceneName": "Raid" },
                  { "type": "ExecuteCode", "code": "public class CPHInline { public bool Execute() { return true; } }" },
                  { "type": "SomethingNew", "value": 1 } ] } ] } }
            """;
        using var buffer = new MemoryStream();
        buffer.Write("SBAE"u8);
        using (var gzip = new GZipStream(buffer, CompressionLevel.Optimal, leaveOpen: true)) gzip.Write(Encoding.UTF8.GetBytes(json));
        vm.LoadText(Convert.ToBase64String(buffer.ToArray()), "raid.txt");
        Pump();

        Assert.True(vm.HasPlan);
        Assert.Contains("from Streamer.bot", vm.PreviewHeader);
        Assert.Equal(2, vm.ReportPlaceholders.Count);
        Assert.True(vm.HasReportWarnings);
        Assert.Contains(vm.ReportMapped, l => l.Contains("twitch.raid"));
        Assert.Contains(vm.Needs, n => n.Key is { Kind: DependencyKind.ObsScene, Value: "Raid" });
        Assert.Contains(vm.Needs, n => n.Key is { Kind: DependencyKind.Script } && !n.IsUnresolved);
        var item = Assert.Single(vm.PreviewGroups.Single(g => g.Title == "Actions").Items);
        Assert.True(item.ContainsCode);
        Assert.True(item.HasPlaceholders);
        ExpandAll(window);
        SaveBothThemes(window, "streamerbot-report");

        vm.ImportText = "not an import";
        vm.PreviewCommand.Execute(null);
        Assert.False(vm.HasPlan);
        Assert.StartsWith("Cannot import", vm.ImportStatus);
        Pump();
        AssertNoBindingErrors();
        window.Close();
    }

    public async ValueTask DisposeAsync()
    {
        await _services.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); } catch (IOException) { }
    }
}
