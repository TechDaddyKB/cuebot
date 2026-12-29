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

public sealed record GlobalVariableChange(string Name, VariableChangeKind Kind, object? OldValue, object? NewValue, bool Persisted)
{
    /// <summary>An import or its undo changed it: lists show the new value, but no trigger fires.</summary>
    internal bool Quiet { get; init; }
}

/// <summary>
/// Named values shared between action runs. Persisted ones survive restarts (globals.json, a JSON object of
/// name → value where values keep their JSON type: string, number or boolean); temporary ones last until the
/// app exits or <see cref="ClearTemporary"/>. Values are stored typed (see <see cref="VariableValues"/>); the
/// string API returns them formatted as they appear in text.
/// </summary>
public sealed class GlobalVariables : IDisposable
{
    /// <summary>Local permission to write to a counter's saved path. Backups and profile copies leave this behind.</summary>
    public const string CounterApprovalsFileName = "counter-file-approvals.json";

    private readonly object _gate = new();
    private readonly Dictionary<string, Entry> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly JsonFile<Dictionary<string, object?>>? _file;
    private readonly JsonFile<List<string>>? _modFile;
    private readonly HashSet<string> _setByMod = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CounterOptions> _counters = new(StringComparer.OrdinalIgnoreCase);
    private readonly JsonFile<Dictionary<string, CounterOptions>>? _countersFile;
    private readonly JsonFile<Dictionary<string, string>>? _counterApprovals;
    private readonly Dictionary<string, string> _approvedPaths = new(StringComparer.OrdinalIgnoreCase);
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

        _dataFolder = Path.TrimEndingDirectorySeparator(CounterPathKey(FullCounterPath(paths.Shared)));
        _countersFile = new JsonFile<Dictionary<string, CounterOptions>>(paths.File("counters.json"), log);
        _counterApprovals = new JsonFile<Dictionary<string, string>>(paths.File(CounterApprovalsFileName), log);
        foreach (var (name, path) in _counterApprovals.Value)
            if (path is not null && Path.IsPathFullyQualified(path)) _approvedPaths[name] = path;
        _textFiles = new CounterFiles(log, Text.Clock, ValidateTextFile);
        foreach (var (name, options) in _countersFile.Value)
            if (options is not null) _counters[name] = options;
        StartCounters(loadedAt, !paths.IsProfileSwitch, log);
    }

    /// <summary>Puts the counters that start over at 0 and writes every counter's text file once.</summary>
    private void StartCounters(DateTimeOffset now, bool reset, AppLog log)
    {
        foreach (var (name, options) in _counters.ToArray())
        {
            if (reset && options.ResetOnStart && _values.TryGetValue(name, out var entry))
            {
                _values[entry.Name] = entry with { Value = 0L, LastWrite = now };
                _file!.Value[entry.Name] = 0L;
                _file.ScheduleSave();
            }
            if (options.TextFile is not { } path) continue;
            if (_approvedPaths.GetValueOrDefault(name) != path)
            {
                log.Warn("Counters", $"Open Variables and press Set to use the text file for counter {name} on this computer.");
                continue;
            }
            if (TextFileProblem(path, name) is { } problem)
            {
                log.Warn("Counters", $"The text file of counter {name} is not written: {problem}");
                _approvedPaths.Remove(name);
            }
            else WriteTextFile(name);
        }
    }

    /// <summary>The extras of a counter; all off when it has none.</summary>
    public CounterOptions GetCounterOptions(string name)
    {
        lock (_gate) return _counters.GetValueOrDefault(name.Trim()) ?? new CounterOptions();
    }

    public bool CounterFileNeedsApproval(string name)
    {
        lock (_gate)
            return _counters.GetValueOrDefault(name)?.TextFile is { } path && _approvedPaths.GetValueOrDefault(name) != path;
    }

    /// <summary>Sets the extras of a counter, by variable name. Setting a path here approves it on this computer.</summary>
    /// <exception cref="ArgumentException">The text file cannot be used (see <see cref="TextFileProblem"/>).</exception>
    public void SetCounterOptions(string name, CounterOptions options) => Change(name, options, approve: true);

    /// <summary>
    /// Sets the extras without permission to write the text file, for an import and its undo: only the streamer gives that.
    /// A path that was allowed before and stays the same keeps its permission.
    /// </summary>
    internal void PutCounterOptions(string name, CounterOptions options) => Change(name, options, approve: false);

    private void Change(string name, CounterOptions options, bool approve)
    {
        name = name.Trim();
        ArgumentException.ThrowIfNullOrEmpty(name);
        var path = string.IsNullOrWhiteSpace(options.TextFile) ? null : options.TextFile.Trim();
        options = options with { TextFile = path };
        lock (_gate)
        {
            if (approve && path is not null && TextFileProblem(path, name) is { } problem) throw new ArgumentException(problem);
            var old = _counters.GetValueOrDefault(name);
            var approved = _approvedPaths.GetValueOrDefault(name);
            var allowed = approve || (approved == path && old?.TextFile == path) ? path : null;
            if (approved != allowed)
            {
                if (approved is not null) _textFiles?.Forget(Path.GetFullPath(approved));
                if (allowed is null) _approvedPaths.Remove(name);
                else _approvedPaths[name] = allowed;
                if (_counterApprovals is not null)
                {
                    _counterApprovals.Value.Clear();
                    foreach (var (key, value) in _approvedPaths) _counterApprovals.Value[key] = value;
                    _counterApprovals.ScheduleSave();
                }
            }
            if (old == options || (old is null && options.IsDefault))
            {
                if (approved != allowed) WriteTextFile(name);
                return;
            }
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
    public string? TextFileProblem(string path, string? counterName = null)
    {
        path = path.Trim();
        if (ValidateTextFile(path) is { } problem) return problem;
        var key = CounterPathKey(FullCounterPath(path));
        lock (_gate)
        {
            foreach (var (name, approved) in _approvedPaths)
                if (!string.Equals(name, counterName, StringComparison.OrdinalIgnoreCase)
                    && _counters.GetValueOrDefault(name)?.TextFile == approved
                    && string.Equals(CounterPathKey(FullCounterPath(approved)), key, StringComparison.OrdinalIgnoreCase))
                    return "Another counter already uses this file. Pick another one.";
        }
        return null;
    }

    private string? ValidateTextFile(string path)
    {
        if (!OperatingSystem.IsWindows() && path.StartsWith("//", StringComparison.Ordinal))
            return "Pick a local file using a path that starts with a single slash.";
        if (!Path.IsPathFullyQualified(path)) return "Give the whole path of the file, starting from the drive or the top folder.";
        try
        {
            if (OperatingSystem.IsWindows() && IsWindowsFileAlias(path))
                return "Windows cannot use that name. Avoid names like CON or NUL, a colon, and a dot or space at the end.";
            var full = FullCounterPath(path);
            var key = CounterPathKey(full);
            if (_dataFolder.Length > 0 && (string.Equals(key, _dataFolder, StringComparison.OrdinalIgnoreCase)
                || key.StartsWith(Path.EndsInDirectorySeparator(_dataFolder) ? _dataFolder : _dataFolder + Path.DirectorySeparatorChar,
                    StringComparison.OrdinalIgnoreCase)))
                return "That is inside Cuebot's data folder. Pick another file.";
            if (Directory.Exists(full)) return "That is a folder. Name a file inside it.";
            var file = new FileInfo(full);
            if (file.LinkTarget is not null) return "That is a link. Pick a file directly.";
            for (var folder = file.Directory; folder is not null; folder = folder.Parent)
                if (folder.LinkTarget is not null) return "That path goes through a link. Pick a file directly.";
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return "That is not a usable file path.";
        }
        return null;
    }

    private static string CounterPathKey(string fullPath) => OperatingSystem.IsMacOS() ? fullPath.Normalize() : fullPath;

    private static string FullCounterPath(string path)
    {
        var full = Path.GetFullPath(path);
        if (!OperatingSystem.IsMacOS()) return full;

        // These system aliases have fixed targets. Other links are still checked along the resulting path.
        if (UsesMacSystemLink(full, "/tmp") || UsesMacSystemLink(full, "/var")) return "/private" + full;
        return full;
    }

    private static bool UsesMacSystemLink(string path, string alias) =>
        (path == alias || path.StartsWith(alias + "/", StringComparison.Ordinal))
        && new DirectoryInfo(alias).LinkTarget is { } target
        && (target == "private" + alias || target == "/private" + alias);

    private static bool IsWindowsFileAlias(string path)
    {
        path = path.Replace('/', '\\');
        if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
            return true;

        var rootLength = Path.GetPathRoot(path)!.Length;
        if (path.AsSpan(rootLength).Contains(':')) return true;
        foreach (var part in path[rootLength..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
        {
            if (part is "." or "..") continue;
            if (part.EndsWith('.') || part.EndsWith(' ')) return true;
            var name = part.Split('.', 2)[0].TrimEnd().ToUpperInvariant();
            if (name is "CON" or "PRN" or "AUX" or "NUL" or "CONIN$" or "CONOUT$") return true;
            if (name.Length == 4 && (name.StartsWith("COM", StringComparison.Ordinal) || name.StartsWith("LPT", StringComparison.Ordinal))
                && name[3] is (>= '1' and <= '9') or '¹' or '²' or '³') return true;
        }
        return false;
    }

    private void WriteTextFile(string name)
    {
        if (_textFiles is not null && _counters.TryGetValue(name, out var options)
            && options.TextFile is { } path && _approvedPaths.GetValueOrDefault(name) == path)
            _textFiles.Write(Path.GetFullPath(path), _values.TryGetValue(name, out var e) ? VariableResolver.Format(e.Value) : "");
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
    public void SetValue(string name, object? value, bool persist) => SetValue(name, value, persist, quiet: false);

    internal void SetValue(string name, object? value, bool persist, bool quiet)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        value = VariableValues.Normalize(value);
        GlobalVariableChange change;
        lock (_gate) change = Store(name, value, persist);
        Raise(quiet ? change with { Quiet = true } : change);
    }

    /// <summary>What these variables hold now, in the same order; null for one that is not there.</summary>
    internal IReadOnlyList<StoredVariable?> Stored(IEnumerable<string> names)
    {
        lock (_gate) return [.. names.Select(n => _values.TryGetValue(n, out var e) ? new StoredVariable(e.Value, e.Persisted, e.LastWrite) : null)];
    }

    /// <summary>Puts many values in place, or takes them away (null), for an import or its undo. One save, and no trigger fires.</summary>
    internal void Put(IReadOnlyList<(string Name, StoredVariable? Value)> values)
    {
        var changes = new List<GlobalVariableChange>();
        lock (_gate)
        {
            foreach (var (name, value) in values)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(name);
                var old = _values.GetValueOrDefault(name);
                if (old is null && value is null) continue;
                var key = old?.Name ?? name;
                if (value is null) _values.Remove(key);
                else _values[key] = new Entry(key, VariableValues.Normalize(value.Value), value.Persisted, value.LastWrite);
                WriteTextFile(key);
                if (_file is not null && value?.Persisted == true) _file.Value[key] = _values[key].Value;
                else _file?.Value.Remove(key);
                changes.Add(new GlobalVariableChange(key, value is null ? VariableChangeKind.Deleted : old is null ? VariableChangeKind.Created : VariableChangeKind.Updated,
                    old?.Value, value?.Value, (value?.Persisted ?? old?.Persisted) == true) { Quiet = true });
            }
            if (changes.Count > 0) _file?.ScheduleSave();
        }
        foreach (var change in changes) Raise(change);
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
                if (result is decimal sum && _counters.ContainsKey(name) && sum == decimal.Truncate(sum))
                    result = decimal.Truncate(sum);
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

    public bool Remove(string name) => Remove(name, quiet: false);

    internal bool Remove(string name, bool quiet)
    {
        GlobalVariableChange? change = null;
        lock (_gate)
        {
            if (_values.Remove(name, out var old))
            {
                change = new GlobalVariableChange(old.Name, VariableChangeKind.Deleted, old.Value, null, old.Persisted) { Quiet = quiet };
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
        _counterApprovals?.Flush();
        _textFiles?.Flush();
    }

    /// <summary>Writes pending changes to disk now; returns why that failed, or null.</summary>
    public Exception? TrySave() => _file?.TrySave();

    /// <summary>The same for the counters' extras and the permissions for their files.</summary>
    internal Exception? TrySaveCounters() => _countersFile?.TrySave() ?? _counterApprovals?.TrySave();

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
        _counterApprovals?.Dispose();
        _textFiles?.Dispose();
    }

    private sealed record Entry(string Name, object? Value, bool Persisted, DateTimeOffset LastWrite);
}
