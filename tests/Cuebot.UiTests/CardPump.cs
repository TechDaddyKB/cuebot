using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Cuebot.App.Controls;

namespace Cuebot.UiTests;

/// <summary>Pages start with their cards folded; tests about what is in the cards open them first.</summary>
internal static class CardPump
{
    public static void Pump()
    {
        Dispatcher.UIThread.RunJobs();
        AvaloniaHeadlessPlatform.ForceRenderTimerTick();
        Dispatcher.UIThread.RunJobs();
    }

    /// <summary>Opens every card in the window (also those that only appear once another one is open).</summary>
    public static void OpenCards(this TopLevel window)
    {
        Pump();
        for (var i = 0; i < 5; i++)
        {
            var folded = Cards(window).Where(c => !c.IsExpanded).ToList();
            if (folded.Count == 0) return;
            foreach (var card in folded) card.IsExpanded = true;
            Pump();
        }
    }

    public static List<CollapsibleCard> Cards(Visual root) => root.GetVisualDescendants().OfType<CollapsibleCard>().ToList();

    public static CollapsibleCard Card(Visual root, string id) => Cards(root).Single(c => c.CardId == id);
}
