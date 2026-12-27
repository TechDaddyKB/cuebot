using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Chat.AutoModeration;

namespace Cuebot.App.ViewModels.Chat;

/// <summary>What the first, second or third strike brings.</summary>
public sealed partial class AutoModLevelViewModel : ObservableObject
{
    private static readonly TimerGroupActionChoice NoAction = new(Guid.Empty, "No action");

    private readonly AutoModService _mod;
    private readonly int _index;
    private bool _loading;

    public AutoModLevelViewModel(AutoModService mod, int index)
    {
        _mod = mod;
        _index = index;
        _selectedAction = Actions[0];
        Load(mod.Settings, []);
    }

    public string Name => _index switch { 0 => "First strike", 1 => "Second strike", _ => "Third strike, and every one after it" };
    public static IReadOnlyList<AutoModActionChoice> Actions => AutoModText.StrikeActions;

    [ObservableProperty] private AutoModActionChoice _selectedAction;
    [ObservableProperty] private decimal? _timeoutSeconds;
    [ObservableProperty] private string _message = "";
    [ObservableProperty] private IReadOnlyList<TimerGroupActionChoice> _runChoices = [NoAction];
    [ObservableProperty] private TimerGroupActionChoice? _selectedRun;

    public bool IsTimeout => SelectedAction.Value == AutoModAction.Timeout;
    public bool IsBan => SelectedAction.Value == AutoModAction.Ban;

    /// <param name="settings">What is saved.</param>
    /// <param name="actions">The profile's actions, by name.</param>
    public void Load(AutoModSettings settings, IReadOnlyList<TimerGroupActionChoice> actions)
    {
        _loading = true;
        var level = settings.Strikes[_index];
        SelectedAction = Actions.First(a => a.Value == level.Action);
        TimeoutSeconds = level.TimeoutSeconds;
        Message = level.Message;
        List<TimerGroupActionChoice> choices = [NoAction, .. actions];
        if (level.ActionId is { } id && choices.All(a => a.Id != id)) choices.Insert(1, new(id, "Missing action"));
        if (!RunChoices.SequenceEqual(choices)) RunChoices = choices;
        SelectedRun = RunChoices.First(a => a.Id == (level.ActionId ?? Guid.Empty));
        _loading = false;
        OnPropertyChanged(nameof(IsTimeout));
        OnPropertyChanged(nameof(IsBan));
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.PropertyName == nameof(SelectedAction))
        {
            OnPropertyChanged(nameof(IsTimeout));
            OnPropertyChanged(nameof(IsBan));
        }
        if (_loading || e.PropertyName is not (nameof(SelectedAction) or nameof(TimeoutSeconds) or nameof(Message) or nameof(SelectedRun))) return;
        _mod.UpdateSettings(s =>
        {
            var level = s.Strikes[_index];
            level.Action = SelectedAction.Value;
            level.TimeoutSeconds = (int?)TimeoutSeconds ?? level.TimeoutSeconds;
            level.Message = Message ?? "";
            // The list has nothing selected for a moment while it is filled.
            if (SelectedRun is { } run) level.ActionId = run.Id == Guid.Empty ? null : run.Id;
        });
    }
}

/// <summary>Somebody with strikes.</summary>
public sealed partial class AutoModPersonViewModel(AutoModStrikes strikes, Action<AutoModPersonViewModel, bool> remove) : ObservableObject
{
    public AutoModStrikes Strikes { get; } = strikes;
    public string Name => $"{(Strikes.UserName.Length > 0 ? Strikes.UserName : Strikes.UserId)} ({Strikes.Platform})";
    public string Count => Strikes.Count == 1 ? "1 strike" : string.Create(CultureInfo.InvariantCulture, $"{Strikes.Count} strikes");
    public string Last => "Last: " + Strikes.Last.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    [RelayCommand]
    private void RemoveOne() => remove(this, false);

    [RelayCommand]
    private void Reset() => remove(this, true);
}

/// <summary>A line of the log.</summary>
public sealed partial class AutoModLogRowViewModel(AutoModViewModel page, AutoModLogRow row, Func<AutoModLogRowViewModel, Task> undo) : ObservableObject
{
    public AutoModViewModel Page { get; } = page;
    public AutoModLogRow Row { get; } = row;
    public string Time => Row.Time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);
    public string Who => $"{(Row.UserName.Length > 0 ? Row.UserName : Row.UserId)} ({Row.Platform})";
    public string Rule => AutoModText.RuleName(Row.Rule);

    /// <summary>What a word was found by is a bad word itself, so it hides with the message.</summary>
    public string Why => Row.Rule is AutoModRuleIds.Words or AutoModRuleIds.SevereWords || Row.Matched.Length == 0 ? Row.Reason : $"{Row.Reason} ({Row.Matched})";
    public string Text => Row.Rule is AutoModRuleIds.Words or AutoModRuleIds.SevereWords && Row.Matched.Length > 0 ? $"{Row.Text}  [{Row.Matched}]" : Row.Text;
    public bool HasText => Text.Length > 0;
    public bool IsWatchOnly => Row.WatchOnly;
    public string Note => Row.Note;
    public bool HasNote => Note.Length > 0;
    public bool CanUndo => !Row.WatchOnly && !Row.Undone && (Row.ModLogId.Length > 0 || Row.Strikes > 0 && !Row.StrikeRemoved);

    /// <summary>"Would delete the message. Strike 1." or "Time out for 1 minute. Strike 2. Undone."</summary>
    public string Outcome
    {
        get
        {
            var does = AutoModText.Does(Row.Action, Row.TimeoutSeconds);
            var text = Row.WatchOnly ? $"Would {does}." : AutoModText.Sentence(does);
            if (Row.Strikes > 0) text += string.Create(CultureInfo.InvariantCulture, $" Strike {Row.Strikes}.");
            return Row.Undone ? text + " Undone." : text;
        }
    }

    [ObservableProperty] private bool _isBusy;

    [RelayCommand(CanExecute = nameof(CanUndo))]
    private async Task Undo()
    {
        IsBusy = true;
        try
        {
            await undo(this);
        }
        finally
        {
            IsBusy = false;
        }
    }
}
