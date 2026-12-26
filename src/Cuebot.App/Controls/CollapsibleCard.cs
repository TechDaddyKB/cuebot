using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Cuebot.App.Controls;

/// <summary>
/// A card that folds into its header: a button with the title, a one-line status and a chevron. Pages made of several
/// cards start folded, so nobody scrolls past nine apps to reach the tenth. Which cards stay open is remembered for each
/// card in app.json (<see cref="CardHost"/>), under <see cref="CardId"/>.
/// <code>&lt;c:CollapsibleCard CardId="apps.vnyan" Title="VNyan" State="{Binding State}" Detail="{Binding StatusMessage}" Problem="{Binding Error}"&gt;</code>
/// Folding only hides the content: its controls, bindings and unsaved text stay as they are, and hidden content takes no
/// part in layout. A problem shows in the header without opening the card. A card that is in the middle of something
/// (<see cref="IsBusy"/>: a sign-in, a pairing code) opens, and only a click on its own header folds it.
/// </summary>
[TemplatePart("PART_Header", typeof(CardHeaderButton))]
[PseudoClasses(":expanded", ":good", ":bad", ":busy", ":status")]
public class CollapsibleCard : ContentControl
{
    public static readonly StyledProperty<string?> TitleProperty = AvaloniaProperty.Register<CollapsibleCard, string?>(nameof(Title));

    /// <summary>The stable name this card is remembered and jumped to by, like "apps.vnyan". Renaming it only forgets that it was open.</summary>
    public static readonly StyledProperty<string?> CardIdProperty = AvaloniaProperty.Register<CollapsibleCard, string?>(nameof(CardId));

    /// <summary>A status in plain words, shown as it is.</summary>
    public static readonly StyledProperty<string?> StatusProperty = AvaloniaProperty.Register<CollapsibleCard, string?>(nameof(Status));

    /// <summary>What the card is for, shown while there is no status to show.</summary>
    public static readonly StyledProperty<string?> HintProperty = AvaloniaProperty.Register<CollapsibleCard, string?>(nameof(Hint));

    /// <summary>A ConnectionState name ("Connected", "Error"...), shown in words with a coloured dot. Wins over <see cref="Status"/>.</summary>
    public static readonly StyledProperty<string?> StateProperty = AvaloniaProperty.Register<CollapsibleCard, string?>(nameof(State));

    /// <summary>The connection's own message, shown with <see cref="State"/>.</summary>
    public static readonly StyledProperty<string?> DetailProperty = AvaloniaProperty.Register<CollapsibleCard, string?>(nameof(Detail));

    /// <summary>What needs attention; shown in red instead of the status while it is not empty.</summary>
    public static readonly StyledProperty<string?> ProblemProperty = AvaloniaProperty.Register<CollapsibleCard, string?>(nameof(Problem));

    /// <summary>Something is running here that must not disappear by itself (sign-in, pairing code, recording).</summary>
    public static readonly StyledProperty<bool> IsBusyProperty = AvaloniaProperty.Register<CollapsibleCard, bool>(nameof(IsBusy));

    /// <summary>What is running, in words ("Signing in").</summary>
    public static readonly StyledProperty<string?> BusyTextProperty = AvaloniaProperty.Register<CollapsibleCard, string?>(nameof(BusyText));

    public static readonly StyledProperty<bool> IsExpandedProperty = AvaloniaProperty.Register<CollapsibleCard, bool>(nameof(IsExpanded));

    /// <summary>
    /// Open until the streamer says otherwise. When it turns false while the card is open (set-up is done), the card folds
    /// itself, but not while something in it has focus, is busy or needs attention.
    /// </summary>
    public static readonly StyledProperty<bool> ExpandedByDefaultProperty = AvaloniaProperty.Register<CollapsibleCard, bool>(nameof(ExpandedByDefault));

    /// <summary>Shown at the right of the header, folded or not (a badge, an on/off switch).</summary>
    public static readonly StyledProperty<object?> HeaderExtraProperty = AvaloniaProperty.Register<CollapsibleCard, object?>(nameof(HeaderExtra));

    public static readonly DirectProperty<CollapsibleCard, string> StatusTextProperty =
        AvaloniaProperty.RegisterDirect<CollapsibleCard, string>(nameof(StatusText), c => c.StatusText);

    public static readonly DirectProperty<CollapsibleCard, bool> HasProblemProperty =
        AvaloniaProperty.RegisterDirect<CollapsibleCard, bool>(nameof(HasProblem), c => c.HasProblem);

    /// <summary>The page's cards and their memory; inherited from the window's page area.</summary>
    public static readonly AttachedProperty<CardHost?> HostProperty =
        AvaloniaProperty.RegisterAttached<CollapsibleCard, Control, CardHost?>("Host", inherits: true);

    static CollapsibleCard() => IsVisibleProperty.OverrideMetadata<CollapsibleCard>(
        new StyledPropertyMetadata<bool>(coerce: (card, visible) => visible && !((CollapsibleCard)card)._isTucked));

    private CardHeaderButton? _header;
    private CardHost? _host;
    private string _statusText = "";
    private bool _hasProblem;
    private bool _foldWhenFree;
    private bool _restored;

    private bool _isTucked;

    /// <summary>The simple view keeps this card behind "Show more settings". The page's own reasons to hide it still count.</summary>
    public bool IsTucked
    {
        get => _isTucked;
        internal set
        {
            if (_isTucked == value) return;
            _isTucked = value;
            CoerceValue(IsVisibleProperty);
        }
    }

    /// <summary>What the card is about is connected or ready.</summary>
    internal bool IsWorking => State is "Connected" or "Ready";

    public string? Title { get => GetValue(TitleProperty); set => SetValue(TitleProperty, value); }
    public string? CardId { get => GetValue(CardIdProperty); set => SetValue(CardIdProperty, value); }
    public string? Status { get => GetValue(StatusProperty); set => SetValue(StatusProperty, value); }
    public string? Hint { get => GetValue(HintProperty); set => SetValue(HintProperty, value); }
    public string? State { get => GetValue(StateProperty); set => SetValue(StateProperty, value); }
    public string? Detail { get => GetValue(DetailProperty); set => SetValue(DetailProperty, value); }
    public string? Problem { get => GetValue(ProblemProperty); set => SetValue(ProblemProperty, value); }
    public bool IsBusy { get => GetValue(IsBusyProperty); set => SetValue(IsBusyProperty, value); }
    public string? BusyText { get => GetValue(BusyTextProperty); set => SetValue(BusyTextProperty, value); }
    public bool IsExpanded { get => GetValue(IsExpandedProperty); set => SetValue(IsExpandedProperty, value); }
    public bool ExpandedByDefault { get => GetValue(ExpandedByDefaultProperty); set => SetValue(ExpandedByDefaultProperty, value); }
    public object? HeaderExtra { get => GetValue(HeaderExtraProperty); set => SetValue(HeaderExtraProperty, value); }

    /// <summary>The header's status line.</summary>
    public string StatusText { get => _statusText; private set => SetAndRaise(StatusTextProperty, ref _statusText, value); }

    /// <summary>The status line tells of a problem.</summary>
    public bool HasProblem { get => _hasProblem; private set => SetAndRaise(HasProblemProperty, ref _hasProblem, value); }

    /// <summary>The header button (null before the template is applied).</summary>
    public Button? Header => _header;

    public static CardHost? GetHost(Control control) => control.GetValue(HostProperty);
    public static void SetHost(Control control, CardHost? value) => control.SetValue(HostProperty, value);

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        if (_header is not null) _header.Click -= OnHeaderClick;
        _header = e.NameScope.Find<CardHeaderButton>("PART_Header");
        if (_header is not null)
        {
            _header.Card = this;
            _header.Click += OnHeaderClick;
        }
        UpdateHeader();
    }

    private void OnHeaderClick(object? sender, Avalonia.Interactivity.RoutedEventArgs e) => Choose(!IsExpanded);

    /// <summary>Opens or folds the card because the streamer asked for it, and remembers that.</summary>
    public void Choose(bool expanded)
    {
        _foldWhenFree = false;
        IsExpanded = expanded;
        IsTucked = false;
        _host?.Remember(this);
    }

    /// <summary>Opens the card and scrolls to it (Ctrl+K, links). Not remembered: the streamer only came to look.</summary>
    public void Reveal()
    {
        IsExpanded = true;
        (TopLevel.GetTopLevel(this) as Window)?.UpdateLayout();
        this.BringIntoView();
        _header?.Focus(NavigationMethod.Directional);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _host = GetHost(this);
        Restore();
        _host?.Add(this);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        _host?.Remove(this);
        _host = null;
    }

    /// <summary>The remembered state, once for each card id this control stands for.</summary>
    private void Restore()
    {
        if (_restored) return;
        _restored = true;
        IsExpanded = (_host?.Recall(this) ?? ExpandedByDefault) || IsBusy;
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsExpandedProperty)
        {
            // Focus must not stay on a control nobody sees; moving it also commits a text box that saves when left.
            if (!IsExpanded && IsKeyboardFocusWithin && _header is { IsKeyboardFocusWithin: false }) _header.Focus();
            if (IsExpanded) IsTucked = false;
            PseudoClasses.Set(":expanded", IsExpanded);
            UpdateHeader();
        }
        else if (change.Property == CardIdProperty)
        {
            _restored = false;
            if (_host is not null) Restore();
        }
        else if (change.Property == IsVisibleProperty) _host?.OnCardsChanged();
        else if (change.Property == ExpandedByDefaultProperty)
        {
            if (_host is null && !_restored) return;
            _foldWhenFree = !ExpandedByDefault && IsExpanded && _host?.Recall(this) is null;
            FoldWhenFree();
        }
        else if (change.Property == IsKeyboardFocusWithinProperty)
        {
            // Posted: focus is between two controls now, and may come back (a drop-down closing).
            if (_foldWhenFree && !IsKeyboardFocusWithin) Dispatcher.UIThread.Post(FoldWhenFree, DispatcherPriority.Background);
        }
        else if (change.Property == IsBusyProperty)
        {
            if (IsBusy) IsExpanded = true;
            UpdateStatus();
            FoldWhenFree();
        }
        else if (change.Property == TitleProperty) UpdateHeader();
        else if (change.Property == StatusProperty || change.Property == HintProperty || change.Property == StateProperty || change.Property == DetailProperty
                 || change.Property == ProblemProperty || change.Property == BusyTextProperty)
        {
            UpdateStatus();
            FoldWhenFree();
        }
    }

    private void FoldWhenFree()
    {
        if (!_foldWhenFree || IsBusy || HasProblem || ExpandedByDefault || IsKeyboardFocusWithin) return;
        if (this.GetVisualDescendants().OfType<ComboBox>().Any(c => c.IsDropDownOpen)) return;
        _foldWhenFree = false;
        IsExpanded = false;
    }

    private void UpdateStatus()
    {
        var (text, good, bad) = Describe();
        HasProblem = bad;
        StatusText = text;
        if (IsBusy || bad || good) IsTucked = false;   // in use, or needs attention
        PseudoClasses.Set(":good", good && !bad);
        PseudoClasses.Set(":bad", bad);
        PseudoClasses.Set(":busy", IsBusy);
        PseudoClasses.Set(":status", text.Length > 0);
        UpdateHeader();
    }

    private (string Text, bool Good, bool Bad) Describe()
    {
        if (!string.IsNullOrWhiteSpace(Problem)) return (OneLine(Problem), false, true);
        if (IsBusy && !string.IsNullOrWhiteSpace(BusyText)) return (BusyText, false, false);
        if (string.IsNullOrEmpty(State)) return (OneLine(string.IsNullOrWhiteSpace(Status) ? Hint : Status), false, false);
        var detail = OneLine(Detail);
        var word = State switch { "Disconnected" => "Not connected", _ => State };
        // The message often starts with the state's own word ("Connected to ..."): say it once.
        var text = detail.Length == 0 ? word : Says(detail, State) || Says(detail, word) ? detail : $"{word}: {detail}";
        return (text, State is "Connected" or "Ready", State == "Error");
    }

    private static bool Says(string detail, string word) => detail.StartsWith(word, StringComparison.OrdinalIgnoreCase);

    private static string OneLine(string? text) => text is null ? "" : text.ReplaceLineEndings(" ").Trim();

    private void UpdateHeader()
    {
        if (_header is null) return;
        // "OBS, collapsed, Connected": the state is also in the header's expand/collapse pattern, but not every reader says that.
        var name = $"{Title}, {(IsExpanded ? "expanded" : "collapsed")}";
        if (StatusText.Length > 0) name += HasProblem ? $", problem: {StatusText}" : $", {StatusText}";
        AutomationProperties.SetName(_header, name);
        ToolTip.SetTip(_header, StatusText.Length > 0 ? $"{Title}: {StatusText}" : null);
    }
}

/// <summary>A <see cref="CollapsibleCard"/>'s header. Screen readers see a button that expands and collapses.</summary>
public sealed class CardHeaderButton : Button
{
    internal CollapsibleCard? Card { get; set; }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(CardHeaderButton owner) : ButtonAutomationPeer(owner), IExpandCollapseProvider
    {
        public ExpandCollapseState ExpandCollapseState =>
            owner.Card?.IsExpanded == true ? ExpandCollapseState.Expanded : ExpandCollapseState.Collapsed;

        public bool ShowsMenu => false;

        public void Expand() => owner.Card?.Choose(true);

        public void Collapse() => owner.Card?.Choose(false);
    }
}

/// <summary>Words for a card's status from the values view models already have.</summary>
public static class CardText
{
    /// <summary>"On" or "Off".</summary>
    public static readonly FuncValueConverter<bool, string> OnOff = new(on => on ? "On" : "Off");

    /// <summary>The converter parameter's text while true, nothing otherwise. "yes text|no text" gives both.</summary>
    public static readonly FuncValueConverter<bool, string, string> If = new((on, words) =>
    {
        var parts = (words ?? "").Split('|');
        return on ? parts[0] : parts.Length > 1 ? parts[1] : "";
    });
}
