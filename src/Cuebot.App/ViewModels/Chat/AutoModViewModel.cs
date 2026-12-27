using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat.AutoModeration;

namespace Cuebot.App.ViewModels.Chat;

/// <summary>What auto-moderation can and cannot do on a platform.</summary>
public sealed record AutoModPlatformLine(string Platform, string Can, string Cannot);

/// <summary>Chat > Auto-moderation: the mode, the rules, strikes and the log of <see cref="AutoModService"/>.</summary>
public sealed partial class AutoModViewModel : PageViewModel
{
    public const string PageTitle = "Auto-moderation";
    private const int LogTab = 3;
    private const int ShownRows = 100;

    /// <summary>In a busy chat the log changes many times a second.</summary>
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(1);

    private readonly AutoModService _mod;
    private readonly ProfileService? _profile;
    private bool _loading;
    private bool _shown;
    private int _refreshing;

    public AutoModViewModel(AutoModService mod, ProfileService? profile = null) : base(PageTitle)
    {
        _mod = mod;
        _profile = profile;
        Rules = AutoModText.Rules.Select(r => new AutoModRuleViewModel(this, mod, r.Id, r.Name, r.Hint)).ToArray();
        Levels = Enumerable.Range(0, AutoModSettings.StrikeLevels).Select(i => new AutoModLevelViewModel(mod, i)).ToArray();
        Load();
        mod.Changed += OnModChanged;
    }

    public override IReadOnlyList<string> SubPages { get; } = ["Overview", "Rules", "Strikes", "Log"];

    public override IEnumerable<CardEntry> OwnCards => Rules.Select(r => new CardEntry(r.CardId, Title, "Rules", r.Name));

    [ObservableProperty] private int _selectedTab;

    public override int SubPageIndex
    {
        get => SelectedTab;
        set
        {
            if (value >= 0) SelectedTab = value;
        }
    }

    partial void OnSelectedTabChanged(int value)
    {
        OnPropertyChanged(nameof(SubPageIndex));
        OnPropertyChanged(nameof(SubPageTitle));
        Info = "";
        RefreshLists();
    }

    public override void OnEntered()
    {
        _shown = true;
        Load();
    }

    public override void OnLeft()
    {
        _shown = false;
        ShowsWords = false;   // it may be on stream next time
        (IsConfirmingReset, IsConfirmingClear) = (false, false);
    }

    // ---- what is saved ----

    public IReadOnlyList<AutoModRuleViewModel> Rules { get; }
    public IReadOnlyList<AutoModLevelViewModel> Levels { get; }

    [ObservableProperty] private string _allowedWords = "";
    [ObservableProperty] private decimal? _strikeDays;
    [ObservableProperty] private bool _resetStrikesAtStart;
    [ObservableProperty] private decimal? _maxActionsPerMinute;
    [ObservableProperty] private decimal? _youTubeDailyUnits;
    [ObservableProperty] private decimal? _logDays;

    /// <summary>The lists and the messages are only readable after a click, since the page may be on stream.</summary>
    [ObservableProperty] private bool _showsWords;

    /// <summary>How the last thing done went.</summary>
    [ObservableProperty] private string _info = "";

    private void Load()
    {
        _loading = true;
        var s = _mod.Settings;
        AllowedWords = AutoModText.Text(s.AllowedWords);
        StrikeDays = s.StrikeDays;
        ResetStrikesAtStart = s.ResetStrikesAtStart;
        MaxActionsPerMinute = s.MaxActionsPerMinute;
        YouTubeDailyUnits = s.YouTubeDailyUnits;
        LogDays = s.LogDays;
        _loading = false;
        foreach (var rule in Rules) rule.Load(s);
        var actions = (_profile?.Snapshot.Actions ?? []).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .Select(a => new TimerGroupActionChoice(a.Id, a.Name)).ToArray();
        foreach (var level in Levels) level.Load(s, actions);
        Refresh();
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_loading || e.PropertyName is not (nameof(AllowedWords) or nameof(StrikeDays) or nameof(ResetStrikesAtStart)
            or nameof(MaxActionsPerMinute) or nameof(YouTubeDailyUnits) or nameof(LogDays))) return;
        _mod.UpdateSettings(s =>
        {
            s.AllowedWords = AutoModText.Lines(AllowedWords);
            s.StrikeDays = (int?)StrikeDays ?? s.StrikeDays;
            s.ResetStrikesAtStart = ResetStrikesAtStart;
            s.MaxActionsPerMinute = (int?)MaxActionsPerMinute ?? s.MaxActionsPerMinute;
            s.YouTubeDailyUnits = (int?)YouTubeDailyUnits ?? s.YouTubeDailyUnits;
            s.LogDays = (int?)LogDays ?? s.LogDays;
        });
        RefreshMode();
    }

    // ---- off, only watch, on ----

    public bool IsOff { get => _mod.Mode == AutoModMode.Off; set => Choose(value, AutoModMode.Off); }
    public bool IsWatching { get => _mod.Mode == AutoModMode.WatchOnly; set => Choose(value, AutoModMode.WatchOnly); }
    public bool IsOn { get => _mod.Mode == AutoModMode.On; set => Choose(value, AutoModMode.On); }

    /// <summary>It has to have watched once before.</summary>
    public bool CanBeOn => _mod.Settings.HasWatched;

    public string ModeStatus => _mod.Mode switch
    {
        AutoModMode.On => "On",
        AutoModMode.WatchOnly => "Only watching",
        _ => "Off",
    };

    /// <summary>It is not off, but no rule is.</summary>
    public string ModeProblem => _mod.Mode != AutoModMode.Off && Rules.All(r => !r.Enabled) ? $"{ModeStatus}, but every rule is off." : "";

    private void Choose(bool chosen, AutoModMode mode)
    {
        if (!chosen || _mod.Mode == mode) return;
        _mod.SetMode(mode);
        RefreshMode();
    }

    private void RefreshMode()
    {
        OnPropertyChanged(nameof(IsOff));
        OnPropertyChanged(nameof(IsWatching));
        OnPropertyChanged(nameof(IsOn));
        OnPropertyChanged(nameof(CanBeOn));
        OnPropertyChanged(nameof(ModeStatus));
        OnPropertyChanged(nameof(ModeProblem));
        OnPropertyChanged(nameof(YouTubeUnits));
        OnPropertyChanged(nameof(WatchTimeNote));
    }

    // ---- keeping up with chat ----

    private void OnModChanged()
    {
        if (Interlocked.Exchange(ref _refreshing, 1) == 1) return;
        Dispatcher.UIThread.Post(() => DispatcherTimer.RunOnce(() =>
        {
            Interlocked.Exchange(ref _refreshing, 0);
            if (_shown) Refresh();
        }, RefreshEvery));
    }

    /// <summary>Shows the mode, the strikes and the log as they are now.</summary>
    internal void Refresh()
    {
        RefreshMode();
        RefreshLists();
    }

    private void RefreshLists()
    {
        if (SelectedTab == LogTab)
        {
            var rows = _mod.Log(ShownRows);
            if (!rows.SequenceEqual(Log.Select(l => l.Row))) Fill(Log, rows.Select(r => new AutoModLogRowViewModel(this, r, UndoAsync)));
            OnPropertyChanged(nameof(HasNoLog));
        }
        else if (SelectedTab == LogTab - 1)
        {
            var people = _mod.AllStrikes();
            if (!people.Select(Key).SequenceEqual(People.Select(p => Key(p.Strikes))))
                Fill(People, people.Take(ShownRows).Select(p => new AutoModPersonViewModel(p, Remove)));
            OnPropertyChanged(nameof(HasNoStrikes));
            OnPropertyChanged(nameof(PeopleStatus));
        }

        static (string, string, int, DateTimeOffset) Key(AutoModStrikes s) => (s.Platform, s.UserId + s.UserName, s.Count, s.Last);

        static void Fill<T>(ObservableCollection<T> list, IEnumerable<T> items)
        {
            list.Clear();
            foreach (var item in items) list.Add(item);
        }
    }

    // ---- try a message ----

    [ObservableProperty] private string _tryText = "";
    [ObservableProperty] private string _tryResult = "";

    [RelayCommand]
    private void Try()
    {
        if (string.IsNullOrWhiteSpace(TryText))
        {
            TryResult = "Type a message first.";
            return;
        }
        if (Rules.All(r => !r.Enabled))
        {
            TryResult = "Every rule is off, so every message passes. Turn a rule on first.";
            return;
        }
        var hits = _mod.Try(TryText);
        if (hits.Count == 0)
        {
            TryResult = "This message passes.";
            return;
        }
        var first = hits[0];
        TryResult = $"{AutoModText.RuleName(first.Rule)}: {first.Matched}. Cuebot would {AutoModText.Does(first.Action, first.TimeoutSeconds)}{(first.Strike ? " and give a strike" : "")}."
            + (hits.Count > 1 ? $" Also found: {string.Join(", ", hits.Skip(1).Select(h => AutoModText.RuleName(h.Rule).ToLowerInvariant()))}. The first rule decides." : "");
    }

    // ---- platforms ----

    public IReadOnlyList<AutoModPlatformLine> Platforms { get; } =
    [
        new("Twitch", "Deletes messages, times out (1 second to 14 days) and bans. Undo lifts a timeout or ban. Cuebot can see how old an account is and who follows you.",
            "deleting messages older than 6 hours, or messages from the other channels in a shared chat. Cuebot only ignores those."),
        new("YouTube", "Deletes messages, times out (up to 24 hours) and bans, while you are live. Undo lifts a timeout or ban, also only while you are live.",
            "seeing how old an account is or who follows you. Those checks let everybody pass."),
        new("Kick", "Deletes messages, times out (1 minute to 7 days) and bans. Undo lifts a timeout or ban.",
            "seeing how old an account is or who follows you. Those checks let everybody pass."),
        new("Rumble", "Cuebot ignores the message: no command, no points, not read out, not on your overlays.",
            "deleting messages or muting people the official way, so the message stays in the chat there. An unofficial way is under Connect › Rumble › Moderation, but Undo cannot lift a mute."),
    ];

    /// <summary>"Today: 40 of 400 units used. It starts again at 09:00."</summary>
    public string YouTubeUnits => _mod.UnitsToday("YouTube") is { } units
        ? string.Create(CultureInfo.InvariantCulture, $"Today: {units.Used} of {units.Limit} units used. ") + $"It starts again at {units.ResetsAt.ToLocalTime().ToString("t", CultureInfo.CurrentCulture)}."
            + (units.Used + 20 > units.Limit ? " Used up: until then, YouTube messages are only kept out of Cuebot." : "")
        : "Nothing used today.";

    public string WatchTimeNote => _mod.KnowsWatchTime
        ? "Cuebot counts watch time, so this works on every platform it counts."
        : "Cuebot does not count watch time now, so everybody passes. Turn it on under Users & Groups.";

    // ---- strikes and log ----

    public ObservableCollection<AutoModPersonViewModel> People { get; } = [];
    public ObservableCollection<AutoModLogRowViewModel> Log { get; } = [];
    public bool HasNoStrikes => People.Count == 0;
    public string PeopleStatus => People.Count switch { 0 => "Nobody", 1 => "1 account", ShownRows => $"The first {ShownRows} accounts", var n => $"{n} accounts" };
    public bool HasNoLog => Log.Count == 0;

    [ObservableProperty] private bool _isConfirmingReset;
    [ObservableProperty] private bool _isConfirmingClear;

    private void Remove(AutoModPersonViewModel person, bool all)
    {
        var s = person.Strikes;
        if (all) _mod.ResetStrikes(s.Platform, s.UserId, s.UserName);
        else _mod.RemoveStrike(s.Platform, s.UserId, s.UserName);
        Info = all ? $"{person.Name} has no strikes any more." : $"Took a strike away from {person.Name}.";
        Refresh();
    }

    [RelayCommand]
    private void AskReset() => IsConfirmingReset = true;

    [RelayCommand]
    private void AskClear() => IsConfirmingClear = true;

    [RelayCommand]
    private void Cancel() => (IsConfirmingReset, IsConfirmingClear) = (false, false);

    [RelayCommand]
    private void ResetAll()
    {
        IsConfirmingReset = false;
        _mod.ResetAllStrikes();
        Info = "Nobody has strikes any more.";
        Refresh();
    }

    [RelayCommand]
    private void ClearLog()
    {
        IsConfirmingClear = false;
        _mod.ClearLog();
        Info = "The log is empty.";
        Refresh();
    }

    private async Task UndoAsync(AutoModLogRowViewModel row)
    {
        Info = await _mod.UndoAsync(row.Row.Id);
        Refresh();
    }
}
