using Avalonia.Controls;

namespace Cuebot.App.Views.Transfer;

public partial class MoveWaitingView : UserControl
{
    public MoveWaitingView()
    {
        InitializeComponent();
        ListPanel.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && ListPanel.IsVisible) WaitingSearch.FocusWhenShown(); };
        GivePanel.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && GivePanel.IsVisible) ViewerSearch.FocusWhenShown(); };
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && IsVisible) WaitingSearch.FocusWhenShown(); };
        WaitingRows.PropertyChanged += (_, e) => { if (e.Property == ItemsControl.ItemsSourceProperty) WaitingScroll.ScrollToHome(); };
    }
}
