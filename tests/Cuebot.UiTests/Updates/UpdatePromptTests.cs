using System.Net;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless.XUnit;
using Avalonia.Styling;
using Avalonia.VisualTree;
using Cuebot.App;
using Cuebot.App.Updates;
using Cuebot.App.ViewModels.Support;
using Cuebot.App.Views.Support;
using Cuebot.Core;
using Cuebot.Update;
using Cuebot.UiTests.Speech;
using Cuebot.UiTests.Support;
using static Cuebot.UiTests.Updates.Kit;

namespace Cuebot.UiTests.Updates;

/// <summary>The update prompt end to end against a fake server and a fake install: no helper runs and nothing is replaced.</summary>
public sealed class UpdatePromptTests : IDisposable
{
    private readonly FakeInstall _install = new();
    private readonly FakeUpdateServer _server = new();
    private readonly List<string> _opened = [];
    private readonly List<(string From, string To)> _announced = [];
    private LiveReading _live = LiveReading.NotLive;
    private bool _idle = true;
    private int _quits;
    private int _flushes;
    private Action? _onFlush;
    private Action? _healthy;
    private int _softwareCenter;
    private readonly List<string> _restores = [];
    private string _onPath = "";
    private Cuebot.App.Diagnostics.IProcessRunner? _pacman;

    public UpdatePromptTests()
    {
        _server.PutRelease("1.2.0", [("Cuebot-1.2.0-linux-x64.tar.gz", Tarball("1.2.0")), ("Cuebot-x86_64.AppImage", [1])]);
        _server.PutIndex(Index("1.2.0"));
        _server.Files["https://api.github.com/repos/TechDaddyKB/cuebot/releases/tags/v1.2.0"] = System.Text.Encoding.UTF8.GetBytes(FakeGitHub.Release("v1.2.0", body: "New overlay editor"));
    }

    public void Dispose()
    {
        foreach (var (file, _) in _install.HelperRuns)
            if (Directory.Exists(Path.GetDirectoryName(file))) Directory.Delete(Path.GetDirectoryName(file)!, recursive: true);
        _install.Dispose();
    }

    private SupportViewModel Support(string current = "1.1.0", UpdateStartNotice? notice = null, bool keys = true, InstallEnvironment? environment = null, PackagingEnvironment? packaging = null) => new(new SupportServices
    {
        Paths = new AppPaths(_install.Data),
        HttpHandler = _server,
        OpenUrl = _opened.Add,
        OpenFolder = _opened.Add,
        Clock = () => _install.Now,
        Environment = () => ReportBuilderTests.Env,
        Packaging = packaging ?? new PackagingEnvironment(false, true, _ => null, _ => false, _install.Lib, Architecture.X64),
        CurrentVersion = V(current),
        CheckUpdatesOnStart = false,
        HomeFolder = _install.Root,
        Updater = new UpdaterServices
        {
            Keys = keys ? FakeUpdateServer.Keys : [],
            Install = _install.Options(current, environment, _pacman),
            OpenSoftwareCenter = () => _softwareCenter++,
            OnPath = p => p == _onPath,
            Live = () => _live,
            Idle = () => _idle,
            Flush = () =>
            {
                _flushes++;
                _onFlush?.Invoke();
            },
            Announce = (from, to) => _announced.Add((from, to)),
            AnnounceTime = TimeSpan.Zero,
            Quit = () => _quits++,
            RestoreAndRestart = _restores.Add,
            WhenHealthy = then => _healthy = then,
            Notice = notice,
        },
    });

    private UpdatesViewModel Updates(string current = "1.1.0") => Support(current).Updates;

    private void Pass(UpdatesViewModel vm, TimeSpan time)
    {
        for (var t = TimeSpan.Zero; t < time; t += TimeSpan.FromSeconds(1))
        {
            _install.Now = _install.Now.AddSeconds(1);
            vm.Tick();
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 200 && !condition(); i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            UiPump.Pump();
        }
        Assert.True(condition());
    }

    [AvaloniaFact]
    public async Task Update_now_downloads_backs_up_tells_the_phones_and_quits()
    {
        var vm = Updates();
        Assert.True(vm.CanInstall);
        await vm.CheckNow();
        Assert.Equal(UpdateStep.Offered, vm.Step);
        Assert.Equal("Cuebot v1.2.0 is ready.", vm.BannerText);
        Assert.Equal("New overlay editor", vm.ReleaseNotes);
        Assert.True(vm.IsBannerVisible && vm.IsInstallable);
        Assert.False(vm.ShowDownloadLink);   // no unchecked download in the browser
        await vm.UpdateNow();
        Assert.Equal("", vm.InstallError);
        Assert.Equal(1, _quits);
        Assert.Equal(1, _flushes);
        Assert.Equal([("1.1.0", "1.2.0")], _announced);
        Assert.Equal("apply", Assert.Single(_install.HelperRuns).Args[0]);
        Assert.Equal((UpdatePhase.Staged, "1.2.0"), (_install.State!.State, _install.State.To));
        Assert.Equal(UpdateStep.Installing, vm.Step);
    }

    [AvaloniaFact]
    public async Task Update_now_is_refused_while_live_and_allowed_when_unknown()
    {
        var vm = Updates();
        _live = new LiveReading(LiveState.Live, "Twitch");
        await vm.CheckNow();
        Assert.False(vm.CanUpdateNow);
        Assert.Equal("You are live on Twitch. Cuebot offers this again when your stream ends.", vm.LiveReason);
        await vm.UpdateNow();
        Assert.Equal(0, _quits);
        Assert.Empty(_install.HelperRuns);
        _live = LiveReading.Unknown;
        vm.Tick();
        Assert.True(vm.CanUpdateNow);
        await vm.UpdateNow();
        Assert.Equal(1, _quits);
    }

    [AvaloniaFact]
    public async Task Going_live_during_the_download_stops_it()
    {
        var vm = Updates();
        await vm.CheckNow();
        _server.OnAsset = () => _live = new LiveReading(LiveState.Live, "OBS");
        await vm.UpdateNow();
        Assert.Equal((UpdateStep.Offered, 0), (vm.Step, _quits));
        Assert.Contains("OBS", vm.LiveReason);
        Assert.Null(_install.State);
    }

    [AvaloniaFact]
    public async Task After_my_stream_waits_counts_down_and_can_be_cancelled()
    {
        var vm = Updates();
        _live = new LiveReading(LiveState.Live, "Twitch");
        await vm.CheckNow();
        await vm.AfterStream();   // the download is fine while live
        Assert.Equal(UpdateStep.Waiting, vm.Step);
        Assert.True(Directory.Exists(_install.Target + ".new"));
        Pass(vm, TimeSpan.FromHours(1));
        Assert.Equal(UpdateStep.Waiting, vm.Step);
        _live = LiveReading.NotLive;
        Pass(vm, TimeSpan.FromSeconds(605));
        Assert.Equal(UpdateStep.Countdown, vm.Step);
        Assert.Contains("seconds", vm.BannerText);
        vm.CancelUpdateCommand.Execute(null);
        Assert.Equal(UpdateStep.Offered, vm.Step);
        Assert.False(vm.IsBannerVisible);
        Pass(vm, TimeSpan.FromHours(1));
        Assert.Equal(0, _quits);

        await vm.AfterStream();
        _idle = false;
        Pass(vm, TimeSpan.FromMinutes(20));
        Assert.Equal(UpdateStep.Waiting, vm.Step);
        _idle = true;
        Pass(vm, TimeSpan.FromSeconds(70));
        await Until(() => _quits == 1);
        Assert.Equal("apply", _install.HelperRuns[^1].Args[0]);
    }

    [AvaloniaFact]
    public async Task After_my_stream_never_installs_without_a_signal()
    {
        _live = LiveReading.Unknown;
        var vm = Updates();
        await vm.CheckNow();
        await vm.AfterStream();
        Pass(vm, TimeSpan.FromHours(2));
        Assert.Equal((UpdateStep.Waiting, 0), (vm.Step, _quits));
    }

    [AvaloniaFact]
    public async Task After_my_stream_survives_a_restart_of_Cuebot()
    {
        var first = Updates();
        await first.CheckNow();
        await first.AfterStream();
        first.Dispose();
        var second = Updates();
        await second.CheckOnStartAsync();   // checked less than a day ago, but something is waiting
        await Until(() => second.Step == UpdateStep.Waiting);
    }

    [AvaloniaFact]
    public async Task Automatic_updates_are_off_until_turned_on_and_then_need_no_click()
    {
        var vm = Updates();
        Assert.False(vm.AutoAfterStream);
        vm.AutoAfterStream = true;
        Assert.True(new UpdateSettingsStore(new AppPaths(_install.Data)).Settings.AutoAfterStream);
        await vm.CheckNow();
        await Until(() => vm.Step == UpdateStep.Waiting);
        Pass(vm, TimeSpan.FromSeconds(605));
        await Until(() => _quits == 1);
    }

    [AvaloniaFact]
    public async Task Skipping_is_per_version()
    {
        var vm = Updates();
        await vm.CheckNow();
        vm.SkipCommand.Execute(null);
        Assert.False(vm.IsBannerVisible);
        await vm.CheckNow();
        Assert.False(vm.IsBannerVisible);
        Assert.True(vm.IsOffered);   // still there on the Updates tab
        _server.PutRelease("1.2.1", [("Cuebot-1.2.1-linux-x64.tar.gz", Tarball("1.2.1"))]);
        _server.PutIndex(Index("1.2.1", serial: 6));
        await vm.CheckNow();
        Assert.True(vm.IsBannerVisible);
        Assert.Equal("Cuebot v1.2.1 is ready.", vm.BannerText);
        vm.LaterCommand.Execute(null);
        await vm.CheckNow();
        Assert.False(vm.IsBannerVisible);
        _install.Now = _install.Now.AddDays(1).AddMinutes(1);
        vm.Tick();   // in a Cuebot that stays open
        Assert.True(vm.IsBannerVisible);
    }

    [AvaloniaFact]
    public async Task A_damaged_download_installs_nothing_and_says_so()
    {
        var url = UpdateFeed.AssetUri(V("1.2.0"), "Cuebot-1.2.0-linux-x64.tar.gz").AbsoluteUri;
        _server.Files[url] = (byte[])_server.Files[url].Clone();
        _server.Files[url][10] ^= 1;
        var vm = Updates();
        await vm.CheckNow();
        await vm.UpdateNow();
        Assert.Equal((UpdateDownloader.DamagedMessage, UpdateStep.Offered, 0), (vm.InstallError, vm.Step, _quits));
        Assert.Empty(_install.HelperRuns);
    }

    [AvaloniaFact]
    public async Task An_index_that_is_not_signed_is_refused_without_asking_GitHub_instead()
    {
        _server.PutIndex(Index("1.2.0"), FakeUpdateServer.OtherPrivateKey);
        _server.Files["https://api.github.com/repos/TechDaddyKB/cuebot/releases/latest"] = System.Text.Encoding.UTF8.GetBytes(FakeGitHub.Release("v1.2.0"));
        var vm = Updates();
        await vm.CheckNow();
        Assert.False(vm.IsUpdateAvailable);
        Assert.Contains("not signed by Cuebot", vm.Status);
    }

    [AvaloniaFact]
    public async Task An_index_that_cannot_be_reached_falls_back_to_the_release_page()
    {
        _server.Files.Remove(UpdateFeed.BaseUrl + "stable.json");
        _server.Files["https://api.github.com/repos/TechDaddyKB/cuebot/releases/latest"] = System.Text.Encoding.UTF8.GetBytes(FakeGitHub.Release("v1.2.0"));
        var vm = Support(packaging: new PackagingEnvironment(false, true, n => n == "APPIMAGE" ? "/x" : null, _ => false, "/tmp", Architecture.X64)).Updates;
        await vm.CheckNow();
        Assert.True(vm.IsUpdateAvailable);
        // GitHub's answer has not been checked: the release page is linked, no file is.
        Assert.False(vm.IsInstallable || vm.ShowThreeButtons || vm.ShowDownloadLink);
        Assert.True(vm.IsBannerVisible && vm.ShowInfoButtons);   // the bar still tells about it
    }

    [AvaloniaFact]
    public async Task Without_a_key_Cuebot_only_checks_GitHub_as_before()
    {
        Assert.Null(UpdaterServicesWithoutKey());
        _server.Files["https://api.github.com/repos/TechDaddyKB/cuebot/releases/latest"] = System.Text.Encoding.UTF8.GetBytes(FakeGitHub.Release("v1.2.0"));
        var vm = Support(keys: false).Updates;
        Assert.False(vm.CanInstall);
        await vm.CheckNow();
        Assert.True(vm.IsUpdateAvailable);
        Assert.False(vm.IsInstallable || vm.ShowThreeButtons);
        Assert.True(vm.IsBannerVisible && vm.ShowInfoButtons);   // the bar tells, and leads to the Updates page
        Assert.Equal("Cuebot v1.2.0 is out.", vm.BannerText);
        Assert.Equal("https://api.github.com/repos/TechDaddyKB/cuebot/releases/latest", Assert.Single(_server.Requests).RequestUri!.AbsoluteUri);
        Assert.False(File.Exists(Path.Combine(_install.Data, "updates", "updater.json")));
    }

    private static object? UpdaterServicesWithoutKey() => UpdateKeys.BuiltIn.Count == 0 ? UpdaterServices.From(null!, null!) : null;

    [AvaloniaFact]
    public async Task A_folder_Cuebot_cannot_replace_gets_the_checked_download_and_the_steps()
    {
        var vm = Support(environment: _install.Environment with { ProcessPath = "/elsewhere/Cuebot" }).Updates;
        await vm.CheckNow();
        await vm.UpdateNow();
        Assert.Equal((UpdateStep.Manual, 0), (vm.Step, _quits));
        Assert.Contains("in the folder Cuebot opens for you", vm.ManualReason);
        Assert.Equal(Path.Combine(_install.Data, "updates", "staging", "v1.2.0"), Assert.Single(_opened));
    }

    private static PackagingEnvironment Flatpak => new(false, true, _ => null, f => f == "/.flatpak-info", "/app/lib/cuebot", Architecture.X64);
    private static PackagingEnvironment Arch => new(false, true, _ => null, _ => false, "/usr/lib/cuebot", Architecture.X64);

    [AvaloniaFact]
    public async Task A_Flatpak_without_a_repository_gets_the_file_and_no_promise_of_automatic_updates()
    {
        var vm = Support(packaging: Flatpak).Updates;
        await vm.CheckNow();
        Assert.True(vm.IsUpdateAvailable);
        Assert.False(vm.IsInstallable || vm.ShowThreeButtons || vm.HasDownload || vm.HasSoftwareCenter);
        Assert.True(vm.IsBannerVisible && vm.ShowInfoButtons);
        Assert.Contains("flatpak install", vm.Instructions);
        Assert.DoesNotContain("software center", vm.Instructions);
    }

    [AvaloniaFact]
    public async Task A_Flatpak_with_a_repository_points_to_the_software_center_and_to_what_it_already_has()
    {
        _server.PutRelease("1.3.0", [("a.zip", [1])]);
        _server.PutIndex(Index("1.3.0") with { Packages = new PackageVersions(Flatpak: V("1.2.0")) });   // 1.3.0 is still being rolled out
        TestApp.BindingErrors.Clear();
        var support = Support(packaging: Flatpak);
        var vm = support.Updates;
        await vm.CheckNow();
        Assert.Equal("Update available: v1.2.0", vm.Headline);
        Assert.True(vm.HasSoftwareCenter);
        Assert.Contains("Update with your software center", vm.Instructions);
        vm.OpenSoftwareCenterCommand.Execute(null);
        Assert.Equal(1, _softwareCenter);
        vm.OpenFlatpakRefCommand.Execute(null);
        Assert.Equal("https://techdaddykb.github.io/cuebot/flatpak/io.github.cuebot.Cuebot.flatpakref", Assert.Single(_opened));

        support.SelectedTab = SupportViewModel.UpdatesTab;
        var window = new Window { Content = new SupportView { DataContext = support }, Width = 1300, Height = 1000, Background = Application.Current!.FindResource("CuebotPanel") as Avalonia.Media.IBrush };
        window.Show();
        UiPump.Pump();
        Assert.Contains(window.GetVisualDescendants().OfType<Button>(), b => b.Name == "SoftwareCenterButton" && b.IsEffectivelyVisible);
        UiPump.Save(window, "update-flatpak");
        window.Close();
        Assert.Empty(TestApp.BindingErrors.Errors);

        var current = Support("1.2.0", packaging: Flatpak).Updates;
        await current.CheckNow();
        Assert.False(current.IsUpdateAvailable);
    }

    [AvaloniaFact]
    public async Task A_Flatpak_update_shows_in_the_bar_without_Update_now_and_can_be_put_off()
    {
        _server.PutIndex(Index("1.2.0") with { Packages = new PackageVersions(Flatpak: V("1.2.0")) });
        TestApp.BindingErrors.Clear();
        var vm = Support(packaging: Flatpak).Updates;
        await vm.CheckNow();
        Assert.True(vm.IsUpdateAvailable && vm.HasSoftwareCenter);
        Assert.True(vm.IsBannerVisible && vm.ShowInfoButtons && vm.ShowPromptButtons);
        Assert.False(vm.ShowThreeButtons || vm.IsInstallable);
        Assert.Equal("Cuebot v1.2.0 is out.", vm.BannerText);

        var window = new Window { Content = new UpdateBannerView { DataContext = vm }, Width = 900, Height = 200 };
        window.Show();
        UiPump.Pump();
        var visible = window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible).Select(b => b.Name).ToArray();
        Assert.Contains("BannerSoftwareCenter", visible);
        Assert.Contains("BannerWhatsNew", visible);
        Assert.DoesNotContain("BannerUpdateNow", visible);
        Assert.DoesNotContain("BannerAfterStream", visible);
        window.Close();
        Assert.Empty(TestApp.BindingErrors.Errors);

        vm.LaterCommand.Execute(null);
        Assert.False(vm.IsBannerVisible);
        await vm.CheckNow();
        Assert.False(vm.IsBannerVisible);
        _install.Now = _install.Now.AddDays(1).AddMinutes(1);
        vm.Tick();
        Assert.True(vm.IsBannerVisible);
        vm.SkipCommand.Execute(null);
        await vm.CheckNow();
        Assert.False(vm.IsBannerVisible);
    }

    [AvaloniaTheory]
    [InlineData(null, "cuebot-bin", true, "yay", "")]                                  // the AUR does not have it
    [InlineData("1.2.0", "cuebot-bin", true, "yay", "yay -Syu cuebot-bin")]
    [InlineData("1.2.0", "cuebot", true, "paru", "paru -Syu cuebot")]
    [InlineData("1.2.0", "cuebot-bin", true, "", "")]                                  // no AUR helper
    [InlineData("1.2.0", "cuebot-git", true, "yay", "")]                               // somebody else's package
    [InlineData(null, "cuebot", false, "", "sudo pacman -Syu")]                        // from a repository
    [InlineData("1.2.0", "", true, "yay", "")]                                         // no package owns it
    public async Task An_Arch_package_is_only_given_a_command_that_works(string? aur, string package, bool foreign, string helper, string command)
    {
        _server.PutIndex(Index("1.2.0") with { Packages = new PackageVersions(Aur: aur is null ? null : V(aur)) });
        _pacman = new FakePacman(package, foreign);
        _onPath = helper;
        var vm = Support(packaging: Arch).Updates;
        await vm.CheckNow();
        Assert.True(vm.IsUpdateAvailable);
        Assert.False(vm.IsInstallable || vm.ShowThreeButtons || vm.HasDownload || vm.HasSoftwareCenter);
        Assert.True(vm.IsBannerVisible && vm.ShowInfoButtons);
        Assert.Equal(command, vm.PackageCommand);
        Assert.Contains("package manager", vm.Instructions);
        Assert.DoesNotContain("AUR", vm.Instructions);
    }

    private sealed class FakePacman(string package, bool foreign) : Cuebot.App.Diagnostics.IProcessRunner
    {
        public Task<Cuebot.App.Diagnostics.ProcessResult> RunAsync(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout, CancellationToken ct = default)
        {
            Assert.Equal("/usr/bin/pacman", fileName);
            var ok = arguments[0] == "-Qqo" ? package.Length > 0 && arguments[1].Replace('\\', '/') == "/usr/lib/cuebot/Cuebot" : arguments[0] == "-Qqm" && foreign && arguments[1] == package;
            return Task.FromResult(new Cuebot.App.Diagnostics.ProcessResult(ok ? 0 : 1, ok ? package + "\n" : "", ""));
        }
    }

    [AvaloniaFact]
    public async Task A_staged_rollout_is_followed_silently_and_Check_now_ignores_it()
    {
        _server.PutIndex(Index("1.2.0", rollout: 0));
        var vm = Updates();
        await vm.CheckOnStartAsync();
        Assert.False(vm.IsUpdateAvailable);
        await vm.CheckNow();
        Assert.True(vm.IsUpdateAvailable);
    }

    [AvaloniaFact]
    public async Task A_Cuebot_that_stays_open_looks_again_after_a_day()
    {
        _server.PutIndex(Index("1.1.0"));
        var vm = Updates();
        await vm.CheckWhenDueAsync();
        Assert.False(vm.IsUpdateAvailable);
        _server.PutIndex(Index("1.2.0", serial: 6));
        _install.Now = _install.Now.AddHours(23);
        await vm.CheckWhenDueAsync();
        Assert.False(vm.IsUpdateAvailable);
        _install.Now = _install.Now.AddHours(1);
        await vm.CheckWhenDueAsync();
        Assert.True(vm.IsUpdateAvailable);

        _install.Now = _install.Now.AddDays(2);
        var asked = _server.Requests.Count;
        vm.CheckOnStart = false;
        await vm.CheckWhenDueAsync();
        Assert.Equal(asked, _server.Requests.Count);
    }

    private void InstalledUpdate()
    {
        Directory.CreateDirectory(_install.Target + ".previous");
        _install.Write(UpdatePhase.Healthy, backup: _install.MakeBackup());
    }

    [AvaloniaFact]
    public async Task A_withdrawn_version_shows_why_and_offers_the_way_back()
    {
        InstalledUpdate();
        _server.PutIndex(Index("1.1.0", withdrawn: new WithdrawnRelease(V("1.2.0"), "Kick chat stopped", false)));
        var vm = Updates("1.2.0");
        await vm.CheckNow();
        Assert.Equal("v1.2.0 was withdrawn: Kick chat stopped", vm.Withdrawn);
        Assert.True(vm.WithdrawalShown);
        Assert.Equal(("Go back to v1.1.0", UpdateStep.None), (vm.GoBackLabel, vm.Step));
        vm.DismissWithdrawalCommand.Execute(null);
        await vm.CheckNow();
        Assert.False(vm.WithdrawalShown);
    }

    [AvaloniaFact]
    public async Task A_critical_withdrawal_never_goes_back_or_restores_by_itself()
    {
        InstalledUpdate();   // healthy: in use, perhaps for weeks
        _server.PutIndex(Index("1.1.0", withdrawn: new WithdrawnRelease(V("1.2.0"), "Data loss", true)));
        var vm = Updates("1.2.0");
        vm.AutoAfterStream = true;
        await vm.CheckNow();
        Assert.True(vm.IsAskingGoBack && vm.WithdrawalShown);   // asks, with both choices
        Pass(vm, TimeSpan.FromHours(2));
        Assert.Equal((UpdateStep.None, 0), (vm.Step, _quits));
        Assert.Empty(_install.HelperRuns);
        Assert.Equal(UpdatePhase.Healthy, _install.State!.State);
        Assert.Null(_install.State.Request);
    }

    [AvaloniaFact]
    public async Task A_critical_withdrawal_with_a_fix_updates_after_the_stream_with_a_countdown()
    {
        _server.PutRelease("1.2.1", [("Cuebot-1.2.1-linux-x64.tar.gz", Tarball("1.2.1"))]);
        _server.PutIndex(Index("1.2.1", serial: 7, withdrawn: new WithdrawnRelease(V("1.2.0"), "Data loss", true)));
        _install.Write(UpdatePhase.Healthy);
        var fix = Updates("1.2.0");
        fix.AutoAfterStream = true;   // even then: not without the countdown
        await fix.CheckNow();
        await Until(() => fix.Step == UpdateStep.Waiting);
        Pass(fix, TimeSpan.FromSeconds(605));
        Assert.Equal(UpdateStep.Countdown, fix.Step);
        Assert.Contains("updates to v1.2.1", fix.BannerText);
    }

    [AvaloniaFact]
    public async Task A_critical_fix_blocked_by_going_live_still_gets_the_countdown()
    {
        _server.PutRelease("1.2.1", [("Cuebot-1.2.1-linux-x64.tar.gz", Tarball("1.2.1"))]);
        _server.PutIndex(Index("1.2.1", serial: 7, withdrawn: new WithdrawnRelease(V("1.2.0"), "Data loss", true)));
        _install.Write(UpdatePhase.Healthy);
        var fix = Updates("1.2.0");
        fix.AutoAfterStream = true;
        await fix.CheckNow();
        await Until(() => fix.Step == UpdateStep.Waiting);
        _onFlush = () => _live = new LiveReading(LiveState.Live, "Twitch");   // goes live just as it begins
        Pass(fix, TimeSpan.FromSeconds(605 + 61));
        await Until(() => fix.Step == UpdateStep.Waiting);
        Assert.Equal(0, _quits);
        _onFlush = null;
        _live = LiveReading.NotLive;
        Pass(fix, TimeSpan.FromSeconds(605));
        Assert.Equal(UpdateStep.Countdown, fix.Step);   // not straight to the install
    }

    [AvaloniaFact]
    public async Task A_used_version_that_was_undone_restores_only_on_a_click()
    {
        var zip = _install.MakeBackup();
        var vm = Support(notice: new UpdateStartNotice(RolledBackFrom: "1.2.0", AskRestore: zip)).Updates;
        Assert.Contains("Your data is as you left it in v1.2.0", vm.Notice);
        Assert.DoesNotContain("restored your data", vm.Notice);
        Assert.True(vm.CanRestoreFromNotice);
        Assert.Empty(_restores);
        vm.RestoreFromNoticeCommand.Execute(null);
        Assert.Equal([zip], _restores);
        Assert.Contains("could not be restored (disk full)", Support(notice: new UpdateStartNotice(RolledBackFrom: "1.2.0", RestoreError: "disk full")).Updates.Notice);
        await Task.CompletedTask;
    }

    [AvaloniaFact]
    public async Task Refused_or_old_update_information_is_told_also_by_a_silent_check()
    {
        _server.PutIndex(Index("1.2.0"), FakeUpdateServer.OtherPrivateKey);
        var vm = Updates();
        await vm.CheckOnStartAsync();
        Assert.Contains("not signed by Cuebot", vm.FeedWarning);
        _server.PutIndex(Index("1.2.0") with { Issued = _install.Now.AddDays(-200) });
        await vm.CheckNow();
        Assert.Contains("release page", vm.FeedWarning);
        Assert.True(vm.IsInstallable);   // old is not wrong
        _server.PutIndex(Index("1.2.0", serial: 6) with { Issued = _install.Now.AddDays(-5) });
        await vm.CheckNow();
        Assert.False(vm.HasFeedWarning);
    }

    [AvaloniaFact]
    public async Task Going_back_is_offered_as_soon_as_the_new_version_has_proved_itself()
    {
        Directory.CreateDirectory(_install.Target + ".previous");
        _install.Write(UpdatePhase.Starting, backup: _install.MakeBackup());
        var vm = Updates("1.2.0");
        Assert.False(vm.CanGoBack);
        _install.Write(UpdatePhase.Healthy, backup: _install.MakeBackup());
        _healthy!();
        await Until(() => vm.CanGoBack);
        Assert.Equal("Go back to v1.1.0", vm.GoBackLabel);
    }

    [AvaloniaFact]
    public async Task Going_back_asks_about_the_data_and_never_happens_live()
    {
        InstalledUpdate();
        var vm = Updates("1.2.0");
        Assert.True(vm.CanGoBack);
        vm.AskGoBackCommand.Execute(null);
        Assert.True(vm.IsAskingGoBack && vm.CanRestoreOnGoBack);
        _live = new LiveReading(LiveState.Live, "YouTube");
        await vm.GoBackAndRestoreCommand.ExecuteAsync(null);
        Assert.Contains("You are live on YouTube", vm.GoBackError);
        Assert.Empty(_install.HelperRuns);
        _live = LiveReading.NotLive;
        await vm.GoBackAndKeepCommand.ExecuteAsync(null);
        Assert.Equal(1, _quits);
        Assert.Equal([("1.2.0", "1.1.0")], _announced);
        Assert.Null(_install.State!.Backup);
        Assert.Equal("1.2.0", new UpdaterMemoryStore(_install.Data).Value.WentBackFrom);
    }

    [AvaloniaFact]
    public void A_rolled_back_start_says_so_and_offers_a_report()
    {
        var support = Support(notice: new UpdateStartNotice(RolledBackFrom: "1.2.0", DataRestored: true));
        var vm = support.Updates;
        Assert.Equal("Cuebot v1.2.0 did not start properly, so Cuebot went back to v1.1.0 and restored your data from just before the update.", vm.Notice);
        Assert.True(vm.NoticeIsProblem);
        var shown = false;
        support.ShowRequested += () => shown = true;
        support.SelectedTab = SupportViewModel.UpdatesTab;
        vm.ReportNoticeCommand.Execute(null);
        Assert.True(shown);
        Assert.Equal(SupportViewModel.ReportTab, support.SelectedTab);
        Assert.Contains("v1.2.0 did not start", support.Report.Title);
        Assert.False(vm.HasNotice);
        Assert.False(Support(notice: new UpdateStartNotice(RolledBackFrom: "1.2.0", ByRequest: true)).Updates.NoticeIsProblem);
        Assert.Contains("updated from v1.0.9", Support(notice: new UpdateStartNotice(UpdatedFrom: "1.0.9")).Updates.Notice);
    }

    [AvaloniaFact]
    public async Task Banner_and_page_render_in_both_themes()
    {
        var app = Application.Current!;
        var original = app.RequestedThemeVariant;
        try
        {
            TestApp.BindingErrors.Clear();
            InstalledUpdate();
            _server.PutRelease("1.3.0", [("Cuebot-1.3.0-linux-x64.tar.gz", Tarball("1.3.0"))]);
            _server.PutIndex(Index("1.3.0", withdrawn: new WithdrawnRelease(V("1.2.0"), "Kick chat stopped after a reconnect", false)));
            var support = Support("1.2.0", notice: new UpdateStartNotice(UpdatedFrom: "1.1.0"));
            await support.Updates.CheckNow();
            support.Updates.AskGoBackCommand.Execute(null);
            support.SelectedTab = SupportViewModel.UpdatesTab;
            var panel = new DockPanel();
            var banner = new UpdateBannerView { DataContext = support.Updates };
            DockPanel.SetDock(banner, Dock.Top);
            panel.Children.Add(banner);
            panel.Children.Add(new SupportView { DataContext = support });
            var window = new Window { Content = panel, Width = 1300, Height = 1100, Background = app.FindResource("CuebotPanel") as Avalonia.Media.IBrush };
            window.Show();
            UiPump.Pump();
            string[] Visible() => window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && b.Name is not null).Select(b => b.Name!).ToArray();
            var visible = Visible();
            foreach (var name in (string[])["BannerUpdateNow", "BannerAfterStream", "BannerSkip", "BannerLater", "UpdateNowButton", "GoBackRestoreButton", "GoBackKeepButton", "DismissNoticeButton"])
                Assert.Contains(name, visible);
            UiPump.Save(window, "update-prompt-dark");
            app.RequestedThemeVariant = ThemeVariant.Light;
            UiPump.Save(window, "update-prompt-light");
            await support.Updates.AfterStream();
            UiPump.Pump();
            Assert.Contains("BannerCancel", Visible());
            Assert.DoesNotContain("BannerUpdateNow", Visible());
            UiPump.Save(window, "update-waiting-light");
            window.Close();
            Assert.Empty(TestApp.BindingErrors.Errors);
        }
        finally
        {
            app.RequestedThemeVariant = original;
        }
    }

    [AvaloniaFact]
    public void The_running_app_reads_its_live_state()
    {
        var dir = Directory.CreateTempSubdirectory("cuebot-live-").FullName;
        var host = AppHost.Create(new AppPaths(dir));
        try
        {
            Assert.Equal(LiveState.Unknown, LiveReading.Of(host).State);   // nothing is connected
            host.Get<Cuebot.Core.Points.PointsService>().SetLive("Twitch", true);
            Assert.Equal("Twitch", LiveReading.Of(host).Where);
        }
        finally
        {
            host.ShutDown(TimeSpan.FromSeconds(10));
            try { Directory.Delete(dir, recursive: true); } catch (IOException) { }
        }
    }
}
