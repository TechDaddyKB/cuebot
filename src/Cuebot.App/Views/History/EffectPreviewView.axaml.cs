using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Cuebot.App.ViewModels.History;

namespace Cuebot.App.Views.History;

/// <summary>The timeline of a preview, in the test dialog and in History.</summary>
public partial class EffectPreviewView : UserControl
{
    public EffectPreviewView() => InitializeComponent();

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        // It opens below what was there, which may not fit the window.
        if (change.Property == IsVisibleProperty && IsVisible) Dispatcher.UIThread.Post(() => this.BringIntoView(), DispatcherPriority.Background);
    }

    private void OnOpenStep(object? sender, RoutedEventArgs e) =>
        (DataContext as EffectPreviewViewModel)?.OpenStepCommand.Execute((sender as Control)?.DataContext as PreviewStepRow);
}
