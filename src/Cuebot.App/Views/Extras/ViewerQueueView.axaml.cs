using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App.ViewModels.Extras;

namespace Cuebot.App.Views.Extras;

public partial class ViewerQueueView : UserControl
{
    private ViewerQueueViewModel? _page;

    public ViewerQueueView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (_page is not null) _page.FocusWanted -= OnFocusWanted;
            _page = DataContext as ViewerQueueViewModel;
            if (_page is not null) _page.FocusWanted += OnFocusWanted;
        };
    }

    /// <summary>A row that moves or goes takes the keyboard with it, so it is put back where the streamer was working.</summary>
    private void OnFocusWanted(QueuedViewerRow? row, string button) => Dispatcher.UIThread.Post(() =>
    {
        if (row is null)
        {
            (NextButton.IsEffectivelyEnabled ? NextButton : OpenButton).Focus(NavigationMethod.Directional);
            return;
        }
        QueueRows.ContainerFromItem(row)?.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => Equals(b.Tag, button) && b.IsEffectivelyEnabled)
            ?.Focus(NavigationMethod.Directional);
    }, DispatcherPriority.Loaded);
}
