using System.Reflection;
using System.Runtime.InteropServices;

namespace Cuebot.App.Diagnostics;

/// <summary>What to do with one unhandled UI-thread exception.</summary>
/// <param name="Fatal">Cuebot ends (the crash file is written first).</param>
/// <param name="Signature">Groups repeats of the same failure (see <see cref="CrashSignature"/>).</param>
/// <param name="Save">Write a crash file for it (the first time a failure is seen).</param>
/// <param name="Log">Write a log line.</param>
/// <param name="Skipped">Repeats since the last log line.</param>
/// <param name="Notify">Show a toast.</param>
/// <param name="Repeating">The same failure keeps coming (see <see cref="UiExceptionGuard.KeepsFailing"/>).</param>
/// <param name="Recent">How often this failure happened within <see cref="UiExceptionGuard.RepeatWindow"/>, this one included.</param>
public sealed record UiExceptionDecision(bool Fatal, string Signature, bool Save = false, bool Log = false, int Skipped = 0,
    bool Notify = false, int Recent = 1, bool Repeating = false);

/// <summary>
/// Decides which unhandled UI-thread exceptions Cuebot survives. Once the main window is up, an ordinary one is caught so
/// a stream goes on. Still fatal: anything before that, a process that can no longer be trusted (out of memory, stack
/// overflow, memory corruption), and a failure that repeats so fast that Cuebot would only spin. UI thread only.
/// </summary>
public sealed class UiExceptionGuard
{
    /// <summary>More than this many of one failure within <see cref="RepeatWindow"/> ends Cuebot. A busy chat stays below it; a failing render loop does not.</summary>
    public const int RepeatLimit = 40;

    /// <summary>The same for all failures together, so a loop that alternates between a few is caught too.</summary>
    public const int TotalLimit = 120;

    public static readonly TimeSpan RepeatWindow = TimeSpan.FromSeconds(3);

    /// <summary>This many of one failure within <see cref="FailingWindow"/> means that something in the window does not work.</summary>
    public const int KeepsFailing = 3;

    /// <summary>Long enough for a layout that is tried again only every few seconds.</summary>
    public static readonly TimeSpan FailingWindow = TimeSpan.FromMinutes(1);

    /// <summary>Crash files for survived errors per run of Cuebot.</summary>
    public const int MaxFiles = 10;

    public static readonly TimeSpan LogGap = TimeSpan.FromSeconds(10);
    public static readonly TimeSpan ToastGap = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan SameToastGap = TimeSpan.FromMinutes(10);

    private sealed class Failure
    {
        public readonly Queue<DateTimeOffset> Times = new();
        public readonly Queue<DateTimeOffset> Last = new();
        public bool Saved;
        public DateTimeOffset? Logged;
        public DateTimeOffset? Notified;
        public int Skipped;
    }

    private const int MaxFailures = 200;
    private readonly Dictionary<string, Failure> _failures = [];
    private readonly Queue<DateTimeOffset> _all = new();
    private DateTimeOffset? _notified;
    private int _files;

    public UiExceptionDecision Decide(Exception ex, bool windowUp, DateTimeOffset now)
    {
        if (!windowUp || IsFatal(ex)) return new UiExceptionDecision(true, "");
        var signature = CrashSignature.Of(ExceptionInfo.From(ex));
        if (!_failures.TryGetValue(signature, out var failure))
        {
            if (_failures.Count >= MaxFailures) _failures.Clear();
            _failures[signature] = failure = new Failure();
        }
        var recent = Count(failure.Times, now);
        if (recent > RepeatLimit | Count(_all, now) > TotalLimit) return new UiExceptionDecision(true, signature, Recent: recent);

        failure.Last.Enqueue(now);
        if (failure.Last.Count > KeepsFailing) failure.Last.Dequeue();
        var repeating = failure.Last.Count == KeepsFailing && now - failure.Last.Peek() <= FailingWindow;

        var save = !failure.Saved && _files < MaxFiles;
        if (save)
        {
            failure.Saved = true;
            _files++;
        }
        var log = failure.Logged is not { } logged || now - logged >= LogGap;
        var skipped = failure.Skipped;
        if (log)
        {
            failure.Logged = now;
            failure.Skipped = 0;
        }
        else
        {
            failure.Skipped++;
        }
        var notify = (failure.Notified is not { } same || now - same >= SameToastGap) && (_notified is not { } any || now - any >= ToastGap);
        if (notify) failure.Notified = _notified = now;
        return new UiExceptionDecision(false, signature, save, log, log ? skipped : 0, notify, recent, repeating);
    }

    /// <summary>The process may be out of memory or have corrupt state, also when wrapped by reflection or a task.</summary>
    public static bool IsFatal(Exception ex) => ex switch
    {
        OutOfMemoryException or StackOverflowException or AccessViolationException or SEHException => true,
        AggregateException many => many.InnerExceptions.Any(IsFatal),
        TargetInvocationException or TypeInitializationException => ex.InnerException is { } inner && IsFatal(inner),
        _ => false,
    };

    private static int Count(Queue<DateTimeOffset> times, DateTimeOffset now)
    {
        times.Enqueue(now);
        while (times.Count > 0 && now - times.Peek() > RepeatWindow) times.Dequeue();
        return times.Count;
    }
}
