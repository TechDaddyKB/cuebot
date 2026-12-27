using Avalonia.Controls;
using Cuebot.App.ViewModels.Transfer;

namespace Cuebot.App.Views.Transfer;

public partial class MoveConfirmView : UserControl
{
    public MoveConfirmView()
    {
        InitializeComponent();
        // The safe answer has the keyboard.
        DataContextChanged += (_, _) => { if (DataContext is MoveConfirm) ConfirmCancel.FocusWhenShown(); };
    }
}
