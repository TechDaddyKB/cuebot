using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.App.Diagnostics;
using Cuebot.App.Updates;

namespace Cuebot.App.ViewModels.Support;

/// <summary>
/// "Updates": current version, channel, check on start, check now. A build with an update key also installs updates
/// (UpdatesViewModel.Install.cs); one without only checks and links to the download.
/// </summary>
public sealed partial class UpdatesViewModel : ObservableObject, IDisposable
{
    private readonly SupportServices _services;
    private readonly UpdateSettingsStore _store;
    private readonly HttpClient _http;
    private readonly UpdateChecker _checker;
    private readonly PackageKind _package;
    private bool _loading;
    private DispatcherTimer? _checks;

    public UpdatesViewModel(SupportServices services)
    {
        _services = services;
        _store = new UpdateSettingsStore(services.Paths);
        _http = UpdateChecker.CreateHttpClient(services.HttpHandler);
        _checker = new UpdateChecker(_http, services.CurrentVersion, services.Clock);
        _package = PackagingDetector.Detect(services.Packaging);
        _loading = true;
        _checkOnStart = _store.Settings.CheckOnStart;
        _channel = _store.Settings.Channel;
        _loading = false;
        _status = _store.Settings.LastResult;
        _afterStream = new AfterStreamTimer(services.Clock);
        if (services.Updater is { Keys.Count: > 0 } updater)
        {
            _updater = updater;
            _memory = new UpdaterMemoryStore(updater.Install.DataRoot);
            _updateHttp = UpdateHttp.CreateClient(services.HttpHandler);
            _feed = new UpdateFeed(_updateHttp, updater.Keys, _memory);
            _installer = new UpdateInstaller(new UpdateDownloader(_updateHttp), updater.Install);
        }
        InitializeInstall();
    }

    public static IReadOnlyList<UpdateChannel> Channels { get; } = [UpdateChannel.Stable, UpdateChannel.Prerelease];

    public string CurrentVersion => $"v{_services.CurrentVersion}";

    public string Package => PackagingDetector.Describe(_package);

    public PackageKind PackageKind => _package;

    [ObservableProperty] private bool _checkOnStart;
    [ObservableProperty] private UpdateChannel _channel;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _isChecking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDownload), nameof(DownloadLabel), nameof(Headline), nameof(ReleaseNotes), nameof(Instructions), nameof(ShowDownloadLink),
        nameof(IsBannerVisible), nameof(BannerText), nameof(ShowInfoButtons), nameof(ShowPromptButtons))]
    private ReleaseInfo? _available;

    public bool IsUpdateAvailable => Available is not null;

    public string Headline => Available is { } r ? $"Update available: v{r.Version}" + (r.Name != r.Tag && r.Name.Length > 0 ? $" — {r.Name}" : "") : "";

    public string ReleaseNotes => Available is { } r ? (r.Notes.Trim().Length > 0 ? r.Notes.Trim() : "(no release notes)") : "";

    public string Instructions => HasSoftwareCenter ? PackageManagers.FlatpakInstructions : PackagingDetector.Instructions(_package);

    private ReleaseAsset? Asset => Available?.FindAsset(PackagingDetector.AssetName(_package, Available.Version.ToString(), _services.Packaging.Architecture));

    public bool HasDownload => Asset is not null;

    public string DownloadLabel => Asset is { } a ? $"Download {a.Name}" : "";

    public string LastChecked => _store.Settings.LastChecked is { } t
        ? $"Last checked {t.LocalDateTime.ToString("g", CultureInfo.CurrentCulture)}"
        : "Not checked yet";

    /// <summary>Raised (on the caller's thread) when a check finds a newer release.</summary>
    public event Action<ReleaseInfo>? UpdateFound;

    partial void OnAvailableChanged(ReleaseInfo? value) => OnPropertyChanged(nameof(IsUpdateAvailable));

    partial void OnCheckOnStartChanged(bool value) => Save(s => s.CheckOnStart = value);

    partial void OnChannelChanged(UpdateChannel value) => Save(s => s.Channel = value);

    private void Save(Action<UpdateSettings> change)
    {
        if (_loading) return;
        change(_store.Settings);
        _store.Save();
    }

    [RelayCommand]
    public Task CheckNow() => CheckAsync(silent: false);

    /// <summary>The start-up check: only when enabled and due (once per 24 h); network problems stay silent.</summary>
    public Task CheckOnStartAsync() =>
        _store.Settings.StartCheckDue(_services.Clock()) || (_store.Settings.CheckOnStart && _memory?.Value.AfterStreamVersion is not null) ? CheckAsync(silent: true) : Task.CompletedTask;

    /// <summary>Has a Cuebot that stays open look once a day as well, or again when the start could not reach anything.</summary>
    public void KeepChecking()
    {
        _checks ??= new DispatcherTimer(TimeSpan.FromHours(1), DispatcherPriority.Background, (_, _) => _ = CheckWhenDueAsync());
        _checks.Start();
    }

    internal Task CheckWhenDueAsync() => _store.Settings.StartCheckDue(_services.Clock()) ? CheckAsync(silent: true) : Task.CompletedTask;

    private async Task CheckAsync(bool silent)
    {
        if (IsChecking) return;
        IsChecking = true;
        if (!silent) Status = "Checking...";
        try
        {
            if (await CheckFeedAsync(silent)) return;
            var result = await _checker.CheckAsync(Channel);
            var failed = result.Status is UpdateCheckStatus.Failed or UpdateCheckStatus.RateLimited;
            if (failed && silent) return;
            Status = result.Message;
            if (!failed)
            {
                Remember(result.Message);
            }
            if (_offer is not null) return;   // an offer from the signed index stays
            var found = result.Status == UpdateCheckStatus.UpdateAvailable ? result.Release : null;
            ApplyOffer(null, found);
            if (found is not null) RaiseFound(found);
        }
        finally
        {
            IsChecking = false;
        }
    }

    private void Remember(string result)
    {
        _store.Settings.LastChecked = _services.Clock();
        _store.Settings.LastResult = result;
        _store.Save();
        OnPropertyChanged(nameof(LastChecked));
    }

    private void RaiseFound(ReleaseInfo release) => UpdateFound?.Invoke(release);

    [RelayCommand]
    private void OpenReleasePage() => _services.OpenUrl(Available?.HtmlUrl ?? SupportLinks.ReleasesUrl);

    /// <summary>Opens the asset's download link in the browser (the browser downloads it; Cuebot does not).</summary>
    [RelayCommand]
    private void Download()
    {
        if (Asset is { } a) _services.OpenUrl(a.DownloadUrl);
    }

    public void Dispose()
    {
        _timer?.Stop();
        _checks?.Stop();
        _work?.Cancel();
        _http.Dispose();
        _updateHttp?.Dispose();
    }
}
