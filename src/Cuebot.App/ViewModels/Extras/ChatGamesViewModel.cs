using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Actions;
using Cuebot.Core.ChatGames;
using Cuebot.Core.Commands;
using Cuebot.Core.Points;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer;

namespace Cuebot.App.ViewModels.Extras;

public sealed partial class ChatGamesViewModel : PageViewModel
{
    public const string PageTitle = "Chat games";
    private readonly ProfileService _profile;
    private readonly PointsService _points;
    private readonly RoundCoordinator _rounds;
    public ChatGamesViewModel(ProfileService profile, PointsService points, RoundCoordinator rounds) : base(PageTitle)
    {
        (_profile, _points, _rounds) = (profile, points, rounds);
        Refresh();
        profile.Changed += () => OnUi(Refresh);
        rounds.Changed += () => OnUi(RefreshRound);
    }

    public static ChatGameKind[] Templates { get; } = Enum.GetValues<ChatGameKind>();
    public static BetStyle[] Bets { get; } = Enum.GetValues<BetStyle>();
    public static Opponents[] Targets { get; } = Enum.GetValues<Opponents>();
    public static ChatPermission[] Roles { get; } = [ChatPermission.Everyone, ChatPermission.Subscriber, ChatPermission.Vip, ChatPermission.Moderator];
    public static string[] Platforms { get; } = ["Every platform", "twitch", "youtube", "kick", "rumble"];
    public string[] Currencies => _points.Currencies.Select(c => c.VariableName).ToArray();
    public ConfirmClick RemoveConfirm { get; } = new("Remove", "Remove game?");
    public ConfirmClick CancelConfirm { get; } = new("Refund bets", "Cancel and refund?");
    public ConfirmClick CloseConfirm { get; } = new("Close now", "Finish round?");
    [ObservableProperty] private ChatGameKind _template;
    [ObservableProperty] private ChatGame[] _games = [];
    [ObservableProperty] private ChatGame? _selected;
    [ObservableProperty] private ChatGame? _draft;
    [ObservableProperty] private ChatPermission _role;
    [ObservableProperty] private string _error = "";
    [ObservableProperty] private string _info = "";
    [ObservableProperty] private string _average = "";
    [ObservableProperty] private string _roundInfo = "";
    [ObservableProperty] private GameResultRow[] _results = [];
    [ObservableProperty] private GameHookRow[] _hooks = [];
    private Guid? _round;

    private readonly ChatGame _blank = new();
    public ChatGame Editor => Draft ?? _blank;
    public bool Editing => Draft is not null;
    public bool Slots => Draft?.Kind == ChatGameKind.Slots;
    public bool Heist => Draft?.Kind == ChatGameKind.Heist;
    public bool Steal => Draft?.Kind == ChatGameKind.Steal;
    public bool Timed => Heist || Draft?.Kind == ChatGameKind.Duel;
    public bool CanAddResult => Slots || Draft?.Kind == ChatGameKind.Spin;
    public bool Running => _round is not null;
    public string Platform
    {
        get => Draft?.Platform is { Length: > 0 } p ? p : Platforms[0];
        set { if (Draft is not null && value is not null) Draft.Platform = value == Platforms[0] ? "" : value; }
    }
    public string Symbols
    {
        get => string.Join(' ', Draft?.Symbols ?? []);
        set { if (Draft is not null) { Draft.Symbols = GameResultRow.Split(value); Calculate(); } }
    }
    public string Tip => Draft?.Kind switch
    {
        ChatGameKind.Duel => "A recent speaker must accept with the same command. The winner takes both bets.",
        ChatGameKind.Steal => "Choose a recent speaker. A win takes the same amount from them. A loss costs only your bet.",
        ChatGameKind.Slots => "Each reel picks a symbol independently. The first match wins. The last row covers every miss.",
        ChatGameKind.Heist => "Each player gets a separate roll. Only the opening and the crew result go to chat. Player actions still run.",
        _ => "Each spin picks one result. A return of 2 pays back 100 for a bet of 50. A return of 0 loses the bet.",
    };

    private void Refresh()
    {
        if (Games.SequenceEqual(_profile.Profile.ChatGames ?? [])) return;
        var id = Draft?.Id;
        Games = [.. _profile.Profile.ChatGames ?? []];
        Selected = Games.FirstOrDefault(g => g.Id == id) ?? Games.FirstOrDefault();
    }

    public override void OnEntered()
    {
        OnPropertyChanged(nameof(Currencies));
        RefreshRound();
        Rows();
    }

    partial void OnSelectedChanged(ChatGame? value)
    {
        if (value is not null) Edit(Json.Clone(value));
    }

    private void Edit(ChatGame? game)
    {
        Draft = game;
        Error = Info = "";
        foreach (var name in new[] { nameof(Editor), nameof(Editing), nameof(Slots), nameof(Heist), nameof(Steal), nameof(Timed),
                     nameof(CanAddResult), nameof(Tip), nameof(Platform), nameof(Symbols) }) OnPropertyChanged(name);
        Rows();
        RefreshRound();
    }

    private void RefreshRound()
    {
        var status = Draft is null ? null : _rounds.Status(Draft.Id);
        _round = status?.Id;
        RoundInfo = status is null ? "" : FormattableString.Invariant($"{status.Players} playing · {status.Held} held · ends at {status.EndsAt.ToLocalTime():HH:mm:ss}");
        OnPropertyChanged(nameof(Running));
    }

    partial void OnRoleChanged(ChatPermission value) => Rows();

    private void Rows()
    {
        if (Draft is not { } g) return;
        var actions = _profile.Snapshot.Actions;
        Results = g.Outcomes.Select((o, i) => new GameResultRow(o, Role, actions, Calculate, Slots && i < g.Outcomes.Count - 1,
            !Slots, !g.Versus, Heist && i == 0, CanAddResult && g.Outcomes.Count > 2 && (!Slots || i < g.Outcomes.Count - 1),
            () => { g.Outcomes.Remove(o); Rows(); })).ToArray();
        var hooks = new List<GameHookRow>();
        if (Timed)
        {
            hooks.Add(new("Round opens", g.Started, actions));
            hooks.Add(new("Bets returned", g.Refunded, actions));
        }
        if (Heist)
        {
            hooks.Add(new("Player joins", g.Joined, actions, false));
            var labels = new[] { "No winners", "Up to a third", "Up to two thirds", "Over two thirds", "All won" };
            hooks.AddRange(g.CrewResults.Select((r, i) => new GameHookRow(labels[i], r, actions)));
        }
        Hooks = [.. hooks];
        Calculate();
    }

    private void Calculate()
    {
        if (Draft is not { } g) return;
        Average = g.Problem() ?? FormattableString.Invariant($"Average back for {Role}: {GameRules.AveragePercent(g, Role):0.##}% before rounding and limits");
    }

    [RelayCommand]
    private void Add()
    {
        var game = ChatGame.Template(Template);
        game.Currency = _points.VariableName;
        game.Name = BundleImporter.UniqueName(game.Name, Games.Select(g => g.Name).ToHashSet(StringComparer.OrdinalIgnoreCase));
        Selected = null;
        Edit(game);
    }

    [RelayCommand]
    private void AddResult()
    {
        if (Draft is not { } g || !CanAddResult || g.Outcomes.Count >= 32) return;
        var row = Json.Clone(g.Outcomes[0]);
        row.Name = BundleImporter.UniqueName("New result", g.Outcomes.Select(o => o.Name).ToHashSet(StringComparer.OrdinalIgnoreCase));
        row.Reply.ActionId = null;
        foreach (var rate in row.Rates.Values) rate.Chance = 0;
        g.Outcomes.Insert(g.Outcomes.Count - 1, row);
        Rows();
    }

    [RelayCommand]
    private void TryGame()
    {
        if (Draft is not { } g) return;
        Error = g.Problem() ?? "";
        Info = "";
        Calculate();
        if (Error.Length > 0) return;
        var stake = g.Bet == BetStyle.Fixed ? g.Minimum : Math.Clamp(50L, g.Minimum, g.Maximum);
        var back = new GameRules().TryThousand(g, Role, stake);
        Info = FormattableString.Invariant($"1,000 test bets of {stake} for {Role} returned {back:0.##} each on average. No points changed.");
    }

    [RelayCommand]
    private void Save()
    {
        if (Draft is not { } g) return;
        g.Name = g.Name.Trim();
        g.Command = g.Command.Trim();
        Info = "";
        Error = g.Problem() ?? _rounds.Conflict(g) ?? (!Currencies.Contains(g.Currency) ? "Choose an existing points currency." :
            g.Replies().Any(r => r.ActionId is Guid id && _profile.Snapshot.FindAction(id) is null) ? "Choose a replacement for the missing action." : "");
        if (Error.Length > 0) return;
        var games = _profile.Profile.ChatGames ??= [];
        var i = games.FindIndex(x => x.Id == g.Id);
        if (i < 0) games.Add(Json.Clone(g));
        else games[i] = Json.Clone(g);
        _profile.NotifyChanged();
        Info = g.Enabled ? $"Saved. Chat can play with {g.Command}." : "Saved. Turn the game on and save to let chat play.";
    }

    [RelayCommand]
    private void Remove()
    {
        if (Draft is not { } g || !RemoveConfirm.Confirm(g.Id.ToString())) return;
        _profile.Profile.ChatGames?.RemoveAll(x => x.Id == g.Id);
        if (_profile.Profile.ChatGames?.Count == 0) _profile.Profile.ChatGames = null;
        Edit(null);
        _profile.NotifyChanged();
        if (Games.Length > 0) Edit(Json.Clone(Games[0]));
    }

    [RelayCommand] private void Close() => End(false);
    [RelayCommand] private void Cancel() => End(true);

    private void End(bool cancel)
    {
        if (Draft is not { } g || _round is not { } id || !(cancel ? CancelConfirm : CloseConfirm).Confirm(id.ToString())) return;
        try { _rounds.Close(g.Id, id, cancel); }
        catch (InvalidOperationException ex) { Error = ex.Message; }
    }
}

public sealed record ActionOption(Guid? Id, string Name)
{
    public override string ToString() => Name;
}

public class GameHookRow(string label, GameReply reply, IReadOnlyList<ActionDefinition> actions, bool speaks = true)
{
    public bool Speaks => speaks;
    public string Label => label;
    public GameReply Reply => reply;
    public ActionOption[] Choices { get; } = [new(null, "No action"), .. actions.Select(a => new ActionOption(a.Id, a.Name))];
    public ActionOption? Selected
    {
        get => Choices.FirstOrDefault(a => a.Id == reply.ActionId);
        set { if (value is not null) reply.ActionId = value.Id; }
    }
}

public sealed class GameResultRow(GameOutcome row, ChatPermission role, IReadOnlyList<ActionDefinition> actions, Action changed,
    bool pattern, bool chance, bool editable, bool variable, bool removable, Action remove) : GameHookRow(row.Name, row.Reply, actions)
{
    public GameOutcome Row => row;
    public GameRate Rate => row.Rates[role];
    public bool Pattern => pattern;
    public bool ChanceShown => chance;
    public bool Editable => editable;
    public bool Variable => variable;
    public bool Removable => removable;
    public RelayCommand RemoveCommand { get; } = new(remove);
    public int Chance { get => Rate.Chance; set { Rate.Chance = value; changed(); } }
    public decimal Return { get => Rate.Return; set { Rate.Return = value; changed(); } }
    public string Symbols { get => string.Join(' ', row.Symbols); set { row.Symbols = Split(value); changed(); } }
    public bool AnyOrder { get => row.AnyOrder; set { row.AnyOrder = value; changed(); } }
    internal static string[] Split(string value) => value.Split(' ', StringSplitOptions.RemoveEmptyEntries);
}
