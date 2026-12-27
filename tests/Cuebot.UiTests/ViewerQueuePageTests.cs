using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Shell;
using Cuebot.App.ViewModels;
using Cuebot.App.ViewModels.Extras;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Commands;
using Cuebot.Core.ViewerQueues;
using Cuebot.UiTests.Speech;

namespace Cuebot.UiTests;

/// <summary>The Viewer queue page: the line, its buttons with mouse and keyboard, the ready-made commands and the settings.</summary>
public sealed class ViewerQueuePageTests : IAsyncDisposable
{
    private static readonly string Shots = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "screenshots"));
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("viewer-queue-ui-");
    private readonly AppHost _host;

    public ViewerQueuePageTests()
    {
        _host = AppHost.Create(new AppPaths(_root.FullName));
        Directory.CreateDirectory(Shots);
        TestApp.BindingErrors.Clear();
    }

    private ViewerQueue Queue => _host.Get<ViewerQueue>();
    private string Line => string.Join(" ", Queue.Viewers.Select(v => v.DisplayName));

    private (MainWindow Window, MainWindowViewModel Main, ViewerQueueViewModel Page) Open(double width = 1360, double height = 900)
    {
        var main = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = main, Width = width, Height = height };
        window.Show();
        var page = main.Pages.OfType<ViewerQueueViewModel>().Single();
        main.SelectedPage = page;
        UiPump.Pump();
        return (window, main, page);
    }

    private async Task Fill(params string[] names)
    {
        Queue.SetOpen(true);
        foreach (var name in names)
            await Queue.JoinAsync(QueuedViewer.Of(name == "Cass" ? "youtube" : "twitch", "id-" + name, name.ToLowerInvariant(), name, ChatRoles.None, name == "Ben" ? "BenPlays#1234" : ""));
        UiPump.Pump();
    }

    private static Button Named(Window window, string name) => window.GetVisualDescendants().OfType<Button>()
        .First(b => (AutomationProperties.GetName(b) is { Length: > 0 } n ? n : b.Content as string) == name && b.IsEffectivelyVisible);

    private static string Focused(Window window) => window.FocusManager?.GetFocusedElement() is Button b ? AutomationProperties.GetName(b) is { Length: > 0 } n ? n : b.Content as string ?? "" : "";

    private static void Press(Window window, string name)
    {
        Assert.True(Named(window, name).Focus(NavigationMethod.Tab), name);
        PressKey(window);
    }

    private static void PressKey(Window window)
    {
        window.KeyPressQwerty(PhysicalKey.Space, RawInputModifiers.None);
        window.KeyReleaseQwerty(PhysicalKey.Space, RawInputModifiers.None);
        UiPump.Pump();
    }

    [AvaloniaFact]
    public async Task The_whole_line_can_be_run_with_the_keyboard()
    {
        var (window, _, page) = Open();
        try
        {
            Assert.Equal("Closed · 0 viewers wait", page.Summary);
            Press(window, "Open queue");
            Assert.True(Queue.IsOpen);
            await Fill("Ada", "Ben", "Cass", "Dot");
            Assert.Equal("Open · 4 viewers wait", page.Summary);
            Assert.Equal("4", page.Badge);

            // The keyboard stays on the viewer who moves, and on the other arrow at the end of the line.
            Press(window, "Move Dot up");
            Assert.Equal("Ada Ben Dot Cass", Line);
            Assert.Equal("Move Dot up", Focused(window));
            PressKey(window);
            PressKey(window);
            Assert.Equal("Dot Ada Ben Cass", Line);
            Assert.Equal("Move Dot down", Focused(window));
            PressKey(window);
            Assert.Equal("Ada Dot Ben Cass", Line);
            Assert.Equal(["1", "2", "3", "4"], page.Rows.Select(r => r.Position.ToString()));

            Press(window, "Remove Dot");
            Assert.Equal("Ada Ben Cass", Line);
            Assert.Equal("Remove Ben", Focused(window));

            Press(window, "Ben plays now");
            Assert.Equal("Ada Cass", Line);
            Assert.Equal("Plays now: Ben (Twitch) · BenPlays#1234", page.Playing);
            Assert.Equal("Cass plays now", Focused(window));

            Press(window, "Next viewer");
            Assert.StartsWith("Plays now: Ada", page.Playing);
            Press(window, "Pick at random");
            Assert.StartsWith("Plays now: Cass (YouTube)", page.Playing);
            Assert.False(page.HasRows);
            Assert.Equal("Close queue", Focused(window));
            PressKey(window);
            Assert.False(Queue.IsOpen);
            Assert.Equal("", page.Badge);
            Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Emptying_asks_twice_and_a_row_that_is_gone_says_so()
    {
        var (window, _, page) = Open();
        try
        {
            await Fill("Ada", "Ben");
            page.EmptyCommand.Execute(null);
            Assert.Equal(2, Queue.Total);
            Assert.Contains("Click again", page.Info);
            page.EmptyCommand.Execute(null);
            Assert.Equal(0, Queue.Total);

            await Fill("Cass");
            var row = page.Rows.Single();
            Queue.Clear();
            row.PlayCommand.Execute(null);
            Assert.Equal("Cass is not in the queue any more.", page.Info);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Commands_are_added_and_on_with_one_click_unless_the_word_is_taken()
    {
        var commands = _host.Get<CommandStore>();
        commands.Save(new CommandDefinition { Name = "Mine", Commands = ["!queue"], Enabled = true });
        var (window, main, page) = Open();
        try
        {
            Assert.DoesNotContain(commands.Snapshot, c => c.Commands.Contains("!join"));
            await page.AddCommandCommand.ExecuteAsync(page.Commands[0]);
            var join = commands.Snapshot.Single(c => c.Commands.Contains("!join"));
            Assert.True(join.Enabled);
            Assert.Contains(_host.Get<ProfileService>().Snapshot.Actions, a => a.Enabled && a.SubActions.Any(s => s.Type == "viewerQueue.join"));
            Assert.Equal("On: !join", page.CommandsSummary);

            var list = page.Commands.Single(c => c.Word == "!queue");
            await page.AddCommandCommand.ExecuteAsync(list);
            Assert.True(list.IsMade);
            Assert.False(list.IsOn);
            Assert.True(list.HasWarning);
            await list.EnableCommand.ExecuteAsync(null);
            Assert.True(list.IsOn);
            Assert.Equal("On: !join, !queue", page.CommandsSummary);

            page.Commands[0].ShowCommandCommand.Execute(null);
            Assert.IsType<CommandsViewModel>(main.SelectedPage);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public void Settings_are_kept()
    {
        var (window, _, page) = Open();
        try
        {
            Assert.Equal("Everyone", page.Who);
            page.Who = "@Subscribers";
            page.MaxSize = 12;
            page.SubscribersFirst = page.ClearOnStreamStart = true;
            page.OnePlacePerPerson = false;
            var settings = Queue.Settings;
            Assert.Equal(("@Subscribers", 12, true, true, false), (settings.Who, settings.MaxSize, settings.SubscribersFirst, settings.ClearOnStreamStart, settings.OnePlacePerPerson));
            page.MaxSize = null;   // an emptied number box
            Assert.Equal(0, Queue.Settings.MaxSize);

            Queue.UpdateSettings(s => s.Who = "@VIPs, @Subscribers");
            page.OnEntered();
            Assert.Equal("@VIPs, @Subscribers", page.Who);
            Assert.Contains("@VIPs, @Subscribers", page.WhoChoices);
            page.Who = "Everyone";
            Assert.Equal("", Queue.Settings.Who);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task A_long_queue_shows_the_first_hundred()
    {
        var (window, _, page) = Open();
        try
        {
            await Fill([.. Enumerable.Range(1, 1000).Select(i => $"Viewer{i}")]);
            Assert.Equal(ViewerQueueViewModel.MostRows, page.Rows.Count);
            Assert.Equal("And 900 more.", page.MoreText);
            page.NextCommand.Execute(null);
            Assert.Equal("Viewer101", page.Rows[^1].Name);
        }
        finally { window.Close(); }
    }

    [AvaloniaFact]
    public async Task Every_button_is_reachable_in_the_smallest_window_and_both_themes()
    {
        var (window, main, page) = Open();
        try
        {
            await Fill("Ada", "Ben", "Cass", "AVeryLongViewerNameThatNeverEnds_1234567890");
            window.OpenCards();
            foreach (var (theme, name) in new[] { (AppTheme.Dark, "dark"), (AppTheme.Light, "light") })
            {
                main.Settings.Theme = theme;
                (window.Width, window.Height) = (1360, 900);
                UiPump.Pump();
                TestApp.SaveFrame(window, Path.Combine(Shots, $"viewer-queue-{name}.png"));
                (window.Width, window.Height) = (window.MinWidth, window.MinHeight);
                UiPump.Pump();
                TestApp.SaveFrame(window, Path.Combine(Shots, $"viewer-queue-small-{name}.png"));
                foreach (var button in window.GetVisualDescendants().OfType<Cuebot.App.Views.Extras.ViewerQueueView>().SelectMany(v => v.GetVisualDescendants()).OfType<Button>().Where(b => b.IsEffectivelyVisible))
                {
                    var right = button.TranslatePoint(new Point(button.Bounds.Width, 0), window)!.Value.X;
                    Assert.True(right <= window.ClientSize.Width, $"{button.Content} ends at {right}");
                    Assert.True(AutomationProperties.GetName(button) is { Length: > 1 } || button.Content is string { Length: > 1 } || button.TemplatedParent is not null, $"{button.Content} has no name");
                }
            }
            Assert.True(TestApp.BindingErrors.Errors.Count == 0, string.Join("\n", TestApp.BindingErrors.Errors));
            Assert.NotEmpty(page.Rows);
        }
        finally
        {
            main.Settings.Theme = AppTheme.Dark;
            window.Close();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        _root.Delete(true);
    }

    [AvaloniaFact]
    public async Task A_changed_name_reaches_the_row_and_its_accessible_buttons()
    {
        var (window, _, page) = Open();
        try
        {
            await Fill("Cass");
            ((Core.Users.IViewerDataStore)Queue).Rename("youtube", new Dictionary<string, Core.Users.ViewerName> { ["id-Cass"] = new("Nova", "@nova") });
            UiPump.Pump();
            Assert.Equal("Nova", Assert.Single(page.Rows).Name);
            Assert.NotNull(Named(window, "Remove Nova"));
        }
        finally { window.Close(); }
    }
}
