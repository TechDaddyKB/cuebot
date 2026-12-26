using CommunityToolkit.Mvvm.ComponentModel;
using Cuebot.App.Diagnostics;

namespace Cuebot.App.ViewModels.Support;

/// <summary>The Support page: "Report a problem" and "Updates", plus the crash prompt for the main window.</summary>
public sealed partial class SupportViewModel : PageViewModel, IDisposable
{
    public const int ReportTab = 0;
    public const int UpdatesTab = 1;

    public SupportViewModel(SupportServices services) : base("Support")
    {
        Report = new ReportProblemViewModel(services);
        Updates = new UpdatesViewModel(services);
        CrashBanner = new CrashBannerViewModel(new CrashStore(services.Paths), Report);
        CrashBanner.ReportRequested += () => SelectedTab = ReportTab;
        Updates.ReportRequested += title =>
        {
            Report.Title = title;
            Report.Refresh();
            SelectedTab = ReportTab;
            ShowRequested?.Invoke();
        };
        Updates.ShowRequested += () =>
        {
            SelectedTab = UpdatesTab;
            ShowRequested?.Invoke();
        };
        _ = Report.DetectGhAsync();
        if (services.CheckUpdatesOnStart)
        {
            _ = Updates.CheckOnStartAsync();
            Updates.KeepChecking();
        }
    }

    public ReportProblemViewModel Report { get; }
    public UpdatesViewModel Updates { get; }

    /// <summary>Show this as a banner in the main window (see <c>CrashBannerView</c>).</summary>
    public CrashBannerViewModel CrashBanner { get; }

    /// <summary>A banner asked for this page.</summary>
    public event Action? ShowRequested;

    [ObservableProperty] private int _selectedTab;

    /// <summary>Shows the report form with an error Cuebot survived attached. Sends nothing: the user reads it first.</summary>
    public void ReviewError(string? path)
    {
        if (path is not null) Report.AttachCrash(path);
        SelectedTab = ReportTab;
    }

    /// <summary>The page lives for the whole session: collect the log and connection states again each time it opens.</summary>
    public override void OnEntered() => Report.Refresh();

    public void Dispose() => Updates.Dispose();
}
