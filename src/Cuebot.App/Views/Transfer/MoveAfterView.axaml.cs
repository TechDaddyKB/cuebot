using Avalonia.Controls;

namespace Cuebot.App.Views.Transfer;

public partial class MoveAfterView : UserControl
{
    public MoveAfterView()
    {
        InitializeComponent();
        OpenPanel.PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && OpenPanel.IsVisible) ShowTop(); };
        PropertyChanged += (_, e) => { if (e.Property == IsVisibleProperty && IsVisible) ShowTop(); };
    }

    // From the top, where it says what happened.
    private void ShowTop()
    {
        OpenPanel.ScrollToHome();
        NewBackup.FocusWhenShown();
    }
}
