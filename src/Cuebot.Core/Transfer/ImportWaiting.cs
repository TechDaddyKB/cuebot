using System.Text.Json;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Transfer;

/// <summary>
/// The imported items the user has not switched on yet, so the list is still there after a restart: signing in and connecting
/// everything after a move takes more than one evening.
/// </summary>
internal sealed class ImportWaiting(AppPaths? paths, AppLog? log)
{
    internal const string FileName = "import-off.json";

    private sealed record Row(TransferKind Kind, Guid Id, string Name, bool WasOn, string ReviewReason, IReadOnlyList<string> Details, IReadOnlyCollection<Guid> Actions);

    private readonly object _gate = new();
    private List<Row>? _rows;

    public IReadOnlyList<ImportedOffItem> Items(string? profileId)
    {
        lock (_gate) return [.. Rows().Select(r => new ImportedOffItem(r.Kind, r.Id, r.Name, r.WasOn, r.ReviewReason, r.Details) { ImportedActions = r.Actions, ProfileId = profileId })];
    }

    public void Add(IReadOnlyCollection<ImportedOffItem> items)
    {
        if (items.Count == 0) return;
        var ids = items.Select(i => i.Id).ToHashSet();
        lock (_gate) Save([.. Rows().Where(r => !ids.Contains(r.Id)), .. items.Select(i => new Row(i.Kind, i.Id, i.Name, i.WasOn, i.ReviewReason, i.Details, i.ImportedActions))]);
    }

    public void Remove(IEnumerable<Guid> ids)
    {
        var gone = ids.ToHashSet();
        lock (_gate)
            if (Rows().Any(r => gone.Contains(r.Id))) Save([.. Rows().Where(r => !gone.Contains(r.Id))]);
    }

    private List<Row> Rows()
    {
        if (_rows is not null) return _rows;
        try
        {
            if (paths is not null && File.Exists(paths.File(FileName))) return _rows = JsonSerializer.Deserialize<List<Row>>(File.ReadAllText(paths.File(FileName)), Json.Options) ?? [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log?.Warn("Import", $"The list of imported items that are still off could not be read: {ex.Message}");
        }
        return _rows = [];
    }

    // Only a reminder: when it cannot be saved, the items can still be switched on, on their own pages.
    private void Save(List<Row> rows)
    {
        _rows = rows;
        if (paths is null) return;
        try
        {
            var file = paths.File(FileName);
            if (rows.Count == 0) File.Delete(file);
            else
            {
                File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(rows, Json.Options));
                File.Move(file + ".tmp", file, overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.Warn("Import", $"The list of imported items that are still off could not be saved: {ex.Message}");
        }
    }
}
