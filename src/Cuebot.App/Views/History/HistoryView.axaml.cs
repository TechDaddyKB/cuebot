using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Cuebot.App.ViewModels.History;

namespace Cuebot.App.Views.History;

public partial class HistoryView : UserControl
{
    public HistoryView() => InitializeComponent();

    // Click handlers, as the rows come and go with the page.
    private void OnOpenStep(object? sender, RoutedEventArgs e) => Page?.OpenStepCommand.Execute(Row<RunStepRow>(sender));

    private void OnOpenChildRun(object? sender, RoutedEventArgs e) => Page?.OpenChildRunCommand.Execute(Row<RunStepRow>(sender));

    private void OnOpenDecisionAction(object? sender, RoutedEventArgs e) =>
        Page?.Triggers.OpenDecisionActionCommand.Execute(Row<DispatchDecisionRow>(sender));

    private void OnShowDecisionRun(object? sender, RoutedEventArgs e) =>
        Page?.Triggers.ShowDecisionRunCommand.Execute(Row<DispatchDecisionRow>(sender));

    private HistoryViewModel? Page => DataContext as HistoryViewModel;

    private static T? Row<T>(object? sender) where T : class => (sender as Control)?.DataContext as T;

    private async void OnCopyRun(object? sender, RoutedEventArgs e)
    {
        if (Page is not { } page || TopLevel.GetTopLevel(this)?.Clipboard is not { } clipboard) return;
        try
        {
            if (page.CopyText() is not { } text) return;
            await clipboard.SetTextAsync(text);
            page.Status = "Copied, without passwords, keys and names.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or PlatformNotSupportedException)
        {
            page.Status = $"Copying failed: {ex.Message}";
        }
    }
}
