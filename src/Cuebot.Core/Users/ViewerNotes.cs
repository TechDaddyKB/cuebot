using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Users;

/// <summary>What the streamer keeps about one viewer.</summary>
/// <param name="Platform">Lower case.</param>
/// <param name="Title">The streamer's own title for them, or "".</param>
public sealed record ViewerNote(string Platform, string UserId, string UserName, string Title, string Note)
{
    [JsonIgnore]
    internal string Key => ViewerMove.Key(Platform, UserId);

    [JsonIgnore]
    public bool IsEmpty => string.IsNullOrWhiteSpace(Title) && string.IsNullOrWhiteSpace(Note);

    public override string ToString() => nameof(ViewerNote);   // never in a log
}

/// <summary>viewer-notes.json.</summary>
public sealed class ViewerNotesFile
{
    public int Version { get; set; } = 1;
    public List<ViewerNote> Viewers { get; set; } = [];
}

/// <summary>
/// The streamer's private notes about viewers, shown on the Users page. Apart from the notes moderators share in the mod
/// log: those need identity links, and other people read them. Nothing here goes to the portal, to moderators, to a shared
/// export or to a log. Thread-safe.
/// </summary>
public sealed class ViewerNotes : IViewerDataStore, IDisposable
{
    public const string FileName = "viewer-notes.json";
    public const int LongestNote = 20_000;
    public const int LongestTitle = 200;

    private readonly JsonFile<ViewerNotesFile>? _file;
    private readonly Dictionary<string, ViewerNote> _notes = new(StringComparer.Ordinal);
    private readonly AccountLinks? _links;
    private readonly object _gate = new();

    /// <param name="paths">Null keeps everything in memory (tests).</param>
    public ViewerNotes(AppPaths? paths, AppLog log, AccountLinks? links = null)
    {
        _links = links;
        if (paths is null) return;
        _file = new JsonFile<ViewerNotesFile>(paths.File(FileName), log);
        foreach (var note in _file.Value.Viewers ?? [])
            if (note is { Platform.Length: > 0, UserId.Length: > 0 }) _notes[note.Key] = note with { UserName = note.UserName ?? "", Title = note.Title ?? "", Note = note.Note ?? "" };
    }

    public event Action? Changed;

    /// <summary>Everyone the streamer keeps something about.</summary>
    public IReadOnlyList<ViewerNote> List()
    {
        lock (_gate) return [.. _notes.Values];
    }

    /// <summary>The note of this account, or else of one linked to it; null when there is none.</summary>
    public ViewerNote? Get(string platform, string userId)
    {
        var accounts = (_links?.LinkedTo(platform, userId).Select(a => a.Key) ?? []).Prepend(ViewerMove.Key(UserVariables.NormalizePlatform(platform), userId));
        lock (_gate) return accounts.Select(k => _notes.GetValueOrDefault(k)).FirstOrDefault(n => n is not null);
    }

    /// <summary>Saves the note and title of a viewer; empty ones take it away.</summary>
    public void Set(string platform, string userId, string userName, string title, string note)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(platform);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        var old = Get(platform, userId);   // on the account that has it
        var now = new ViewerNote(old?.Platform ?? UserVariables.NormalizePlatform(platform), old?.UserId ?? userId, old?.UserName ?? userName, Cut(title, LongestTitle), Cut(note, LongestNote));
        if (now == old || old is null && now.IsEmpty) return;
        Replace(new Dictionary<string, ViewerNote?> { [now.Key] = now.IsEmpty ? null : now });

        static string Cut(string text, int most) => text.Trim() is var t && t.Length > most ? t[..most] : t;
    }

    internal Dictionary<string, ViewerNote> All()
    {
        lock (_gate) return new(_notes, StringComparer.Ordinal);
    }

    /// <summary>Puts notes in place by <see cref="ViewerNote.Key"/>, or takes them away (null).</summary>
    internal void Replace(IReadOnlyDictionary<string, ViewerNote?> notes)
    {
        if (notes.Count == 0) return;
        lock (_gate)
        {
            foreach (var (key, note) in notes)
                if (note is null) _notes.Remove(key);
                else _notes[key] = note;
            Save();
        }
        Changed?.Invoke();
    }

    internal Exception? TrySave() => _file?.TrySave();

    string IViewerDataStore.Name => "viewer notes";

    IEnumerable<ViewerHolding> IViewerDataStore.Holdings(string platform)
    {
        platform = UserVariables.NormalizePlatform(platform);
        lock (_gate) return _notes.Values.Where(n => n.Platform == platform).Select(n => new ViewerHolding(n.UserId, n.UserName, true)).ToArray();
    }

    int IViewerDataStore.Forget(Func<ViewerRef, bool> match)
    {
        string[] gone;
        lock (_gate) gone = [.. _notes.Values.Where(n => match(new ViewerRef(n.Platform, n.UserId, n.UserName))).Select(n => n.Key)];
        Replace(gone.ToDictionary(k => k, _ => (ViewerNote?)null));
        return gone.Length;
    }

    void IViewerDataStore.Rename(string platform, IReadOnlyDictionary<string, ViewerName> names)
    {
        platform = UserVariables.NormalizePlatform(platform);
        Dictionary<string, ViewerNote?> renamed;
        lock (_gate)
            renamed = _notes.Values.Where(n => n.Platform == platform && names.ContainsKey(n.UserId)).Select(n => n with { UserName = names[n.UserId].Replace(n.UserName) })
                .Where(n => _notes[n.Key] != n).ToDictionary(n => n.Key, n => (ViewerNote?)n);
        Replace(renamed);
    }

    JsonNode? IViewerDataStore.Export(IReadOnlyList<ViewerRef> accounts)
    {
        lock (_gate)
        {
            var held = accounts.Where(a => a.UserId.Length > 0).Select(a => _notes.GetValueOrDefault(ViewerMove.Key(a.Platform, a.UserId))).OfType<ViewerNote>().ToArray();
            return held.Length == 0 ? null : new JsonArray([.. held.Select(n => (JsonNode)new JsonObject { ["platform"] = n.Platform, ["userId"] = n.UserId, ["title"] = n.Title, ["note"] = n.Note })]);
        }
    }

    private void Save()
    {
        if (_file is null) return;
        _file.Value.Viewers = [.. _notes.Values.OrderBy(n => n.Key, StringComparer.Ordinal)];
        _file.ScheduleSave();
    }

    public void Dispose() => _file?.Dispose();
}
