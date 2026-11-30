using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Cuebot.App.Views.Support;

/// <summary>Says why Cuebot cannot start, before any of it is running.</summary>
public sealed class StartupProblemWindow : Window
{
    public StartupProblemWindow(string message)
    {
        Title = "Cuebot";
        Width = 560;
        SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var close = new Button { Content = "Close", HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Close();
        Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 16,
            Children =
            {
                new TextBlock { Text = "Cuebot cannot start", FontSize = 20, FontWeight = FontWeight.SemiBold },
                new SelectableTextBlock { Text = message, TextWrapping = TextWrapping.Wrap },
                close,
            },
        };
    }
}
