using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App.ViewModels;

namespace Cuebot.App.Views;

public partial class DashboardView : UserControl
{
    private const double LeastActivity = 380;
    private const double LeastSide = 220;

    /// <summary>Keeps "checked 24 s ago" true while the page is shown. It reads memory only.</summary>
    private readonly DispatcherTimer _clock;

    public DashboardView()
    {
        InitializeComponent();
        _clock = new DispatcherTimer(TimeSpan.FromSeconds(10), DispatcherPriority.Background,
            (_, _) => (DataContext as DashboardViewModel)?.RefreshState()) { IsEnabled = false };
        Scroll.PropertyChanged += (_, e) =>
        {
            if (e.Property == ScrollViewer.ViewportProperty) FillHeight();
        };
        foreach (var part in new Control[] { Left, Right, Tiles, ConnectRow }) part.SizeChanged += (_, _) => FillHeight();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        (DataContext as DashboardViewModel)?.RefreshState();
        _clock.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _clock.Stop();
    }

    /// <summary>
    /// The two lists take the room that is left, but never less than is useful: then the page scrolls. (Star rows would give
    /// lists inside a scrolling page endless room.)
    /// </summary>
    private void FillHeight()
    {
        var viewport = Scroll.Viewport.Height;
        if (viewport <= 0) return;
        var top = Tiles.Bounds.Height + Tiles.Margin.Bottom + (ConnectRow.IsVisible ? ConnectRow.Bounds.Height + ConnectRow.Margin.Bottom : 0);
        var room = viewport - Body.Margin.Top - Body.Margin.Bottom - top;
        Set(ActivityCard, room - (Left.Bounds.Height - ActivityCard.Bounds.Height), LeastActivity);
        Set(SideCard, room - (Right.Bounds.Height - SideCard.Bounds.Height), LeastSide);

        static void Set(Control card, double height, double least)
        {
            var wanted = Math.Floor(Math.Max(least, height));
            if (double.IsNaN(card.Height) || Math.Abs(card.Height - wanted) > 1) card.Height = wanted;
        }
    }
}
