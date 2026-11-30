using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Cuebot.Core.Status;

namespace Cuebot.App.Controls;

/// <summary>The words of the badges for parts of Cuebot that were not fully tried with the real thing.</summary>
public static class MaturityText
{
    public static string Word(Maturity maturity) => maturity switch
    {
        Maturity.Partly => "Partly tested",
        Maturity.Untested => "Untested",
        Maturity.Experimental => "Experimental",
        _ => "",
    };

    /// <summary>The badge's text: the word, and what it is about when that is not the whole thing it sits beside.</summary>
    public static string Label(IntegrationStatus status) =>
        status.Scope is { Length: > 0 } scope ? $"{Word(status.Maturity)}: {scope}" : Word(status.Maturity);

    /// <summary>What a screen reader says.</summary>
    public static string AccessibleName(IntegrationStatus status) => $"{Word(status.Maturity)}: {status.Name}";

    /// <summary>The section of the "What's experimental" page this status is listed in.</summary>
    public static string DocsUrl(IntegrationStatus status) =>
        IntegrationStatuses.DocsPage + (status.Maturity == Maturity.Partly ? "#partly-checked" : "#not-tried-with-the-real-thing-yet");

    public static string Tip(IntegrationStatus status)
    {
        var text = status.Note;
        if (status.LastVerified is { } date) text += $"\nLast tried with the real thing: {date:yyyy-MM-dd}.";
        return text;
    }
}

/// <summary>
/// A small "Untested", "Experimental" or "Partly tested" button beside an integration's title, from
/// integrations-status.json. The tooltip says why; clicking it opens the "What's experimental" page. Nothing is shown
/// for tested parts. <c>&lt;c:MaturityBadge Status="vrchat" /&gt;</c>
/// </summary>
public sealed class MaturityBadge : Button
{
    /// <summary>The id in integrations-status.json.</summary>
    public static readonly StyledProperty<string?> StatusProperty = AvaloniaProperty.Register<MaturityBadge, string?>(nameof(Status));

    public MaturityBadge()
    {
        Classes.Add("maturity");
        IsVisible = false;
    }

    public string? Status
    {
        get => GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    /// <summary>The system to show the status for; this one by default.</summary>
    internal string? Platform { get; init; }

    /// <summary>Opens the docs page (the browser by default).</summary>
    internal Action<string> OpenUrl { get; set; } = Shell.UrlLauncher.Open;

    protected override Type StyleKeyOverride => typeof(Button);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != StatusProperty) return;
        var status = IntegrationStatuses.FindHere(Status, Platform);
        IsVisible = status is not null && status.Maturity != Maturity.Tested;
        if (!IsVisible) return;
        Content = MaturityText.Label(status!);
        Classes.Set("partly", status!.Maturity == Maturity.Partly);
        ToolTip.SetTip(this, $"{MaturityText.Tip(status)}\nClick for what was and was not checked: {MaturityText.DocsUrl(status)}");
        AutomationProperties.SetName(this, MaturityText.AccessibleName(status));
        AutomationProperties.SetHelpText(this, $"{status.Note} Opens the What's experimental page in your browser.");
    }

    protected override void OnClick()
    {
        base.OnClick();
        if (IntegrationStatuses.FindHere(Status, Platform) is { } status) OpenUrl(MaturityText.DocsUrl(status));
    }
}

/// <summary>
/// The badge for rows of pickers and lists: only the word, so it does not take the row's clicks or a tab stop. Shown
/// only for parts nobody tried with the real thing (untested or experimental), to keep long lists calm.
/// </summary>
public sealed class MaturityTag : Border
{
    public static readonly StyledProperty<string?> StatusProperty = AvaloniaProperty.Register<MaturityTag, string?>(nameof(Status));

    private readonly TextBlock _text = new() { Classes = { "maturity" } };

    public MaturityTag()
    {
        Classes.Add("maturity");
        IsVisible = false;
        Child = _text;
    }

    public string? Status
    {
        get => GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(Border);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property != StatusProperty) return;
        var status = IntegrationStatuses.FindHere(Status);
        IsVisible = status?.Maturity is Maturity.Untested or Maturity.Experimental;
        if (!IsVisible) return;
        _text.Text = MaturityText.Word(status!.Maturity);
        ToolTip.SetTip(this, $"{MaturityText.Tip(status)}\nMore: {MaturityText.DocsUrl(status)}");
        AutomationProperties.SetName(_text, MaturityText.AccessibleName(status));
        AutomationProperties.SetHelpText(_text, status.Note);
    }
}
