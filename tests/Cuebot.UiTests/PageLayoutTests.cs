using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Controls;
using Cuebot.App.ViewModels;
using Cuebot.App.Views;
using Cuebot.Core;

namespace Cuebot.UiTests;

/// <summary>Where things end up on the pages: margins, widths, and nothing on top of something else.</summary>
public sealed class PageLayoutTests : IAsyncDisposable
{
    private readonly string _dataDir = Directory.CreateTempSubdirectory("cuebot-ui-layout-").FullName;
    private readonly AppHost _host;

    public PageLayoutTests() => _host = AppHost.Create(new AppPaths(_dataDir));

    private (MainWindow Window, MainWindowViewModel ViewModel) Open(double width)
    {
        var vm = new MainWindowViewModel(_host);
        var window = new MainWindow { DataContext = vm, Width = width, Height = 860 };
        window.Show();
        CardPump.Pump();
        return (window, vm);
    }

    private static Rect In(Visual control, Visual root) => new(control.TranslatePoint(default, root)!.Value, control.Bounds.Size);

    [AvaloniaTheory]
    [InlineData(1360)]
    [InlineData(960)]
    public void Cards_keep_off_the_edge_and_are_as_wide_folded_as_open(double width)
    {
        var (window, vm) = Open(width);
        var host = window.GetVisualDescendants().OfType<ContentControl>().Single(c => c.Name == "PageHost");
        var problems = new List<string>();
        var checkedCards = 0;
        foreach (var page in vm.Pages)
        {
            vm.SelectedPage = page;
            CardPump.Pump();
            var cards = CardPump.Cards(host).Where(c => c.IsEffectivelyVisible).ToList();
            foreach (var card in cards) card.IsExpanded = false;
            CardPump.Pump();
            var folded = cards.ToDictionary(c => c, c => In(c, host));
            foreach (var card in cards) card.IsExpanded = true;
            CardPump.Pump();
            foreach (var card in cards)
            {
                checkedCards++;
                if (folded[card].Left < 20) problems.Add($"{page.Title}: '{card.Title}' starts at {folded[card].Left:0}, against the edge");
                var open = In(card, host).Width;
                if (Math.Abs(open - folded[card].Width) > 20) problems.Add($"{page.Title}: '{card.Title}' is {folded[card].Width:0} wide folded and {open:0} open");
            }
        }
        window.Close();
        Assert.True(checkedCards > 60, $"only {checkedCards} cards were looked at");
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    [AvaloniaTheory]
    [InlineData(1360)]
    [InlineData(960)]
    public void Top_spenders_filters_stay_beside_the_settings(double width)
    {
        var (window, vm) = Open(width);
        vm.SelectedPage = vm.Pages.Single(p => p.Title == "Top Spenders");
        CardPump.Pump();
        var filters = window.GetVisualDescendants().OfType<WrapPanel>().Single(c => c.Name == "Filters");
        var currency = window.GetVisualDescendants().OfType<TextBlock>().Single(t => t.Text == "Currency" && t.IsEffectivelyVisible);
        var edge = In(currency, window).Left;
        AllBeside(4);
        ((Cuebot.App.ViewModels.Extras.TopSpendersViewModel)vm.SelectedPage!).Period = Cuebot.App.ViewModels.Extras.TopSpendersViewModel.DateRange;
        CardPump.Pump();
        AllBeside(6);   // with the two dates

        void AllBeside(int count)
        {
            var shown = filters.Children.Where(c => c.IsVisible).ToList();
            Assert.Equal(count, shown.Count);
            Assert.All(shown, c => Assert.True(In(c, window).Right <= edge, $"{c.GetType().Name} ends at {In(c, window).Right:0}, the settings start at {edge:0}"));
        }
        window.Close();
    }

    [AvaloniaTheory]
    [InlineData(1360)]
    [InlineData(960)]
    public void Points_balance_controls_stay_beside_the_settings(double width)
    {
        var (window, vm) = Open(width);
        if (width == 960) window.Height = 600;
        vm.SelectedPage = vm.Pages.Single(p => p.Title == "Points");
        CardPump.Pump();
        var page = window.GetVisualDescendants().OfType<Cuebot.App.Views.Extras.PointsView>().Single();
        var edge = In(CardPump.Cards(page).Single(c => c.CardId == "points.currency"), window).Left;
        var controls = page.GetVisualDescendants().OfType<Control>().Where(c => c.IsEffectivelyVisible && c is
            Button { Content: "Give" or "Take" or "Refresh" or "Reset balances" } or
            TextBox { PlaceholderText: "User name" } or TextBlock { Text: "BALANCE" }).ToList();
        Assert.Equal(6, controls.Count);
        var overflow = controls.Where(c => In(c, window).Right > edge)
            .Select(c => $"{c.GetType().Name} ends at {In(c, window).Right:0}, settings start at {edge:0}").ToList();
        // Each heading needs its whole word: a cut one runs into the next.
        var cut = page.GetVisualDescendants().OfType<TextBlock>().Where(t => t.Text is "RANK" or "USER" or "PLATFORM" or "BALANCE")
            .Where(t => t.TextLayout.WidthIncludingTrailingWhitespace > t.Bounds.Width + 0.5).Select(t => t.Text).ToList();
        var leaderboard = page.GetVisualDescendants().OfType<ListBox>().Single();
        var leaderboardHeight = leaderboard.Bounds.Height;
        window.Close();
        Assert.Empty(overflow);
        Assert.Empty(cut);
        Assert.True(leaderboardHeight >= 40, $"Only {leaderboardHeight:0}px is left for the leaderboard.");
    }

    [AvaloniaTheory]
    [InlineData(1360)]
    [InlineData(960)]
    public void Queue_run_headings_do_not_overlap(double width)
    {
        var (window, vm) = Open(width);
        vm.SelectedPage = vm.Pages.Single(p => p.Title == "Queues");
        CardPump.Pump();
        string[] headings = ["STATE", "ACTION", "QUEUE", "SOURCE", "QUEUED", "STARTED", "TIME"];
        var texts = window.GetVisualDescendants().OfType<TextBlock>().Where(t => t.IsEffectivelyVisible && headings.Contains(t.Text)).ToList();
        Assert.Equal(headings, texts.Select(t => t.Text));
        for (var i = 1; i < texts.Count; i++)
        {
            var left = In(texts[i - 1], window);
            Assert.True(left.X + texts[i - 1].TextLayout.Width <= In(texts[i], window).X, $"{headings[i - 1]} runs into {headings[i]}");
        }
        window.Close();
    }

    [AvaloniaFact]
    public void The_chat_message_box_has_room_for_its_hint()
    {
        var (window, vm) = Open(1360);
        vm.SelectedPage = vm.Pages.Single(p => p.Title == "Chat");
        CardPump.Pump();
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "DraftBox");
        var hint = box.GetVisualDescendants().OfType<TextBlock>().First(t => t.Text == box.PlaceholderText);
        hint.Measure(Size.Infinity);
        Assert.True(box.Bounds.Width >= hint.DesiredSize.Width + box.Padding.Left + box.Padding.Right,
            $"the hint needs {hint.DesiredSize.Width:0} px, the box is {box.Bounds.Width:0}");
        window.Close();
    }

    public async ValueTask DisposeAsync()
    {
        await _host.DisposeAsync();
        Directory.Delete(_dataDir, recursive: true);
    }
}
