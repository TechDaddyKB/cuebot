using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.App.Updates;

namespace Cuebot.App.ViewModels.Support;

/// <summary>Where the update on offer stands.</summary>
public enum UpdateStep
{
    None,

    /// <summary>The three buttons.</summary>
    Offered,
    Downloading,

    /// <summary>Downloaded, waiting for the stream to be over.</summary>
    Waiting,
    Countdown,
    Installing,

    /// <summary>Downloaded and checked, but the streamer has to put it in place.</summary>
    Manual,
}

/// <summary>Installing updates: the prompt, the download, "After my stream", going back and withdrawn versions.</summary>
public sealed partial class UpdatesViewModel
{
    private readonly UpdaterServices? _updater;
    private readonly UpdaterMemoryStore? _memory;
    private readonly UpdateFeed? _feed;
    private readonly UpdateInstaller? _installer;
    private readonly HttpClient? _updateHttp;
    private readonly AfterStreamTimer _afterStream;
    private DispatcherTimer? _timer;
    private UpdateOffer? _offer;
    private PreparedUpdate? _prepared;
    private CancellationTokenSource? _work;

    /// <summary>The wait is for the fix of a critically withdrawn version: it always gets the minute to cancel.</summary>
    private bool _armedCritical;

    /// <summary>This build can install updates. Without an update key it only checks and links to the download.</summary>
    public bool CanInstall => _updater is not null;

    public bool CannotInstall => !CanInstall;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOffered), nameof(IsDownloading), nameof(IsWaiting), nameof(IsCountdown), nameof(IsInstalling), nameof(IsManual),
        nameof(CanCancel), nameof(IsBannerVisible), nameof(BannerText), nameof(ShowThreeButtons), nameof(ShowDownloadLink), nameof(ShowInfoButtons),
        nameof(ShowPromptButtons))]
    private UpdateStep _step;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(BannerText))] private string _progress = "";
    [ObservableProperty] private double _progressPercent;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(BannerText))] private int _secondsLeft;
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasInstallError))] private string _installError = "";
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsBannerVisible))] private bool _promptDismissed;
    [ObservableProperty] private bool _autoAfterStream;
    [ObservableProperty] private string _liveReason = "";
    [ObservableProperty] private bool _canUpdateNow = true;
    [ObservableProperty] private string _manualReason = "";

    /// <summary>The update information was refused or is old.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasFeedWarning))] private string _feedWarning = "";

    public bool HasFeedWarning => FeedWarning.Length > 0;

    /// <summary>The Flatpak repository has this version: the software center updates Cuebot.</summary>
    [ObservableProperty] private bool _hasSoftwareCenter;

    /// <summary>The command that updates the installed package, where Cuebot is sure of it.</summary>
    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasPackageCommand))] private string _packageCommand = "";
    [ObservableProperty] private bool _isCommandCopied;

    public bool HasPackageCommand => PackageCommand.Length > 0;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(HasNotice))] private string _notice = "";
    [ObservableProperty] private bool _noticeIsProblem;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(IsWithdrawn))] private string _withdrawn = "";
    [ObservableProperty] private bool _withdrawalShown;

    [ObservableProperty] [NotifyPropertyChangedFor(nameof(GoBackLabel), nameof(CanGoBack))] private string _goBackVersion = "";
    [ObservableProperty] private bool _isAskingGoBack;
    [ObservableProperty] private bool _canRestoreOnGoBack;
    [ObservableProperty] private string _goBackError = "";

    public bool IsOffered => Step == UpdateStep.Offered;
    public bool IsDownloading => Step == UpdateStep.Downloading;
    public bool IsWaiting => Step == UpdateStep.Waiting;
    public bool IsCountdown => Step == UpdateStep.Countdown;
    public bool IsInstalling => Step == UpdateStep.Installing;
    public bool IsManual => Step == UpdateStep.Manual;
    public bool CanCancel => Step is UpdateStep.Downloading or UpdateStep.Waiting or UpdateStep.Countdown;
    public bool HasInstallError => InstallError.Length > 0;
    public bool HasNotice => Notice.Length > 0;
    public bool IsWithdrawn => Withdrawn.Length > 0;
    public bool CanGoBack => GoBackVersion.Length > 0;
    public string GoBackLabel => CanGoBack ? $"Go back to v{GoBackVersion}" : "";
    public bool ShowThreeButtons => Step == UpdateStep.Offered;

    /// <summary>
    /// A newer version is out that Cuebot does not install itself (a package manager's, or one only GitHub told about):
    /// the bar says so and points to the Updates page.
    /// </summary>
    public bool ShowInfoButtons => _offer is null && Step == UpdateStep.None && Available is not null;

    /// <summary>"Skip this version", "What's new" and "Ask me tomorrow": for an offer and for a version Cuebot only tells about.</summary>
    public bool ShowPromptButtons => ShowThreeButtons || ShowInfoButtons;

    /// <summary>The version the bar is about, which Skip and Later remember.</summary>
    private string? PromptVersion => (_offer?.Version.ToString()) ?? Available?.Version.ToString();

    /// <summary>The browser download, where Cuebot does not install the update.</summary>
    /// <remarks>
    /// Not in a build that checks signatures: what GitHub's answer alone names has not been checked, so only the release
    /// page is linked.
    /// </remarks>
    public bool ShowDownloadLink => HasDownload && CannotInstall;

    /// <summary>Cuebot offers to install this one itself, so the steps by hand are not shown.</summary>
    public bool IsInstallable => _offer is not null;

    public string RestartHint => "Cuebot restarts, usually within a minute. Your actions and settings stay; a backup is made first.";

    /// <summary>The strip above every page.</summary>
    public bool IsBannerVisible => Step switch
    {
        UpdateStep.None => Available is not null && !PromptDismissed,
        UpdateStep.Offered => !PromptDismissed,
        _ => true,
    };

    public string BannerText => Step switch
    {
        UpdateStep.Offered => $"Cuebot v{_offer?.Version} is ready.",
        UpdateStep.Downloading => $"Getting Cuebot v{_offer?.Version}. {Progress}",
        UpdateStep.Waiting => $"Cuebot updates to v{_offer?.Version} when your stream has been over for 10 minutes.",
        UpdateStep.Countdown => $"Cuebot updates to v{_offer?.Version} in {SecondsLeft} seconds.",
        UpdateStep.Installing => "Making a backup. Cuebot restarts in a moment.",
        UpdateStep.Manual => $"Cuebot v{_offer?.Version} is downloaded and checked. Put it in place by hand.",
        UpdateStep.None when Available is { } r => $"Cuebot v{r.Version} is out.",
        _ => "",
    };

    /// <summary>The streamer wants to report the version that was undone: show the report form with this title.</summary>
    public event Action<string>? ReportRequested;

    /// <summary>The streamer wants to see the Updates tab.</summary>
    public event Action? ShowRequested;

    partial void OnAutoAfterStreamChanged(bool value)
    {
        Save(s => s.AutoAfterStream = value);
        if (!_loading && value && Step == UpdateStep.Offered) _ = AfterStream();
    }

    private void InitializeInstall()
    {
        if (_updater is null) return;
        _loading = true;
        AutoAfterStream = _store.Settings.AutoAfterStream;
        _loading = false;
        RefreshGoBack();
        // "Go back" appears while the new version is open, not only at its next start.
        _updater.WhenHealthy(() => Dispatcher.UIThread.Post(RefreshGoBack));
        if (_updater.Notice is { } n)
        {
            NoticeIsProblem = n.RolledBackFrom is not null && !n.ByRequest;
            var undone = n.ByRequest
                ? $"Cuebot went back from v{n.RolledBackFrom} to v{_services.CurrentVersion}"
                : $"Cuebot v{n.RolledBackFrom} did not start properly, so Cuebot went back to v{_services.CurrentVersion}";
            Notice = n switch
            {
                { RolledBackFrom: not null, DataRestored: true } => $"{undone} and restored your data from just before the update.",
                { RolledBackFrom: not null, RestoreError: { } error } => $"{undone}. Your data from before the update could not be restored ({error}), so it is as v{n.RolledBackFrom} left it.",
                { RolledBackFrom: not null, AskRestore: not null } => $"{undone}. Your data is as you left it in v{n.RolledBackFrom}. If something is wrong with it, you can restore it from just before the update.",
                { RolledBackFrom: not null } => $"{undone}.",
                { UpdatedFrom: { } from } => $"Cuebot was updated from v{from} to v{_services.CurrentVersion}.",
                { GoBackError: { } error } => $"Cuebot could not go back: {error}",
                { Error: { } error } => $"The last update was not installed: {error}",
                _ => "",
            };
            CanRestoreFromNotice = n.AskRestore is not null && File.Exists(n.AskRestore);
        }
    }

    /// <summary>The signed index. False when it cannot be reached: the caller then asks GitHub, as Cuebot always did.</summary>
    private async Task<bool> CheckFeedAsync(bool silent)
    {
        if (_updater is null || _feed is null || _memory is null) return false;
        var current = _services.CurrentVersion;
        ChannelIndex index;
        ReleaseManifest? manifest;
        try
        {
            index = await _feed.GetIndexAsync(Channel, CancellationToken.None);
            // A package manager offers one version of its own: nothing newer is announced before it is there.
            var packaged = _package switch
            {
                PackageKind.Flatpak => index.Packages.Flatpak,
                PackageKind.SystemPackage => index.Packages.Aur,
                _ => null,
            };
            manifest = packaged is null
                ? await UpdatePlanner.ResolveAsync(index, current, _memory.Value.InstallId, checkNow: !silent, v => _feed.GetManifestAsync(v, CancellationToken.None))
                : packaged > current && index.FindWithdrawn(packaged) is null ? await _feed.GetManifestAsync(packaged, CancellationToken.None) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException)
        {
            return false;
        }
        catch (Exception ex) when (ex is UpdateTrustException or UpdateDownloadException)
        {
            _updater.Log($"Update information was refused: {ex.Message}");
            // Told also when Cuebot checked by itself: someone may be keeping it from the real one.
            FeedWarning = $"{ex.Message} Cuebot does not use it, so it cannot tell whether there is a newer version. Look on the release page.";
            if (!silent) Status = $"{ex.Message} Nothing was installed.";
            return true;
        }

        FeedWarning = _services.Clock() - index.Issued > UpdateFeed.OldAfter
            ? $"The update information is from {index.Issued.LocalDateTime:d}. If there have been releases since, something keeps Cuebot from seeing them: look on the release page."
            : "";
        _memory.Update(_ => { });   // keeps the install ID this answer was worked out with
        RefreshGoBack();
        ReleaseInfo? release = null;
        UpdateOffer? offer = null;
        if (manifest is not null)
        {
            var name = PackagingDetector.AssetName(_package, manifest.Version.ToString(), _services.Packaging.Architecture);
            offer = new UpdateOffer(manifest, manifest.Find(name));
            var notes = await _checker.GetReleaseAsync(manifest.Version, CancellationToken.None);   // a check, like the requests above; _work is the download's
            release = new ReleaseInfo(manifest.Version, "v" + manifest.Version, "v" + manifest.Version, notes?.Notes ?? "",
                $"{Diagnostics.SupportLinks.ReleasesUrl}/tag/v{manifest.Version}", manifest.Version.IsPrerelease, manifest.Published,
                manifest.Assets.Select(a => new ReleaseAsset(a.Name, UpdateFeed.AssetUri(manifest.Version, a.Name).AbsoluteUri, a.Size)).ToArray());
        }
        Status = release is null ? $"Cuebot is up to date (newest release: v{index.Latest})." : $"Update available: v{release.Version}";
        if (release is null && index.Latest > current && index.FindWithdrawn(index.Latest) is null && silent)
            Status = "Cuebot is up to date. A newer version is being sent out little by little; Check now offers it right away.";
        Remember(Status);
        ApplyOffer(offer, release, critical: index.FindWithdrawn(current) is { Critical: true });
        HasSoftwareCenter = _package == PackageKind.Flatpak && release is not null && index.Packages.Flatpak is not null;
        PackageCommand = _package == PackageKind.SystemPackage && release is not null
            ? await PackageManagers.UpdateCommandAsync(_updater.Install.Processes, _services.Packaging.BaseDirectory, index.Packages.Aur is not null, _updater.OnPath) ?? ""
            : "";
        IsCommandCopied = false;
        OnPropertyChanged(nameof(Instructions));
        ApplyWithdrawal(index, offer);
        if (release is not null) RaiseFound(release);
        return true;
    }

    private void ApplyOffer(UpdateOffer? offer, ReleaseInfo? release, bool critical = false)
    {
        if (!TakeOffer(offer, release) || PromptVersion is not { } version) return;
        ApplyPrompt(version, critical);
    }

    /// <summary>Shows the new offer; false when the one already there stays.</summary>
    private bool TakeOffer(UpdateOffer? offer, ReleaseInfo? release)
    {
        // A check never disturbs an update that is already being fetched or waiting for the stream to end.
        if (Step is UpdateStep.Downloading or UpdateStep.Waiting or UpdateStep.Countdown or UpdateStep.Installing) return false;
        var same = offer is not null && _offer?.Version.Equals(offer.Version) == true;
        if (same && Step == UpdateStep.Manual) return false;
        if (!same) _prepared = null;
        _offer = offer?.Asset is null ? null : offer;
        Available = release;
        InstallError = "";
        Step = _offer is null ? UpdateStep.None : UpdateStep.Offered;
        OnPropertyChanged(nameof(ShowDownloadLink));
        OnPropertyChanged(nameof(IsInstallable));
        OnPropertyChanged(nameof(BannerText));
        return true;
    }

    /// <summary>Whether the bar shows for <paramref name="version"/>, and the wait for the stream to end when it is due.</summary>
    private void ApplyPrompt(string version, bool critical)
    {
        var memory = _memory?.Value;
        PromptDismissed = memory is not null && IsDismissed(memory, version);
        if (_offer is null || memory is null)
        {
            if (memory is not null) StartTimer();   // "Ask me tomorrow" comes back in a Cuebot that stays open
            return;
        }
        RefreshLive();
        StartTimer();
        if (memory.SkippedVersion != version && (AutoAfterStream || memory.AfterStreamVersion == version)) _ = AfterStream(critical);
    }

    /// <summary>Skipped, or put off until a time that has not come yet.</summary>
    private bool IsDismissed(UpdaterMemory memory, string version) =>
        memory.SkippedVersion == version
        || (memory.PostponedVersion == version && memory.AskAgainAfter is { } after && _services.Clock() < after);

    private void ApplyWithdrawal(ChannelIndex index, UpdateOffer? offer)
    {
        var withdrawn = index.FindWithdrawn(_services.CurrentVersion);
        Withdrawn = withdrawn is null ? "" : $"v{withdrawn.Version} was withdrawn: {withdrawn.Reason}";
        WithdrawalShown = withdrawn is not null && _memory?.Value.DismissedWithdrawal != withdrawn.Version.ToString();
        if (withdrawn is not { Critical: true } || Step is not (UpdateStep.None or UpdateStep.Offered)) return;
        if (offer?.Asset is not null) _ = AfterStream(critical: true);
        // There is nothing to update to, and going back is the streamer's choice: this version has been in use, so its data
        // must not be replaced, and the older one may not understand it.
        else if (CanGoBack)
        {
            WithdrawalShown = true;
            IsAskingGoBack = true;
            _updater?.Notify("This version of Cuebot was withdrawn", $"{Withdrawn} Open Updates to go back to v{GoBackVersion}.");
        }
    }

    /// <summary>Update now: refused while live; not knowing is the streamer's own call.</summary>
    [RelayCommand]
    public async Task UpdateNow()
    {
        if (_updater is null || _offer is null || Step is UpdateStep.Downloading or UpdateStep.Installing) return;
        InstallError = "";
        if (!RefreshLive()) return;
        _afterStream.Cancel();
        if (!await PrepareAsync()) return;
        if (Step == UpdateStep.Manual) return;
        if (!RefreshLive())   // went live during the download
        {
            Step = UpdateStep.Offered;
            return;
        }
        await InstallAsync(allowUnknown: true);
    }

    [RelayCommand]
    public Task AfterStream() => AfterStream(critical: false);

    private async Task AfterStream(bool critical)
    {
        if (_updater is null || _offer is null || _memory is null || Step is UpdateStep.Downloading or UpdateStep.Waiting or UpdateStep.Countdown or UpdateStep.Installing) return;
        InstallError = "";
        var version = _offer.Version.ToString();
        _memory.Update(m => m.AfterStreamVersion = version);
        if (!await PrepareAsync() || Step == UpdateStep.Manual) return;
        _armedCritical = critical;
        Arm(skipCountdown: AutoAfterStream && !critical);
    }

    private void Arm(bool skipCountdown)
    {
        _afterStream.Arm(skipCountdown);
        Step = UpdateStep.Waiting;
        StartTimer();
    }

    private void StartTimer()
    {
        if (_timer is null)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (_, _) => Tick();
        }
        _timer.Start();
    }

    /// <summary>Once a second: the live state while asking, the clock while waiting.</summary>
    public void Tick()
    {
        if (Step == UpdateStep.Offered) RefreshLive();
        if (ShowPromptButtons && PromptDismissed && _memory?.Value is { } m && m.PostponedVersion == PromptVersion && m.SkippedVersion != m.PostponedVersion
            && m.AskAgainAfter <= _services.Clock()) PromptDismissed = false;   // it is tomorrow
        if (_updater is null || Step is not (UpdateStep.Waiting or UpdateStep.Countdown)) return;
        var before = Step;
        switch (_afterStream.Tick(_updater.Live().State, _updater.Idle()))
        {
            case AfterStreamPhase.Waiting:
                Step = UpdateStep.Waiting;
                break;
            case AfterStreamPhase.Countdown:
                SecondsLeft = _afterStream.SecondsLeft;
                Step = UpdateStep.Countdown;
                if (before != UpdateStep.Countdown) _updater.Notify("Cuebot is about to update", BannerText + " Choose Cancel in Cuebot to stop it.");
                break;
            case AfterStreamPhase.Due:
                _timer?.Stop();
                _ = InstallAsync(allowUnknown: false);
                break;
        }
    }

    [RelayCommand]
    private void Skip()
    {
        if (PromptVersion is not { } version) return;
        _memory?.Update(m =>
        {
            m.SkippedVersion = version;
            m.AfterStreamVersion = null;
        });
        PromptDismissed = true;
        Status = $"v{version} is skipped. Cuebot asks again when there is a newer one.";
    }

    /// <summary>Closing the prompt: ask me tomorrow.</summary>
    [RelayCommand]
    private void Later()
    {
        if (PromptVersion is not { } version) return;
        var after = _services.Clock().AddDays(1);
        _memory?.Update(m =>
        {
            m.PostponedVersion = version;
            m.AskAgainAfter = after;
        });
        PromptDismissed = true;
    }

    /// <summary>Stops a download, the wait or the countdown. The finished part of a download is kept.</summary>
    [RelayCommand]
    private void CancelUpdate()
    {
        if (!CanCancel) return;
        _work?.Cancel();
        _timer?.Stop();
        _afterStream.Cancel();
        if (_offer is null)
        {
            Step = UpdateStep.None;
            return;
        }
        Step = UpdateStep.Offered;
        _memory?.Update(m => m.AfterStreamVersion = null);
        Later();   // not again within the next minute
    }

    [RelayCommand]
    private void OpenDownload()
    {
        if (_prepared is { } p) _services.OpenFolder(Path.GetDirectoryName(p.Download)!);
    }

    [RelayCommand]
    private void OpenSoftwareCenter() => _updater?.OpenSoftwareCenter();

    [RelayCommand]
    private void OpenFlatpakRef() => _services.OpenUrl(PackageManagers.FlatpakRefUrl);

    [RelayCommand]
    private async Task CopyPackageCommand()
    {
        if (_services.Clipboard is not { IsAvailable: true } clipboard) return;
        await clipboard.SetTextAsync(PackageCommand);
        IsCommandCopied = true;
    }

    [RelayCommand]
    private void ShowUpdates() => ShowRequested?.Invoke();

    /// <summary>"Restore my data" after a version that had been in use was undone: never without this click.</summary>
    [ObservableProperty] private bool _canRestoreFromNotice;

    [RelayCommand]
    private void RestoreFromNotice()
    {
        if (_updater?.Notice?.AskRestore is not { } zip || !CanRestoreFromNotice) return;
        if (_updater.Live() is { IsLive: true } live)
        {
            Notice = LiveMessage(live, "can restore");
            return;
        }
        try { _updater.RestoreAndRestart(zip); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException) { Notice = $"The backup could not be restored: {ex.Message}"; }
    }

    [RelayCommand]
    private void DismissNotice() => Notice = "";

    [RelayCommand]
    private void ReportNotice()
    {
        var title = $"Cuebot v{_updater?.Notice?.RolledBackFrom} did not start after updating from v{_services.CurrentVersion}";
        Notice = "";
        ReportRequested?.Invoke(title);
    }

    [RelayCommand]
    private void DismissWithdrawal()
    {
        WithdrawalShown = false;
        _memory?.Update(m => m.DismissedWithdrawal = _services.CurrentVersion.ToString());
    }

    // ---- Go back ----

    private void RefreshGoBack()
    {
        var state = _installer?.GoBackState();
        GoBackVersion = state?.From ?? "";
        CanRestoreOnGoBack = state is not null && _installer!.HasBackup(state);
    }

    [RelayCommand]
    private void AskGoBack()
    {
        RefreshGoBack();
        GoBackError = "";
        IsAskingGoBack = CanGoBack;
    }

    [RelayCommand]
    private void CancelGoBack() => IsAskingGoBack = false;

    [RelayCommand]
    private Task GoBackAndRestore() => GoBackAsync(restoreData: true);

    [RelayCommand]
    private Task GoBackAndKeep() => GoBackAsync(restoreData: false);

    private async Task GoBackAsync(bool restoreData)
    {
        if (_updater is null || _installer is null || _memory is null || Step == UpdateStep.Installing) return;
        var live = _updater.Live();
        if (live.IsLive)
        {
            GoBackError = LiveMessage(live, "can go back");
            return;
        }
        var before = Step;
        Step = UpdateStep.Installing;
        var current = _services.CurrentVersion.ToString();
        var to = GoBackVersion;
        try
        {
            _updater.Flush();
            _memory.Update(m => m.WentBackFrom = current);
            // Not to be cancelled: once the switch begins it has to finish or fail by itself.
            await Task.Run(() => _installer.BeginGoBack(restoreData), CancellationToken.None);
        }
        catch (UpdateInstallException ex)
        {
            _memory.Update(m => m.WentBackFrom = null);
            GoBackError = ex.Message;
            Step = before;
            RefreshGoBack();
            return;
        }
        await AnnounceAndQuitAsync(current, to);
    }

    // ---- Installing ----

    private async Task<bool> PrepareAsync()
    {
        if (_installer is null || _offer is not { } offer) return false;
        if (_prepared is { } ready && ready.Offer.Version.Equals(offer.Version) && (ready.ManualReason is not null || Directory.Exists(ready.Target!.Staged) || File.Exists(ready.Target.Staged)))
        {
            if (ready.ManualReason is not null) ShowManual(ready);
            return true;
        }
        using var work = _work = new CancellationTokenSource();
        Progress = "";
        ProgressPercent = 0;
        Step = UpdateStep.Downloading;
        var reported = 0;
        try
        {
            _prepared = await Task.Run(() => _installer.PrepareAsync(offer, (have, total) =>
            {
                var percent = (int)(have * 100 / Math.Max(1, total));
                if (Interlocked.Exchange(ref reported, percent) == percent) return;
                Dispatcher.UIThread.Post(() =>
                {
                    ProgressPercent = percent;
                    Progress = $"{have >> 20} of {total >> 20} MB";
                });
            }, work.Token));
        }
        catch (OperationCanceledException)
        {
            if (Step == UpdateStep.Downloading) Step = UpdateStep.Offered;
            return false;
        }
        catch (Exception ex) when (ex is UpdateTrustException or UpdateInstallException or UpdateDownloadException or HttpRequestException or IOException or UnauthorizedAccessException)
        {
            _updater?.Log($"Getting v{offer.Version} failed: {ex.Message}");
            InstallError = ex.Message;
            Step = UpdateStep.Offered;
            _memory?.Update(m => m.AfterStreamVersion = null);
            return false;
        }
        finally
        {
            _work = null;
        }
        if (work.IsCancellationRequested) return false;
        _updater?.Log($"v{offer.Version} is downloaded and checked");
        _installer.CleanStaging(offer.Version);
        if (_prepared.ManualReason is not null) ShowManual(_prepared);
        return true;
    }

    private void ShowManual(PreparedUpdate prepared)
    {
        ManualReason = $"{prepared.ManualReason} {PackagingDetector.InstructionsForDownloaded(_package)}";
        Step = UpdateStep.Manual;
        _memory?.Update(m => m.AfterStreamVersion = null);
        OpenDownload();
    }

    private async Task InstallAsync(bool allowUnknown)
    {
        if (_updater is null || _installer is null || _prepared is not { IsStaged: true } prepared) return;
        bool Allowed() => _updater.Live().State is var s && (s == LiveState.NotLive || (allowUnknown && s == LiveState.Unknown));
        if (!Allowed())
        {
            Blocked();
            return;
        }
        Step = UpdateStep.Installing;
        try
        {
            _updater.Flush();
            // Not to be cancelled: what may still stop it is Allowed, asked up to the last moment.
            if (!await Task.Run(() => _installer.Begin(prepared, Allowed), CancellationToken.None))
            {
                Blocked();
                return;
            }
        }
        catch (UpdateInstallException ex)
        {
            _updater.Log($"Installing v{prepared.Offer.Version} failed: {ex.Message}");
            InstallError = ex.Message;
            _memory?.Update(m => m.AfterStreamVersion = null);
            Step = UpdateStep.Offered;
            return;
        }
        _memory?.Update(m => m.AfterStreamVersion = null);
        await AnnounceAndQuitAsync(_services.CurrentVersion.ToString(), prepared.Offer.Version.ToString());

        void Blocked()
        {
            if (allowUnknown)
            {
                RefreshLive();
                Step = UpdateStep.Offered;
            }
            else Arm(skipCountdown: AutoAfterStream && !_armedCritical);   // the ten minutes start over
        }
    }

    private async Task AnnounceAndQuitAsync(string from, string to)
    {
        _updater!.Log($"Closing to change from v{from} to v{to}");
        _updater.Announce(from, to);
        // The change has begun and waits for this process to end, so Cuebot quits whatever happens to the download's token.
        await Task.Delay(_updater.AnnounceTime, CancellationToken.None);
        _updater.Quit();
    }

    /// <summary>Update now is allowed: not live.</summary>
    private bool RefreshLive()
    {
        var live = _updater?.Live() ?? LiveReading.NotLive;
        CanUpdateNow = !live.IsLive;
        LiveReason = live.IsLive ? LiveMessage(live, "offers this again") : "";
        return CanUpdateNow;
    }

    private static string LiveMessage(LiveReading live, string what) => $"You are live on {live.Where}. Cuebot {what} when your stream ends.";
}
