using Avalonia;
using Cuebot.App.Shell;

namespace Cuebot.App.Controls;

/// <summary>
/// The cards of the page being shown, and the memory of which ones stay open: app.json, so the same for every profile.
/// The window puts one on its page area (<see cref="CollapsibleCard.HostProperty"/>); cards sign themselves in and out.
/// </summary>
public sealed class CardHost(AppSettingsStore? settings = null)
{
    private readonly List<CollapsibleCard> _cards = [];
    private string? _pending;
    private bool _batch;

    /// <summary>The cards of the page (its current tab), in no particular order.</summary>
    public IReadOnlyList<CollapsibleCard> Cards => _cards;

    /// <summary>The page has cards to open and fold together.</summary>
    public bool HasSeveral => _cards.Count(c => c.IsEffectivelyVisible) > 1;

    /// <summary>A card came, went, or was shown or hidden.</summary>
    public event Action? CardsChanged;

    public void ExpandAll() => ChooseAll(true, _ => true);

    /// <summary>Folds every card except those in the middle of something.</summary>
    public void CollapseAll() => ChooseAll(false, c => !c.IsBusy);

    private void ChooseAll(bool expanded, Func<CollapsibleCard, bool> which)
    {
        _batch = true;
        try
        {
            foreach (var card in _cards.Where(c => c.IsEffectivelyVisible).Where(which).ToList()) card.Choose(expanded);
        }
        finally
        {
            _batch = false;
        }
        settings?.TrySave();
    }

    /// <summary>Opens the card and scrolls to it, now or as soon as the page shows it.</summary>
    public void Reveal(string cardId)
    {
        _pending = null;
        if (_cards.FirstOrDefault(c => c.CardId == cardId && c.IsEffectivelyVisible) is { } card) card.Reveal();
        else _pending = cardId;
    }

    /// <summary>Forgets a card that was asked for but never came (another page is shown now).</summary>
    public void ForgetPending() => _pending = null;

    internal void Add(CollapsibleCard card)
    {
        if (!_cards.Contains(card)) _cards.Add(card);
        OnCardsChanged();
        if (_pending is not null && card.CardId == _pending)
        {
            _pending = null;
            // The page is still being put together here.
            Avalonia.Threading.Dispatcher.UIThread.Post(card.Reveal, Avalonia.Threading.DispatcherPriority.Background);
        }
    }

    internal void Remove(CollapsibleCard card)
    {
        _cards.Remove(card);
        OnCardsChanged();
    }

    internal void OnCardsChanged() => CardsChanged?.Invoke();

    /// <summary>What the streamer last chose for this card; null when nothing is remembered.</summary>
    internal bool? Recall(CollapsibleCard card) => settings?.Settings.Cards.Recall(card.CardId);

    internal void Remember(CollapsibleCard card)
    {
        if (settings is null || !settings.Settings.Cards.Remember(card.CardId, card.IsExpanded, card.ExpandedByDefault)) return;
        if (!_batch) settings.TrySave();
    }
}
