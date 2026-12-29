using Avalonia;
using Avalonia.Controls;

namespace Cuebot.App.Views.Transfer;

public partial class MoveWorkView : UserControl
{
    public MoveWorkView() => InitializeComponent();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsVisibleProperty && IsVisible) CancelWork.FocusWhenShown();
    }
}
