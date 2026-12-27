using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Actions;
using Cuebot.Core.Commands;
using Cuebot.Core.Desktop.Clipboard;
using Cuebot.Core.Overlays;
using Cuebot.Server;

namespace Cuebot.App.ViewModels.Home;

public enum SetupStepState { ToDo, Done, Skipped, Blocked }

/// <summary>One step of the checklist: how it is going, in words.</summary>
public sealed partial class SetupStepViewModel(int number, string title) : ObservableObject
{
    public string Title { get; } = title;
    public int Number { get; } = number;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(IsDone), nameof(IsOpen), nameof(IsBlocked), nameof(IsSkipped), nameof(AccessibleName))]
    private SetupStepState _state = SetupStepState.ToDo;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AccessibleName))]
    private string _detail = "";

    public string StateText => State switch
    {
        SetupStepState.Done => "Done",
        SetupStepState.Skipped => "Skipped",
        SetupStepState.Blocked => "Not working",
        _ => "To do",
    };

    public bool IsDone => State == SetupStepState.Done;
    public bool IsSkipped => State == SetupStepState.Skipped;
    public bool IsBlocked => State == SetupStepState.Blocked;

    /// <summary>Not done and not skipped: its buttons show.</summary>
    public bool IsOpen => State is SetupStepState.ToDo or SetupStepState.Blocked;

    /// <summary>What a screen reader says: "Step 1, Sign in to a platform, done. Signed in to Twitch as Ann".</summary>
    public string AccessibleName => $"Step {Number}, {Title}, {StateText.ToLowerInvariant()}. {Detail}";

    public void Set(SetupStepState state, string detail)
    {
        State = state;
        Detail = detail;
    }
}

/// <summary>
/// The first-run checklist on the Dashboard: sign in, OBS, a first command, an overlay. Per profile, shown only where
/// nothing is set up yet (or when asked for), and steps are read from what is really there: a step done elsewhere is done
/// here, and doing one again makes nothing twice.
/// </summary>
public sealed partial class SetupChecklistViewModel : ObservableObject
{
    private readonly DashboardMemory _memory;
    private readonly IReadOnlyList<ConnectionStatusViewModel> _connections;
    private readonly CommandStore _commands;
    private readonly OverlayStore _overlays;
    private readonly ServerManager? _servers;
    private readonly IClipboardService? _clipboard;
    private readonly Func<string, string> _accountOf;

    public SetupChecklistViewModel(DashboardMemory memory, IReadOnlyList<ConnectionStatusViewModel> connections, CommandStarters starters,
        CommandStore commands, ProfileService profile, OverlayStore overlays, ServerManager? servers = null, IClipboardService? clipboard = null,
        Func<string, string>? accountOf = null)
    {
        _memory = memory;
        _connections = connections;
        _commands = commands;
        _overlays = overlays;
        _servers = servers;
        _clipboard = clipboard;
        _accountOf = accountOf ?? (_ => "");
        First = new StarterViewModel(CommandStarters.Hello, starters);
        First.Changed += Refresh;
        _platform = StreamChecks.ChatPlatforms.FirstOrDefault(p => p == S.Platform) ?? StreamChecks.ChatPlatforms[0];
        if (S.Shown is null)
        {
            S.Shown = !AlreadyWorks(profile.Snapshot);
            _memory.Save();
        }
        Refresh();
    }

    private SetupSettings S => _memory.Settings.Setup;

    /// <summary>Opens a card, a page, or goes somewhere; set by the window.</summary>
    public Action<string> OpenCard { get; set; } = _ => { };
    public Action<string> OpenPage { get; set; } = _ => { };

    /// <summary>Makes an overlay with a chat box when there is none; set by the window.</summary>
    public Action MakeOverlay { get; set; } = () => { };

    public Func<Task>? StartOverlayServer { get; set; }

    public IReadOnlyList<string> Platforms => StreamChecks.ChatPlatforms;

    public SetupStepViewModel PlatformStep { get; } = new(1, "Sign in to a platform");
    public SetupStepViewModel ObsStep { get; } = new(3, "Connect OBS (optional)");
    public SetupStepViewModel CommandStep { get; } = new(2, "Make your first command");
    public SetupStepViewModel OverlayStep { get; } = new(4, "Add an overlay to OBS");

    public IReadOnlyList<SetupStepViewModel> Steps => [PlatformStep, CommandStep, ObsStep, OverlayStep];

    /// <summary>The first command, made from a starter.</summary>
    public StarterViewModel First { get; }

    public bool IsShown
    {
        get => S.Shown == true;
        set
        {
            if (S.Shown == value) return;
            S.Shown = value;
            _memory.Save();
            OnPropertyChanged();
        }
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SignInLabel))]
    private string _platform;

    partial void OnPlatformChanged(string value)
    {
        if (S.Platform == value) return;
        S.Platform = value ?? "";
        _memory.Save();
    }

    public string SignInLabel => $"Sign in to {Platform}";

    /// <summary>How many steps are done or skipped.</summary>
    public int DoneCount => Steps.Count(s => !s.IsOpen);

    public string Progress => $"{DoneCount} of {Steps.Count} done";
    public bool IsFinished => DoneCount == Steps.Count;

    [ObservableProperty] private string _overlayLabel = "";
    [ObservableProperty] private string _overlayStatus = "";

    /// <summary>
    /// Something was set up before the checklist existed: any connection, a command, an overlay, a timer, or an action that
    /// is not an example as Cuebot made it (a changed or switched-on example counts). Decided once for a profile.
    /// </summary>
    private bool AlreadyWorks(ProfileSnapshot profile) =>
        _connections.Any(c => c.IsSetUp)
        || _commands.Snapshot.Count > 0
        || _overlays.All().Count > 0
        || profile.Timers.Count > 0
        || profile.Actions.Any(a => !SampleProfile.IsUntouched(a));

    [RelayCommand]
    private void Hide() => IsShown = false;

    [RelayCommand]
    private void SignIn() => OpenCard(StreamChecks.CardOf(Platform));

    [RelayCommand]
    private void SetUpObs() => OpenCard("obs.connection");

    [RelayCommand]
    private void SkipObs(object? skip) => Skip(() => S.SkipObs = skip is not "undo");

    [RelayCommand]
    private void SkipOverlay(object? skip) => Skip(() => S.SkipOverlay = skip is not "undo");

    private void Skip(Action change)
    {
        change();
        _memory.Save();
        Refresh();
    }

    [RelayCommand]
    private void ImportActions() => OpenPage("Import / Export");

    [RelayCommand]
    private void OpenOverlays() => OpenPage(OverlaysViewModel.PageTitle);

    /// <summary>The overlay step's one button: start the server, make the overlay, or copy its link.</summary>
    [RelayCommand]
    private async Task DoOverlay()
    {
        OverlayStatus = "";
        if (OverlayStep.IsBlocked && StartOverlayServer is { } start)
        {
            await start();
            if (_servers?.Statuses.FirstOrDefault(s => s.Kind == ServerKind.Overlays) is { Running: false } status)
                OverlayStatus = "It could not start: " + status.Message;
        }
        else if (_overlays.All().Count == 0)
        {
            MakeOverlay();
        }
        else
        {
            await CopyLinkAsync(_overlays.All()[0]);
        }
        Refresh();
    }

    /// <summary>Copies an overlay's link for OBS. The link holds its token, so it is copied, never shown.</summary>
    public async Task CopyLinkAsync(Overlay overlay)
    {
        if (_servers is null || _clipboard is not { IsAvailable: true })
        {
            OverlayStatus = "The clipboard is not available. Copy the link on the Overlays page.";
            return;
        }
        try
        {
            await _clipboard.SetTextAsync(_servers.OverlayUrl(overlay));
            OverlayStatus = $"Copied. In OBS: Sources > + > Browser, paste it as the URL, {overlay.Width} × {overlay.Height}.";
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            OverlayStatus = "The link could not be copied. Copy it on the Overlays page.";
        }
    }

    /// <summary>Reads every step again from what is there (UI thread).</summary>
    public void Refresh()
    {
        var signedIn = _connections.Where(c => Platforms.Contains(c.Name) && c.IsSetUp).ToList();
        PlatformStep.Set(signedIn.Count > 0 ? SetupStepState.Done : SetupStepState.ToDo, signedIn.Count > 0
            ? string.Join(" · ", signedIn.Select(SignedIn))
            : "Pick where you stream. Chat, follows and commands come from there.");

        var obs = _connections.FirstOrDefault(c => c.Name == "OBS");
        if (obs?.IsConnected == true && !S.ObsSeen)
        {
            S.ObsSeen = true;
            _memory.Save();
        }
        if (obs?.IsConnected == true) ObsStep.Set(SetupStepState.Done, "Connected.");
        else if (S.ObsSeen) ObsStep.Set(SetupStepState.Done, "It was connected. It is not right now.");
        else if (S.SkipObs) ObsStep.Set(SetupStepState.Skipped, "You can connect it any time. Chat commands work without it.");
        else if (obs is { IsError: true }) ObsStep.Set(SetupStepState.Blocked, obs.Message);
        else ObsStep.Set(SetupStepState.ToDo, "Lets Cuebot switch scenes and show or hide things. Chat and overlays work without it.");

        First.Refresh();
        var others = _commands.Snapshot.Count(c => c.Enabled && c.Id != CommandStarters.Hello.CommandId);
        if (First.IsOn) CommandStep.Set(SetupStepState.Done, $"{First.Word} is on.");
        else if (First.IsMade) CommandStep.Set(SetupStepState.ToDo, $"{First.Word} is made, and off. Look at its reply, then turn it on.");
        else if (others > 0) CommandStep.Set(SetupStepState.Done, others == 1 ? "You have 1 command." : $"You have {others} commands.");
        else CommandStep.Set(SetupStepState.ToDo, "A word viewers type, and what Cuebot answers. It answers nobody until you turn it on.");

        RefreshOverlay();
        OnPropertyChanged(nameof(DoneCount));
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(IsFinished));
    }

    private string SignedIn(ConnectionStatusViewModel c)
    {
        var account = _accountOf(c.Name);
        return (account.Length > 0 ? $"Signed in to {c.Name} as {account}" : $"Signed in to {c.Name}") + (c.IsConnected ? "" : c.IsConnecting ? " (connecting)" : " (not connected)");
    }

    private void RefreshOverlay()
    {
        var all = _overlays.All();
        var seen = all.Any(o => _servers?.OverlayPresence.Of(o.Id).LastHeard is not null);
        if (seen && !S.OverlaySeen)
        {
            S.OverlaySeen = true;
            _memory.Save();
        }
        var server = _servers?.Statuses.FirstOrDefault(s => s.Kind == ServerKind.Overlays);
        OverlayLabel = all.Count == 0 ? "Make an overlay" : "Copy its link";
        if (S.OverlaySeen && all.Count > 0) OverlayStep.Set(SetupStepState.Done, "Its page has connected.");
        else if (S.SkipOverlay) OverlayStep.Set(SetupStepState.Skipped, "You can add one any time on the Overlays page.");
        else if (all.Count > 0 && server is { Running: false })
        {
            OverlayStep.Set(SetupStepState.Blocked, "The overlay server is not running, so OBS cannot show it.");
            OverlayLabel = "Start overlay server";
        }
        else if (all.Count == 0) OverlayStep.Set(SetupStepState.ToDo, "Shows chat and alerts on your stream, as a browser source.");
        else OverlayStep.Set(SetupStepState.ToDo, $"\"{all[0].Name}\" is ready. Copy its link into an OBS browser source; this is done once its page connects.");
    }
}
