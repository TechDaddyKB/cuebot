using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Speech;

namespace Cuebot.App.ViewModels.Speech;

/// <summary>A kind of VoxCPM2 installation, with what it runs on and how big the download is.</summary>
public sealed record VoxCpm2Choice(string Runtime, string Display)
{
    public override string ToString() => Display;
}

/// <summary>One of the user's VoxCPM2 voices.</summary>
public sealed partial class VoxCpm2VoiceRow(VoxCpm2Voice voice, VoxCpm2PanelViewModel panel) : ObservableObject
{
    public VoxCpm2Voice Voice => voice;

    public string Name => voice.Name;

    public string Detail => (voice.Recordings.Count == 1 ? "1 recording" : $"{voice.Recordings.Count} recordings ({string.Join(", ", voice.Recordings)})")
        + (voice.Adapter is null ? "" : " · trained adapter");

    public IReadOnlyList<string> Styles => VoxCpm2Styles.All;

    public string DefaultStyle
    {
        get => voice.DefaultStyle;
        set
        {
            if (value is { Length: > 0 } && value != voice.DefaultStyle) panel.SetStyle(voice, value);
        }
    }

    public bool HasAdapter => voice.Adapter is not null;

    [RelayCommand]
    private void Hear() => panel.Hear(voice);

    public Task AttachAdapterAsync(IReadOnlyList<string> files) => panel.AttachAdapterAsync(voice, files);

    [RelayCommand]
    private void RemoveAdapter() => panel.RemoveAdapter(voice);

    [RelayCommand]
    private void Delete() => panel.Delete(voice);
}

/// <summary>VoxCPM2's own part of its card: installing it, making voices, where it runs and what it does with memory.</summary>
public sealed partial class VoxCpm2PanelViewModel : ObservableObject
{
    private readonly VoxCpm2Engine _engine;
    private readonly SpeechPageContext _ctx;
    private readonly Action<string> _hear;
    private CancellationTokenSource? _working;

    public VoxCpm2PanelViewModel(VoxCpm2Engine engine, SpeechPageContext ctx, Action changed, Action<string> hear)
    {
        _engine = engine;
        _ctx = ctx;
        _hear = hear;
        var pins = VoxCpm2Pins.Current;
        Choices = [.. VoxCpm2Runtime.Offered().Select(r => new VoxCpm2Choice(r, r switch
        {
            _ when r.EndsWith("-cuda", StringComparison.Ordinal) => "NVIDIA graphics card (fast)",
            _ when r.StartsWith("osx", StringComparison.Ordinal) => "This Mac",
            _ => "Processor (slow, works on any computer)",
        } + $", {VoxCpm2Runtime.Gigabytes(pins.DownloadSize(r))}"))];
        _choice = Choices.FirstOrDefault(c => c.Runtime == engine.Runtime.InstalledRuntime) ?? Choices.FirstOrDefault();
        void Refresh() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            RefreshAll();
            changed();
        });
        engine.Runtime.Changed += Refresh;
        engine.Voices.Changed += Refresh;
        ctx.ChoicesChanged += () => OnPropertyChanged(nameof(Fallback), nameof(FallbackChoices));
        RefreshAll();
    }

    private VoxCpm2Settings Settings => _ctx.Settings.Engines.VoxCpm2;

    public IReadOnlyList<VoxCpm2Choice> Choices { get; }

    [ObservableProperty] private VoxCpm2Choice? _choice;

    public bool CanInstallHere => Choices.Count > 0;
    public bool IsInstalled => _engine.Runtime.IsInstalled;
    public bool ShowsInstall => CanInstallHere && !IsInstalled;
    public bool HasUpdate => _engine.Runtime.HasUpdate;
    public string ReinstallText => HasUpdate ? "Update VoxCPM2" : "Install again";

    public IReadOnlyList<VoxCpm2VoiceRow> Voices { get; private set; } = [];
    public bool HasVoices => Voices.Count > 0;

    [ObservableProperty] private string _newName = "";
    [ObservableProperty] private string _description = "";

    /// <summary>The user says the recording is of themselves, or of someone who agreed. Without it nothing is copied.</summary>
    [ObservableProperty] private bool _mayUseRecording;

    [ObservableProperty] private string _progress = "";
    [ObservableProperty] private string _error = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand), nameof(RemoveCommand), nameof(DescribeCommand), nameof(LoadCommand), nameof(UnloadCommand))]
    [NotifyPropertyChangedFor(nameof(Idle))]
    private bool _busy;

    /// <summary>True while something runs that Cancel can stop.</summary>
    [ObservableProperty] private bool _canCancel;

    public bool Idle => !Busy;

    public IReadOnlyList<Choice> Devices => [new("auto", "Pick the best one"), .. _engine.Runtime.Devices.Select(d => new Choice(d.Id, d.Name))];

    public Choice? Device
    {
        get => SpeechPageContext.Find(Devices, Settings.Device) ?? new Choice(Settings.Device, $"{Settings.Device} (not found)");
        set
        {
            if (value is null || value.Value == Settings.Device) return;
            Settings.Device = value.Value;
            _ctx.Save();
            _ = _engine.Runtime.UnloadAsync(); // the next line loads it on the other device
            OnPropertyChanged();
        }
    }

    public IReadOnlyList<Choice> FallbackChoices => _ctx.AliasChoices("Nobody (the line is not spoken)");

    public Choice? Fallback
    {
        get => SpeechPageContext.Find(FallbackChoices, Settings.FallbackAlias);
        set
        {
            if (value is null || value.Value == Settings.FallbackAlias) return;
            Settings.FallbackAlias = value.Value;
            _ctx.Save();
            OnPropertyChanged();
        }
    }

    public bool KeepLoaded
    {
        get => Settings.KeepLoaded;
        set
        {
            if (value == Settings.KeepLoaded) return;
            Settings.KeepLoaded = value;
            _ctx.Save();
            OnPropertyChanged();
        }
    }

    public bool IsLoaded => _engine.Runtime.LoadedDevice is not null;

    public string LoadedText => _engine.Runtime.LoadedDevice is { } device
        ? $"Ready to speak. It is using memory on: {_engine.Runtime.Devices.FirstOrDefault(d => d.Id == device)?.Name ?? device}."
        : "Not loaded, so it uses no memory. The first line then takes longer.";

    [RelayCommand(CanExecute = nameof(Idle))]
    private Task Install() => Choice is not { } choice ? Task.CompletedTask
        : RunAsync("", (progress, ct) => Task.Run(() => _engine.Runtime.InstallAsync(choice.Runtime, progress, ct), ct));

    [RelayCommand(CanExecute = nameof(Idle))]
    private Task Remove() => RunAsync("Removing VoxCPM2", (_, _) => _engine.Runtime.RemoveAsync(), cancel: false);

    [RelayCommand]
    private void Cancel() => _working?.Cancel();

    [RelayCommand(CanExecute = nameof(Idle))]
    private Task Load() => RunAsync("Loading VoxCPM2", (_, ct) => _engine.Runtime.LoadAsync(ct));

    [RelayCommand(CanExecute = nameof(Idle))]
    private Task Unload() => RunAsync("Freeing the memory", (_, _) => _engine.Runtime.UnloadAsync(), cancel: false);

    [RelayCommand(CanExecute = nameof(Idle))]
    private Task Describe() => RunAsync("Making the voice", async (_, ct) =>
    {
        await _engine.AddFromDescriptionAsync(NewName, Description, ct);
        NewName = Description = "";
    });

    /// <summary>Makes a voice from the files the view's file picker returned.</summary>
    public Task ImportAsync(IReadOnlyList<string> files) => files.Count == 0 ? Task.CompletedTask : RunAsync("Copying the recording", async (_, ct) =>
    {
        if (!MayUseRecording) throw new InvalidOperationException("Tick the box first: only use your own voice, or one you have permission for.");
        await _engine.AddFromRecordingsAsync(NewName, files, ct);
        NewName = "";
        MayUseRecording = false;
    });

    public Task AttachAdapterAsync(VoxCpm2Voice voice, IReadOnlyList<string> files) => files.Count == 0 ? Task.CompletedTask
        : RunAsync("Checking the adapter", (_, ct) => _engine.AttachAdapterAsync(voice, files, ct));

    internal void SetStyle(VoxCpm2Voice voice, string style) => Try(() => _engine.Voices.SetDefaultStyle(voice, style));

    internal void RemoveAdapter(VoxCpm2Voice voice) => Try(() => _engine.Voices.RemoveAdapter(voice));

    internal void Delete(VoxCpm2Voice voice) => Try(() => _engine.Voices.Delete(voice));

    internal void Hear(VoxCpm2Voice voice) => _hear(voice.Id);

    private void Try(Action change)
    {
        Error = "";
        try
        {
            change();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = ex.Message;
        }
    }

    private async Task RunAsync(string what, Func<IProgress<string>, CancellationToken, Task> work, bool cancel = true)
    {
        if (Busy) return;
        Error = "";
        Progress = what;
        Busy = true;
        CanCancel = cancel;
        using var working = new CancellationTokenSource();
        _working = working;
        try
        {
            await work(new Progress<string>(m =>
            {
                if (Busy) Progress = m;
            }), working.Token);
        }
        catch (OperationCanceledException) when (working.IsCancellationRequested)
        {
            // Cancelled. Finished downloads are kept for the next time.
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        finally
        {
            _working = null;
            Busy = CanCancel = false;
            Progress = "";
        }
    }

    private void RefreshAll()
    {
        Voices = [.. _engine.Voices.All().Select(v => new VoxCpm2VoiceRow(v, this))];
        OnPropertyChanged(nameof(Voices), nameof(HasVoices), nameof(IsInstalled), nameof(ShowsInstall), nameof(HasUpdate), nameof(ReinstallText),
            nameof(Devices), nameof(Device), nameof(IsLoaded), nameof(LoadedText));
    }

    private void OnPropertyChanged(params string[] names)
    {
        foreach (var name in names) OnPropertyChanged(new System.ComponentModel.PropertyChangedEventArgs(name));
    }
}
