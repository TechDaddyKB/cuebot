using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Commands;
using Cuebot.Core.Storage;

namespace Cuebot.App.ViewModels;

/// <summary>Stage the whole set so chat never sees half a price or an unfinished access rule.</summary>
public sealed partial class CommandRulesEditor : ObservableObject
{
    private readonly Action<CommandRules?> _save;

    public CommandRulesEditor(CommandRules? rules, Action<CommandRules?> save)
    {
        _save = save;
        var copy = rules is null ? new CommandRules() : Json.Clone(rules);
        IsExpanded = rules is not null;
        OneWinner = copy.Routing is not null;
        Routing = copy.Routing ?? new();
        Personal = Routing.OwnerPlatform is not null || Routing.OwnerId is not null;
        RefundOnFailure = copy.RefundOnFailure;
        Feedback = copy.Feedback ?? new();
        foreach (var rule in copy.Requirements ?? []) Rows.Add(new(this, rule));
    }

    public ObservableCollection<CommandRuleRow> Rows { get; } = [];
    public CommandRouting Routing { get; }
    public CommandFeedback Feedback { get; }
    public bool RefundOnFailure { get; set; }
    public int Scope { get => (int)Feedback.Scope; set { if (value >= 0) Feedback.Scope = (CommandErrorScope)value; } }
    public static IReadOnlyList<string> Scopes { get; } = ["Each rule", "Each command", "Each kind of rule", "All commands", "Stay quiet"];
    public static IReadOnlyList<string> Labels { get; } =
        ["Unsupported rule", "Allowed groups", "Cost in points", "Minimum balance", "Named rank", "Viewer target", "Word after the command", "Cooldown"];
    /// <summary>What can be added. An unsupported rule only comes with a command from elsewhere.</summary>
    public static IReadOnlyList<string> Choices { get; } = Labels.Skip(1).ToArray();
    [ObservableProperty] private int _selection;
    [ObservableProperty] private bool _isExpanded;
    [ObservableProperty] private bool _oneWinner;
    [ObservableProperty] private bool _personal;
    [ObservableProperty] private string _status = "";

    [RelayCommand]
    private void Add()
    {
        if (Selection < 0) return;
        var kind = (RequirementKind)(Selection + 1);
        Rows.Add(new(this, new CommandRequirement { Kind = kind,
            Seconds = kind is RequirementKind.Cooldown or RequirementKind.Viewers ? 30 : 0,
            Amount = kind == RequirementKind.Viewers ? 2 : 0 }));
    }

    [RelayCommand]
    private void Apply()
    {
        if (OneWinner && Personal && (string.IsNullOrWhiteSpace(Routing.OwnerId) || string.IsNullOrWhiteSpace(Routing.OwnerPlatform)))
        {
            Status = "Fill in the viewer's platform and ID.";
            return;
        }
        if (Rows.Count(r => r.IsViewers) > 1)
        {
            Status = "Choose just one viewer target.";
            return;
        }
        if (Rows.Where(r => r.IsArgument && !string.IsNullOrWhiteSpace(r.Rule.Name)).GroupBy(r => r.Rule.Name!.Trim(), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(g => g.Count() > 1) is { } same)
        {
            Status = $"Two words are both named {same.Key}. Give each its own name.";
            return;
        }
        foreach (var row in Rows)
        {
            if (row.Problem() is not { } problem) continue;
            Status = problem;
            return;
        }
        if (OneWinner && !Personal) Routing.OwnerId = Routing.OwnerPlatform = null;
        var result = new CommandRules
        {
            Routing = OneWinner ? Routing : null,
            Requirements = Rows.Count == 0 ? null : Rows.Select(r => r.Rule).ToList(),
            RefundOnFailure = RefundOnFailure,
            Feedback = Json.Same(Feedback, new CommandFeedback()) ? null : Feedback,
        };
        var empty = Json.Same(result, new CommandRules());
        _save(empty ? null : Json.Clone(result));
        Status = empty ? "Extra rules removed." : "Extra rules saved.";
    }
}

public sealed partial class CommandRuleRow(CommandRulesEditor editor, CommandRequirement rule) : ObservableObject
{
    public CommandRequirement Rule { get; } = rule;
    public string Title => Enum.IsDefined(Rule.Kind) ? CommandRulesEditor.Labels[(int)Rule.Kind] : "Unknown rule";
    public string UpName => $"Move {Title} up";
    public string DownName => $"Move {Title} down";
    public string RemoveName => $"Remove {Title}";
    public string ReplyName => $"Reply if {Title} fails";
    public bool IsRoles => Rule.Kind == RequirementKind.Roles;
    public bool IsCost => Rule.Kind == RequirementKind.Cost;
    public bool IsRank => Rule.Kind == RequirementKind.Rank;
    public bool IsViewers => Rule.Kind == RequirementKind.Viewers;
    public bool IsArgument => Rule.Kind == RequirementKind.Argument;
    public bool IsCooldown => Rule.Kind == RequirementKind.Cooldown;
    public bool Unsupported => Rule.Kind == RequirementKind.Unsupported || !Enum.IsDefined(Rule.Kind);
    public bool HasCurrency => IsCost || IsRank || Rule.Kind == RequirementKind.Balance;
    public bool HasAmount => IsViewers || IsCost || Rule.Kind == RequirementKind.Balance;
    public bool HasTime => IsCooldown || IsViewers;
    public bool HasName => IsRank || IsArgument || Unsupported || IsCooldown &&
        Rule.Cooldown is CommandCooldown.Group or CommandCooldown.PersonInGroup;
    public string NameLabel => IsCooldown ? "Shared group name" : IsRank ? "Rank name" :
        IsArgument ? "Variable name, like size for %size%" : "Missing feature";
    public bool HasMaximum => IsCost && Rule.Cost == CommandCost.Range;
    public bool HasWord => IsCost && Rule.Cost != CommandCost.Fixed;
    public string AmountLabel => IsViewers ? "Different viewers" : HasWord ? "Minimum cost" : "Amount";
    public string GroupsText
    {
        get => string.Join('\n', Rule.Groups ?? []);
        set => Rule.Groups = value.ReplaceLineEndings("\n").Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToList();
    }

    public static IReadOnlyList<string> Costs { get; } = ["Fixed amount", "Viewer picks at least", "Viewer picks within a range"];
    public static IReadOnlyList<string> Timers { get; } = ["Whole command", "Each viewer", "Shared group", "Each viewer in a shared group"];
    public static IReadOnlyList<string> Inputs { get; } = ["Text", "Whole number", "Decimal", "Viewer"];
    public static IReadOnlyList<string> Comparisons { get; } = ["At least", "Exactly", "At most"];
    public int Input { get => (int)Rule.Input; set { if (value >= 0) Rule.Input = (CommandInput)value; } }
    public int Comparison { get => (int)Rule.Comparison; set { if (value >= 0) Rule.Comparison = (RankComparison)value; } }
    public int Cost
    {
        get => (int)Rule.Cost;
        set
        {
            if (value < 0) return;
            Rule.Cost = (CommandCost)value;
            OnPropertyChanged(nameof(HasMaximum));
            OnPropertyChanged(nameof(HasWord));
            OnPropertyChanged(nameof(AmountLabel));
        }
    }
    public int Cooldown
    {
        get => (int)Rule.Cooldown;
        set
        {
            if (value < 0) return;
            Rule.Cooldown = (CommandCooldown)value;
            OnPropertyChanged(nameof(HasName));
        }
    }

    internal string? Problem()
    {
        if (IsRoles && Rule.Groups is not { Count: > 0 }) return "Add at least one allowed group.";
        if (HasName && !Unsupported && string.IsNullOrWhiteSpace(Rule.Name)) return $"Fill in the name for {Title}.";
        if (IsViewers && Rule.Amount < 1) return "Choose at least one viewer.";
        if (HasMaximum && Rule.Maximum < Rule.Amount) return "The highest cost must cover the minimum.";
        return null;
    }

    [RelayCommand] private void Remove() => editor.Rows.Remove(this);
    [RelayCommand] private void Up() => Move(-1);
    [RelayCommand] private void Down() => Move(1);
    private void Move(int direction)
    {
        var index = editor.Rows.IndexOf(this);
        var target = index + direction;
        if (index >= 0 && target >= 0 && target < editor.Rows.Count) editor.Rows.Move(index, target);
    }
}
