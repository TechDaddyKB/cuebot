using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Cuebot.Core.Chat.AutoModeration;
using Cuebot.Core.Commands;

namespace Cuebot.App.ViewModels.Chat;

/// <summary>One rule's card. Every change is saved at once.</summary>
public sealed partial class AutoModRuleViewModel : ObservableObject
{
    private static readonly string[] Boxes = [BuiltInGroups.Vips, BuiltInGroups.Subscribers, BuiltInGroups.Regulars];

    private readonly AutoModService _mod;
    private bool _loading;

    public AutoModRuleViewModel(AutoModViewModel page, AutoModService mod, string id, string name, string hint)
    {
        Page = page;
        _mod = mod;
        (Id, Name, Hint) = (id, name, hint);
        _selectedAction = Actions[0];
        Load(mod.Settings);
    }

    /// <summary>The page the card is on.</summary>
    public AutoModViewModel Page { get; }

    public string Id { get; }
    public string Name { get; }
    public string Hint { get; }
    public string CardId => "automod.rule." + Id;
    public string SwitchName => Name + ": on or off";

    public bool HasWords => Id is AutoModRuleIds.Words or AutoModRuleIds.SevereWords;
    public bool HasSites => Id == AutoModRuleIds.Links;
    public bool HasLimit => Id is AutoModRuleIds.Capitals or AutoModRuleIds.Symbols or AutoModRuleIds.Emotes;
    public bool HasShare => Id is AutoModRuleIds.Capitals or AutoModRuleIds.Symbols;
    public bool HasRepeats => Id == AutoModRuleIds.Repeats;
    public bool HasLength => Id == AutoModRuleIds.Length;
    public bool HasConditions => Id == AutoModRuleIds.WhoMayChat;

    public static IReadOnlyList<AutoModActionChoice> Actions => AutoModText.RuleActions;

    [ObservableProperty] private bool _enabled;
    [ObservableProperty] private string _words = "";
    [ObservableProperty] private bool _catchTricks;
    [ObservableProperty] private string _sites = "";
    [ObservableProperty] private decimal? _limit;
    [ObservableProperty] private bool _isPercent;
    [ObservableProperty] private decimal? _minLength;
    [ObservableProperty] private decimal? _times;
    [ObservableProperty] private decimal? _seconds;
    [ObservableProperty] private decimal? _maxLength;
    [ObservableProperty] private decimal? _accountHours;
    [ObservableProperty] private bool _followersOnly;
    [ObservableProperty] private decimal? _watchMinutes;
    [ObservableProperty] private bool _subscribersOnly;
    [ObservableProperty] private bool _exemptVips;
    [ObservableProperty] private bool _exemptSubscribers;
    [ObservableProperty] private bool _exemptRegulars;
    [ObservableProperty] private string _exemptGroups = "";
    [ObservableProperty] private AutoModActionChoice _selectedAction;
    [ObservableProperty] private decimal? _timeoutSeconds;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private bool _strike;

    public bool IsTimeout => SelectedAction.Value == AutoModAction.Timeout;
    public bool IsBan => SelectedAction.Value == AutoModAction.Ban;

    /// <summary>"Delete the message, and a strike"; "" while it is off, so the card says what it is for.</summary>
    public string Status { get; private set; } = "";

    /// <summary>It is on, but there is nothing it could find.</summary>
    public string Problem { get; private set; } = "";

    public string WordCount { get; private set; } = "";

    public void Load(AutoModSettings settings)
    {
        _loading = true;
        var rule = Pick(settings);
        Enabled = rule.Enabled;
        SelectedAction = Actions.First(a => a.Value == rule.Action);
        TimeoutSeconds = rule.TimeoutSeconds;
        Message = rule.Message;
        Strike = rule.Strike;
        ExemptVips = Has(BuiltInGroups.Vips);
        ExemptSubscribers = Has(BuiltInGroups.Subscribers);
        ExemptRegulars = Has(BuiltInGroups.Regulars);
        ExemptGroups = string.Join(", ", rule.Exempt.Where(g => !Boxes.Contains(g, StringComparer.OrdinalIgnoreCase)));
        switch (rule)
        {
            case WordsRule r: (Words, CatchTricks) = (AutoModText.Text(r.Words), r.CatchTricks); break;
            case LinksRule r: Sites = AutoModText.Text(r.Allowed); break;
            case CountRule r: (Limit, IsPercent, MinLength) = (r.Limit, r.IsPercent, r.MinLength); break;
            case RepeatsRule r: (Times, Seconds) = (r.Times, r.Seconds); break;
            case LengthRule r: MaxLength = r.MaxLength; break;
            case WhoMayChatRule r:
                (AccountHours, FollowersOnly, WatchMinutes, SubscribersOnly) = (r.AccountHours, r.FollowersOnly, r.WatchMinutes, r.SubscribersOnly);
                break;
        }
        _loading = false;
        Describe(rule);

        bool Has(string group) => rule.Exempt.Contains(group, StringComparer.OrdinalIgnoreCase);
    }

    private AutoModRule Pick(AutoModSettings s) => Id switch
    {
        AutoModRuleIds.SevereWords => s.SevereWords,
        AutoModRuleIds.Words => s.Words,
        AutoModRuleIds.Links => s.Links,
        AutoModRuleIds.WhoMayChat => s.WhoMayChat,
        AutoModRuleIds.Repeats => s.Repeats,
        AutoModRuleIds.Length => s.Length,
        AutoModRuleIds.Capitals => s.Capitals,
        AutoModRuleIds.Symbols => s.Symbols,
        _ => s.Emotes,
    };

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_loading || e.PropertyName is nameof(Status) or nameof(Problem) or nameof(WordCount) or nameof(IsTimeout) or nameof(IsBan)) return;
        _mod.UpdateSettings(s => Write(Pick(s)));
        Describe(Pick(_mod.Settings));
    }

    private void Write(AutoModRule rule)
    {
        rule.Enabled = Enabled;
        rule.Action = SelectedAction.Value;
        // An empty box is somebody still typing: the number stays as it was.
        rule.TimeoutSeconds = (int?)TimeoutSeconds ?? rule.TimeoutSeconds;
        rule.Message = Message ?? "";
        rule.Strike = Strike;
        rule.Exempt = [.. Boxes.Where((_, i) => i switch { 0 => ExemptVips, 1 => ExemptSubscribers, _ => ExemptRegulars }), .. AutoModText.Names(ExemptGroups)];
        switch (rule)
        {
            case WordsRule r: (r.Words, r.CatchTricks) = (AutoModText.Lines(Words), CatchTricks); break;
            case LinksRule r: r.Allowed = AutoModText.Lines(Sites); break;
            case CountRule r: (r.Limit, r.IsPercent, r.MinLength) = ((int?)Limit ?? r.Limit, IsPercent, (int?)MinLength ?? r.MinLength); break;
            case RepeatsRule r: (r.Times, r.Seconds) = ((int?)Times ?? r.Times, (int?)Seconds ?? r.Seconds); break;
            case LengthRule r: r.MaxLength = (int?)MaxLength ?? r.MaxLength; break;
            case WhoMayChatRule r:
                r.AccountHours = (int?)AccountHours ?? r.AccountHours;
                r.FollowersOnly = FollowersOnly;
                r.WatchMinutes = (int?)WatchMinutes ?? r.WatchMinutes;
                r.SubscribersOnly = SubscribersOnly;
                break;
        }
    }

    private void Describe(AutoModRule rule)
    {
        Status = !rule.Enabled ? "" : AutoModText.Sentence(AutoModText.Does(rule.Action, rule.TimeoutSeconds) + (rule.Strike ? ", and a strike" : ""));
        Problem = rule switch
        {
            { Enabled: false } => "",
            WordsRule { Words.Count: 0 } => "On, but the list is empty.",
            WhoMayChatRule { AccountHours: 0, FollowersOnly: false, WatchMinutes: 0, SubscribersOnly: false } => "On, but nothing is chosen.",
            _ => "",
        };
        WordCount = rule is WordsRule words ? words.Words.Count == 1 ? "1 word or phrase" : $"{words.Words.Count} words and phrases" : "";
        OnPropertyChanged(nameof(Status));
        OnPropertyChanged(nameof(Problem));
        OnPropertyChanged(nameof(WordCount));
        OnPropertyChanged(nameof(IsTimeout));
        OnPropertyChanged(nameof(IsBan));
    }
}
