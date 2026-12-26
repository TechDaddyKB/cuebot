using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;

namespace Cuebot.App.ViewModels.Home;

/// <summary>
/// One starter command: made off with one click, previewed here without sending anything, switched on when the streamer
/// says so. The checklist and the Commands page use the same one.
/// </summary>
public sealed partial class StarterViewModel : ObservableObject
{
    private readonly CommandStarters _starters;
    private bool _busy;

    public StarterViewModel(CommandStarter starter, CommandStarters starters)
    {
        Starter = starter;
        _starters = starters;
        _word = starter.Word;
        _message = starter.Message;
        Refresh();
    }

    public CommandStarter Starter { get; }
    public string Title => Starter.Title;
    public string Description => Starter.Description;
    public bool HasMessage => Starter.Message.Length > 0;

    /// <summary>The word viewers type, until the command is made; then the command's own.</summary>
    [ObservableProperty] private string _word;

    /// <summary>What it writes, for a starter whose text can be typed first.</summary>
    [ObservableProperty] private string _message;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanEdit), nameof(IsWaiting), nameof(StateText), nameof(CanUse))]
    private bool _isMade;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsWaiting), nameof(StateText))]
    private bool _isOn;

    /// <summary>What is missing before it can be made ("" when nothing is).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMissing), nameof(CanUse))]
    private string _missing = "";

    /// <summary>The connection to set up for that ("" for none).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MissingLabel), nameof(CanOpenMissing))]
    private string _missingConnection = "";

    /// <summary>What else answers the same word, or a problem making it.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasWarning))]
    private string _warning = "";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasError))]
    private string _error = "";

    public ObservableCollection<StarterPreviewLine> Preview { get; } = [];

    public bool HasMissing => Missing.Length > 0;
    public bool HasWarning => Warning.Length > 0;
    public bool HasError => Error.Length > 0;
    public bool CanEdit => !IsMade;
    public bool CanUse => !IsMade && !HasMissing;
    public bool CanOpenMissing => MissingConnection.Length > 0;
    public string MissingLabel => $"Set up {MissingConnection}";

    /// <summary>Made, and not on yet.</summary>
    public bool IsWaiting => IsMade && !IsOn;

    public string StateText => IsOn ? "On" : IsMade ? "Made, not on yet" : "";

    public string UseName => $"Make {Starter.Word}, off for now";
    public string OpenName => $"Show {Starter.Word}";
    public string EnableName => $"Turn on {Word}";

    /// <summary>Opens what it needs, its command, or its action; set by the page's owner.</summary>
    public Action<string> OpenConnection { get; set; } = _ => { };
    public Action<Guid> OpenCommand { get; set; } = _ => { };
    public Action<Guid> OpenAction { get; set; } = _ => { };

    /// <summary>Raised after it was made or switched.</summary>
    public event Action? Changed;

    partial void OnMessageChanged(string value) => RefreshPreview();
    partial void OnWordChanged(string value)
    {
        OnPropertyChanged(nameof(EnableName));
        RefreshPreview();
        RefreshWarning();
    }

    /// <summary>Makes the command and its action together, off. Again, it only shows what is there.</summary>
    [RelayCommand]
    private async Task Use()
    {
        if (_busy) return;
        _busy = true;
        Error = "";
        try
        {
            var made = await _starters.CreateAsync(Starter, Word, Message);
            Refresh();
            if (made || IsMade) Changed?.Invoke();
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or IOException)
        {
            Error = ex.Message;
        }
        finally
        {
            _busy = false;
        }
    }

    /// <summary>Switches the command and the action on together.</summary>
    [RelayCommand]
    private async Task Enable()
    {
        await _starters.SetEnabledAsync(Starter, true);
        Refresh();
        Changed?.Invoke();
    }

    [RelayCommand]
    private void ShowCommand() => OpenCommand(Starter.CommandId);

    [RelayCommand]
    private void ShowAction() => OpenAction(Starter.ActionId);

    [RelayCommand]
    private void SetUpMissing()
    {
        if (CanOpenMissing) OpenConnection(MissingConnection);
    }

    /// <summary>Reads everything again (UI thread).</summary>
    public void Refresh()
    {
        IsMade = _starters.IsMade(Starter);
        IsOn = _starters.IsOn(Starter);
        if (IsMade)
        {
            Error = "";
            if (_starters.CommandOf(Starter)?.Commands.FirstOrDefault() is { Length: > 0 } word) Word = word;
            if (HasMessage && _starters.ActionOf(Starter)?.SubActions.FirstOrDefault(s => s.Type == "chat.send")?.Parameters.GetValueOrDefault("message") is { } text) Message = text;
        }
        var missing = _starters.Missing(Starter).FirstOrDefault();
        Missing = missing?.Text ?? "";
        MissingConnection = missing?.Connection ?? "";
        RefreshPreview();
        RefreshWarning();
    }

    private void RefreshPreview()
    {
        var lines = _starters.Preview(Starter, Message);
        if (lines.SequenceEqual(Preview)) return;
        Preview.Clear();
        foreach (var line in lines) Preview.Add(line);
    }

    private void RefreshWarning() => Warning = IsOn ? "" : string.Join('\n', _starters.Conflicts(Starter, Word.Trim()));
}
