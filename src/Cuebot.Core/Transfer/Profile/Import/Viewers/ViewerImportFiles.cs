using System.Text.Json;
using System.Text.Json.Serialization;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Core.Users;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>What an import knows about one account: what it had in Cuebot before, and what was written.</summary>
internal sealed class ViewerImportAccount
{
    /// <summary>Before the first import, by currency (<see cref="ViewerImportState.Currencies"/>); null when there was nothing.</summary>
    public long[]? Before { get; set; }
    public long MinutesBefore { get; set; }

    /// <summary>The last import set the balances to this; null when it did not touch the account.</summary>
    public long[]? Wrote { get; set; }
    public long? MinutesWrote { get; set; }
}

/// <summary>Somebody who is not in Cuebot yet, with everything they own.</summary>
internal sealed class WaitingEntry
{
    public Guid Id { get; set; }
    public ViewerWaitReason Reason { get; set; }

    /// <summary>Accounts with an id.</summary>
    public ViewerRef[] Accounts { get; set; } = [];

    /// <summary>A name without an id, or an account on a platform Cuebot does not have.</summary>
    public ViewerRef[]? Others { get; set; }

    /// <summary>By <see cref="Points.ImportedPoints.Id"/>.</summary>
    public Dictionary<Guid, long>? Points { get; set; }
    public long Minutes { get; set; }
    public string? Title { get; set; }
    public string? Note { get; set; }
    public bool Excluded { get; set; }
    public int Strikes { get; set; }
    public Guid? Welcome { get; set; }
    public DateTimeOffset? LastActive { get; set; }

    /// <summary>Start of the wait when the source has no reliable activity date.</summary>
    public DateTimeOffset? Noticed { get; set; }

    /// <summary>When YouTube was asked about the channel and did not know it.</summary>
    public DateTimeOffset? Asked { get; set; }

    /// <summary>The person is in Cuebot already, and only this link to them waits.</summary>
    public ViewerRef? LinkTo { get; set; }

    public WaitingEntry Copy() => (WaitingEntry)MemberwiseClone();

    public WaitingEntry Again(DateTimeOffset asked)
    {
        var copy = Copy();
        (copy.Reason, copy.Asked) = (ViewerWaitReason.NotFound, asked);
        return copy;
    }
}

/// <summary>How to go back: the values something had before it was written. Null in here means that there was none.</summary>
internal sealed class ViewerImportRecord
{
    public Guid Run { get; set; }

    /// <summary>The state before; null in the record of a gift to a waiting viewer, which is part of the import before it.</summary>
    public ViewerImportState? State { get; set; }

    /// <summary>The user variable of each currency.</summary>
    public List<string> Variables { get; set; } = [];
    public List<ViewerRecordRow> Rows { get; set; } = [];
    public List<StrikeChange>? Strikes { get; set; }
    public Dictionary<string, AccountLinkGroup?> Links { get; set; } = [];
    public Dictionary<string, ViewerNote?> Notes { get; set; } = [];

    /// <summary>The group that was changed, or null.</summary>
    public string? Group { get; set; }
    public GroupDefinition? GroupBefore { get; set; }

    /// <summary>Whether watch time left that group out; null when that was not changed.</summary>
    public bool? LeftOutBefore { get; set; }
}

internal sealed class ViewerRecordRow
{
    public string Platform { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Name { get; set; } = "";

    /// <summary>The numbers of <see cref="ViewerImportRecord.Variables"/> that were written, and what was there.</summary>
    public int[]? At { get; set; }
    public StoredVariable?[]? Before { get; set; }
    public bool HasMinutes { get; set; }
    public WatchTimeEntry? Minutes { get; set; }

    [JsonIgnore]
    public string Key => ViewerMove.Key(Platform, UserId);
}

internal sealed record ViewerUndoStep(Guid Run, string? From);

/// <summary>import-viewers.json: what the import of viewers has to remember. Private: it holds the waiting viewers.</summary>
internal sealed class ViewerImportState
{
    public int Version { get; set; } = 1;

    /// <summary>Stands for what was imported. The other parts of an import see only this, never a viewer.</summary>
    public string? Token { get; set; }

    /// <summary>The write that made this state.</summary>
    public Guid Run { get; set; }

    /// <summary>Changes even for edits outside an import, like a claim or an erasure.</summary>
    public Guid Revision { get; set; }

    /// <summary>When the streamer stopped using the other bot. Numbers are not imported after that.</summary>
    public DateTimeOffset? Switched { get; set; }

    /// <summary>Random salt for detecting changes to private notes. Erasure uses a separate local key.</summary>
    public string Salt { get; set; } = "";
    // The key stays in the local encrypted secret store. A backup has only the reference.
    public string? ErasureKeyId { get; set; }
    [JsonIgnore] public byte[]? ErasureKey { get; set; }
    public HashSet<string> Erased { get; set; } = new(StringComparer.Ordinal);

    public List<Guid> Currencies { get; set; } = [];
    public bool HasMinutes { get; set; }
    public Dictionary<string, ViewerImportAccount> Accounts { get; set; } = new(StringComparer.Ordinal);

    /// <summary>Accounts the import linked, marked or gave a note once. What the streamer or viewer changes after that stays.</summary>
    public HashSet<string> Linked { get; set; } = new(StringComparer.Ordinal);
    public HashSet<string> Marked { get; set; } = new(StringComparer.Ordinal);
    public Dictionary<string, string> Noted { get; set; } = new(StringComparer.Ordinal);
    public string? Group { get; set; }
    public List<WaitingEntry> Waiting { get; set; } = [];
    public Dictionary<string, StrikeStamp>? Strikes { get; set; }
    public Dictionary<string, Guid>? Welcomes { get; set; }

    /// <summary>Who the streamer said a waiting person is, so the next import knows it too.</summary>
    public Dictionary<Guid, ViewerRef> Known { get; set; } = [];

    /// <summary>Which account received each source credit. A new backup can move the same row elsewhere.</summary>
    public Dictionary<Guid, string> Recipients { get; set; } = [];

    /// <summary>People the streamer left out for good, by their id in the source.</summary>
    public HashSet<Guid>? LeftOut { get; set; }

    /// <summary>When the import was finished. Everything about single viewers was deleted then, but who was erased.</summary>
    public DateTimeOffset? Finished { get; set; }

    /// <summary>YouTube viewers who were taken off the list because they stayed away too long.</summary>
    public int Expired { get; set; }

    /// <summary>What waiting viewers were given since, to undo it with the import.</summary>
    public List<ViewerImportRecord> Given { get; set; } = [];

    /// <summary>The records that lead back from here.</summary>
    public List<ViewerUndoStep> Undo { get; set; } = [];

    public ViewerImportState Copy() => (ViewerImportState)MemberwiseClone();
}

/// <summary>
/// The files of an import of viewers. They are written as streams, because there can be a hundred thousand people in them,
/// and only the owner of the computer account can read them.
/// </summary>
internal sealed class ViewerImportFiles(AppPaths paths, AppLog log)
{
    public const string StateName = "import-viewers.json";
    /// <summary>There only while viewers are written.</summary>
    public const string MovingName = "import-viewers-moving.json";
    /// <summary>Followed by the run and ".json".</summary>
    public const string UndoPrefix = "import-viewers-undo-";
    private const string LockName = "import-viewers-lock.tmp";

    private static readonly JsonSerializerOptions Options = new(ImportJson.Options)
    {
        IgnoreReadOnlyProperties = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    internal sealed record Moving(Guid Run);

    /// <summary>For tests: told before a file is written or deleted.</summary>
    internal Action<string>? Writing { get; set; }

    private string UndoPath(Guid run) => paths.File($"{UndoPrefix}{run:N}.json");

    /// <summary>Held while something is written. A second Cuebot on this folder must not take a write that goes on for one that was cut off.</summary>
    public FileStream Lock(ViewerImportState state)
    {
        FileStream lease;
        try
        {
            lease = new FileStream(paths.File(LockName), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new IOException("Another Cuebot is writing viewers in this folder.");
        }
        try
        {
            // A second process may have opened the folder before this one finished writing.
            var path = paths.File(StateName);
            var current = File.Exists(path) ? ReadStamp(path) : new Stamp(default, default);
            if (current.Run != state.Run || current.Revision != state.Revision) throw new ImportStaleException();
            return lease;
        }
        catch
        {
            lease.Dispose();
            throw;
        }
    }

    private sealed record Stamp(Guid Run, Guid Revision);

    private static Stamp ReadStamp(string path)
    {
        using var file = File.OpenRead(path);
        return JsonSerializer.Deserialize<Stamp>(file, Options) ?? throw new IOException("Could not check the saved import.");
    }

    public bool IsMoving => File.Exists(paths.File(MovingName));

    public ViewerImportState LoadState()
    {
        var state = Load<ViewerImportState>(paths.File(StateName)) ?? new();
        if (state.ErasureKeyId is { } id && SecretStore.For(paths.Root).Get(StateName, "/erasureKey", id) is { Length: 64 } key && key.All(char.IsAsciiHexDigit))
            state.ErasureKey = Convert.FromHexString(key);
        return state;
    }

    public void RequireErasureKey(ViewerImportState state)
    {
        if (state.ErasureKey is not null) return;
        if (state.ErasureKeyId is not null) throw new IOException("Cannot read the local key for forgotten viewers.");
        var store = SecretStore.For(paths.Root);
        var key = System.Security.Cryptography.RandomNumberGenerator.GetBytes(32);
        state.ErasureKeyId = store.Update(StateName, [new SecretSlot("/erasureKey", Convert.ToHexString(key), null, true)])[0]
            ?? throw new IOException("Cannot save the local key for forgotten viewers.");
        state.ErasureKey = key;
    }

    public void SaveState(ViewerImportState state)
    {
        state.Revision = Guid.NewGuid();
        Save(paths.File(StateName), state);
    }

    public Moving? LoadMoving() => Load<Moving>(paths.File(MovingName));
    public void SaveMoving(Guid run) => Save(paths.File(MovingName), new Moving(run));
    public void DeleteMoving()
    {
        Writing?.Invoke("delete " + MovingName);
        File.Delete(paths.File(MovingName));
    }

    public bool HasRecord(Guid run) => File.Exists(UndoPath(run));
    public ViewerImportRecord? LoadRecord(Guid run) => Load<ViewerImportRecord>(UndoPath(run));
    public void SaveRecord(ViewerImportRecord record) => Save(UndoPath(record.Run), record);

    public IReadOnlyList<Guid> Records() =>
        [.. Directory.EnumerateFiles(Path.GetDirectoryName(paths.File(StateName))!, UndoPrefix + "*.json")
            .Select(f => Guid.TryParseExact(Path.GetFileNameWithoutExtension(f)[UndoPrefix.Length..], "N", out var run) ? run : Guid.Empty).Where(r => r != Guid.Empty)];

    public void DeleteRecord(Guid run)
    {
        try
        {
            File.Delete(UndoPath(run));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warn("Import", $"Could not delete old undo data of viewers ({ex.GetType().Name})");
        }
    }

    /// <summary>There is a file beside the state that tells something about viewers.</summary>
    public bool HasOthers => Others().Any();

    /// <summary>All of them, also what was set aside. Throws when one cannot be deleted.</summary>
    public void DeleteOthers()
    {
        foreach (var file in Others())
        {
            Writing?.Invoke("delete " + (Path.GetFileName(file).StartsWith(UndoPrefix, StringComparison.Ordinal) ? "record" : Path.GetFileName(file)));
            File.Delete(file);
        }
    }

    private IReadOnlyList<string> Others() =>
        [.. Directory.EnumerateFiles(paths.Root, "import-viewers*").Where(f => Path.GetFileName(f) is not (StateName or LockName)).Order(StringComparer.Ordinal)];

    private void Save<T>(string path, T value)
    {
        Writing?.Invoke(Path.GetFileName(path) is var name && name.StartsWith(UndoPrefix, StringComparison.Ordinal) ? "record" : name);
        var temp = path + ".tmp";
        var options = new FileStreamOptions { Mode = FileMode.Create, Access = FileAccess.Write, Share = FileShare.None, BufferSize = 1 << 16 };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        File.Delete(temp);
        try
        {
            using (var stream = new FileStream(temp, options))
            {
                JsonSerializer.Serialize(stream, value, Options);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            File.Delete(temp);
        }
    }

    private T? Load<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16);
            return JsonSerializer.Deserialize<T>(stream, Options);
        }
        catch (JsonException)
        {
            // The message of the exception can quote the file, and the file is about people.
            log.Error("Import", $"{Path.GetFileName(path)} is damaged. It is kept as {Path.GetFileName(path)}.damaged");
            File.Move(path, path + ".damaged", overwrite: true);
            return null;
        }
    }
}
