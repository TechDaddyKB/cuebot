using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Cuebot.Core.Storage;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>One item to write: what it is now and what it becomes, as JSON. Null means it does not exist.</summary>
public sealed record ImportWrite(string Key, string? Before, string? After)
{
    // A fresh backup can contain exactly the same numbers as an earlier one.
    internal bool Restoring { get; init; }
    internal int? Position { get; init; }
    public override string ToString() => nameof(ImportWrite);
}

/// <summary>
/// One kind of item an import can write, seen as JSON texts by key. Add a store to give a new kind of item the same safety:
/// all or nothing with the others, undo, and repair after a crash.
/// </summary>
public interface IImportStore
{
    /// <summary>Its short, fixed name in the undo data and the ledger ("action").</summary>
    string Kind { get; }

    /// <summary>What to call it in a message ("actions").</summary>
    string Title { get; }

    /// <summary>The items with these keys as they are now; a missing one is left out.</summary>
    IReadOnlyDictionary<string, string> Read(IReadOnlyCollection<string> keys);

    /// <summary>
    /// Stands for what the streamer can edit. It ignores what using an item changes, such as switching it on or approving it,
    /// so only a real edit makes it differ.
    /// </summary>
    string Print(string json);

    /// <summary>Whether an item still counts as the one that was brought in.</summary>
    bool SamePrint(string imported, string now) => string.Equals(imported, now, StringComparison.Ordinal);

    /// <summary>
    /// Whether <paramref name="imported"/> differs from <paramref name="now"/> only in what Cuebot picks from this computer,
    /// which a later import leaves as it was picked the first time.
    /// </summary>
    bool SamePick(string now, string imported) => false;

    /// <summary>
    /// What a newer import writes over an item that is there: <paramref name="imported"/>, as on or off as the item is now.
    /// </summary>
    /// <param name="mayBeOn">False when something in the import has to keep it off.</param>
    string Update(string now, string imported, bool mayBeOn) => imported;

    /// <summary>
    /// What an undo writes over <paramref name="now"/> to get <paramref name="before"/> back: nothing that is off now may be
    /// switched on by it.
    /// </summary>
    string Restore(string now, string before) => before;

    /// <summary>False for something that goes along with other items and is no item to the streamer, so it is not counted.</summary>
    bool Counts(string key) => true;

    /// <summary>What the streamer calls the item, for lists on the screen.</summary>
    string Name(string key, string json);

    /// <summary>
    /// Writes all items, or none and throws <see cref="ImportStaleException"/> when one of them is no longer as it was
    /// (<see cref="ImportWrite.Before"/>). Nothing may run or fire because of it.
    /// </summary>
    Task WriteAsync(IReadOnlyList<ImportWrite> writes);

    /// <summary>The same for a store with so many items that the streamer may want to stop it. Nothing is written then.</summary>
    Task WriteAsync(IReadOnlyList<ImportWrite> writes, CancellationToken cancel) => WriteAsync(writes);

    /// <summary>What the streamer loses when an undo restores the store, one sentence each.</summary>
    IReadOnlyList<string> LostByRestore() => [];

    /// <summary>An import or undo is complete. Undo data of the store's own that nobody can use any more has to go.</summary>
    /// <param name="canUndo">It was an import that wrote to this store, and can be undone.</param>
    void Completed(bool canUndo)
    {
    }

    /// <summary>The store keeps data of its own about an import, beside the items themselves.</summary>
    bool HasImportData => false;

    /// <summary>
    /// The streamer keeps the import for good: what only served to undo or repeat it is deleted, copies of the other bot's data
    /// first of all. Throws when that is not possible; it is called again then, also after a restart.
    /// </summary>
    void Finish(DateTimeOffset at)
    {
    }

    /// <summary>Puts everything on the disk now; returns why that failed, or null.</summary>
    Exception? TrySave();
}

/// <summary>Something in Cuebot changed between looking at it and writing it.</summary>
public sealed class ImportStaleException() : Exception("Something in Cuebot changed in the meantime. Check the import again.");

/// <summary>The one way items become text in import data, so that texts can be compared.</summary>
internal static class ImportJson
{
    public static readonly JsonSerializerOptions Options = new(Json.Options) { WriteIndented = false };

    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);

    public static T Read<T>(string json) => JsonSerializer.Deserialize<T>(json, Options) ?? throw new JsonException("Empty item");

    public static string Hash(string text) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    public static void ThrowIfStale(IEnumerable<ImportWrite> writes, IReadOnlyDictionary<string, string> now)
    {
        foreach (var write in writes)
            if (!string.Equals(now.GetValueOrDefault(write.Key), write.Before, StringComparison.Ordinal)) throw new ImportStaleException();
    }
}
