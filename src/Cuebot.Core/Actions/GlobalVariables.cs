using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Actions;

public enum VariableChangeKind { Created, Updated, Deleted }

/// <summary>A global variable as shown in the viewer. <see cref="Text"/> is how it appears in ~name~.</summary>
public sealed record GlobalVariableInfo(string Name, object? Value, bool Persisted, DateTimeOffset LastWrite)
{
    public string Text => VariableResolver.Format(Value);
    public string TypeName => VariableValues.TypeName(Value);
}

public sealed record GlobalVariableChange(string Name, VariableChangeKind Kind, object? OldValue, object? NewValue, bool Persisted);

/// <summary>
/// Named values shared between action runs. Persisted ones survive restarts (globals.json, a JSON object of
/// name → value where values keep their JSON type: string, number or boolean); temporary ones last until the
/// app exits or <see cref="ClearTemporary"/>. Values are stored typed (see <see cref="VariableValues"/>); the
/// string API returns them formatted as they appear in text.
/// </summary>
public sealed class GlobalVariables : IDisposable
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly JsonFile<Dictionary<string, object?>>? _file;
    private readonly JsonFile<List<string>>? _modFile;
    private readonly HashSet<string> _setByMod = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CounterOptions> _counters = new(StringComparer.OrdinalIgnoreCase);
    private readonly JsonFile<Dictionary<string, CounterOptions>>? _countersFile;
    private readonly CounterFiles? _textFiles;
    private readonly string _dataFolder = "";

    public GlobalVariables(AppPaths? paths, AppLog log, TextEnvironment? text = null)
    {
        Text = text ?? new TextEnvironment { Log = log };
        if (paths is null) return;
        _file = new JsonFile<Dictionary<string, object?>>(paths.File("globals.json"), log);
        var loadedAt = Text.Clock.GetUtcNow();
        foreach (var key in _file.Value.Keys.ToArray())
        {
            var value = VariableValues.Normalize(_file.Value[key]);
            _file.Value[key] = value;
            _values[key] = new Entry(key, value, true, loadedAt);
        }
        _modFile = new JsonFile<List<string>>(paths.File("mod-marks.json"), log);
        _setByMod.UnionWith(_modFile.Value);

        _dataFolder = Path.TrimEndingDirectorySeparator(Path.GetFullPath(paths.Shared));
        _countersFile = new JsonFile<Dictionary<string, CounterOptions>>(paths.File("counters.json"), log);
        _textFiles = new CounterFiles(log, Text.Clock);
        foreach (var (name, options) in _countersFile.Value)
            if (options is not null) _counters[name] = options;
        StartCounters(loadedAt, log);
    }

    /// <summary>Puts the counters that start over at 0 and writes every counter's text file once.</summary>
    private void StartCounters(DateTimeOffset now, AppLog log)
    {
        foreach (var (name, options) in _counters.ToArray())
        {
            if (options.ResetOnStart && _values.TryGetValue(name, out var entry))
            {
                _values[entry.Name] = entry with { Value = 0L, LastWrite = now };
                _file!.Value[entry.Name] = 0L;
                _file.ScheduleSave();
            }
            if (options.TextFile is not { } path) continue;
            if (TextFileProblem(path) is { } problem)
            {
                log.Warn("Counters", $"The text file of counter {name} is not written: {problem}");
                _counters[name] = options with { TextFile = null };
            }
            else WriteTextFile(name);
        }
    }

    /// <summary>The extras of a counter; all off when it has none.</summary>
    public CounterOptions GetCounterOptions(string name)
    {
        lock (_gate) return _counters.GetValueOrDefault(name.Trim()) ?? new CounterOptions();
    }

    /// <summary>Sets the extras of a counter, by variable name. All off removes them.</summary>
    /// <exception cref="ArgumentException">The text file cannot be used (see <see cref="TextFileProblem"/>).</exception>
    public void SetCounterOptions(string name, CounterOptions options)
    {
        name = name.Trim();
        ArgumentException.ThrowIfNullOrEmpty(name);
        var path = string.IsNullOrWhiteSpace(options.TextFile) ? null : options.TextFile.Trim();
        if (path is not null && TextFileProblem(path) is { } problem) throw new ArgumentException(problem);
        options = options with { TextFile = path };
        lock (_gate)
        {
            var old = _counters.GetValueOrDefault(name);
            if (old == options || (old is null && options.IsDefault)) return;
            if (old?.TextFile is { } previous && previous != path) _textFiles?.Forget(previous);
            if (options.IsDefault) _counters.Remove(name);
            else _counters[name] = options;
            if (_countersFile is not null)
            {
                _countersFile.Value.Clear();
                foreach (var (key, value) in _counters) _countersFile.Value[key] = value;
                _countersFile.ScheduleSave();
            }
            WriteTextFile(name);
        }
    }

    /// <summary>Why this path cannot be a counter's text file, in words for the streamer; null when it can.</summary>
    public string? TextFileProblem(string path)
    {
        path = path.Trim();
        if (!Path.IsPathFullyQualified(path)) return "Give the whole path of the file, starting from the drive or the top folder.";
        try
        {
            var full = Path.GetFullPath(path);
            if (Directory.Exists(full)) return "That is a folder. Name a file inside it.";
            if (_dataFolder.Length > 0 && full.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                && full.StartsWith(_dataFolder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                return "That is one of Cuebot's own files. Pick another one.";
        }
        catch (Exception ex) when (ex is ArgumentException or PathTooLongException or NotSupportedException)
        {
            return "That is not a usable file path.";
        }
        return null;
    }

    private void WriteTextFile(string name)
    {
        if (_textFiles is not null && _counters.TryGetValue(name, out var options) && options.TextFile is { } path)
            _textFiles.Write(path, _values.TryGetValue(name, out var e) ? VariableResolver.Format(e.Value) : "");
    }

    /// <summary>Clock, culture and error log used when text is resolved against these globals.</summary>
    public TextEnvironment Text { get; }

    /// <summary>Raised with the variable name after any change (kept for simple listeners).</summary>
    public event Action<string>? Changed;

    /// <summary>Raised after a variable is created, updated or deleted, with old and new values.</summary>
    public event Action<GlobalVariableChange>? VariableChanged;

    /// <summary>The value as text (as inserted by ~name~), or null when it does not exist.</summary>
    public string? Get(string name)
    {
        lock (_gate) return _values.TryGetValue(name, out var e) ? VariableResolver.Format(e.Value) : null;
    }

    /// <summary>The typed value (string, long, decimal, double, bool or null).</summary>
    public object? GetValue(string name)
    {
        lock (_gate) return _values.TryGetValue(name, out var e) ? e.Value : null;
    }

    public bool TryGetValue(string name, out object? value)
    {
        lock (_gate)
        {
            var found = _values.TryGetValue(name, out var e);
            value = e?.Value;
            return found;
        }
    }

    public bool Contains(string name)
    {
        lock (_gate) return _values.ContainsKey(name);
    }

    public IReadOnlyDictionary<string, string> All()
    {
        lock (_gate) return _values.ToDictionary(p => p.Key, p => VariableResolver.Format(p.Value.Value), StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>All variables, or only persisted (true) / temporary (false) ones, sorted by name.</summary>
    public IReadOnlyList<GlobalVariableInfo> Snapshot(bool? persisted = null)
    {
        lock (_gate)
        {
            return _values
                .Where(p => persisted is null || p.Value.Persisted == persisted)
                .Select(p => new GlobalVariableInfo(p.Key, p.Value.Value, p.Value.Persisted, p.Value.LastWrite))
                .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
    }

    public bool IsPersisted(string name)
    {
        lock (_gate) return _values.TryGetValue(name, out var e) && e.Persisted;
    }

    /// <summary>Stores text as-is (no auto typing), as the original API did.</summary>
    public void Set(string name, string value, bool persist) => SetValue(name, value, persist);

    /// <summary>Stores a value (normalized to a stored type). Switching to temporary removes it from the file.</summary>
    public void SetValue(string name, object? value, bool persist)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        value = VariableValues.Normalize(value);
        GlobalVariableChange change;
        lock (_gate) change = Store(name, value, persist);
        Raise(change);
    }

    /// <summary>
    /// Atomically adds <paramref name="amount"/> (negative to decrement) to a numeric variable; a missing one
    /// starts at 0. Returns the new value.
    /// </summary>
    /// <exception cref="InvalidOperationException">The current value is not a number.</exception>
    public object Increment(string name, decimal amount, bool persist)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        GlobalVariableChange change;
        object result;
        lock (_gate)
        {
            var current = _values.TryGetValue(name, out var e) ? e.Value : null;
            try
            {
                result = VariableValues.Add(current, amount);
            }
            catch (InvalidOperationException ex)
            {
                throw new InvalidOperationException($"Global '{name}': {ex.Message}", ex);
            }
            change = Store(name, result, persist);
        }
        Raise(change);
        return result;
    }

    public bool Remove(string name)
    {
        GlobalVariableChange? change = null;
        lock (_gate)
        {
            if (_values.Remove(name, out var old))
            {
                change = new GlobalVariableChange(old.Name, VariableChangeKind.Deleted, old.Value, null, old.Persisted);
                WriteTextFile(old.Name);
                if (old.Persisted && _file is not null)
                {
                    _file.Value.Remove(old.Name);
                    _file.ScheduleSave();
                }
            }
        }
        if (change is null) return false;
        Raise(change);
        return true;
    }

    /// <summary>Deletes every temporary (non-persisted) variable. Returns how many were removed.</summary>
    public int ClearTemporary() => Clear(persisted: false);

    /// <summary>Deletes all variables, or only persisted / temporary ones. Returns how many were removed.</summary>
    public int Clear(bool? persisted = null)
    {
        var changes = new List<GlobalVariableChange>();
        lock (_gate)
        {
            foreach (var (name, entry) in _values.ToArray())
            {
                if (persisted is not null && entry.Persisted != persisted) continue;
                _values.Remove(name);
                WriteTextFile(name);
                if (entry.Persisted) _file?.Value.Remove(name);
                changes.Add(new GlobalVariableChange(name, VariableChangeKind.Deleted, entry.Value, null, entry.Persisted));
            }
            if (_file is not null && changes.Any(c => c.Persisted)) _file.ScheduleSave();
        }
        foreach (var change in changes) Raise(change);
        return changes.Count;
    }

    /// <summary>
    /// Variable names (global or user) a mod portal member's step last set (<see cref="ModInfluence"/>). Kept in
    /// mod-marks.json; a later write by the streamer's own step clears the mark.
    /// </summary>
    public IReadOnlyCollection<string> SetByMod()
    {
        lock (_gate) return [.. _setByMod];
    }

    public void MarkSetByMod(string name, bool byMod)
    {
        lock (_gate)
        {
            if (!(byMod ? _setByMod.Add(name) : _setByMod.Remove(name)) || _modFile is null) return;
            _modFile.Value.Clear();
            _modFile.Value.AddRange(_setByMod.Order(StringComparer.OrdinalIgnoreCase));
            _modFile.ScheduleSave();
        }
    }

    /// <summary>Writes pending changes to disk now.</summary>
    public void Flush()
    {
        _file?.Flush();
        _modFile?.Flush();
        _countersFile?.Flush();
        _textFiles?.Flush();
    }

    /// <summary>Writes pending changes to disk now; returns why that failed, or null.</summary>
    public Exception? TrySave() => _file?.TrySave();

    private GlobalVariableChange Store(string name, object? value, bool persist)
    {
        var existed = _values.TryGetValue(name, out var old);
        // Keep the original spelling of an existing name.
        var key = old?.Name ?? name;
        _values[key] = new Entry(key, value, persist, Text.Clock.GetUtcNow());
        WriteTextFile(key);
        if (_file is not null && (persist || old?.Persisted == true))
        {
            if (persist) _file.Value[key] = value;
            else _file.Value.Remove(key);
            _file.ScheduleSave();
        }
        return new GlobalVariableChange(key, existed ? VariableChangeKind.Updated : VariableChangeKind.Created, old?.Value, value, persist);
    }

    private void Raise(GlobalVariableChange change)
    {
        Changed?.Invoke(change.Name);
        VariableChanged?.Invoke(change);
    }

    public void Dispose()
    {
        _file?.Dispose();
        _modFile?.Dispose();
        _countersFile?.Dispose();
        _textFiles?.Dispose();
    }

    private sealed record Entry(string Name, object? Value, bool Persisted, DateTimeOffset LastWrite);
}
