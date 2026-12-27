using System.Text;
using Cuebot.Core.Logging;

namespace Cuebot.Core.Actions;

/// <summary>
/// Keeps counters' text files up to date: written off the caller's thread, at most once every <see cref="Interval"/>
/// (values in between are skipped), and replaced whole so a reader never sees half a value. A file that cannot be
/// written is tried again later, and never stops anything else.
/// </summary>
internal sealed class CounterFiles : IDisposable
{
    public static readonly TimeSpan Interval = TimeSpan.FromMilliseconds(250);
    private static readonly TimeSpan MaxRetry = TimeSpan.FromSeconds(30);
    private static readonly StringComparer PathNames = StringComparer.OrdinalIgnoreCase;
    private sealed record PendingValue(string Text);

    private readonly AppLog _log;
    private readonly TimeProvider _time;
    private readonly Func<string, string?> _validate;
    private readonly object _gate = new();          // the fields below
    private readonly object _writing = new();       // one writer at a time, so an older value never lands last
    private readonly Dictionary<string, PendingValue> _pending = new(PathNames);
    private readonly HashSet<string> _failing = new(PathNames);
    private ITimer? _timer;
    private bool _scheduled;
    private bool _disposed;
    private long? _lastWrite;
    private TimeSpan _retry;

    public CounterFiles(AppLog log, TimeProvider time, Func<string, string?> validate)
    {
        _log = log;
        _time = time;
        _validate = validate;
    }

    /// <summary>The value this file should hold from now on.</summary>
    public void Write(string path, string value)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _pending[path] = new PendingValue(value);
            var wait = _lastWrite is { } last ? Interval - _time.GetElapsedTime(last) : TimeSpan.Zero;
            // A file that keeps failing must not hold the others back for as long as its own retry waits.
            if (!_scheduled || (_retry > TimeSpan.Zero && !_failing.Contains(path))) Schedule(wait > TimeSpan.Zero ? wait : TimeSpan.Zero);
        }
    }

    /// <summary>The counter no longer writes to this file: stop retrying one that keeps failing.</summary>
    public void Forget(string path)
    {
        lock (_gate)
        {
            _failing.Remove(path);
            _pending.Remove(path);
        }
    }

    private void Schedule(TimeSpan wait)
    {
        _scheduled = true;
        _timer ??= _time.CreateTimer(_ => Flush(), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        _timer.Change(wait, Timeout.InfiniteTimeSpan);
    }

    /// <summary>Writes what is waiting now. Never throws: it runs on a timer thread.</summary>
    public void Flush()
    {
        lock (_writing)
        {
            KeyValuePair<string, PendingValue>[] batch;
            lock (_gate)
            {
                _scheduled = false;
                batch = [.. _pending];
                if (batch.Length == 0) return;
                _lastWrite = _time.GetTimestamp();
            }
            var failed = false;
            foreach (var (path, value) in batch)
            {
                if (!IsCurrent(path, value)) continue;
                var error = TryWrite(path, value);
                bool warn;
                lock (_gate)
                {
                    if (error is null)
                    {
                        // A newer value may have arrived while writing: that one is still waiting.
                        if (_pending.TryGetValue(path, out var now) && ReferenceEquals(now, value)) _pending.Remove(path);
                        _failing.Remove(path);
                        continue;
                    }
                    failed = true;
                    warn = _pending.ContainsKey(path) && _failing.Add(path);
                }
                if (warn) TryLog($"Could not write the counter file {path}, will try again: {error.Message}");
            }
            lock (_gate)
            {
                _retry = !failed ? TimeSpan.Zero
                    : _retry == TimeSpan.Zero ? TimeSpan.FromSeconds(1) : TimeSpan.FromTicks(Math.Min(_retry.Ticks * 2, MaxRetry.Ticks));
                if (!_disposed && !_scheduled && _pending.Count > 0) Schedule(failed ? _retry : Interval);
            }
        }
    }

    private bool IsCurrent(string path, PendingValue value)
    {
        lock (_gate) return _pending.TryGetValue(path, out var pending) && ReferenceEquals(pending, value);
    }

    private Exception? TryWrite(string path, PendingValue value)
    {
        string? temp = null;
        try
        {
            if (_validate(path) is { } problem) throw new IOException(problem);
            if (File.Exists(path))
            {
                if (File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
                    throw new UnauthorizedAccessException("The file is read-only");
                // Opening without truncating also checks for a lock on systems that allow replacing an open file.
                using var existing = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite | FileShare.Delete);
            }
            var candidate = Path.Combine(Path.GetDirectoryName(path)!, $".cuebot-{Guid.NewGuid():N}.tmp");
            using (var file = new FileStream(candidate, FileMode.CreateNew, FileAccess.Write))
            {
                temp = candidate;
                using var writer = new StreamWriter(file, new UTF8Encoding(false));
                writer.Write(value.Text);
            }
            if (_validate(path) is { } changed) throw new IOException(changed);
            if (IsCurrent(path, value)) File.Move(temp, path, overwrite: true);
            else File.Delete(temp);
            return null;
        }
        catch (Exception ex)
        {
            if (temp is not null)
            {
                try { File.Delete(temp); }
                catch (Exception) { /* the first problem is the one to report */ }
            }
            return ex;
        }
    }

    private void TryLog(string message)
    {
        try { _log.Warn("Counters", message); }
        catch (Exception) { /* a log listener must not end the process from a timer thread */ }
    }

    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed) return;
            _disposed = true;
            _timer?.Dispose();
        }
        Flush();
    }
}
