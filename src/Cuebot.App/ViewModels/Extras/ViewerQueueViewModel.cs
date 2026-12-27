using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Commands;
using Cuebot.Core.Events;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Core.ViewerQueues;

namespace Cuebot.App.ViewModels.Extras;

/// <summary>Somebody waiting. The row stays the same object while they wait, so the keyboard stays on it.</summary>
public sealed partial class QueuedViewerRow(QueuedViewer viewer, ViewerQueueViewModel page) : ObservableObject
{
    public string Id { get; } = viewer.Id;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RowName), nameof(PlayName), nameof(UpName), nameof(DownName), nameof(RemoveName))]
    private string _name = viewer.ShownName;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RowName))]
    private string _detail = Details(viewer);

    private static string Details(QueuedViewer viewer) => $"{AccountLinks.DisplayName(viewer.Platform)} · since {viewer.JoinedAt.ToLocalTime():t}" + (viewer.Input is { Length: > 0 } typed ? $" · {typed}" : "");

    internal void Refresh(QueuedViewer current)
    {
        Name = current.ShownName;
        Detail = Details(current);
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMoveUp), nameof(CanMoveDown), nameof(RowName))]
    private int _position;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanMoveDown))]
    private int _total;

    public bool CanMoveUp => Position > 1;
    public bool CanMoveDown => Position < Total;

    /// <summary>What a screen reader says for the row and its buttons.</summary>
    public string RowName => $"{Position}. {Name}, {Detail}";
    public string PlayName => $"{Name} plays now";
    public string UpName => $"Move {Name} up";
    public string DownName => $"Move {Name} down";
    public string RemoveName => $"Remove {Name}";

    [RelayCommand] private void Play() => page.Play(this);
    [RelayCommand] private void Up() => page.Move(this, QueueMove.Up);
    [RelayCommand] private void Down() => page.Move(this, QueueMove.Down);
    [RelayCommand] private void Remove() => page.Remove(this);
}

/// <summary>The viewers waiting to play along: who is next, the ready-made chat commands, and the rules.</summary>
public sealed partial class ViewerQueueViewModel : PageViewModel
{
    public const string PageTitle = "Viewer queue";

    /// <summary>As many rows as the list shows; the rest is counted under it.</summary>
    internal const int MostRows = 100;
    private const string Everyone = "Everyone";

    private readonly ViewerQueue _queue;
    private bool _busy;

    [ObservableProperty] private string _info = "";
    [ObservableProperty] private string _error = "";

    /// <summary>Who was taken last, here or by a command.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPlaying))]
    private string _playing = "";

    public ViewerQueueViewModel(ViewerQueue queue, CommandStarters starters, EventBus bus) : base(PageTitle)
    {
        _queue = queue;
        Commands = [.. QueueStarters.List.Select(s => new Home.StarterViewModel(s, starters))];
        foreach (var command in Commands) command.Changed += RefreshCommands;
        queue.Changed += () => OnUi(Refresh);
        bus.Subscribe(e =>
        {
            if (e.Type == ViewerQueueEvents.Taken) OnUi(() => ShowTurn(e));
        });
        Refresh();
    }

    public override void OnEntered()
    {
        RefreshCommands();
        OnPropertyChanged(nameof(WhoChoices));   // a group of the streamer's may be new
        OnPropertyChanged(nameof(Who));
    }

    // ---- the line ----

    public ObservableCollection<QueuedViewerRow> Rows { get; } = [];

    /// <summary>After a click moved or removed a row: the row and what to put the keyboard on ("up", "down", "play", "remove"; null row = the main buttons).</summary>
    public event Action<QueuedViewerRow?, string>? FocusWanted;

    public bool IsOpen => _queue.IsOpen;
    public bool IsClosed => !IsOpen;
    public bool HasRows => Rows.Count > 0;
    public bool HasPlaying => Playing.Length > 0;
    public string OpenText => IsOpen ? "Close queue" : "Open queue";
    public string Summary => $"{(IsOpen ? "Open" : "Closed")} · {(_queue.Total is var n && n == 1 ? "1 viewer waits" : $"{n} viewers wait")}";
    public string EmptyText => IsOpen ? "Nobody is waiting yet." : "The queue is closed. Open it, and viewers can join.";
    public string MoreText => _queue.Total > Rows.Count ? $"And {_queue.Total - Rows.Count} more." : "";

    private void Refresh()
    {
        var viewers = _queue.Viewers;
        var shown = viewers.Take(MostRows).ToArray();
        for (var i = 0; i < shown.Length; i++)
        {
            var at = -1;
            for (var j = i; j < Rows.Count; j++)
                if (Rows[j].Id == shown[i].Id) { at = j; break; }
            if (at < 0) Rows.Insert(i, new(shown[i], this));
            else if (at != i) Rows.Move(at, i);
            Rows[i].Refresh(shown[i]);
            Rows[i].Position = i + 1;
            Rows[i].Total = viewers.Count;
        }
        while (Rows.Count > shown.Length) Rows.RemoveAt(Rows.Count - 1);
        Badge = _queue.IsOpen && viewers.Count > 0 ? viewers.Count.ToString(System.Globalization.CultureInfo.CurrentCulture) : "";
        foreach (var name in (string[])[nameof(IsOpen), nameof(IsClosed), nameof(HasRows), nameof(OpenText), nameof(Summary), nameof(EmptyText), nameof(MoreText),
                     nameof(Who), nameof(SubscribersFirst), nameof(MaxSize), nameof(OnePlacePerPerson), nameof(ClearOnStreamStart)])
            OnPropertyChanged(name);
    }

    private void ShowTurn(BotEvent e) =>
        Playing = $"Plays now: {e.Args.GetString("user")} ({e.Args.GetString("platform")})" + (e.Args.GetString("queueInput") is { Length: > 0 } typed ? $" · {typed}" : "");

    [RelayCommand]
    private void OpenOrClose()
    {
        Say(_queue.IsOpen ? "Closed. Nobody else can join; the viewers who wait keep their place." : "Open. Viewers can join now.");
        _queue.SetOpen(!_queue.IsOpen);
    }

    [RelayCommand] private Task Next() => TakeAsync(QueuePick.First);
    [RelayCommand] private Task PickRandom() => TakeAsync(QueuePick.Random);

    private async Task TakeAsync(QueuePick pick)
    {
        var turn = await _queue.TakeAsync(pick);
        Say(turn is null ? "Nobody is waiting." : "");
        if (turn is not null && !HasRows) FocusWanted?.Invoke(null, "play");
    }

    public ConfirmClick EmptyConfirm { get; } = new("Empty queue", "Click again to empty it");

    [RelayCommand]
    private void Empty()
    {
        if (!EmptyConfirm.Confirm())
        {
            Say("Click again within 5 seconds to take everyone out of the queue.");
            return;
        }
        Say(_queue.Clear() == 1 ? "1 viewer was taken out." : "The queue is empty now.");
        FocusWanted?.Invoke(null, "play");
    }

    internal void Play(QueuedViewerRow row) => TakeOut(row, "play", () => _queue.Take(row.Id) is not null);
    internal void Remove(QueuedViewerRow row) => TakeOut(row, "remove", () => _queue.Remove(row.Id));

    private void TakeOut(QueuedViewerRow row, string button, Func<bool> run)
    {
        var at = Rows.IndexOf(row);
        Say(run() ? button == "remove" ? $"{row.Name} was taken out." : "" : $"{row.Name} is not in the queue any more.");
        FocusWanted?.Invoke(Rows.Count == 0 ? null : Rows[Math.Clamp(at, 0, Rows.Count - 1)], button);
    }

    internal void Move(QueuedViewerRow row, QueueMove move)
    {
        var place = _queue.Move(row.Id, move);
        Say(place > 0 ? $"{row.Name} is number {place} now." : $"{row.Name} is not in the queue any more.");
        if (place > 0) FocusWanted?.Invoke(row, move == QueueMove.Up ? row.CanMoveUp ? "up" : "down" : row.CanMoveDown ? "down" : "up");
    }

    private void Say(string info) => (Info, Error) = (info, "");

    // ---- chat commands ----

    /// <summary>!join, !leave, !position and !queue, as ordinary commands the streamer can change afterwards.</summary>
    public IReadOnlyList<Home.StarterViewModel> Commands { get; }

    public string CommandsSummary => Commands.Count(c => c.IsOn) is var on && on == 0 ? "None on yet" : $"On: {string.Join(", ", Commands.Where(c => c.IsOn).Select(c => c.Word))}";

    private void RefreshCommands()
    {
        foreach (var command in Commands) command.Refresh();
        OnPropertyChanged(nameof(CommandsSummary));
    }

    /// <summary>One click: made and switched on. When something else answers the word, it stays off and says so.</summary>
    [RelayCommand]
    private async Task AddCommand(Home.StarterViewModel command)
    {
        if (_busy) return;
        _busy = true;
        try
        {
            await command.UseCommand.ExecuteAsync(null);
            if (!command.IsMade || command.HasError)
            {
                (Info, Error) = ("", command.Error);
                return;
            }
            if (!command.HasWarning && !command.IsOn) await command.EnableCommand.ExecuteAsync(null);
            Say(command.IsOn ? $"{command.Word} is on. You can change what it says on the Chat Commands page." : $"{command.Word} is made, but still off. Read the note next to it first.");
        }
        finally
        {
            _busy = false;
            RefreshCommands();
        }
    }

    // ---- settings ----

    public IReadOnlyList<string> WhoChoices => _queue.Settings.Who is { Length: > 0 } who && !_queue.Groups.Contains(who, StringComparer.OrdinalIgnoreCase)
        ? [Everyone, .. _queue.Groups, who]
        : [Everyone, .. _queue.Groups];

    public string? Who
    {
        get => _queue.Settings.Who is { Length: > 0 } who ? _queue.Groups.FirstOrDefault(g => g.Equals(who, StringComparison.OrdinalIgnoreCase)) ?? who : Everyone;
        set
        {
            if (value is not null && value != Who) _queue.UpdateSettings(s => s.Who = value == Everyone ? "" : value);
        }
    }

    public bool SubscribersFirst
    {
        get => _queue.Settings.SubscribersFirst;
        set => Set(value, SubscribersFirst, s => s.SubscribersFirst = value);
    }

    /// <summary>0 = no limit.</summary>
    public decimal? MaxSize
    {
        get => _queue.Settings.MaxSize;
        set => Set(value, MaxSize, s => s.MaxSize = (int)(value ?? 0));
    }

    public bool OnePlacePerPerson
    {
        get => _queue.Settings.OnePlacePerPerson;
        set => Set(value, OnePlacePerPerson, s => s.OnePlacePerPerson = value);
    }

    public bool ClearOnStreamStart
    {
        get => _queue.Settings.ClearOnStreamStart;
        set => Set(value, ClearOnStreamStart, s => s.ClearOnStreamStart = value);
    }

    private void Set<T>(T value, T old, Action<ViewerQueueSettings> change)
    {
        if (!EqualityComparer<T>.Default.Equals(value, old)) _queue.UpdateSettings(change);
    }
}
