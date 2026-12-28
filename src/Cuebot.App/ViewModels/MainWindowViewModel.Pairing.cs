using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.App.Shell;
using Cuebot.Core.Desktop.Notifications;
using Cuebot.Core.Logging;
using Cuebot.Server;
using Cuebot.Server.Api;

namespace Cuebot.App.ViewModels;

/// <summary>
/// A program on this computer that asks to connect (<see cref="ApiPairing"/>). It is not one of Cuebot's own requests:
/// mods and the phone app can answer those, and this one only the person at this window may.
/// </summary>
public sealed partial class MainWindowViewModel
{
    private ApiPairing? _pairing;
    private Guid _announced;

    public PairingRequest? PairingRequest => _pairing?.Pending;
    public bool HasPairingRequest => PairingRequest is not null;

    public string PairingText => PairingRequest is { } r
        ? $"Connect the {r.Name}? It can then run your actions, turn them on or off, and read and change your global variables. Click Allow only if you just clicked Connect there and it shows the number {r.Number}."
        : "";

    /// <summary>False for a moment after the question appears: a click meant for what was there before must not say yes.</summary>
    [ObservableProperty, NotifyCanExecuteChangedFor(nameof(AllowPairingCommand))]
    private bool _canAllowPairing;

    internal static readonly TimeSpan AllowDelay = TimeSpan.FromSeconds(1);

    // The request on the button, so a new one that comes just before the click is not answered by it.
    [RelayCommand(CanExecute = nameof(CanAllowPairing))]
    private void AllowPairing(PairingRequest? request) => AnswerPairing(request, true);

    [RelayCommand]
    private void RefusePairing(PairingRequest? request) => AnswerPairing(request, false);

    private void AnswerPairing(PairingRequest? request, bool allow)
    {
        if (request is not null) _pairing?.Answer(request.Id, allow);
    }

    private void WatchPairing(AppHost host)
    {
        _pairing = host.Get<ServerManager>().Pairing;
        var log = host.Get<AppLog>();
        _pairing.Changed += () => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (PairingRequest?.Id != _announced) CanAllowPairing = false;
            OnPropertyChanged(nameof(PairingRequest));
            OnPropertyChanged(nameof(HasPairingRequest));
            OnPropertyChanged(nameof(PairingText));
            if (PairingRequest is not { } r || r.Id == _announced) return;
            _announced = r.Id;
            Avalonia.Threading.DispatcherTimer.RunOnce(() => CanAllowPairing = PairingRequest?.Id == r.Id, AllowDelay);
            _ = NotifyAsync(host, new DesktopNotification("Cuebot needs a yes", $"The {r.Name} wants to connect. Open Cuebot to answer.")
                { Id = "cuebot-pairing", DurationSeconds = 15 }, log);
        });
    }
}
