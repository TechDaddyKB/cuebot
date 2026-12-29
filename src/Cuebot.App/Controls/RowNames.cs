using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Cuebot.App.Controls;

/// <summary>
/// Names every list row by the words it shows. Without a name, Avalonia tells a screen reader the row's data object, like
/// "Cuebot.App.ViewModels.DashboardViewModel". A row that has its own AutomationProperties.Name keeps it.
/// </summary>
internal static class RowNames
{
    private const int MaxLength = 300;

    /// <summary>The row's name is ours, so it may be replaced when its words change.</summary>
    private static readonly AttachedProperty<bool> OursProperty =
        AvaloniaProperty.RegisterAttached<ListBoxItem, bool>("Ours", typeof(RowNames));

    private static readonly AttachedProperty<bool> WaitingProperty =
        AvaloniaProperty.RegisterAttached<ListBoxItem, bool>("Waiting", typeof(RowNames));

    static RowNames()
    {
        Control.LoadedEvent.AddClassHandler<ListBoxItem>((row, _) => NameSoon(row));
        StyledElement.DataContextProperty.Changed.AddClassHandler<ListBoxItem>((row, _) => NameSoon(row));
        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((text, _) => NameSoon(text.FindAncestorOfType<ListBoxItem>()));
    }

    /// <summary>Starts naming rows; calling it again changes nothing.</summary>
    public static void Attach()
    {
        // The static constructor registers the handlers once.
    }

    /// <summary>Once for all changes of this moment, after the row has its new words.</summary>
    private static void NameSoon(ListBoxItem? row)
    {
        if (row is not { IsLoaded: true } || row.GetValue(WaitingProperty)) return;
        row.SetValue(WaitingProperty, true);
        Dispatcher.UIThread.Post(() =>
        {
            row.SetValue(WaitingProperty, false);
            if (row.IsLoaded) Name(row);
        }, DispatcherPriority.Background);
    }

    private static void Name(ListBoxItem row)
    {
        if (!row.GetValue(OursProperty) && row.IsSet(AutomationProperties.NameProperty)) return;
        var words = new List<string>();
        Collect(row, words);
        var name = string.Join(", ", words);
        if (name.Length > MaxLength) name = name[..MaxLength];
        if (name.Length == 0)
        {
            if (row.GetValue(OursProperty)) row.ClearValue(AutomationProperties.NameProperty);
            row.SetValue(OursProperty, false);
            return;
        }
        row.SetValue(OursProperty, true);
        AutomationProperties.SetName(row, name);
    }

    /// <summary>The visible texts, without those of the row's buttons and of lists inside it: they have names of their own.</summary>
    private static void Collect(Visual parent, List<string> words)
    {
        foreach (var child in parent.GetVisualChildren())
        {
            if (!child.IsVisible || child is Button or ListBox or TextBox or ComboBox) continue;
            if (child is not TextBlock block)
            {
                Collect(child, words);
                continue;
            }
            var text = (block.Inlines is { Count: > 0 } inlines ? string.Concat(inlines.OfType<Run>().Select(r => r.Text)) : block.Text)?.Trim();
            if (text is not null && text.Any(char.IsLetterOrDigit)) words.Add(text);
        }
    }
}
