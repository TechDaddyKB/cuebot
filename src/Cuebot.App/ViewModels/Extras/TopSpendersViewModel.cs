using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Spending;

namespace Cuebot.App.ViewModels.Extras;

public sealed class TopSpenderRowViewModel(TopSpender spender, string currency)
{
    public TopSpender Spender => spender;
    public string Rank => spender.Rank.ToString(CultureInfo.InvariantCulture);
    public string User => spender.User;
    public string Platform => spender.Platform;
    public string Total => SpendingText.Money(spender.Total, currency);
    public string Count => spender.Count == 1 ? "1 purchase" : $"{spender.Count} purchases";

    public string Breakdown => string.Join(", ", spender.Breakdown.OrderByDescending(b => b.Value)
        .Select(b => $"{b.Key} {SpendingText.Money(b.Value, currency)}"));
}

/// <summary>Top spenders per stream, day, week, month, year or all time, or for days you pick, per platform, and the spending settings.</summary>
public sealed partial class TopSpendersViewModel : PageViewModel
{
    public const string PageTitle = "Top Spenders";
    public const string AllPlatforms = "All platforms";
    public const string SinceDate = "Since date";
    public const string DateRange = "Date range";
    public static IReadOnlyList<string> Periods { get; } = [.. SpendingPeriods.Choices, SinceDate, DateRange];
    public static IReadOnlyList<DayOfWeek> WeekDays { get; } = [DayOfWeek.Monday, DayOfWeek.Sunday, DayOfWeek.Saturday];

    private readonly SpendingLedger _ledger;
    private bool _loading;

    public TopSpendersViewModel(SpendingLedger ledger, Func<DateTime>? today = null) : base(PageTitle)
    {
        _ledger = ledger;
        var s = ledger.Settings;
        _loading = true;
        Currency = s.Currency;
        BitUsd = (decimal)s.BitUsd;
        KickUsd = (decimal)s.KickUsd;
        JewelUsd = (decimal)s.JewelUsd;
        TwitchTier1Usd = (decimal)s.TwitchTier1Usd;
        TwitchTier2Usd = (decimal)s.TwitchTier2Usd;
        TwitchTier3Usd = (decimal)s.TwitchTier3Usd;
        KickSubscriptionUsd = (decimal)s.KickSubscriptionUsd;
        YouTubeMembershipUsd = (decimal)s.YouTubeMembershipUsd;
        OtherSubscriptionUsd = (decimal)s.OtherSubscriptionUsd;
        IncludeCharity = s.IncludeCharity;
        IgnoredUsers = string.Join(", ", s.IgnoredUsers);
        WeekStart = s.WeekStart;
        _loading = false;
        _now = today ?? (() => DateTime.Today);
        _today = _now();
        ledger.Changed += () => OnUi(() =>
        {
            Refresh();
            ShowHistory();
        });
        Refresh();
        ShowHistory();
    }

    public ObservableCollection<TopSpenderRowViewModel> Rows { get; } = [];
    public ObservableCollection<string> Platforms { get; } = [AllPlatforms];

    [ObservableProperty] private string _period = SpendingPeriods.Choices[0];
    [ObservableProperty] private string _platform = AllPlatforms;

    /// <summary>The first day of <see cref="SinceDate"/> and <see cref="DateRange"/>.</summary>
    [ObservableProperty] private DateTime? _from;

    /// <summary>The last day of <see cref="DateRange"/>, itself included.</summary>
    [ObservableProperty] private DateTime? _to;

    /// <summary>The first day of the other of the two: "since" and "range" each keep their own while Cuebot runs.</summary>
    private DateTime? _otherFrom;

    /// <summary>The last day the calendars offer.</summary>
    [ObservableProperty] private DateTime _today;

    private readonly Func<DateTime> _now;

    /// <summary>Cuebot can stay open for days: a calendar that opens asks what day it is.</summary>
    public void CalendarOpens() => Today = _now();

    /// <summary>Count a viewer's linked accounts (Games &amp; Commands) as one person in "All platforms".</summary>
    [ObservableProperty] private bool _combineLinked;
    [ObservableProperty] private TopSpenderRowViewModel? _selected;
    [ObservableProperty] private string _summary = "";
    [ObservableProperty] private string _ratesText = "";
    [ObservableProperty] private string _currencyError = "";
    [ObservableProperty] private bool _confirmClear;

    [ObservableProperty] private string _currency = "USD";
    [ObservableProperty] private decimal? _bitUsd;
    [ObservableProperty] private decimal? _kickUsd;
    [ObservableProperty] private decimal? _jewelUsd;
    [ObservableProperty] private decimal? _twitchTier1Usd;
    [ObservableProperty] private decimal? _twitchTier2Usd;
    [ObservableProperty] private decimal? _twitchTier3Usd;
    [ObservableProperty] private decimal? _kickSubscriptionUsd;
    [ObservableProperty] private decimal? _youTubeMembershipUsd;
    [ObservableProperty] private decimal? _otherSubscriptionUsd;
    [ObservableProperty] private bool _includeCharity;
    [ObservableProperty] private string _ignoredUsers = "";
    [ObservableProperty] private DayOfWeek _weekStart = DayOfWeek.Monday;

    public bool IsEmpty => Rows.Count == 0;
    public bool HasSelection => Selected is not null && !CombineLinked;
    public bool PicksFrom => Period is SinceDate or DateRange;
    public bool PicksTo => Period == DateRange;

    /// <summary>Which of the two last had <see cref="From"/>.</summary>
    private bool _fromIsRange;

    partial void OnPeriodChanged(string value)
    {
        Today = _now();
        if (PicksFrom)
        {
            _switching = true;
            if (PicksTo != _fromIsRange) (From, _otherFrom) = (_otherFrom, From);
            _fromIsRange = PicksTo;
            // Nothing chosen yet: the last seven days, today included.
            if (PicksTo) To ??= Today;
            From ??= Today.AddDays(-6);
            _switching = false;
            KeepOrder(movedFrom: false);
        }
        OnPropertyChanged(nameof(PicksFrom));
        OnPropertyChanged(nameof(PicksTo));
        Refresh();
    }

    private bool _switching;

    partial void OnFromChanged(DateTime? value)
    {
        if (_switching) return;
        KeepOrder(movedFrom: true);
        if (PicksFrom) Refresh();
    }

    partial void OnToChanged(DateTime? value)
    {
        if (_switching) return;
        KeepOrder(movedFrom: false);
        if (PicksTo) Refresh();
    }

    /// <summary>A range never ends before it starts: the day you just picked stays, the other one follows.</summary>
    private void KeepOrder(bool movedFrom)
    {
        if (!PicksTo || From is not { } from || To is not { } to || from.Date <= to.Date) return;
        if (movedFrom) To = from; else From = to;
    }

    private bool PicksFuture => PicksFrom && (From?.Date > _now() || (PicksTo && To?.Date > _now()));

    /// <summary>The picked days; null when a calendar period is chosen, or a day is missing or still to come.</summary>
    private SpendingDays? Days =>
        !PicksFrom || PicksFuture || From is not { } from ? null
        : !PicksTo ? new SpendingDays(DateOnly.FromDateTime(from))
        : To is { } to ? new SpendingDays(DateOnly.FromDateTime(from), DateOnly.FromDateTime(to)) : null;

    private bool MissesDate => PicksFrom && Days is null;
    partial void OnPlatformChanged(string value) => Refresh();
    partial void OnCombineLinkedChanged(bool value)
    {
        OnPropertyChanged(nameof(HasSelection));
        Refresh();
    }
    partial void OnSelectedChanged(TopSpenderRowViewModel? value) => OnPropertyChanged(nameof(HasSelection));

    partial void OnCurrencyChanged(string value)
    {
        var code = value.Trim().ToUpperInvariant();
        CurrencyError = code.Length == 3 && code.All(char.IsAsciiLetterUpper) ? "" : "Use a three-letter code, like USD, EUR or GBP.";
        if (CurrencyError.Length == 0) Save();
    }

    partial void OnBitUsdChanged(decimal? value) => Save();
    partial void OnKickUsdChanged(decimal? value) => Save();
    partial void OnJewelUsdChanged(decimal? value) => Save();
    partial void OnTwitchTier1UsdChanged(decimal? value) => Save();
    partial void OnTwitchTier2UsdChanged(decimal? value) => Save();
    partial void OnTwitchTier3UsdChanged(decimal? value) => Save();
    partial void OnKickSubscriptionUsdChanged(decimal? value) => Save();
    partial void OnYouTubeMembershipUsdChanged(decimal? value) => Save();
    partial void OnOtherSubscriptionUsdChanged(decimal? value) => Save();
    partial void OnIncludeCharityChanged(bool value) => Save();
    partial void OnIgnoredUsersChanged(string value) => Save();
    partial void OnWeekStartChanged(DayOfWeek value) => Save();

    private void Save()
    {
        if (_loading) return;
        static double Price(decimal? value, double fallback) => value is { } v && v >= 0 ? (double)v : fallback;
        _ledger.UpdateSettings(s =>
        {
            if (CurrencyError.Length == 0) s.Currency = Currency.Trim().ToUpperInvariant();
            s.BitUsd = Price(BitUsd, s.BitUsd);
            s.KickUsd = Price(KickUsd, s.KickUsd);
            s.JewelUsd = Price(JewelUsd, s.JewelUsd);
            s.TwitchTier1Usd = Price(TwitchTier1Usd, s.TwitchTier1Usd);
            s.TwitchTier2Usd = Price(TwitchTier2Usd, s.TwitchTier2Usd);
            s.TwitchTier3Usd = Price(TwitchTier3Usd, s.TwitchTier3Usd);
            s.KickSubscriptionUsd = Price(KickSubscriptionUsd, s.KickSubscriptionUsd);
            s.YouTubeMembershipUsd = Price(YouTubeMembershipUsd, s.YouTubeMembershipUsd);
            s.OtherSubscriptionUsd = Price(OtherSubscriptionUsd, s.OtherSubscriptionUsd);
            s.IncludeCharity = IncludeCharity;
            s.WeekStart = WeekStart;
            s.IgnoredUsers = IgnoredUsers.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(u => u.TrimStart('@')).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        });
    }

    /// <summary>After an import there is history, but no stream yet: an empty page would look like a failed import.</summary>
    private void ShowHistory()
    {
        if (IsEmpty && _ledger.CurrentSession is null && _ledger.Platforms().Any() && Period == SpendingPeriods.Choices[0]) Period = SpendingPeriods.Choices[^1];
    }

    internal void Refresh()
    {
        foreach (var p in _ledger.Platforms())
            if (!Platforms.Contains(p, StringComparer.OrdinalIgnoreCase)) Platforms.Add(p);
        var platform = Platform == AllPlatforms ? "" : Platform;
        var list = Days is { } days ? _ledger.Top(days, platform, 50, CombineLinked)
            : _ledger.Top(SpendingPeriods.Parse(Period), platform, MissesDate ? 0 : 50, CombineLinked);
        var when = Days is { } picked ? Describe(picked) : Describe(SpendingPeriods.Parse(Period));
        Rows.Clear();
        foreach (var s in list.Spenders) Rows.Add(new TopSpenderRowViewModel(s, list.Currency));
        Summary = PicksFuture ? "Choose today or an earlier date." : MissesDate ? "Choose a date."
            : list.Spenders.Count == 0 ? Days is null ? $"Nobody has spent anything {when} yet." : $"Nobody spent anything {when}."
            : $"{list.Spenders.Count} spender(s) {when}, {SpendingText.Money(list.Total, list.Currency)} in all."
              + (list.Pending > 0 ? $" {list.Pending} purchase(s) are waiting for exchange rates." : "");
        var stream = _ledger.CurrentSession;
        RatesText = stream is null
            ? "No stream yet. The exchange rates are fetched and locked when your next stream starts."
            : stream.Rates.Count == 0
                ? $"This stream started {Local(stream.StartedAt)}. Waiting for exchange rates; purchases in other currencies are counted when they arrive."
                : $"This stream started {Local(stream.StartedAt)}. Its exchange rates are locked: {stream.RatesSource}, {stream.RatesDate}.";
        OnPropertyChanged(nameof(IsEmpty));
    }

    private static string Describe(SpendingPeriod period) => period switch
    {
        SpendingPeriod.Stream => "this stream",
        SpendingPeriod.Day => "today",
        SpendingPeriod.Week => "this week",
        SpendingPeriod.Month => "this month",
        SpendingPeriod.Year => "this year",
        _ => "so far",
    };

    private static string Describe(SpendingDays days) =>
        days.To is not { } to ? $"since {Text(days.From)}"
        : to == days.From ? $"on {Text(to)}"
        : $"from {Text(days.From)} to {Text(to)}";

    private static string Text(DateOnly day) => day.ToString("d MMM yyyy", CultureInfo.InvariantCulture);

    private static string Local(DateTimeOffset time) => time.ToLocalTime().ToString("ddd d MMM HH:mm", CultureInfo.InvariantCulture);

    [RelayCommand]
    private void NewStream() => _ledger.StartSession();

    [RelayCommand]
    private void RemoveSelected()
    {
        if (Selected is not { } row || MissesDate) return;   // never fall back to a period nobody chose
        if (Days is { } days) _ledger.RemoveUser(row.Platform, row.User, days);
        else _ledger.RemoveUser(row.Platform, row.User, SpendingPeriods.Parse(Period));
        Selected = null;
    }

    [RelayCommand]
    private void ClearAll()
    {
        if (!ConfirmClear)
        {
            ConfirmClear = true;   // the button asks to be clicked again
            return;
        }
        ConfirmClear = false;
        _ledger.ClearAll();
    }
}
