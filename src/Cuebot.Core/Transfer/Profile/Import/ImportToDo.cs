using System.Text.Json.Serialization;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>One thing the streamer has to do after an import, ticked off when it is done.</summary>
public sealed class ImportToDoItem
{
    /// <summary>The same for the same task in every import.</summary>
    public Guid Id { get; set; }
    public MoveTaskKind Kind { get; set; }
    public string Text { get; set; } = "";

    /// <summary>How many items need it. Which ones is only in the report: names are not kept here.</summary>
    public int Count { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Done { get; set; }

    public override string ToString() => $"{nameof(ImportToDoItem)} ({Kind})";
}

/// <summary>import-todo.json.</summary>
public sealed class ImportToDoFile
{
    public int Version { get; set; } = 1;
    public List<ImportToDoItem> Items { get; set; } = [];
}

/// <summary>The list after an import, as one item for the import and its undo.</summary>
internal sealed class ImportToDoList : IImportStore, IDisposable
{
    public const string Id = "todo";
    public const string Key = "list";
    public const string FileName = "import-todo.json";

    private readonly JsonFile<ImportToDoFile> _file;
    private readonly object _gate = new();

    public ImportToDoList(AppPaths paths, AppLog log)
    {
        _file = new JsonFile<ImportToDoFile>(paths.File(FileName), log);
        _file.Value.Items ??= [];
    }

    public string Kind => Id;
    public string Title => "to-do list";

    public IReadOnlyList<ImportToDoItem> Items
    {
        get { lock (_gate) return Json.Clone(_file.Value.Items); }
    }

    public bool SetDone(Guid id, bool done)
    {
        lock (_gate)
        {
            if (_file.Value.Items.FirstOrDefault(i => i.Id == id) is not { } item) return false;
            if (item.Done == done) return true;
            item.Done = done;
            _file.ScheduleSave();
            return true;
        }
    }

    /// <summary>The tasks of a report, with the ticks of the ones that are on the list already.</summary>
    public string? From(IEnumerable<MoveTask> tasks)
    {
        var done = Items.Where(i => i.Done).Select(i => i.Id).ToHashSet();
        var items = tasks.Select(t =>
        {
            var id = SourceProfileIds.Derive("to-do", $"{t.Kind}\n{t.Text}");
            return new ImportToDoItem { Id = id, Kind = t.Kind, Text = t.Text, Count = t.Items.Count, Done = done.Contains(id) };
        }).DistinctBy(i => i.Id).ToList();
        return items.Count == 0 ? null : ImportJson.Write(items);
    }

    public IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys)
    {
        lock (_gate)
            return keys.Contains(Key) && _file.Value.Items.Count > 0 ? new Dictionary<string, string> { [Key] = ImportJson.Write(_file.Value.Items) } : new Dictionary<string, string>();
    }

    public string Print(string json)
    {
        var items = ImportJson.Read<List<ImportToDoItem>>(json);
        foreach (var item in items) item.Done = false;
        return ImportJson.Hash(ImportJson.Write(items));
    }

    public string Restore(string now, string before)
    {
        var done = ImportJson.Read<List<ImportToDoItem>>(now).Where(i => i.Done).Select(i => i.Id).ToHashSet();
        var items = ImportJson.Read<List<ImportToDoItem>>(before);
        foreach (var item in items) item.Done |= done.Contains(item.Id);
        return ImportJson.Write(items);
    }

    public string Name(string key, string json) => "";

    public Task WriteAsync(IReadOnlyList<ImportWrite> writes)
    {
        lock (_gate)
        {
            ImportJson.ThrowIfStale(writes, Read([Key]));
            foreach (var write in writes)
            {
                _file.Value.Items = write.After is null ? [] : ImportJson.Read<List<ImportToDoItem>>(write.After);
                _file.ScheduleSave();
            }
        }
        return Task.CompletedTask;
    }

    public Exception? TrySave() => _file.TrySave();
    public void Dispose() => _file.Dispose();
}
