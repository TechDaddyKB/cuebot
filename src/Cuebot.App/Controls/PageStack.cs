using Avalonia;
using Avalonia.Controls;

namespace Cuebot.App.Controls;

/// <summary>
/// The column a page puts its cards in: as wide as the page allows, up to MaxWidth. A plain StackPanel that is aligned
/// left is only as wide as its content, so folded cards were narrow and jumped wider when one was opened.
/// </summary>
public sealed class PageStack : StackPanel
{
    protected override Size MeasureOverride(Size availableSize)
    {
        var size = base.MeasureOverride(availableSize);
        return double.IsInfinity(availableSize.Width) ? size : size.WithWidth(availableSize.Width);
    }
}
