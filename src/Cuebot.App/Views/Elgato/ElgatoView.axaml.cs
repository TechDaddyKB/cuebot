using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Cuebot.App.ViewModels.Elgato;

namespace Cuebot.App.Views.Elgato;

public partial class ElgatoView : UserControl
{
    private readonly DispatcherTimer _apps = new() { Interval = TimeSpan.FromSeconds(3) };

    public ElgatoView()
    {
        InitializeComponent();
        _apps.Tick += (_, _) => (DataContext as ElgatoViewModel)?.RefreshApps();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _apps.Start();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _apps.Stop();
    }
}
