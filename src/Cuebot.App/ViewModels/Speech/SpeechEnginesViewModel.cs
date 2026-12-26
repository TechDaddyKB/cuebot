using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Status;
using Cuebot.Speech;

namespace Cuebot.App.ViewModels.Speech;

/// <summary>
/// One credential or option of an engine. Secret values are masked unless revealed, never appear in
/// <see cref="ToString"/>, and are only ever read through <see cref="Value"/> by the text box.
/// </summary>
public sealed partial class CredentialFieldViewModel : ObservableObject
{
    private readonly Func<string> _get;
    private readonly Action<string> _set;
    private readonly Action _changed;

    public CredentialFieldViewModel(string label, Func<string> get, Action<string> set, Action changed,
        bool secret = false, string placeholder = "", IReadOnlyList<string>? choices = null)
    {
        Label = label;
        _get = get;
        _set = set;
        _changed = changed;
        IsSecret = secret;
        Placeholder = placeholder;
        Choices = choices ?? [];
    }

    public string Label { get; }
    public string Placeholder { get; }
    public bool IsSecret { get; }
    public IReadOnlyList<string> Choices { get; }
    public bool IsChoice => Choices.Count > 0;
    public bool IsText => !IsChoice;

    /// <summary>Bullet while masked; '\0' shows the text.</summary>
    public char PasswordChar => IsSecret ? '•' : '\0';

    [ObservableProperty] private bool _revealed;

    public bool HasValue => _get().Length > 0;

    public string Value
    {
        get => _get();
        set
        {
            var trimmed = (value ?? "").Trim();
            if (trimmed == _get()) return;
            _set(trimmed);
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasValue));
            OnPropertyChanged(nameof(SelectedChoice));
            _changed();
        }
    }

    public string? SelectedChoice
    {
        get => Choices.FirstOrDefault(c => string.Equals(c, _get(), StringComparison.OrdinalIgnoreCase));
        set
        {
            if (value is not null) Value = value;
        }
    }

    /// <summary>The label only: the value (possibly a secret) must not leak into logs, tooltips or automation names.</summary>
    public override string ToString() => IsSecret ? $"{Label} (secret)" : Label;
}

/// <summary>A row of the engine's voice list.</summary>
public sealed record EngineVoiceRow(string Name, string Id, string Detail, string Styles)
{
    /// <summary>The styles as a list, after an empty entry for "the voice's own".</summary>
    public IReadOnlyList<Choice> StyleChoices { get; init; } = [];

    public override string ToString() => Name;
}

/// <summary>An engine's status, credentials, voices and voice test.</summary>
public sealed partial class EngineCardViewModel : ObservableObject
{
    private readonly SpeechPageContext _ctx;
    private readonly ITtsEngine _engine;
    private CancellationTokenSource? _playing;

    public EngineCardViewModel(ITtsEngine engine, SpeechPageContext ctx)
    {
        _engine = engine;
        _ctx = ctx;
        Fields = BuildFields(engine.Id);
        Hint = HintFor(engine.Id);
        if (engine is VoiceLibraryEngine library) Library = new VoiceLibraryPanelViewModel(library, OnLibraryChanged, HearVoice);
        if (engine is VoxCpm2Engine voxCpm2) VoxCpm2 = new VoxCpm2PanelViewModel(voxCpm2, ctx, OnLibraryChanged, HearVoice);
        if (HasOwnVoices) _ = LoadLibraryVoicesAsync();
    }

    /// <summary>Getting voices for this engine and the ones on this computer (null for engines whose voices are not files).</summary>
    public VoiceLibraryPanelViewModel? Library { get; }

    public bool HasLibrary => Library is not null;

    /// <summary>Installing VoxCPM2 and making its voices (null for every other engine).</summary>
    public VoxCpm2PanelViewModel? VoxCpm2 { get; }

    public bool HasVoxCpm2 => VoxCpm2 is not null;

    /// <summary>The voices are files on this computer, shown on the card as "Your voices".</summary>
    private bool HasOwnVoices => HasLibrary || HasVoxCpm2;

    private void OnLibraryChanged()
    {
        _ctx.Voices.Invalidate(_engine.Id);
        RefreshStatus();
        _ = LoadLibraryVoicesAsync();
        _ctx.NotifyChoicesChanged();
    }

    /// <summary>Library voices are folders on this computer, so they are listed without pressing "Check".</summary>
    private async Task LoadLibraryVoicesAsync()
    {
        try
        {
            ShowVoices(await _ctx.Voices.GetAsync(_engine.Id));
        }
        catch (Exception ex)
        {
            TestError = ex.Message;
        }
    }

    private void ShowVoices(IReadOnlyList<VoiceOption> voices)
    {
        var selected = SelectedVoice?.Id;
        Voices = voices.Select(v => new EngineVoiceRow(v.Name, v.Id, v.Detail, string.Join(", ", v.Styles))
        {
            StyleChoices = v.Styles.Count == 0 ? [] : [new Choice("", "Its own style"), .. v.Styles.Select(s => new Choice(s, s))],
        }).ToArray();
        OnPropertyChanged(nameof(Voices));
        OnPropertyChanged(nameof(HasVoices));
        OnPropertyChanged(nameof(ShowsVoiceList));
        SelectedVoice = Voices.FirstOrDefault(v => v.Id == selected) ?? Voices.FirstOrDefault();
    }

    public string Id => _engine.Id;
    public string Name => _engine.DisplayName;
    public string CardId => "speech.engine." + _engine.Id;

    /// <summary>The voices most streamers start with: free, on this computer, nothing to sign up for.</summary>
    public bool IsCommon => _engine.Id is "windows" or "espeak" or "piper";

    /// <summary>Its id in integrations-status.json (null: no status recorded).</summary>
    public string? StatusId => IntegrationStatuses.ForEngine(_engine.Id)?.Id;

    public bool IsAvailable => _engine.IsAvailable;
    public bool IsCloud => Fields.Count > 0;
    public string Status => _engine.IsAvailable ? "Available" : _engine.UnavailableReason ?? "Unavailable";
    public string Hint { get; }
    public bool HasHint => Hint.Length > 0;
    public IReadOnlyList<CredentialFieldViewModel> Fields { get; }
    public bool HasFields => Fields.Count > 0;

    public IReadOnlyList<EngineVoiceRow> Voices { get; private set; } = [];
    public bool HasVoices => Voices.Count > 0;

    /// <summary>Library engines show their voices as "Your voices" instead of a plain list.</summary>
    public bool ShowsVoiceList => HasVoices && !HasOwnVoices;

    /// <summary>The voice "Play test" speaks with.</summary>
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(PlayTestCommand))] private EngineVoiceRow? _selectedVoice;

    partial void OnSelectedVoiceChanged(EngineVoiceRow? value)
    {
        OnPropertyChanged(nameof(StyleChoices));
        OnPropertyChanged(nameof(HasStyles));
        OnPropertyChanged(nameof(SelectedStyle)); // after its list, which the picker looks it up in
    }

    public IReadOnlyList<Choice> StyleChoices => SelectedVoice?.StyleChoices ?? [];

    public bool HasStyles => StyleChoices.Count > 0;

    /// <summary>How "Play test" says it, for voices with styles; "its own style" until another is picked.</summary>
    public Choice? SelectedStyle
    {
        get => StyleChoices.FirstOrDefault(s => s.Value == _style) ?? StyleChoices.FirstOrDefault();
        set
        {
            if (value is null || value.Value == _style) return; // null: the picker while its list changes
            _style = value.Value;
            OnPropertyChanged();
        }
    }

    private string _style = "";

    /// <summary>What "Play test" says.</summary>
    [ObservableProperty] private string _sampleText = "This is a test of the currently selected voice.";

    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(PlayTestCommand))] private bool _isPlaying;

    [ObservableProperty] private string _testResult = "";
    [ObservableProperty] private string _testError = "";
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(TestCommand))] private bool _isTesting;

    public override string ToString() => Name;

    private bool CanTest() => !IsTesting;

    /// <summary>Lists the engine's voices, proving the credentials work.</summary>
    [RelayCommand(CanExecute = nameof(CanTest))]
    private async Task Test()
    {
        TestError = "";
        TestResult = "";
        ShowVoices([]);
        RefreshStatus();
        if (!_engine.IsAvailable)
        {
            TestError = Status;
            return;
        }
        IsTesting = true;
        try
        {
            _ctx.Voices.Invalidate(_engine.Id);
            var voices = await _ctx.Voices.GetAsync(_engine.Id);
            ShowVoices(voices);
            TestResult = voices.Count == 1 ? "1 voice" : $"{voices.Count} voices";
        }
        catch (Exception ex)
        {
            TestError = Redact(ex.Message);
        }
        finally
        {
            IsTesting = false;
        }
    }

    private bool CanPlayTest() => SelectedVoice is not null && !IsPlaying;

    /// <summary>Speaks <see cref="SampleText"/> with the selected voice, the way Cuebot speaks everything else.</summary>
    [RelayCommand(CanExecute = nameof(CanPlayTest))]
    private async Task PlayTest()
    {
        if (SelectedVoice is not { } voice) return;
        TestError = "";
        if (!_ctx.Speech.Enabled)
        {
            TestError = "Speech is off. Turn it on in Overview to test voices.";
            return;
        }
        if (_ctx.Speech.Paused)
        {
            TestError = "The speech queue is paused. Press Resume in Overview to test voices.";
            return;
        }
        if (string.IsNullOrWhiteSpace(SampleText))
        {
            TestError = "Type something for the voice to say.";
            return;
        }
        using var playing = new CancellationTokenSource();
        _playing = playing;
        IsPlaying = true;
        try
        {
            await _ctx.Speech.TestVoiceAsync(new VoiceAlias { Name = voice.Name, EngineId = _engine.Id, VoiceId = voice.Id, Style = SelectedStyle?.Value ?? "" }, SampleText, playing.Token);
        }
        catch (OperationCanceledException)
        {
            // Stopped.
        }
        catch (Exception ex)
        {
            TestError = Redact(ex.Message);
        }
        finally
        {
            _playing = null;
            IsPlaying = false;
        }
    }

    [RelayCommand]
    private void StopTest() => _playing?.Cancel();

    /// <summary>"Test" next to a voice under "Your voices": selects it (its first speaker) and plays the test.</summary>
    private void HearVoice(string voiceId)
    {
        SelectedVoice = Voices.FirstOrDefault(v => v.Id == voiceId || v.Id.StartsWith(voiceId + "#", StringComparison.Ordinal));
        if (PlayTestCommand.CanExecute(null)) PlayTestCommand.Execute(null);
    }

    public void RefreshStatus()
    {
        OnPropertyChanged(nameof(IsAvailable));
        OnPropertyChanged(nameof(Status));
    }

    /// <summary>Removes any configured secret from an error message before it is shown.</summary>
    internal string Redact(string message)
    {
        foreach (var field in Fields.Where(f => f.IsSecret && f.Value.Length >= 4))
            message = message.Replace(field.Value, "•••", StringComparison.Ordinal);
        return message;
    }

    private void OnCredentialChanged()
    {
        _ctx.Save();
        _ctx.Voices.Invalidate(_engine.Id);
        ShowVoices([]);
        TestResult = "";
        TestError = "";
        RefreshStatus();
        _ctx.NotifyChoicesChanged(); // engine names in voice pickers show availability
    }

    private IReadOnlyList<CredentialFieldViewModel> BuildFields(string id)
    {
        var s = _ctx.Settings;
        var e = s.Engines;
        CredentialFieldViewModel F(string label, Func<string> get, Action<string> set, bool secret = false, string placeholder = "",
            IReadOnlyList<string>? choices = null) => new(label, get, set, OnCredentialChanged, secret, placeholder, choices);

        return id switch
        {
            "elevenlabs" => [F("API key", () => s.ElevenLabsApiKey, v => s.ElevenLabsApiKey = v, secret: true)],
            "azure" =>
            [
                F("Speech resource key", () => e.Azure.Key, v => e.Azure.Key = v, secret: true, placeholder: "KEY 1"),
                F("Region", () => e.Azure.Region, v => e.Azure.Region = v, placeholder: "eastus"),
            ],
            "polly" =>
            [
                F("Access key ID", () => e.Polly.AccessKeyId, v => e.Polly.AccessKeyId = v, secret: true),
                F("Secret access key", () => e.Polly.SecretAccessKey, v => e.Polly.SecretAccessKey = v, secret: true),
                F("Region", () => e.Polly.Region, v => e.Polly.Region = v, choices: SpeechDefaults.PollyRegions),
                F("Default engine", () => e.Polly.Engine, v => e.Polly.Engine = v, choices: SpeechDefaults.PollyEngines),
            ],
            "google" =>
            [
                F("API key", () => e.Google.ApiKey, v => e.Google.ApiKey = v, secret: true),
                F("Service account JSON file", () => e.Google.ServiceAccountFile, v => e.Google.ServiceAccountFile = v,
                    placeholder: "Used when no API key is set"),
            ],
            "watson" =>
            [
                F("API key", () => e.Watson.ApiKey, v => e.Watson.ApiKey = v, secret: true),
                F("Service URL", () => e.Watson.Url, v => e.Watson.Url = v,
                    placeholder: "https://api.us-south.text-to-speech.watson.cloud.ibm.com/instances/..."),
                F("ibm-credentials.env file", () => e.Watson.CredentialsFile, v => e.Watson.CredentialsFile = v,
                    placeholder: "Read when the key or URL is empty"),
            ],
            "uberduck" =>
            [
                F("API key", () => e.UberDuck.ApiKey, v => e.UberDuck.ApiKey = v, secret: true),
                F("API secret", () => e.UberDuck.ApiSecret, v => e.UberDuck.ApiSecret = v, secret: true),
            ],
            "ttsmonster" =>
            [
                F("API key or overlay URL", () => e.TtsMonster.ApiKey, v => e.TtsMonster.ApiKey = v, secret: true),
            ],
            "acapela" =>
            [
                F("Account email", () => e.Acapela.Email, v => e.Acapela.Email = v),
                F("Password", () => e.Acapela.Password, v => e.Acapela.Password = v, secret: true),
            ],
            "cereproc" =>
            [
                F("CereVoice Cloud email", () => e.CereProc.Email, v => e.CereProc.Email = v),
                F("Password", () => e.CereProc.Password, v => e.CereProc.Password = v, secret: true),
            ],
            "openai" =>
            [
                F("API key", () => e.OpenAi.ApiKey, v => e.OpenAi.ApiKey = v, secret: true, placeholder: "sk-..."),
                F("Model", () => OpenAiSpeechSettings.CurrentModel(e.OpenAi.Model), v => e.OpenAi.Model = v,
                    choices: [OpenAiSpeechSettings.DefaultModel]),
                F("How the voices should sound (optional)", () => e.OpenAi.Instructions, v => e.OpenAi.Instructions = v,
                    placeholder: "e.g. Cheerful and a bit fast"),
            ],
            _ => [],
        };
    }

    private static string HintFor(string id) => id switch
    {
        "windows" => "Built-in Windows voices (SAPI and OneCore). Windows only.",
        "espeak" => "Offline voices on Windows, macOS and Linux. Install espeak-ng first (Linux: your package manager; macOS: brew install espeak-ng; Windows: the eSpeak NG installer).",
        "elevenlabs" => "Create a key in your ElevenLabs profile. Free accounts include a monthly character quota.",
        "azure" => "Azure portal → Speech service → Keys and Endpoint.",
        "polly" => "Use an IAM user with the AmazonPollyReadOnlyAccess policy.",
        "google" => "Restrict the API key to the Cloud Text-to-Speech API.",
        "watson" => "IBM Cloud → Text to Speech → Manage → Credentials.",
        "uberduck" => "Account → API keys.",
        "ttsmonster" => "TTS Monster console → API key (or paste the overlay URL that contains it).",
        "acapela" => "Acapela Cloud account login.",
        "cereproc" => "CereVoice Cloud account login.",
        "openai" => "platform.openai.com → API keys. Paid per use; a chat message costs a fraction of a cent.",
        "piper" => "Free voices that run on this computer, no account needed. Quick on any computer, and the biggest choice: more than 180 voices in about 60 languages.",
        "kokoro" => "Free voices that run on this computer, no account needed. Kokoro sounds more natural than Piper but needs a faster computer. One download has many voices.",
        "kitten" => "Free English voices that run on this computer, no account needed. Kitten is tiny and quick, good for an older computer.",
        "voxcpm2" => "Copies a voice from a short recording, or makes a new one from your description. It runs on this computer: no account, and your texts and recordings stay here. It is big, and only quick with an NVIDIA graphics card.",
        "matcha" => "A free English voice that runs on this computer, no account needed. Matcha speaks calmly and clearly.",
        _ => "",
    };
}

/// <summary>Engines tab: one card per engine.</summary>
public sealed class SpeechEnginesViewModel
{
    public SpeechEnginesViewModel(SpeechPageContext ctx)
    {
        Cards = ctx.Speech.Engines.Select(e => new EngineCardViewModel(e, ctx)).ToArray();
    }

    public IReadOnlyList<EngineCardViewModel> Cards { get; }

    public IReadOnlyList<EngineCardViewModel> LocalEngines => [.. Cards.Where(c => !c.IsCloud)];

    public IReadOnlyList<EngineCardViewModel> CloudEngines => [.. Cards.Where(c => c.IsCloud)];

    public void RefreshStatus()
    {
        foreach (var card in Cards) card.RefreshStatus();
    }
}

/// <summary>A voice in the voice library, with what it is, what speaks it (or why nothing can), a test and a delete button.</summary>
public sealed partial class LibraryVoiceRow(string id, string detail, string note, Action<string> delete, Action<string> hear) : ObservableObject
{
    public string Id => id;

    /// <summary>"Kokoro voice · voice engine".</summary>
    public string Detail => detail;

    /// <summary>Why the voice cannot speak; empty when it can.</summary>
    public string Note => note;

    public bool CanSpeak => note.Length == 0;

    [RelayCommand]
    private void Delete() => delete(id);

    [RelayCommand]
    private void Hear() => hear(id);
}

/// <summary>A voice this card can download: from Piper's catalog, or one of a family's packages.</summary>
public sealed record DownloadableVoice(string Id, string Display, Func<IProgress<double>, Task> Download)
{
    public override string ToString() => Display;
}

/// <summary>
/// Getting voices, on the card of one <see cref="VoiceFamily"/> (Piper, Kokoro, Kitten, Matcha): downloading, importing
/// voice files and packages, and the family's voices on this computer. The program that speaks them is shared by the
/// four cards and comes with the first download. Changes made to the voices folder outside Cuebot show up by themselves.
/// </summary>
public sealed partial class VoiceLibraryPanelViewModel : ObservableObject
{
    private readonly VoiceLibraryEngine _engine;
    private readonly Action _changed;
    private readonly Action<string> _hear;
    private IReadOnlyList<DownloadableVoice> _catalog;

    public VoiceLibraryPanelViewModel(VoiceLibraryEngine engine, Action changed, Action<string> hear)
    {
        _engine = engine;
        _changed = changed;
        _hear = hear;
        _catalog = [.. engine.Family.Packages.Select(p => new DownloadableVoice(p.Id, $"{p.Display}, {Math.Round(p.Size / 1_000_000d)} MB",
            progress => Library.DownloadPackageAsync(p, progress)))];
        void Refresh() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            RefreshInstalled();
            _changed();
        });
        engine.Library.Changed += Refresh;
        engine.Engine.Changed += Refresh; // installed from another card
        RefreshInstalled();
        SelectedVoice = HasCatalogSearch ? null : Available.FirstOrDefault();
    }

    private VoiceLibrary Library => _engine.Library;

    public string FolderPath => Library.Directory;

    public string Name => _engine.DisplayName;

    /// <summary>Piper's catalog is long and comes from the internet; the other families have a few packages.</summary>
    public bool HasCatalogSearch => _engine.Family.Packages.Count == 0;

    public bool CanGetEngine => VoiceEngine.CanInstall;

    public string EngineStatus
    {
        get
        {
            if (_engine.Engine.IsInstalled)
                return "The voice engine, the program that speaks these voices, is installed. Piper, Kokoro, Kitten and Matcha share it.";
            if (!VoiceEngine.CanInstall) return "Cuebot's voice engine has no build for this computer.";
            return _engine.Family == VoiceFamily.Piper && _engine.Store.FindProgram("") is not null
                ? $"Piper ({PiperRelease.Tag}) speaks your older Piper voices. Get the voice engine (about {VoiceEngine.DownloadMegabytes} MB, once) for newer Piper voices."
                : $"These voices need the voice engine, a small program that speaks them (about {VoiceEngine.DownloadMegabytes} MB, once). It comes with your first download. Piper, Kokoro, Kitten and Matcha share it.";
        }
    }

    public string EngineButton => _engine.Engine.IsInstalled ? "Repair voice engine" : "Get voice engine";

    public IReadOnlyList<LibraryVoiceRow> Installed { get; private set; } = [];

    public bool HasInstalled => Installed.Count > 0;

    /// <summary>Voices to download that match <see cref="Filter"/> and are not on this computer yet.</summary>
    public IReadOnlyList<DownloadableVoice> Available { get; private set; } = [];

    /// <summary>False once every package of a family is on this computer.</summary>
    public bool HasDownloads => HasCatalogSearch || Available.Count > 0;

    [ObservableProperty] private DownloadableVoice? _selectedVoice;
    [ObservableProperty] private string _progress = "";
    [ObservableProperty] private string _error = "";
    [ObservableProperty] [NotifyCanExecuteChangedFor(nameof(GetEngineCommand), nameof(DownloadVoiceCommand), nameof(LoadCatalogCommand))]
    private bool _busy;

    [ObservableProperty] private string _filter = "English";

    /// <summary>Import moves the picked files into the library instead of copying them.</summary>
    [ObservableProperty] private bool _moveImportedFiles;

    partial void OnFilterChanged(string value) => ApplyFilter();

    private bool Idle() => !Busy;

    [RelayCommand(CanExecute = nameof(Idle))]
    private Task GetEngine() => RunAsync("Voice engine", p => _engine.Engine.InstallAsync(p));

    [RelayCommand]
    private void OpenFolder() => Cuebot.App.Shell.FolderLauncher.Open(Library.Directory);

    /// <summary>Imports the files the view's file picker returned (see SpeechEnginesView).</summary>
    public Task ImportAsync(IReadOnlyList<string> paths) => paths.Count == 0 ? Task.CompletedTask
        : RunAsync("Importing", async p =>
        {
            var ids = await Library.ImportAsync(paths, MoveImportedFiles, p);
            var elsewhere = ids.Select(Library.Find).OfType<LibraryVoice>().Select(VoiceFamily.Of)
                .Where(f => f.Id != _engine.Id).Select(f => f.Name).Distinct().ToList();
            p.Report($"Imported {string.Join(", ", ids)}" + (elsewhere.Count == 0 ? "" : $". Find it on the {string.Join(" and ", elsewhere)} card."));
        }, keepLastProgress: true);

    [RelayCommand(CanExecute = nameof(Idle))]
    private async Task LoadCatalog()
    {
        Error = "";
        Busy = true;
        try
        {
            _catalog = [.. (await _engine.Store.GetCatalogAsync()).Select(v =>
                new DownloadableVoice(v.Key, v.Display, progress => _engine.Store.DownloadVoiceAsync(v, progress)))];
            ApplyFilter();
        }
        catch (Exception ex)
        {
            Error = ex.Message;
        }
        finally
        {
            Busy = false;
        }
    }

    /// <summary>Downloads the picked voice, and the voice engine when nothing here can speak that voice yet.</summary>
    [RelayCommand(CanExecute = nameof(Idle))]
    private Task DownloadVoice()
    {
        if (SelectedVoice is not { } voice)
        {
            Error = HasCatalogSearch && _catalog.Count == 0 ? "Press Show voices, then pick a voice." : "Pick a voice first.";
            return Task.CompletedTask;
        }
        return RunAsync($"Downloading {voice.Display}", async p =>
        {
            await voice.Download(new Progress<double>(f => p.Report($"{f:P0}")));
            if (VoiceEngine.CanInstall && Library.Find(voice.Id) is { Problem: null } added && _engine.Choose(added).Backend == VoiceBackend.None)
                await _engine.Engine.InstallAsync(p);
        });
    }

    private async Task RunAsync(string what, Func<IProgress<string>, Task> work, bool keepLastProgress = false)
    {
        Error = "";
        Busy = true;
        var progress = new Progress<string>(m => Progress = $"{what}: {m}");
        try
        {
            await work(progress);
            if (!keepLastProgress) Progress = "";
        }
        catch (Exception ex)
        {
            Progress = "";
            Error = ex.Message;
        }
        finally
        {
            Busy = false;
            Library.Refresh();
        }
    }

    private void DeleteVoice(string id)
    {
        try
        {
            Library.Delete(id);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Error = $"Could not delete {id}: {ex.Message}";
        }
    }

    private void RefreshInstalled()
    {
        Installed = [.. _engine.Voices().Select(v =>
        {
            var (backend, why) = _engine.Choose(v);
            var by = backend switch
            {
                VoiceBackend.VoiceEngine => " · voice engine",
                VoiceBackend.PiperProgram => $" · Piper {PiperRelease.Tag}",
                _ => "",
            };
            var speakers = v.Speakers.Count > 1 ? $" · {v.Speakers.Count} voices" : "";
            return new LibraryVoiceRow(v.Id, v.FormatName + speakers + by + (v.Note is null ? "" : $" · {v.Note}"), why ?? "", DeleteVoice, _hear);
        })];
        OnPropertyChanged(nameof(Installed));
        OnPropertyChanged(nameof(HasInstalled));
        OnPropertyChanged(nameof(EngineStatus));
        OnPropertyChanged(nameof(EngineButton));
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var words = HasCatalogSearch ? Filter.Split(' ', StringSplitOptions.RemoveEmptyEntries) : [];
        Available = [.. _catalog.Where(v => !Library.Contains(v.Id)
            && words.All(w => v.Display.Contains(w, StringComparison.OrdinalIgnoreCase) || v.Id.Contains(w, StringComparison.OrdinalIgnoreCase)))];
        OnPropertyChanged(nameof(Available));
        OnPropertyChanged(nameof(HasDownloads));
        if (SelectedVoice is null || !Available.Contains(SelectedVoice)) SelectedVoice = HasCatalogSearch ? null : Available.FirstOrDefault();
    }
}
