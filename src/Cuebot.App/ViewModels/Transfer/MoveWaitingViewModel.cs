using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;

namespace Cuebot.App.ViewModels.Transfer;

/// <summary>A viewer of the other bot who waits, and what they own.</summary>
public sealed class MoveWaitingRow
{
    public MoveWaitingRow(WaitingViewer viewer, Action<MoveWaitingRow> give, Action<MoveWaitingRow> leaveOut)
    {
        Viewer = viewer;
        Name = viewer.Accounts.Count == 0 ? "Unknown viewer" : string.Join(", ", viewer.Accounts.Select(Say));
        var owns = viewer.Points.Where(p => p.Value != 0).Select(p => $"{p.Value.ToString("N0", CultureInfo.CurrentCulture)} {p.Key}").ToList();
        if (viewer.Minutes > 0) owns.Add(WatchTimeText.Readable(viewer.Minutes));
        if (viewer.Title.Length + viewer.Note.Length > 0) owns.Add("your note");
        if (viewer.Strikes > 0) owns.Add(viewer.Strikes == 1 ? "1 strike" : $"{viewer.Strikes.ToString("N0", CultureInfo.CurrentCulture)} strikes");
        if (viewer.HasWelcome) owns.Add("own welcome");
        Owns = viewer.OnlyALink ? "Has their points already. Only the link to this account waits." : owns.Count == 0 ? "No points or watch time" : string.Join(" · ", owns);
        Why = ImportedViewers.WhyWaiting(viewer.Reason);
        GiveCommand = new RelayCommand(() => give(this));
        LeaveOutCommand = new RelayCommand(() => leaveOut(this));
    }

    public WaitingViewer Viewer { get; }
    public string Name { get; }
    public string Owns { get; }
    public string Why { get; }

    /// <summary>With only a link there is nothing to give.</summary>
    public bool CanGive => !Viewer.OnlyALink;
    public string Spoken => $"{Name}. {Owns}. {Why}";
    public string GiveSpoken => $"Give what {Name} has to a viewer in Cuebot";
    public string LeaveOutSpoken => $"Leave out {Name}";
    public IRelayCommand GiveCommand { get; }
    public IRelayCommand LeaveOutCommand { get; }

    internal static string Say(ViewerRef account) => $"{(account.UserName.Length > 0 ? account.UserName : account.UserId)} ({AccountLinks.DisplayName(account.Platform)})";
}

/// <summary>Somebody Cuebot knows, to give the things of a waiting viewer to.</summary>
public sealed class MoveViewerMatch(UserRecord user, Action<ViewerRef> choose)
{
    public ViewerRef Account { get; } = new(user.Platform, user.UserId, user.UserName);
    public string Name { get; } = MoveWaitingRow.Say(new(user.Platform, user.UserId, user.DisplayName.Length > 0 ? user.DisplayName : user.UserName));
    public string Seen { get; } = $"Last seen {user.LastSeen.ToLocalTime().ToString("d", CultureInfo.CurrentCulture)}";
    public string Spoken => $"Choose {Name}. {Seen}";
    public IRelayCommand ChooseCommand => new RelayCommand(() => choose(Account));
}

/// <summary>The viewers who wait for a match: search them, give what they have to a viewer, ask YouTube again, or leave them out.</summary>
public sealed class MoveWaitingViewModel : ObservableObject, IAsyncDisposable
{
    public const int PageSize = 50;
    private const int MostMatches = 20;

    private readonly ImportedViewers _viewers;
    private readonly UserRegistry _users;
    private readonly CancellationTokenSource _closing = new();
    private int _asked, _matchesAsked, _page, _total, _posted;
    private Task _reading = Task.CompletedTask;
    private string _search = "", _message = "", _viewerSearch = "";
    private MoveWaitingRow? _giving;
    private MoveConfirm? _confirm;
    private bool _isShown;

    public MoveWaitingViewModel(ImportedViewers viewers, UserRegistry users)
    {
        (_viewers, _users) = (viewers, users);
        NextCommand = new AsyncRelayCommand(() => GoAsync(_page + 1), () => HasNext);
        PreviousCommand = new AsyncRelayCommand(() => GoAsync(_page - 1), () => _page > 0);
        CheckCommand = new AsyncRelayCommand(CheckAsync, () => !Work.IsOn);
        StopGivingCommand = new RelayCommand(() => Giving = null);
        CloseCommand = new RelayCommand(Close);
        Work.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(MoveWork.IsOn)) Raise(); };
        viewers.Changed += OnChanged;
    }

    public MoveWork Work { get; } = new();

    public bool IsShown
    {
        get => _isShown;
        private set => SetProperty(ref _isShown, value);
    }

    public string Search
    {
        get => _search;
        set
        {
            if (!SetProperty(ref _search, value ?? "")) return;
            _page = 0;
            _ = RefreshAsync();
        }
    }

    public IReadOnlyList<MoveWaitingRow> Rows { get; private set; } = [];
    public string PageText { get; private set; } = "";
    public bool HasNext => (_page + 1) * PageSize < _total;
    public bool HasPages => _total > PageSize;

    /// <summary>What happened last.</summary>
    public string Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    public MoveConfirm? Confirm
    {
        get => _confirm;
        private set
        {
            if (SetProperty(ref _confirm, value)) Raise();
        }
    }

    public bool HasConfirm => Confirm is not null;

    /// <summary>Whose things are given now; null while the list is shown.</summary>
    public MoveWaitingRow? Giving
    {
        get => _giving;
        private set
        {
            if (!SetProperty(ref _giving, value)) return;
            Matches = [];
            _viewerSearch = "";
            OnPropertyChanged(nameof(ViewerSearch));
            OnPropertyChanged(nameof(Matches));
            Raise();
            if (value is not null) _ = FindAsync();
        }
    }

    public bool IsGiving => Giving is not null && Confirm is null && !Work.IsOn;
    public bool ShowsList => Giving is null && Confirm is null && !Work.IsOn;
    public string GivingTitle => Giving is { } row ? $"Who is {row.Name} in Cuebot?" : "";
    public string GivingOwns => Giving?.Owns ?? "";

    /// <summary>A part of the name of the viewer who gets it.</summary>
    public string ViewerSearch
    {
        get => _viewerSearch;
        set
        {
            if (SetProperty(ref _viewerSearch, value ?? "")) _ = FindAsync();
        }
    }

    public IReadOnlyList<MoveViewerMatch> Matches { get; private set; } = [];
    public string MatchesText { get; private set; } = "";

    public IAsyncRelayCommand NextCommand { get; }
    public IAsyncRelayCommand PreviousCommand { get; }
    public IAsyncRelayCommand CheckCommand { get; }
    public IRelayCommand StopGivingCommand { get; }
    public IRelayCommand CloseCommand { get; }

    public Task OpenAsync()
    {
        (_page, _search, Message, Giving, Confirm) = (0, "", "", null, null);
        OnPropertyChanged(nameof(Search));
        IsShown = true;
        return RefreshAsync();
    }

    public void Close()
    {
        (Giving, Confirm) = (null, null);
        IsShown = false;
    }

    private Task GoAsync(int page)
    {
        _page = Math.Max(0, page);
        return RefreshAsync();
    }

    /// <summary>Reads the list again. The latest call wins, and every caller waits for it.</summary>
    public Task RefreshAsync() => _reading = ReadAsync();

    internal Task Reading => _reading;

    private async Task ReadAsync()
    {
        var turn = ++_asked;
        var (search, page) = (_search, _page);
        var (found, total) = await Task.Run(() =>
        {
            var result = _viewers.FindWaiting(search, page * PageSize, PageSize);
            // The last ones of the last page are gone.
            return result.Viewers.Count == 0 && result.Total > 0 ? _viewers.FindWaiting(search, (page = (result.Total - 1) / PageSize) * PageSize, PageSize) : result;
        });
        if (turn != _asked)
        {
            await _reading;
            return;
        }
        (_page, _total) = (page, total);
        Rows = [.. found.Select(v => new MoveWaitingRow(v, r => Giving = r, AskToLeaveOut))];
        PageText = total == 0 ? search.Trim().Length > 0 ? "Nobody here fits your search." : "Nobody waits. Everybody has their points."
            : total == 1 ? "1 viewer" : $"{(page * PageSize + 1).ToString("N0", CultureInfo.CurrentCulture)}–{(page * PageSize + found.Count).ToString("N0", CultureInfo.CurrentCulture)} of {total.ToString("N0", CultureInfo.CurrentCulture)} viewers";
        OnPropertyChanged(nameof(Rows));
        OnPropertyChanged(nameof(PageText));
        OnPropertyChanged(nameof(HasPages));
        Raise();
    }

    private async Task FindAsync()
    {
        var turn = ++_matchesAsked;
        var search = _viewerSearch.Trim().TrimStart('@');
        var found = search.Length == 0 ? [] : await Task.Run(() => _users.All()
            .Where(u => u.UserId.Length > 0 && !u.IsBotAccount && (u.UserName.Contains(search, StringComparison.OrdinalIgnoreCase) || u.DisplayName.Contains(search, StringComparison.OrdinalIgnoreCase)))
            .OrderByDescending(u => u.UserName.Equals(search, StringComparison.OrdinalIgnoreCase)).ThenByDescending(u => u.LastSeen).Take(MostMatches + 1).ToList());
        if (turn != _matchesAsked) return;
        Matches = [.. found.Take(MostMatches).Select(u => new MoveViewerMatch(u, AskToGive))];
        MatchesText = search.Length == 0 ? "Type a part of their name." : found.Count == 0 ? "Cuebot knows nobody with that name. Ask them to write something in your chat, then search again."
            : found.Count > MostMatches ? $"The first {MostMatches}. Type more of the name to see fewer." : "";
        OnPropertyChanged(nameof(Matches));
        OnPropertyChanged(nameof(MatchesText));
    }

    private void AskToGive(ViewerRef account)
    {
        if (Giving is not { } row) return;
        Confirm = new($"Give this to {MoveWaitingRow.Say(account)}?",
            [$"{MoveWaitingRow.Say(account)} gets: {row.Owns}.", "It is added to what they have now. A later import knows them too.", "You can give it only once, so be sure that it is the same person."],
            "Give it", () => Confirm = null, () => GiveAsync(row, account));
    }

    private async Task GiveAsync(MoveWaitingRow row, ViewerRef account)
    {
        var given = await TryAsync(() => _viewers.GiveAsync(row.Viewer, account));
        Giving = null;
        if (given is not null) Message = given == true ? $"{MoveWaitingRow.Say(account)} has it now." : "That did not work: this viewer no longer waits, or the account cannot get it. The list is up to date now.";
        await RefreshAsync();
    }

    private void AskToLeaveOut(MoveWaitingRow row) => Confirm = new($"Leave out {row.Name}?",
        [$"What they had in the other bot is deleted here: {row.Owns}.", "A later import does not bring it back. This cannot be undone."],
        "Leave out", () => Confirm = null, async () =>
        {
            var left = await TryAsync(() => _viewers.LeaveOutAsync(row.Viewer));
            if (left is not null) Message = left == true ? $"{row.Name} was left out." : "This viewer no longer waits.";
            await RefreshAsync();
        });

    private async Task<bool?> TryAsync(Func<Task<bool>> change)
    {
        bool? done = null;
        try
        {
            await Work.RunAsync("Saving", "", false, async (_, _) => done = await change().ConfigureAwait(false));
        }
        catch (ImportFailedException ex)
        {
            Message = ex.Message;
        }
        catch (Exception ex) when (ex is ImportStaleException or ImportProfileChangedException)
        {
            Message = "Your profile changed. Open the waiting list again.";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Message = "Cuebot could not save that, so nothing was changed. Check that the disk has free space, then try again.";
        }
        return done;
    }

    private async Task CheckAsync()
    {
        ViewerCheckResult? result = null;
        try
        {
            await Work.RunAsync("Asking YouTube about waiting viewers", "Cuebot sends only their channel IDs. Whoever YouTube knows gets their points now.", true,
                async (_, cancel) => result = await _viewers.CheckWaitingAsync(cancel).ConfigureAwait(false));
        }
        catch (OperationCanceledException)
        {
            Message = "Stopped. The others keep waiting.";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            Message = "Cuebot could not ask YouTube now. It tries again by itself.";
        }
        if (result is not null) Message = MoveImportViewModel.Say(result);
        await RefreshAsync();
    }

    // Many viewers can turn up at once: one refresh for all of them.
    private void OnChanged()
    {
        if (_closing.IsCancellationRequested || Interlocked.Exchange(ref _posted, 1) != 0) return;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            Volatile.Write(ref _posted, 0);
            if (IsShown) _ = RefreshAsync();
        }, Avalonia.Threading.DispatcherPriority.Background);
    }

    private void Raise()
    {
        foreach (var name in new[] { nameof(HasConfirm), nameof(IsGiving), nameof(ShowsList), nameof(GivingTitle), nameof(GivingOwns), nameof(HasNext) }) OnPropertyChanged(name);
        NextCommand.NotifyCanExecuteChanged();
        PreviousCommand.NotifyCanExecuteChanged();
        CheckCommand.NotifyCanExecuteChanged();
    }

    public async ValueTask DisposeAsync()
    {
        _viewers.Changed -= OnChanged;
        _closing.Cancel();
        await Work.CloseAsync().ConfigureAwait(false);
    }
}
