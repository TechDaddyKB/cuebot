using System.Reflection;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.VisualTree;

namespace Cuebot.App.Diagnostics;

/// <summary>
/// An exception in a layout pass leaves Avalonia's layout manager believing that a pass is still queued, so it never
/// queues another one and that window never lays out again: it looks frozen although Cuebot works. There is no public
/// way to clear that, hence the reflection (a test fails when an Avalonia update changes it; without it the window
/// stays frozen and nothing else breaks).
/// </summary>
internal static class LayoutRecovery
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    private static readonly PropertyInfo? Manager = typeof(TopLevel).GetProperty("LayoutManager", Any);

    /// <summary>
    /// Queues a layout pass when one is thought to be queued already (harmless when it really is), with everything left
    /// undone: Avalonia queues a control only when it turns invalid, and these already are. Not inside a layout pass.
    /// </summary>
    public static void Restart(TopLevel window)
    {
        if (Manager?.GetValue(window) is not ILayoutManager manager || manager.GetType().GetField("_queued", Any) is not { } queued
            || queued.GetValue(manager) is not true)
            return;
        queued.SetValue(manager, false);
        foreach (var control in window.GetSelfAndVisualDescendants().OfType<Layoutable>())
        {
            if (!control.IsMeasureValid) manager.InvalidateMeasure(control);
            else if (!control.IsArrangeValid) manager.InvalidateArrange(control);
        }
    }
}
