using Avalonia;
using Avalonia.VisualTree;
using Cuebot.App.Shell;

namespace Cuebot.App.Controls;

/// <summary>
/// The cards of the page being shown, and the memory of which ones stay open: app.json, so the same for every profile.
/// The window puts one on its page area (<see cref="CollapsibleCard.HostProperty"/>); cards sign themselves in and out.
/// </summary>
/// <param name="isExtra">Whether the simple view keeps the card with this id behind "Show more settings".</param>
public sealed class CardHost(AppSettingsStore? settings = null, Func<string, bool>? isExtra = null)
{
    private readonly List<CollapsibleCard> _cards = [];
    private string? _pending;
    private CollapsibleCard? _watched;
    private bool _batch;
    private bool _isSimple;
    private bool _showsExtras;

    /// <summary>Extra cards wait behind "Show more settings", until they are used, need attention or are asked for.</summary>
    public bool IsSimple
    {
        get => _isSimple;
        set
        {
            if (_isSimple == value) return;
            _isSimple = value;
            _showsExtras = false;
            TuckAll();
        }
    }

    /// <summary>"Show more settings" was clicked on this page.</summary>
    public bool ShowsExtras
    {
        get => _showsExtras;
        set
        {
            if (_showsExtras == value) return;
            _showsExtras = value;
            TuckAll();
        }
    }

    /// <summary>The cards the page would show, were it not for the simple view.</summary>
    public IReadOnlyList<CollapsibleCard> TuckedAway => _cards.Where(c => c.IsTucked && (c.GetVisualParent()?.IsEffectivelyVisible ?? false)).ToList();

    private void TuckAll()
    {
        foreach (var card in _cards.ToList()) card.IsTucked = Tucks(card);
        OnCardsChanged();
    }

    /// <summary>A card in use, in trouble or opened before stays where it is.</summary>
    private bool Tucks(CollapsibleCard card) =>
        IsSimple && !ShowsExtras && card.CardId is { Length: > 0 } id && isExtra?.Invoke(id) == true
        && !card.IsBusy && !card.HasProblem && !card.IsWorking && !card.IsExpanded
        && settings?.Settings.Cards.Used.Contains(id) != true;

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
        ForgetPending();
        var card = _cards.FirstOrDefault(c => c.CardId == cardId);
        if (card is not null) card.IsTucked = false;
        if (card is { IsEffectivelyVisible: true })
        {
            card.Reveal();
            return;
        }
        _pending = cardId;
        Watch(card);
    }

    /// <summary>Forgets a card that was asked for but never came (another page is shown now).</summary>
    public void ForgetPending()
    {
        _pending = null;
        Watch(null);
    }

    /// <summary>The card asked for is on the page, but hidden: it, or what it is in, may be shown at any layout.</summary>
    private void Watch(CollapsibleCard? card)
    {
        if (_watched is not null) _watched.LayoutUpdated -= OnWatchedLayout;
        _watched = card;
        if (card is not null) card.LayoutUpdated += OnWatchedLayout;
    }

    private void OnWatchedLayout(object? sender, EventArgs e)
    {
        if (_watched is { IsEffectivelyVisible: true }) RevealLater(_watched);
    }

    private void RevealLater(CollapsibleCard card)
    {
        ForgetPending();
        // The page is still being put together here.
        Avalonia.Threading.Dispatcher.UIThread.Post(card.Reveal, Avalonia.Threading.DispatcherPriority.Background);
    }

    internal void Add(CollapsibleCard card)
    {
        if (!_cards.Contains(card)) _cards.Add(card);
        card.IsTucked = card.CardId != _pending && Tucks(card);
        OnCardsChanged();
        if (_pending is not null && card.CardId == _pending)
        {
            if (card.IsEffectivelyVisible) RevealLater(card);
            else Watch(card);
        }
    }

    internal void Remove(CollapsibleCard card)
    {
        _cards.Remove(card);
        if (_watched == card) Watch(null);
        OnCardsChanged();
    }

    internal void OnCardsChanged() => CardsChanged?.Invoke();

    /// <summary>What the streamer last chose for this card; null when nothing is remembered.</summary>
    internal bool? Recall(CollapsibleCard card) => settings?.Settings.Cards.Recall(card.CardId);

    internal void Remember(CollapsibleCard card)
    {
        if (settings is null) return;
        if (card.CardId is { Length: > 0 } id && !_batch && isExtra?.Invoke(id) == true && !settings.Settings.Cards.Used.Contains(id))
        {
            settings.Settings.Cards.Used.Add(id);
            settings.TrySave();
        }
        if (!settings.Settings.Cards.Remember(card.CardId, card.IsExpanded, card.ExpandedByDefault)) return;
        if (!_batch) settings.TrySave();
    }
}
