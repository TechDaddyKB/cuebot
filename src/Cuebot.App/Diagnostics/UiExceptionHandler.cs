using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Cuebot.Core.Logging;

namespace Cuebot.App.Diagnostics;

/// <summary>An error in the window that Cuebot survived, for the toast.</summary>
/// <param name="Path">Its crash file; null when none was written (too many already, or the disk is full).</param>
public sealed record SurvivedError(string? Path);

/// <summary>
/// Handles unhandled UI-thread exceptions as <see cref="UiExceptionGuard"/> decides: fatal ones are written as a crash
/// and end Cuebot as before; the rest are saved, logged and shown as a toast, and Cuebot goes on.
/// </summary>
public sealed class UiExceptionHandler
{
    /// <summary>
    /// A layout that keeps failing is tried again only every <see cref="LayoutRetry"/> after this many tries in a row, so
    /// it cannot fail in a loop. It works again once the failing page is closed.
    /// </summary>
    internal const int LayoutTries = 3;

    internal static readonly TimeSpan LayoutRetry = TimeSpan.FromSeconds(2);

    private bool _layoutRetryPending;
    private int _lastRecent;

    private readonly UiExceptionGuard _guard = new();
    private readonly Dictionary<string, string> _files = [];

    private long _repeatedAt = long.MinValue;   // UTC ticks

    /// <summary>
    /// Something in the window keeps failing (a page that cannot lay itself out) although Cuebot goes on: true until a
    /// <see cref="UiExceptionGuard.FailingWindow"/> has passed without it. From any thread.
    /// </summary>
    public bool IsFailing => Interlocked.Read(ref _repeatedAt) is var at && at != long.MinValue
        && Clock().UtcTicks - at < UiExceptionGuard.FailingWindow.Ticks;

    /// <summary>The main window is up (see <c>ShellContext.UiReady</c>).</summary>
    public required Func<bool> IsWindowUp { get; init; }

    /// <summary>Writes the crash file of a fatal exception.</summary>
    public required Action<Exception> WriteFatal { get; init; }

    /// <summary>Writes the crash file of a survived one and returns its path.</summary>
    public required Func<Exception, string> WriteSurvived { get; init; }

    public required Action<Action<AppLog>> Log { get; init; }

    public Action<SurvivedError>? Notify { get; set; }

    public Func<DateTimeOffset> Clock { get; init; } = () => DateTimeOffset.UtcNow;

    /// <summary>The windows to check for a layout that stopped (tests replace it).</summary>
    public Func<IEnumerable<TopLevel>> Windows { get; init; } =
        () => Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop ? desktop.Windows : [];

    public void Attach(Dispatcher dispatcher) => dispatcher.UnhandledException += OnUnhandled;

    public void Detach(Dispatcher dispatcher) => dispatcher.UnhandledException -= OnUnhandled;

    private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        if (!Survive(e.Exception)) return;
        e.Handled = true;
        // Avalonia asks before the stack has unwound (so its own clean-up is still to come): look at the layout afterwards.
        if (_lastRecent <= LayoutTries) ((Dispatcher)sender).Post(RecoverLayout);
        else RecoverLayoutLater();
    }

    /// <summary>True when Cuebot goes on. Never throws.</summary>
    public bool Survive(Exception ex)
    {
        var decision = _guard.Decide(ex, IsWindowUp(), Clock());
        if (decision.Fatal)
        {
            try
            {
                WriteFatal(ex);
                if (decision.Signature.Length > 0)
                    Log(log => log.Error("Cuebot", "Errors in the window keep coming, so Cuebot has to close", ex));
            }
            catch (Exception) { }   // it ends either way
            return false;
        }
        try
        {
            if (decision.Repeating) Interlocked.Exchange(ref _repeatedAt, Clock().UtcTicks);
            _lastRecent = decision.Recent;
            if (decision.Save) Save(ex, decision.Signature);
            var path = _files.GetValueOrDefault(decision.Signature);
            if (decision.Log)
            {
                var repeats = decision.Skipped > 0 ? $" (and {decision.Skipped} more times since the last line)" : "";
                var details = path is null ? "" : $", details in {path}";
                Log(log => log.Error("Cuebot", $"An error in the window was caught and Cuebot goes on{repeats}{details} ({ex.GetType().Name})", ex));
            }
            if (decision.Notify) Notify?.Invoke(new SurvivedError(path));
        }
        catch (Exception)
        {
            // Reporting failed (a full disk, a log being disposed). The exception itself was survivable, so go on.
        }
        return true;
    }

    private void Save(Exception ex, string signature)
    {
        try { _files[signature] = WriteSurvived(ex); }
        catch (Exception write) when (write is IOException or UnauthorizedAccessException) { }   // the log line still says what happened
    }

    /// <summary>Restarts the layout of windows whose layout pass threw. Also what the delayed retry does.</summary>
    internal void RecoverLayout()
    {
        foreach (var window in Windows().ToArray()) LayoutRecovery.Restart(window);
    }

    private void RecoverLayoutLater()
    {
        if (_layoutRetryPending) return;
        _layoutRetryPending = true;
        DispatcherTimer.RunOnce(() =>
        {
            _layoutRetryPending = false;
            RecoverLayout();
        }, LayoutRetry);
    }
}
