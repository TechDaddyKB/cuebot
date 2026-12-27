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
    private static readonly StringComparer PathNames = OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;

    private readonly AppLog _log;
    private readonly TimeProvider _time;
    private readonly object _gate = new();          // the fields below
    private readonly object _writing = new();       // one writer at a time, so an older value never lands last
    private readonly Dictionary<string, string> _pending = new(PathNames);
    private readonly HashSet<string> _failing = new(PathNames);
    private ITimer? _timer;
    private bool _scheduled;
    private bool _disposed;
    private long? _lastWrite;
    private TimeSpan _retry;

    public CounterFiles(AppLog log, TimeProvider time)
    {
        _log = log;
        _time = time;
    }

    /// <summary>The value this file should hold from now on.</summary>
    public void Write(string path, string value)
    {
        lock (_gate)
        {
            if (_disposed) return;
            _pending[path] = value;
            var wait = _lastWrite is { } last ? Interval - _time.GetElapsedTime(last) : TimeSpan.Zero;
            // A file that keeps failing must not hold the others back for as long as its own retry waits.
            if (!_scheduled || (_retry > TimeSpan.Zero && !_failing.Contains(path))) Schedule(wait > TimeSpan.Zero ? wait : TimeSpan.Zero);
        }
    }

    /// <summary>The counter no longer writes to this file: drop what is still waiting for it.</summary>
    public void Forget(string path)
    {
        lock (_gate)
        {
            _pending.Remove(path);
            _failing.Remove(path);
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
            KeyValuePair<string, string>[] batch;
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
                var error = TryWrite(path, value);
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
                    if (_pending.ContainsKey(path) && _failing.Add(path)) TryLog($"Could not write the counter file {path}, will try again: {error.Message}");
                }
            }
            lock (_gate)
            {
                _retry = !failed ? TimeSpan.Zero
                    : _retry == TimeSpan.Zero ? TimeSpan.FromSeconds(1) : TimeSpan.FromTicks(Math.Min(_retry.Ticks * 2, MaxRetry.Ticks));
                if (!_disposed && !_scheduled && _pending.Count > 0) Schedule(failed ? _retry : Interval);
            }
        }
    }

    private static Exception? TryWrite(string path, string value)
    {
        var temp = path + ".cuebot-tmp";
        try
        {
            // Renaming over a read-only file works on some systems: leave it alone on all of them.
            if (File.Exists(path) && File.GetAttributes(path).HasFlag(FileAttributes.ReadOnly))
                throw new UnauthorizedAccessException("The file is read-only");
            File.WriteAllText(temp, value, new UTF8Encoding(false));
            File.Move(temp, path, overwrite: true);
            return null;
        }
        catch (Exception ex)
        {
            try { File.Delete(temp); }
            catch (Exception) { /* nothing to tidy up, or no access: the first problem is the one to report */ }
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
