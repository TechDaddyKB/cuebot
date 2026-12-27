using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;

namespace Cuebot.App.Views.Transfer;

/// <summary>Keeps the keyboard in the page when a part of it is replaced by another.</summary>
internal static class MoveFocus
{
    public static void FocusWhenShown(this Control control) => Dispatcher.UIThread.Post(() =>
    {
        if (control.IsEffectivelyVisible) control.Focus(NavigationMethod.Tab);
    });
}
