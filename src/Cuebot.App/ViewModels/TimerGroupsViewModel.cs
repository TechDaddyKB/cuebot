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

    [RelayCommand]
    private void AddTimerGroup()
    {
        var names = TimerGroups.Select(g => g.Name.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        (_profile.Profile.TimerGroups ??= []).Add(new TimerGroupDefinition { Name = BundleImporter.UniqueName("Timer group", names) });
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
        Platforms = TimerGroupPlatformViewModel.For(() => definition.Platforms, list => definition.Platforms = list, changed);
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

public sealed partial class TimerGroupMemberViewModel : ObservableObject
{
    private readonly Action _changed;
    private readonly Action<TimerGroupMemberViewModel> _remove;
    private readonly Action<TimerGroupMemberViewModel, int> _move;

    public TimerGroupMemberViewModel(TimerGroupMember definition, Action changed, Action<TimerGroupMemberViewModel> remove,
        Action<TimerGroupMemberViewModel, int> move)
    {
        Definition = definition;
        _changed = changed;
        _remove = remove;
        _move = move;
        Platforms = TimerGroupPlatformViewModel.For(() => definition.Platforms, list => definition.Platforms = list, () =>
        {
            OnPropertyChanged(nameof(PlatformsText));
            changed();
        });
    }

    public TimerGroupMember Definition { get; }
    public bool IsAction => Definition.ActionId.HasValue;
    public IReadOnlyList<TimerGroupPlatformViewModel> Platforms { get; }
    public string PlatformsText => Definition.Platforms is { Count: > 0 } own ? string.Join(", ", own) : "Group's platforms";
    public IReadOnlyList<TimerGroupActionChoice> Actions { get; private set; } = [];

    public TimerGroupActionChoice? SelectedAction
    {
        get => Actions.FirstOrDefault(a => a.Id == Definition.ActionId);
        set
        {
            if (value is null || value.Id == Definition.ActionId) return;
            Definition.ActionId = value.Id;
            OnPropertyChanged();
            _changed();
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
            _changed();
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
            _changed();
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

    [RelayCommand] private void Remove() => _remove(this);
    [RelayCommand] private void MoveUp() => _move(this, -1);
    [RelayCommand] private void MoveDown() => _move(this, 1);
}

public sealed record TimerGroupActionChoice(Guid Id, string Name);

/// <summary>One platform box of a group or of one item. No box ticked is saved as no list.</summary>
public sealed class TimerGroupPlatformViewModel(
    string name, Func<List<string>?> get, Action<List<string>?> set, Action changed) : ObservableObject
{
    public static IReadOnlyList<TimerGroupPlatformViewModel> For(Func<List<string>?> get, Action<List<string>?> set, Action changed) =>
        StreamLiveState.Platforms.Concat(get() ?? []).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(p => new TimerGroupPlatformViewModel(p, get, set, changed)).ToArray();

    public string Name { get; } = name;

    public bool IsSelected
    {
        get => get()?.Contains(Name, StringComparer.OrdinalIgnoreCase) == true;
        set
        {
            if (value == IsSelected) return;
            var list = get()?.Where(p => !string.Equals(p, Name, StringComparison.OrdinalIgnoreCase)).ToList() ?? [];
            if (value) list.Add(Name);
            set(list.Count == 0 ? null : list);
            OnPropertyChanged();
            changed();
        }
    }
}
