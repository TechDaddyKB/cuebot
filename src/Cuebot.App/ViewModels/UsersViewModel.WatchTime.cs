using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;

namespace Cuebot.App.ViewModels;

/// <summary>Watch time and regulars: the settings, and the time of the selected viewer.</summary>
public sealed partial class UsersViewModel
{
    private readonly WatchTimeService? _watch;

    [ObservableProperty] private bool _countWatchTime;
    [ObservableProperty] private decimal? _regularHours;
    [ObservableProperty] private decimal? _watchChatMinutes;
    [ObservableProperty] private bool _countOfflineTime;
    [ObservableProperty] private bool _leaveOutBots;
    [ObservableProperty] private string _leftOutNames = "";
    [ObservableProperty] private string _leftOutGroups = "";
    [ObservableProperty] private decimal? _selectedMinutes;

    public bool HasWatchTime => _watch is not null;

    /// <summary>Whether people who only watch count on Twitch, and what to do when they do not.</summary>
    public string WatchTimeTwitchLine => _watch?.AsksForViewerList("Twitch") == true
        ? "Twitch: everyone in your chat counts, also people who only watch."
        : "Twitch: only people who chat count now. To count everyone in chat, sign in to Twitch and leave its viewer list on (Connect › Twitch › Settings).";

    public bool ShowsSelectedTime => _watch?.HasData == true && SelectedUser is { User.UserId.Length: > 0 };

    /// <summary>"Alice watched 12 hours 5 minutes. A regular."</summary>
    public string SelectedTime
    {
        get
        {
            if (!ShowsSelectedTime || SelectedUser is not { } row) return "";
            var time = _watch!.Get(row.User.Platform, row.User.UserId);
            return $"{row.Name} watched {WatchTimeText.Readable(time.Minutes)}."
                + (time.OfflineMinutes > 0 ? $" Offline: {WatchTimeText.Readable(time.OfflineMinutes)}." : "")
                + (time.IsRegular ? " A regular." : time.MinutesToRegular > 0 ? $" {WatchTimeText.Readable(time.MinutesToRegular)} to go to be a regular." : "");
        }
    }

    /// <summary>Called while <see cref="_loading"/> is set, so nothing is saved back.</summary>
    private void LoadWatchTime()
    {
        if (_watch is null) return;
        var s = _watch.Settings;
        CountWatchTime = s.Enabled;
        RegularHours = s.RegularHours;
        WatchChatMinutes = s.ChatMinutes;
        CountOfflineTime = s.CountOffline;
        LeaveOutBots = s.IgnoreBots;
        LeftOutNames = string.Join(", ", s.IgnoredUsers);
        LeftOutGroups = string.Join(", ", s.IgnoredGroups);
        _watch.Changed += () => OnUi(RefreshSelectedTime);
    }

    partial void OnCountWatchTimeChanged(bool value) => UpdateWatchTime();
    partial void OnRegularHoursChanged(decimal? value) => UpdateWatchTime();
    partial void OnWatchChatMinutesChanged(decimal? value) => UpdateWatchTime();
    partial void OnCountOfflineTimeChanged(bool value) => UpdateWatchTime();
    partial void OnLeaveOutBotsChanged(bool value) => UpdateWatchTime();
    partial void OnLeftOutNamesChanged(string value) => UpdateWatchTime();
    partial void OnLeftOutGroupsChanged(string value) => UpdateWatchTime();

    private void UpdateWatchTime()
    {
        if (_loading) return;
        _watch?.UpdateSettings(s =>
        {
            s.Enabled = CountWatchTime;
            // An empty box is somebody still typing: the number stays as it was.
            s.RegularHours = (int?)RegularHours ?? s.RegularHours;
            s.ChatMinutes = (int?)WatchChatMinutes ?? s.ChatMinutes;
            s.CountOffline = CountOfflineTime;
            s.IgnoreBots = LeaveOutBots;
            s.IgnoredUsers = Names(LeftOutNames);
            s.IgnoredGroups = Names(LeftOutGroups);
        });

        static List<string> Names(string? text) =>
            [.. (text ?? "").Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct(StringComparer.OrdinalIgnoreCase)];
    }

    private void RefreshSelectedTime()
    {
        OnPropertyChanged(nameof(WatchTimeTwitchLine));
        OnPropertyChanged(nameof(ShowsSelectedTime));
        OnPropertyChanged(nameof(SelectedTime));
    }

    private void SelectTimeOf(UserRowViewModel? row)
    {
        RefreshSelectedTime();
        SelectedMinutes = ShowsSelectedTime ? _watch!.Get(row!.User.Platform, row.User.UserId).Minutes : null;
    }

    /// <summary>Sets the selected viewer's total.</summary>
    [RelayCommand]
    private void SetSelectedTime()
    {
        if (!ShowsSelectedTime || SelectedUser is not { } row || SelectedMinutes is not { } minutes) return;
        _watch!.Set(row.User.Platform, row.User.UserId, row.User.UserName, (long)minutes);
    }
}
