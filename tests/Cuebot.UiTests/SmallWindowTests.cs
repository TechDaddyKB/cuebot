using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.ViewModels;
using Cuebot.App.Views;
using Cuebot.Core;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Speech;

namespace Cuebot.UiTests;

/// <summary>The page header, and pages at the smallest window (960 × 600): nothing may stick out of what holds it.</summary>
public sealed class SmallWindowTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-small-").FullName;
    private readonly AppHost _host;

    public SmallWindowTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    private (MainWindow Window, MainWindowViewModel ViewModel) Open()
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = 960, Height = 600 };
        Assert.Equal((960, 600), (window.MinWidth, window.MinHeight));
        window.Show();
        Pump();
        return (window, vm);
    }

    private static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    private static T Named<T>(Window window, string name) where T : Control =>
        window.GetVisualDescendants().OfType<T>().Single(c => c.Name == name);

    [AvaloniaFact]
    public void The_header_leaves_out_a_section_named_like_its_page()
    {
        var (window, vm) = Open();
        void Check(string title, string? group)
        {
            vm.SelectedPage = vm.Pages.Single(p => p.Title == title);
            Pump();
            Assert.Equal(title, Named<TextBlock>(window, "PageTitle").Text);
            Assert.Equal(group is not null, Named<TextBlock>(window, "PageGroup").IsVisible);
            Assert.Equal(group is not null, Named<TextBlock>(window, "PageGroupSlash").IsVisible);
            if (group is not null) Assert.Equal(group, Named<TextBlock>(window, "PageGroup").Text);
        }

        Check("Text to Speech", "Audio");
        Check(OverlaysViewModel.PageTitle, "On stream");
        Check("Chat", null);
        Check("Music", "Audio");
        Check("Settings", null);
        Check("Text to Speech", "Audio");
        window.Close();
    }

    [AvaloniaFact]
    public void Overlays_fit_the_smallest_window()
    {
        var store = _host.Get<OverlayStore>();
        var (window, vm) = Open();
        var page = vm.Pages.OfType<OverlaysViewModel>().Single();
        vm.SelectedPage = page;
        page.NewCanvas = OverlaysViewModel.Presets[^1];   // custom size: two more boxes
        page.CreateCommand.Execute(null);
        var row = page.Overlays.Single();
        row.AddChatBoxCommand.Execute(null);
        page.Overlays.Single().AddAlertBoxCommand.Execute(null);
        Pump();
        Assert.Equal(2, store.Get(row.Id)!.Layers.Count);
        Assert.NotEqual("", page.ServerHint);   // the banner shows
        foreach (var expander in window.GetVisualDescendants().OfType<Expander>()) expander.IsExpanded = true;
        page.GalleryOpen = true;
        Pump();
        AssertNothingSticksOut(window, "overlays-960");

        // Every button of a widget's row can be scrolled to.
        Assert.Equal(2, window.GetVisualDescendants().OfType<Button>().Count(b => b.Content as string == "Remove" && b.IsEffectivelyVisible));
        window.Close();
    }

    [AvaloniaFact]
    public async Task Speech_fits_the_smallest_window()
    {
        var speech = _host.Get<SpeechService>();
        speech.Paused = true;
        foreach (var text in new[] { "Short", "A long message from chat that certainly does not fit on one line of the queue at this size, so it is cut off" })
            await speech.SpeakAsync(text, new SpeakOptions { UserName = "a_viewer_with_a_long_name", UserId = "1", Platform = "Twitch", Source = "chat" });
        var (window, vm) = Open();
        vm.SelectedPage = vm.Pages.OfType<SpeechViewModel>().Single();
        Pump();
        Assert.Equal(2, window.GetVisualDescendants().OfType<Button>().Count(b => b.Content as string == "Mute user" && b.IsEffectivelyVisible));
        AssertNothingSticksOut(window, "speech-960");
        window.Close();
    }

    /// <summary>
    /// Every visible control the page's own markup made must lie inside its parent (a scrolling area's content may be
    /// longer than the area, never wider), and a text that neither wraps nor trims must have room for all of it.
    /// </summary>
    private static void AssertNothingSticksOut(Window window, string picture)
    {
        Cuebot.UiTests.Speech.UiPump.Save(window, picture);
        var host = Named<ContentControl>(window, "PageHost");
        var problems = new List<string>();
        var count = 0;
        foreach (var control in host.GetVisualDescendants().OfType<Control>())
        {
            if (!control.IsEffectivelyVisible || control.TemplatedParent is not null && control is not TextBlock) continue;
            if (control.GetVisualParent() is not Control parent) continue;
            count++;
            var b = control.Bounds;
            var wide = b.Left < -1 || b.Right > parent.Bounds.Width + 1;
            var tall = parent is not ScrollContentPresenter && (b.Top < -1 || b.Bottom > parent.Bounds.Height + 1);
            if (wide || tall) problems.Add($"{Describe(control)} {b} in {Describe(parent)} {parent.Bounds.Size}");
            if (control is TextBlock { TextWrapping: TextWrapping.NoWrap } text && text.TextTrimming == TextTrimming.None
                && text.TextLayout.WidthIncludingTrailingWhitespace > b.Width - text.Padding.Left - text.Padding.Right + 1)
                problems.Add($"{Describe(text)} needs {text.TextLayout.WidthIncludingTrailingWhitespace:0} and has {b.Width:0}");
        }
        Assert.True(count > 30, $"only {count} controls were checked");
        Assert.True(problems.Count == 0, string.Join("\n", problems));
    }

    private static string Describe(Control control) => control switch
    {
        TextBlock t => $"TextBlock \"{t.Text}\"",
        ContentControl { Content: string s } => $"{control.GetType().Name} \"{s}\"",
        _ => $"{control.GetType().Name} {control.Name}",
    };

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        try { Directory.Delete(_dataDir, recursive: true); }
        catch (IOException) { }
    }
}
