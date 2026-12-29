using System.Text.Json;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Transfer;

/// <summary>
/// The imported items the user has not switched on yet and what they still have to do, so both lists are there after a restart: signing in and connecting
/// everything after a move takes more than one evening.
/// </summary>
internal sealed class ImportWaiting(AppPaths? paths, AppLog? log)
{
    internal const string FileName = "import-off.json";

    private sealed record Row(TransferKind Kind, Guid Id, string Name, bool WasOn, string ReviewReason, IReadOnlyList<string> Details, IReadOnlyCollection<Guid> Actions);

    private sealed record Kept(IReadOnlyList<Row> Items, IReadOnlyList<string> ToDo);

    private readonly object _gate = new();
    private Kept? _kept;

    public IReadOnlyList<string> ToDo
    {
        get { lock (_gate) return Read().ToDo; }
    }

    public void SetToDo(IEnumerable<string> tasks)
    {
        List<string> now = [.. tasks.Distinct()];
        lock (_gate)
            if (!now.SequenceEqual(Read().ToDo)) Save(Read() with { ToDo = now });
    }

    public IReadOnlyList<ImportedOffItem> Items(string? profileId)
    {
        lock (_gate) return [.. Read().Items.Select(r => new ImportedOffItem(r.Kind, r.Id, r.Name, r.WasOn, r.ReviewReason, r.Details) { ImportedActions = r.Actions, ProfileId = profileId })];
    }

    public void Add(IReadOnlyCollection<ImportedOffItem> items)
    {
        if (items.Count == 0) return;
        var ids = items.Select(i => i.Id).ToHashSet();
        lock (_gate) Save(Read() with { Items = [.. Read().Items.Where(r => !ids.Contains(r.Id)), .. items.Select(i => new Row(i.Kind, i.Id, i.Name, i.WasOn, i.ReviewReason, i.Details, i.ImportedActions))] });
    }

    public void Remove(IEnumerable<Guid> ids)
    {
        var gone = ids.ToHashSet();
        lock (_gate)
            if (Read().Items.Any(r => gone.Contains(r.Id))) Save(Read() with { Items = [.. Read().Items.Where(r => !gone.Contains(r.Id))] });
    }

    private Kept Read()
    {
        if (_kept is not null) return _kept;
        try
        {
            if (paths is not null && File.Exists(paths.File(FileName))
                && JsonSerializer.Deserialize<Kept>(File.ReadAllText(paths.File(FileName)), Json.Options) is { Items: not null, ToDo: not null } kept)
                return _kept = kept;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            log?.Warn("Import", $"The list of imported items that are still off could not be read: {ex.Message}");
        }
        return _kept = new([], []);
    }

    // Only a reminder: when it cannot be saved, the items can still be switched on, on their own pages.
    private void Save(Kept kept)
    {
        _kept = kept;
        if (paths is null) return;
        try
        {
            var file = paths.File(FileName);
            if (kept is { Items.Count: 0, ToDo.Count: 0 }) File.Delete(file);
            else
            {
                File.WriteAllText(file + ".tmp", JsonSerializer.Serialize(kept, Json.Options));
                File.Move(file + ".tmp", file, overwrite: true);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log?.Warn("Import", $"The list of imported items that are still off could not be saved: {ex.Message}");
        }
    }
}
