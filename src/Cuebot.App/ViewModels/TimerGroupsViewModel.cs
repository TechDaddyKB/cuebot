using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Actions;
using Cuebot.Core.Chat;
using Cuebot.Core.Transfer;

namespace Cuebot.App.ViewModels;

public sealed partial class TimersViewModel
{
    public ObservableCollection<TimerGroupItemViewModel> TimerGroups { get; } = [];

    public bool TimerGroupsOn
    {
        get => !_profile.Profile.TimerGroupsPaused;
        set
        {
            if (value == TimerGroupsOn) return;
            _profile.Profile.TimerGroupsPaused = !value;
            _profile.NotifyChanged();
        }
    }

    public bool CanAddDefaultGroup => TimerGroups.All(g =>
        !string.Equals(g.Name.Trim(), TimerGroupDefinition.DefaultName, StringComparison.OrdinalIgnoreCase));

    [RelayCommand]
    private void AddDefaultGroup()
    {
        if (CanAddDefaultGroup) AddGroup(TimerGroupDefinition.DefaultName);
    }

    [RelayCommand]
    private void AddTimerGroup()
    {
        var names = TimerGroups.Select(g => g.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        AddGroup(BundleImporter.UniqueName("Timer group", names));
    }

    private void AddGroup(string name)
    {
        (_profile.Profile.TimerGroups ??= []).Add(new TimerGroupDefinition { Name = name });
        _profile.NotifyChanged();
    }

    private void RemoveGroup(TimerGroupDefinition group)
    {
        if (_profile.Profile.TimerGroups is not { } groups || !groups.Remove(group)) return;
        if (groups.Count == 0) _profile.Profile.TimerGroups = null;
        _profile.NotifyChanged();
    }

    private void SyncGroups()
    {
        var groups = _profile.Profile.TimerGroups ?? [];
        for (var i = TimerGroups.Count - 1; i >= 0; i--)
        {
            var editor = TimerGroups[i];
            if (groups.Contains(editor.Definition)) continue;
            if (groups.FirstOrDefault(g => g.Id == editor.Definition.Id) is { } replaced) TimerGroups[i] = WrapGroup(replaced);
            else TimerGroups.RemoveAt(i);
        }
        var wrapped = TimerGroups.Select(g => g.Definition).ToHashSet();
        foreach (var group in groups.Where(g => !wrapped.Contains(g))) TimerGroups.Add(WrapGroup(group));
        var actions = _profile.Snapshot.Actions.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
            .Select(a => new TimerGroupActionChoice(a.Id, a.Name)).ToArray();
        foreach (var group in TimerGroups) group.Refresh(actions);
        OnPropertyChanged(nameof(TimerGroupsOn));
        OnPropertyChanged(nameof(CanAddDefaultGroup));
    }

    private TimerGroupItemViewModel WrapGroup(TimerGroupDefinition group) => new(group, _profile.NotifyChanged, RemoveGroup);
}

public sealed partial class TimerGroupItemViewModel : ObservableObject
{
    private readonly Action _changed;
    private readonly Action<TimerGroupDefinition> _remove;
    private IReadOnlyList<TimerGroupActionChoice> _actions = [];

    public TimerGroupItemViewModel(TimerGroupDefinition definition, Action changed, Action<TimerGroupDefinition> remove)
    {
        Definition = definition;
        _changed = changed;
        _remove = remove;
        Members = new(definition.Members.Select(Wrap));
        Platforms = StreamLiveState.Platforms.Concat(definition.Platforms ?? []).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => new TimerGroupPlatformViewModel(p, definition, changed)).ToArray();
    }

    public TimerGroupDefinition Definition { get; }
    public ObservableCollection<TimerGroupMemberViewModel> Members { get; }
    public IReadOnlyList<TimerGroupPlatformViewModel> Platforms { get; }

    public string Name
    {
        get => Definition.Name;
        set
        {
            if (SetProperty(Definition.Name, value, Definition, static (g, v) => g.Name = v)) _changed();
        }
    }

    public decimal? IntervalSeconds
    {
        get => Definition.IntervalSeconds;
        set
        {
            if (SetProperty(Definition.IntervalSeconds, (int)Math.Clamp(value ?? 1, 1, int.MaxValue),
            Definition, static (g, v) => g.IntervalSeconds = v)) _changed();
        }
    }

    public decimal? MinChatLines
    {
        get => Definition.MinChatLines;
        set
        {
            if (SetProperty(Definition.MinChatLines, (int)Math.Clamp(value ?? 0, 0, int.MaxValue),
            Definition, static (g, v) => g.MinChatLines = v)) _changed();
        }
    }

    public bool Enabled
    {
        get => Definition.Enabled;
        set
        {
            if (SetProperty(Definition.Enabled, value, Definition, static (g, v) => g.Enabled = v)) _changed();
        }
    }

    public bool Shuffle
    {
        get => Definition.Shuffle;
        set
        {
            if (SetProperty(Definition.Shuffle, value, Definition, static (g, v) => g.Shuffle = v)) _changed();
        }
    }

    public bool OnlyWhileLive
    {
        get => Definition.OnlyWhileLive;
        set
        {
            if (SetProperty(Definition.OnlyWhileLive, value, Definition, static (g, v) => g.OnlyWhileLive = v)) _changed();
        }
    }

    // Keep definitions and their editors together when a timer step or a profile import changes the page.
    internal void Refresh(IReadOnlyList<TimerGroupActionChoice> actions)
    {
        if (!_actions.SequenceEqual(actions))
        {
            _actions = actions;
            foreach (var member in Members) member.RefreshActions(actions);
        }
        OnPropertyChanged(nameof(Enabled));
    }

    private TimerGroupMemberViewModel Wrap(TimerGroupMember member) => new(member, _changed, RemoveMember, MoveMember);

    [RelayCommand] private void AddMessage() => Add(new TimerGroupMember { Message = "" });
    [RelayCommand] private void AddAction() => Add(new TimerGroupMember { ActionId = Guid.Empty });
    [RelayCommand] private void Remove() => _remove(Definition);

    private void Add(TimerGroupMember member)
    {
        Definition.Members.Add(member);
        var editor = Wrap(member);
        editor.RefreshActions(_actions);
        Members.Add(editor);
        _changed();
    }

    private void RemoveMember(TimerGroupMemberViewModel member)
    {
        Definition.Members.Remove(member.Definition);
        Members.Remove(member);
        _changed();
    }

    private void MoveMember(TimerGroupMemberViewModel member, int offset)
    {
        var from = Members.IndexOf(member);
        var to = from + offset;
        if (from < 0 || to < 0 || to >= Members.Count) return;
        Definition.Members.RemoveAt(from);
        Definition.Members.Insert(to, member.Definition);
        Members.Move(from, to);
        _changed();
    }
}

public sealed partial class TimerGroupMemberViewModel(
    TimerGroupMember definition, Action changed, Action<TimerGroupMemberViewModel> remove,
    Action<TimerGroupMemberViewModel, int> move) : ObservableObject
{
    public TimerGroupMember Definition { get; } = definition;
    public bool IsAction => Definition.ActionId.HasValue;
    public IReadOnlyList<TimerGroupActionChoice> Actions { get; private set; } = [];

    public TimerGroupActionChoice? SelectedAction
    {
        get => Actions.FirstOrDefault(a => a.Id == Definition.ActionId);
        set
        {
            if (value is null || value.Id == Definition.ActionId) return;
            Definition.ActionId = value.Id;
            OnPropertyChanged();
            changed();
        }
    }

    public string Message
    {
        get => Definition.Message ?? "";
        set
        {
            if (Definition.Message == value) return;
            Definition.Message = value;
            OnPropertyChanged();
            changed();
        }
    }

    public bool Enabled
    {
        get => Definition.Enabled;
        set
        {
            if (Definition.Enabled == value) return;
            Definition.Enabled = value;
            OnPropertyChanged();
            changed();
        }
    }

    internal void RefreshActions(IReadOnlyList<TimerGroupActionChoice> actions)
    {
        if (!IsAction) return;
        Actions = Definition.ActionId is { } id && id != Guid.Empty && actions.All(a => a.Id != id)
            ? [new(id, "Missing action"), .. actions]
            : actions;
        OnPropertyChanged(nameof(Actions));
        OnPropertyChanged(nameof(SelectedAction));
    }

    [RelayCommand] private void Remove() => remove(this);
    [RelayCommand] private void MoveUp() => move(this, -1);
    [RelayCommand] private void MoveDown() => move(this, 1);
}

public sealed record TimerGroupActionChoice(Guid Id, string Name);

public sealed class TimerGroupPlatformViewModel(string name, TimerGroupDefinition definition, Action changed) : ObservableObject
{
    public string Name { get; } = name;

    public bool IsSelected
    {
        get => definition.Platforms?.Contains(Name, StringComparer.OrdinalIgnoreCase) == true;
        set
        {
            if (value == IsSelected) return;
            if (value) (definition.Platforms ??= []).Add(Name);
            else
            {
                definition.Platforms?.RemoveAll(p => string.Equals(p, Name, StringComparison.OrdinalIgnoreCase));
                if (definition.Platforms?.Count == 0) definition.Platforms = null;
            }
            OnPropertyChanged();
            changed();
        }
    }
}
