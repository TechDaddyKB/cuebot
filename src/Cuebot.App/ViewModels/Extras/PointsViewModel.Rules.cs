using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Commands;
using Cuebot.Core.Points;

namespace Cuebot.App.ViewModels.Extras;

/// <summary>One line of the Ranks card.</summary>
public sealed partial class RankRowViewModel(PointsViewModel page, string name, decimal? amount) : ObservableObject
{
    [ObservableProperty] private string _name = name;
    [ObservableProperty] private decimal? _amount = amount;

    partial void OnNameChanged(string value) => page.SaveRanks();
    partial void OnAmountChanged(decimal? value) => page.SaveRanks();

    [RelayCommand]
    private void Remove()
    {
        page.Ranks.Remove(this);
        page.SaveRanks();
    }
}

/// <summary>The Ranks, Extra points and Automatic reset cards.</summary>
public sealed partial class PointsViewModel
{
    public ObservableCollection<RankRowViewModel> Ranks { get; } = [];

    [ObservableProperty] private string _ranksError = "";
    [ObservableProperty] private string _ranksStatus = "";

    [ObservableProperty] private decimal? _followerExtra;
    [ObservableProperty] private decimal? _subscriberExtra;
    [ObservableProperty] private decimal? _vipExtra;
    [ObservableProperty] private decimal? _moderatorExtra;
    [ObservableProperty] private decimal? _regularExtra;
    [ObservableProperty] private string _groupExtras = "";
    [ObservableProperty] private string _groupExtrasError = "";

    public string ExtrasStatus => _points.GetCurrency(Currency)?.GroupExtras is { Count: var n } ? $"{n} group{(n == 1 ? "" : "s")}" : "Off";

    /// <summary>In the order of <see cref="PointsResetEvery"/>.</summary>
    public static IReadOnlyList<string> ResetChoices { get; } = ["Never", "Every day", "Every week", "Every month", "Every year"];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResetIsOn), nameof(ResetText), nameof(CanTurnOnReset))]
    private int _resetEvery;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ResetText), nameof(CanTurnOnReset))]
    private DateTime? _resetFirst;

    public bool ResetIsOn => ResetEvery > 0;

    private PointsReset? SavedReset => _points.GetCurrency(Currency)?.Reset;

    private DateOnly? PickedFirst => ResetFirst is { } day ? DateOnly.FromDateTime(day) : null;

    /// <summary>The choice on the card is not what is running.</summary>
    public bool CanTurnOnReset => ResetIsOn && !(SavedReset is { Confirmed: true } saved && (int)saved.Every == ResetEvery && saved.First == PickedFirst);

    public string ResetStatus => SavedReset switch
    {
        null => "Never",
        { Next: { } next } => "Next: " + next.ToString("d MMMM yyyy", CultureInfo.InvariantCulture),
        _ => "Waits for your OK",
    };

    public string ResetText
    {
        get
        {
            var picked = new PointsReset { Every = (PointsResetEvery)ResetEvery, First = PickedFirst };
            var next = CanTurnOnReset ? picked.NextAfter(_points.Today) : SavedReset?.Next;
            if (next is not { } day) return "";
            var every = ResetChoices[ResetEvery].ToLowerInvariant();
            var warning = !CanTurnOnReset ? "" : SavedReset?.Next is { } current
                ? $"The old schedule is still on. It resets balances on {current.ToString("d MMMM yyyy", CultureInfo.InvariantCulture)}. Here’s what you’re about to confirm. "
                : "Not on yet. ";
            return warning + $"Everyone's {CurrencyName.Trim()} go back to zero on "
                + $"{day.ToString("dddd d MMMM yyyy", CultureInfo.InvariantCulture)}, and then {every}. Ranks start again too.";
        }
    }

    private void LoadRules(PointsCurrency c)
    {
        Ranks.Clear();
        foreach (var rank in c.Ranks ?? []) Ranks.Add(new RankRowViewModel(this, rank.Name, rank.Amount));
        RanksError = "";
        ShowRankCount(c.Ranks?.Count ?? 0);

        var extras = new Dictionary<string, long>(c.GroupExtras ?? [], StringComparer.OrdinalIgnoreCase);
        FollowerExtra = Take(BuiltInGroups.Followers);
        SubscriberExtra = Take(BuiltInGroups.Subscribers);
        VipExtra = Take(BuiltInGroups.Vips);
        ModeratorExtra = Take(BuiltInGroups.Moderators);
        RegularExtra = Take(BuiltInGroups.Regulars);
        GroupExtras = string.Join(", ", extras.OrderBy(e => e.Key, StringComparer.OrdinalIgnoreCase)
            .Select(e => $"{e.Key}={e.Value.ToString(CultureInfo.InvariantCulture)}"));
        GroupExtrasError = "";
        OnPropertyChanged(nameof(ExtrasStatus));

        ResetEvery = (int)(c.Reset?.Every ?? PointsResetEvery.Never);
        ResetFirst = c.Reset?.First?.ToDateTime(TimeOnly.MinValue);
        RefreshReset();

        decimal Take(string group) => extras.Remove(group, out var amount) ? amount : 0;
    }

    /// <summary>All extras, or null while the text has a mistake (nothing changes then).</summary>
    private Dictionary<string, long>? ReadExtras()
    {
        var result = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var error = "";
        foreach (var part in GroupExtras.Split([',', ';', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var at = part.LastIndexOf('=');
            if (at > 0 && long.TryParse(part[(at + 1)..].Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var amount)) result[part[..at].Trim()] = amount;
            else if (error.Length == 0) error = $"'{part}' is not group=points (e.g. Regulars=2)";
        }
        GroupExtrasError = error;
        if (error.Length > 0) return null;
        foreach (var (group, value) in new[] { (BuiltInGroups.Followers, FollowerExtra), (BuiltInGroups.Subscribers, SubscriberExtra),
                     (BuiltInGroups.Vips, VipExtra), (BuiltInGroups.Moderators, ModeratorExtra), (BuiltInGroups.Regulars, RegularExtra) })
            if (L(value) > 0) result[group] = L(value);
        return result;
    }

    [RelayCommand]
    private void AddRank() => Ranks.Add(new RankRowViewModel(this, "", null));

    /// <summary>Saves the ranks when every line is complete; a line that is still empty is left out.</summary>
    internal void SaveRanks()
    {
        if (_loading) return;
        var rows = Ranks.Where(r => !string.IsNullOrWhiteSpace(r.Name) || r.Amount is not null).ToArray();
        if (rows.FirstOrDefault(r => string.IsNullOrWhiteSpace(r.Name) || r.Amount is null) is { } open)
        {
            RanksError = string.IsNullOrWhiteSpace(open.Name) ? "Give every rank a name." : $"Fill in how many points {open.Name.Trim()} needs.";
            return;
        }
        try
        {
            _points.UpdateCurrency(Currency, c => c.Ranks = rows.Select(r => new PointsRank(r.Name, L(r.Amount))).ToList());
        }
        catch (InvalidOperationException ex)
        {
            RanksError = ex.Message + ".";
            return;
        }
        RanksError = "";
        ShowRankCount(rows.Length);
    }

    private void ShowRankCount(int count) => RanksStatus = count switch { 0 => "None", 1 => "1 rank", _ => $"{count} ranks" };

    partial void OnResetEveryChanged(int value)
    {
        if (_loading || value < 0) return;
        if (value == 0)
        {
            // Turning it off is always safe, so it needs no yes.
            _points.ScheduleReset(Currency, PointsResetEvery.Never);
            ResetFirst = null;
        }
        else
        {
            ResetFirst = new PointsReset { Every = (PointsResetEvery)value }.NextAfter(_points.Today)?.ToDateTime(TimeOnly.MinValue);
        }
        RefreshReset();
    }

    [RelayCommand]
    private void TurnOnReset()
    {
        if (!ResetIsOn) return;
        try { _points.ScheduleReset(Currency, (PointsResetEvery)ResetEvery, PickedFirst); }
        catch (InvalidOperationException ex) { Status = ex.Message; return; }
        ResetFirst = SavedReset?.First?.ToDateTime(TimeOnly.MinValue);
        RefreshReset();
    }

    private void RefreshReset()
    {
        OnPropertyChanged(nameof(ResetText));
        OnPropertyChanged(nameof(ResetStatus));
        OnPropertyChanged(nameof(CanTurnOnReset));
    }
}
