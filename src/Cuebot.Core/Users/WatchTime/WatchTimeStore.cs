using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Json;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Users.WatchTime;

/// <summary>
/// The minutes per account. All of them are in watch-time-viewers.json; a minute of counting only adds one line with the
/// changed accounts to a journal beside it, because the file can hold a hundred thousand people. The journal is folded
/// into the file when it gets long, at the next start and when Cuebot closes. A line that was cut off by a crash is
/// dropped, which costs that minute. Not thread-safe: <see cref="WatchTimeService"/> locks <see cref="Gate"/>.
/// </summary>
internal sealed class WatchTimeStore : IDisposable
{
    public const string FileName = "watch-time-viewers.json";
    public const string JournalName = "watch-time-journal.jsonl";
    private const long MinJournalBytes = 4 * 1024 * 1024;
    private static readonly JsonSerializerOptions Lines = new(JsonSerializerDefaults.Web);

    private sealed record Header(long Revision);

    private readonly Dictionary<string, WatchTimeEntry> _entries = new(StringComparer.Ordinal);
    private readonly HashSet<string> _changed = new(StringComparer.Ordinal);
    private readonly JsonFile<WatchTimeFile>? _file;
    private readonly string _journal = "";
    private readonly AppLog _log;
    private readonly object _writing = new();   // taken before Gate
    private long _revision;
    private long _journalBytes;
    private bool _needsFile;   // the journal does not hold everything since the file
    private bool _warned;
    private Task _saving = Task.CompletedTask;

    public WatchTimeStore(AppPaths? paths, AppLog log)
    {
        _log = log;
        if (paths is null) return;
        _file = new JsonFile<WatchTimeFile>(paths.File(FileName), log);
        _journal = paths.File(JournalName);
        _revision = _file.Value.Revision;
        foreach (var e in _file.Value.Viewers ?? [])
            if (e is { Platform.Length: > 0, UserId.Length: > 0 }) _entries[e.Key] = e with { UserName = e.UserName ?? "" };
        _file.Value.Viewers = [];
        ReadJournal();
    }

    public object Gate { get; } = new();

    /// <summary>How often the whole file was written (tests).</summary>
    internal int FileWrites { get; private set; }

    public IReadOnlyCollection<WatchTimeEntry> All => _entries.Values;

    public WatchTimeEntry? Get(string key) => _entries.GetValueOrDefault(key);

    /// <summary>Puts an account in; one without any minutes is taken out.</summary>
    public void Put(WatchTimeEntry entry)
    {
        if (entry is { Minutes: <= 0, OfflineMinutes: <= 0 }) _entries.Remove(entry.Key);
        else _entries[entry.Key] = entry;
        _changed.Add(entry.Key);
    }

    /// <summary>Writes the changes soon, on another thread.</summary>
    public void SaveSoon()
    {
        if (_file is null || _changed.Count == 0 || !_saving.IsCompleted) return;
        _saving = Task.Run(Save);
    }

    /// <summary>Writes the changes now.</summary>
    public void Save()
    {
        if (_file is null) return;
        lock (_writing)
        {
            byte[] line;
            lock (Gate)
            {
                if (_changed.Count == 0 && !_needsFile) return;
                if (_needsFile || _journalBytes > Math.Max(MinJournalBytes, FileLength()))
                {
                    _needsFile = true;
                    line = [];
                }
                else
                {
                    line = Line(_changed.Select(k => (k, _entries.GetValueOrDefault(k))));
                    _changed.Clear();
                }
            }
            if (line.Length > 0 && Append(line)) return;
            if (WriteFile() is { } error) Warn(error);
        }
    }

    /// <summary>
    /// Makes a change and writes everything before anybody else can change it. When it cannot be saved the change is
    /// taken back and an <see cref="IOException"/> is thrown.
    /// </summary>
    public T Commit<T>(Func<T> change)
    {
        lock (_writing)
        lock (Gate)
        {
            var before = new Dictionary<string, WatchTimeEntry>(_entries, StringComparer.Ordinal);
            var result = change();
            if (_file is null || WriteFile() is not { } error) return result;
            _entries.Clear();
            foreach (var (key, entry) in before) _entries[key] = entry;
            Schedule();   // the file that is tried again later must not hold the change
            throw new IOException($"Could not save {FileName}: {error.Message}", error);
        }
    }

    // ---- under _writing ----

    private Exception? WriteFile()
    {
        lock (Gate) Schedule();
        if (_file!.TrySave() is { } error) return error;
        lock (Gate) _needsFile = _changed.Count > 0;
        FileWrites++;
        try { File.Delete(_journal); }   // names the revision before, so it would not be read either
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _log.Debug("Users", $"Could not delete {JournalName}: {ex.Message}"); }
        _journalBytes = 0;
        _warned = false;
        return null;
    }

    private void Schedule()
    {
        _needsFile = true;   // until it is on disk
        _changed.Clear();
        _file!.Value.Revision = ++_revision;
        _file.Value.Viewers = [.. _entries.Values];
        _file.ScheduleSave();
        _file.Value.Viewers = [];
    }

    private bool Append(byte[] line)
    {
        try
        {
            using var stream = new FileStream(_journal, _journalBytes == 0 ? FileMode.Create : FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
            if (_journalBytes == 0) stream.Write(Bytes(new Header(_revision)));
            stream.Write(line);
            stream.Flush(flushToDisk: true);
            _journalBytes = stream.Length;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Warn(ex);
            return false;
        }
    }

    private void Warn(Exception error)
    {
        if (!_warned) _log.Error("Users", $"Could not save the watch time, will retry: {error.Message}");
        _warned = true;
    }

    private long FileLength()
    {
        try { return new FileInfo(_file!.FilePath) is { Exists: true } f ? f.Length : 0; }
        catch (IOException) { return 0; }
    }

    // ---- the journal: a header line, then one array per save with [platform, id, name, minutes, offline minutes, time] per account ----

    private static byte[] Bytes<T>(T value) => Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, Lines) + "\n");

    private static byte[] Line(IEnumerable<(string Key, WatchTimeEntry? Entry)> changes) => Bytes(changes.Select(c =>
    {
        var colon = c.Key.IndexOf(':');
        return c.Entry is { } e
            ? new object[] { e.Platform, e.UserId, e.UserName, e.Minutes, e.OfflineMinutes, e.Updated.ToUnixTimeSeconds() }
            : [c.Key[..colon], c.Key[(colon + 1)..], "", 0L, 0L, 0L];
    }).ToArray());

    private void ReadJournal()
    {
        if (!File.Exists(_journal)) return;
        try
        {
            using var reader = new StreamReader(new FileStream(_journal, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
            if (!TryRead<Header>(reader.ReadLine(), out var header) || header.Revision != _revision) return;
            while (reader.ReadLine() is { } line)
            {
                if (!TryRead<JsonElement[][]>(line, out var batch) || !Apply(batch))
                {
                    _log.Warn("Users", "The last minute of watch time was not saved completely and is left out");
                    break;
                }
            }
            _needsFile = true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Error("Users", $"Could not read {JournalName}", ex);
        }
    }

    private bool Apply(JsonElement[][] batch)
    {
        var entries = new List<WatchTimeEntry>(batch.Length);
        foreach (var x in batch)
        {
            if (x is not { Length: 6 } || x[0].ValueKind != JsonValueKind.String || x[1].ValueKind != JsonValueKind.String || x[2].ValueKind != JsonValueKind.String
                || !Number(x[3], out var minutes) || !Number(x[4], out var offline) || !Number(x[5], out var time)) return false;
            entries.Add(new(x[0].GetString()!, x[1].GetString()!, x[2].GetString()!, minutes, DateTimeOffset.FromUnixTimeSeconds(Math.Clamp(time, 0, 253_402_300_799))) { OfflineMinutes = offline });
        }
        foreach (var entry in entries) Put(entry);
        return true;

        static bool Number(JsonElement e, out long value)
        {
            value = 0;
            return e.ValueKind == JsonValueKind.Number && e.TryGetInt64(out value);
        }
    }

    private static bool TryRead<T>(string? line, [NotNullWhen(true)] out T? value) where T : class
    {
        value = null;
        if (string.IsNullOrEmpty(line)) return false;
        try { value = JsonSerializer.Deserialize<T>(line, Lines); }
        catch (JsonException) { }
        return value is not null;
    }

    public void Dispose()
    {
        if (_file is null) return;
        lock (_writing)
        {
            if (_changed.Count > 0 || _needsFile || _journalBytes > 0)
                if (WriteFile() is { } error) Warn(error);
        }
        _file.Dispose();
    }
}
