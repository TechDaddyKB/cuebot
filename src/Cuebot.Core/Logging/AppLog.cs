namespace Cuebot.Core.Logging;

public enum LogLevel { Debug, Info, Warning, Error }

public sealed record LogEntry(DateTimeOffset Time, LogLevel Level, string Source, string Message)
{
    public override string ToString() => $"{Time:HH:mm:ss} [{Level}] {Source}: {Message}";
}

/// <summary>
/// Application log: keeps a bounded in-memory history for the UI and appends to a daily file. Daily files older than
/// <see cref="Storage.DataRetention.KeepDays"/> days are deleted at start.
/// </summary>
public sealed class AppLog : IDisposable
{
    private const int HistorySize = 1000;
    private readonly object _gate = new();
    private readonly Queue<LogEntry> _history = new();
    private readonly StreamWriter? _file;
    private bool _closed;

    public AppLog(AppPaths? paths = null)
    {
        if (paths is null) return;
        Storage.DataRetention.PruneLogs(paths.Logs, DateTime.Now);
        var path = Path.Combine(paths.Logs, $"cuebot-{DateTime.Now:yyyyMMdd}.log");
        _file = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite)) { AutoFlush = true };
    }

    /// <summary>Raised on the writing thread. Not after <see cref="Dispose"/>: the listeners' UI may be gone by then.</summary>
    public event Action<LogEntry>? EntryAdded;

    public IReadOnlyList<LogEntry> Recent()
    {
        lock (_gate) return _history.ToArray();
    }

    public void Write(LogLevel level, string source, string message)
    {
        var entry = new LogEntry(DateTimeOffset.Now, level, source, message);
        lock (_gate)
        {
            _history.Enqueue(entry);
            while (_history.Count > HistorySize) _history.Dequeue();
            // Logging never throws: a closed log (late in shutdown) or a full disk must not take the caller down.
            try { _file?.WriteLine(entry.ToString()); }
            catch (Exception ex) when (ex is ObjectDisposedException or IOException) { }
            if (_closed) return;
        }
        EntryAdded?.Invoke(entry);
    }

    public void Debug(string source, string message) => Write(LogLevel.Debug, source, message);
    public void Info(string source, string message) => Write(LogLevel.Info, source, message);
    public void Warn(string source, string message) => Write(LogLevel.Warning, source, message);

    public void Error(string source, string message, Exception? ex = null) =>
        Write(LogLevel.Error, source, ex is null ? message : $"{message}: {ex.Message}");

    public void Dispose()
    {
        lock (_gate)
        {
            _closed = true;
            try { _file?.Dispose(); }
            catch (IOException) { }   // A final flush can fail on the same full disk as WriteLine.
        }
    }
}
