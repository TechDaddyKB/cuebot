using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Cuebot.App.ViewModels.History;

namespace Cuebot.App.Views.History;

public partial class HistoryView : UserControl
{
    public HistoryView()
    {
        InitializeComponent();
        RunFilters.SizeChanged += (_, e) => WrapFilters(e.NewSize.Width < NarrowFilters);
        // Another run starts at its title, not where the last one was scrolled to.
        RunList.SelectionChanged += (_, _) => RunInspector.Offset = default;
    }

    /// <summary>Below this the search box would get squeezed out, so it takes a line of its own.</summary>
    private const double NarrowFilters = 460;

    private void WrapFilters(bool wrap)
    {
        Grid.SetColumnSpan(SearchBox, wrap ? 5 : 1);
        SearchBox.Margin = new(0, 0, 0, wrap ? 6 : 0);
        Grid.SetRow(StateFilterBox, wrap ? 1 : 0);
        Grid.SetColumn(StateFilterBox, wrap ? 0 : 2);
        Grid.SetColumnSpan(StateFilterBox, wrap ? 3 : 1);
        Grid.SetRow(ClearHistoryButton, wrap ? 1 : 0);
        RunFilters.ColumnDefinitions[2].Width = new GridLength(wrap ? 0 : 170);
    }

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
