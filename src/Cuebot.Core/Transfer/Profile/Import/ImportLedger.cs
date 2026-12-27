using System.Text.Json.Serialization;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>What is remembered of one imported item. Only ids, hashes and times: no names, texts, viewers or logins.</summary>
public sealed class ImportLedgerEntry
{
    /// <summary>Stands for the item in the other bot: the same on every import of the same profile, and not to be turned back.</summary>
    public Guid Source { get; set; }

    /// <summary>The kind of Cuebot item (<see cref="IImportStore.Kind"/>). Its id is the key of the entry.</summary>
    public string Kind { get; set; } = "";

    /// <summary>What was brought in (<see cref="IImportStore.Print"/>).</summary>
    public string Print { get; set; } = "";

    /// <summary>It was switched on in the other bot.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool WasOn { get; set; }

    /// <summary>Eligible, still off and not dismissed. Written in the same transaction as the item.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool OfferSwitchOn { get; set; }

    public DateTimeOffset At { get; set; }

    /// <summary>The source file date, when known. An earlier date warrants a check before replacing this item.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? SourceSaved { get; set; }
}

/// <summary>import-ledger.json: which Cuebot items came from another bot's profile.</summary>
public sealed class ImportLedgerFile
{
    public int Version { get; set; } = 1;

    /// <summary>The last import or undo that was carried out completely.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? LastRun { get; set; }

    /// <summary>By the id of the Cuebot item. A variable has no id, so it gets one made from its source.</summary>
    public Dictionary<Guid, ImportLedgerEntry> Items { get; set; } = [];
}

/// <summary>
/// The ledger as a store of its own. It is written last, so its <see cref="Run"/> tells after a crash whether everything
/// before it is there.
/// </summary>
internal sealed class ImportLedger : IImportStore, IDisposable
{
    public const string Id = "ledger";
    public const string Run = "run";
    public const string FileName = "import-ledger.json";

    private readonly JsonFile<ImportLedgerFile> _file;
    private readonly object _gate = new();

    public ImportLedger(AppPaths paths, AppLog log)
    {
        _file = new JsonFile<ImportLedgerFile>(paths.File(FileName), log);
        _file.Value.Items ??= [];
    }

    public string Kind => Id;
    public string Title => "import records";

    public ImportLedgerEntry? Find(Guid item)
    {
        lock (_gate) return _file.Value.Items.GetValueOrDefault(item);
    }

    public Guid? LastRun
    {
        get { lock (_gate) return _file.Value.LastRun; }
    }

    /// <summary>Something of an import is in Cuebot, or was and the streamer deleted it.</summary>
    public bool HasItems
    {
        get { lock (_gate) return _file.Value.Items.Count > 0; }
    }

    // Called under the import lock. A second host may have loaded these stores before the first one committed.
    public void CheckCurrent()
    {
        try
        {
            var saved = File.Exists(_file.FilePath) ? ImportJson.Read<ImportLedgerFile>(File.ReadAllText(_file.FilePath)).LastRun : null;
            if (saved != LastRun) throw new ImportStaleException();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Text.Json.JsonException)
        {
            throw new ImportStaleException();
        }
    }

    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys)
    {
        lock (_gate)
        {
            var found = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var key in keys)
            {
                if (key == Run)
                {
                    if (_file.Value.LastRun is { } run) found[key] = ImportJson.Write(run);
                }
                else if (Guid.TryParse(key, out var id) && _file.Value.Items.TryGetValue(id, out var entry)) found[key] = ImportJson.Write(entry);
            }
            return found;
        }
    }

    public string Print(string json)
    {
        // Dismissing a suggestion is not an edit to the imported item. Undo must still remove it.
        if (!json.StartsWith('{')) return ImportJson.Hash(json);   // run id
        var entry = ImportJson.Read<ImportLedgerEntry>(json);
        entry.OfferSwitchOn = false;
        return ImportJson.Hash(ImportJson.Write(entry));
    }

    internal Dictionary<Guid, string> Offered()
    {
        lock (_gate)
        {
            if (!_file.Value.Items.Values.Any(i => i.OfferSwitchOn)) return [];
            // Another window can dismiss an offer without making a new import.
            var saved = ImportJson.Read<ImportLedgerFile>(File.ReadAllText(_file.FilePath));
            if (saved.LastRun != LastRun) throw new ImportStaleException();
            return saved.Items.Where(i => i.Value.OfferSwitchOn).ToDictionary(i => i.Key, i => i.Value.Kind);
        }
    }

    internal void Dismiss(IEnumerable<Guid> ids)
    {
        lock (_gate)
        {
            CheckCurrent();
            var saved = ImportJson.Read<ImportLedgerFile>(File.ReadAllText(_file.FilePath));
            foreach (var id in ids)
                if (saved.Items.TryGetValue(id, out var item)) item.OfferSwitchOn = false;
            foreach (var (id, item) in _file.Value.Items)
                item.OfferSwitchOn &= saved.Items.GetValueOrDefault(id)?.OfferSwitchOn == true;
            _file.ScheduleSave();
            if (_file.TrySave() is { } error) throw new IOException("Could not save the list.", error);
        }
    }
    public string Name(string key, string json) => "";

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
    {
        lock (_gate)
        {
            ImportJson.ThrowIfStale(writes, Read([.. writes.Select(w => w.Key)]));
            foreach (var (key, _, after) in writes)
            {
                if (key == Run) _file.Value.LastRun = after is null ? null : ImportJson.Read<Guid?>(after);
                else if (after is null) _file.Value.Items.Remove(Guid.Parse(key));
                else _file.Value.Items[Guid.Parse(key)] = ImportJson.Read<ImportLedgerEntry>(after);
            }
            _file.ScheduleSave();
        }
        return Task.CompletedTask;
    }

    public Exception? TrySave() => _file.TrySave();
    public void Dispose() => _file.Dispose();
}
