using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.App.ViewModels.Transfer;

/// <summary>Something the page does that takes a while: one at a time, with progress, and with a way to stop it when that is possible.</summary>
public sealed class MoveWork : ObservableObject
{
    private readonly CancellationTokenSource _closing = new();
    private CancellationTokenSource? _cancel;
    private string _title = "", _text = "", _hint = "";
    private double _percent;
    private bool _isOn, _isKnown, _canCancel;

    public MoveWork() => CancelCommand = new RelayCommand(() =>
    {
        _cancel?.Cancel();
        CanCancel = false;
        Text = "Stopping…";
    });

    public bool IsOn
    {
        get => _isOn;
        private set => SetProperty(ref _isOn, value);
    }

    public string Title
    {
        get => _title;
        private set => SetProperty(ref _title, value);
    }

    public string Text
    {
        get => _text;
        private set => SetProperty(ref _text, value);
    }

    public string Hint
    {
        get => _hint;
        private set => SetProperty(ref _hint, value);
    }

    public double Percent
    {
        get => _percent;
        private set => SetProperty(ref _percent, value);
    }

    public bool IsKnown
    {
        get => _isKnown;
        private set => SetProperty(ref _isKnown, value);
    }

    public bool CanCancel
    {
        get => _canCancel;
        private set => SetProperty(ref _canCancel, value);
    }

    public IRelayCommand CancelCommand { get; }

    /// <summary>Done when the work of now is. Never fails.</summary>
    internal Task Running { get; private set; } = Task.CompletedTask;

    /// <summary>
    /// Does <paramref name="work"/> away from the UI thread. False, with nothing done, while something else runs or Cuebot closes.
    /// What it throws comes back to the caller.
    /// </summary>
    internal async Task<bool> RunAsync(string title, string hint, bool canCancel, Func<IProgress<ProfileImportProgress>, CancellationToken, Task> work)
    {
        if (IsOn || _closing.IsCancellationRequested) return false;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(_closing.Token);
        _cancel = cancel;
        (Title, Text, Hint, CanCancel, IsKnown, Percent) = (title, "One moment…", hint, canCancel, false, 0);
        IsOn = true;
        try
        {
            var task = Task.Run(() => work(new Shown(this, cancel), cancel.Token));
            Running = task.ContinueWith(_ => { }, CancellationToken.None, TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
            await task;
            return true;
        }
        finally
        {
            _cancel = null;
            IsOn = false;
        }
    }

    /// <summary>Cuebot closes: stops what can be stopped and waits for the rest. Needs no UI thread.</summary>
    internal async Task CloseAsync()
    {
        _closing.Cancel();
        await Running.ConfigureAwait(false);
    }

    private void Show(ProfileImportProgress p)
    {
        Text = p.Saving.Length == 0 ? "Making a backup of your Cuebot first…" : $"Saving your {p.Saving}…";
        IsKnown = p.Total > 1;
        Percent = p.Total > 0 ? 100.0 * p.Done / p.Total : 0;
    }

    private sealed class Shown(MoveWork work, CancellationTokenSource run) : IProgress<ProfileImportProgress>
    {
        public void Report(ProfileImportProgress value) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (work._cancel == run && !run.IsCancellationRequested) work.Show(value);
        });
    }
}

/// <summary>A question before something that is hard to take back. It fills the page, so that it is read.</summary>
public sealed class MoveConfirm
{
    public MoveConfirm(string title, IEnumerable<string> lines, string yes, Action close, Func<Task> go)
    {
        (Title, Lines, Yes) = (title, [.. lines.Where(l => l.Length > 0)], yes);
        CancelCommand = new RelayCommand(close);
        YesCommand = new AsyncRelayCommand(() =>
        {
            close();
            return go();
        });
    }

    public string Title { get; }
    public IReadOnlyList<string> Lines { get; }
    public string Yes { get; }
    public string Spoken => $"{Title} {string.Join(" ", Lines)}";
    public IRelayCommand CancelCommand { get; }
    public IAsyncRelayCommand YesCommand { get; }
}
