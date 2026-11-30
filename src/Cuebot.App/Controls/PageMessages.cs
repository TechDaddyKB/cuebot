using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;

namespace Cuebot.App.Controls;

/// <summary>
/// How the last thing done on a page went (<see cref="Error"/>, <see cref="Info"/>), above its cards and outside their
/// scrolling: a page with several cards must not put this inside one of them, where it is hidden while that card is folded.
/// </summary>
public sealed class PageMessages : StackPanel
{
    public static readonly StyledProperty<string?> InfoProperty = AvaloniaProperty.Register<PageMessages, string?>(nameof(Info));
    public static readonly StyledProperty<string?> ErrorProperty = AvaloniaProperty.Register<PageMessages, string?>(nameof(Error));

    private readonly TextBlock _error = Line("error");
    private readonly TextBlock _info = Line("note");

    public PageMessages()
    {
        Spacing = 4;
        IsVisible = false;
        Children.Add(_error);
        Children.Add(_info);
    }

    public string? Info { get => GetValue(InfoProperty); set => SetValue(InfoProperty, value); }
    public string? Error { get => GetValue(ErrorProperty); set => SetValue(ErrorProperty, value); }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == InfoProperty) Show(_info, Info);
        else if (change.Property == ErrorProperty) Show(_error, Error);
    }

    private void Show(TextBlock line, string? text)
    {
        line.Text = text;
        line.IsVisible = !string.IsNullOrWhiteSpace(text);
        IsVisible = _error.IsVisible || _info.IsVisible;
    }

    private static TextBlock Line(string style)
    {
        var line = new TextBlock { TextWrapping = TextWrapping.Wrap, IsVisible = false };
        line.Classes.Add(style);
        AutomationProperties.SetLiveSetting(line, AutomationLiveSetting.Polite);
        return line;
    }
}
