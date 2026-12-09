using System.Text.Json;

namespace Cuebot.Donations;

/// <summary>
/// Remembers the last few hundred event ids so a re-sent event is published once. With a <c>path</c> the ids are also
/// kept on disk, so they survive a restart.
/// </summary>
internal sealed class RecentIds
{
    private readonly HashSet<string> _set = new(StringComparer.Ordinal);
    private readonly Queue<string> _order = new();
    private readonly object _gate = new();
    private readonly int _capacity;
    private readonly string? _path;

    public RecentIds(int capacity = 500, string? path = null)
    {
        _capacity = capacity;
        _path = path;
        if (_path is not null) Load();
    }

    /// <summary>True the first time an id is seen. Empty ids are never deduplicated.</summary>
    public bool Add(string id) => AddAll([id]);

    /// <summary>
    /// True when none of the (non-empty) keys was seen before; then all of them are remembered. An event without
    /// keys is always new.
    /// </summary>
    public bool AddAll(IReadOnlyList<string> keys)
    {
        var real = keys.Where(k => k.Length > 0).Distinct(StringComparer.Ordinal).ToArray();
        if (real.Length == 0) return true;
        lock (_gate)
        {
            if (real.Any(_set.Contains)) return false;
            foreach (var key in real) Remember(key);
            Save();
            return true;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _set.Clear();
            _order.Clear();
            Save();
        }
    }

    private void Remember(string key)
    {
        _set.Add(key);
        _order.Enqueue(key);
        while (_order.Count > _capacity) _set.Remove(_order.Dequeue());
    }

    private void Load()
    {
        if (_path is null) return;
        try
        {
            if (!File.Exists(_path)) return;
            var keys = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(_path)) ?? [];
            foreach (var key in keys.Where(k => !string.IsNullOrEmpty(k)).Distinct(StringComparer.Ordinal)) Remember(key);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // A broken file only means an old id is not recognised; start empty.
        }
    }

    /// <summary>Written synchronously (atomic rename): the file is small and must be on disk before the event goes out.</summary>
    private void Save()
    {
        if (_path is null) return;
        try
        {
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_order));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Not fatal: the in-memory set still works until Cuebot restarts.
        }
    }
}
