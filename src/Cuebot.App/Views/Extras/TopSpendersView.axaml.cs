using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Threading;
using Cuebot.App.ViewModels.Extras;

namespace Cuebot.App.Views.Extras;

public partial class TopSpendersView : UserControl
{
    /// <summary>The clear button's text: a second click is needed to clear.</summary>
    public static readonly IValueConverter ClearText =
        new FuncValueConverter<bool, string>(confirm => confirm ? "Click again to clear all history" : "Clear all history");

    public TopSpendersView()
    {
        InitializeComponent();
        FromDay.CalendarOpened += (_, _) => (DataContext as TopSpendersViewModel)?.CalendarOpens();
        ToDay.CalendarOpened += (_, _) => (DataContext as TopSpendersViewModel)?.CalendarOpens();
        // Choosing "Since date" or "Date range" from the list opens the calendar right away. Arrow keys on the closed
        // list only change the period, so nobody is thrown into a calendar while stepping through the choices.
        object? before = null;
        PeriodBox.DropDownOpened += (_, _) => before = PeriodBox.SelectedItem;
        PeriodBox.DropDownClosed += (_, _) =>
        {
            if (!Equals(before, PeriodBox.SelectedItem) && DataContext is TopSpendersViewModel { PicksFrom: true })
                Dispatcher.UIThread.Post(() => FromDay.IsDropDownOpen = true, DispatcherPriority.Input);
        };
    }
}
