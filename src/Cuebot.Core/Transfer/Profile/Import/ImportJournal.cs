using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Cuebot.Core.Logging;

namespace Cuebot.Core.Transfer.Profile.Import;

/// <summary>One item an import (or an undo) writes: how to take it back, and how to see that it is still the one written.</summary>
internal sealed class ImportJournalItem
{
    public string Store { get; set; } = "";
    public string Key { get; set; } = "";

    /// <summary>Stands for the source item this belongs to. Its parts are kept or undone together.</summary>
    public Guid Owner { get; set; }

    /// <summary>Where to reinsert a removed item if undo is interrupted. Order affects command matching.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Position { get; set; }

    /// <summary>The item as it was; null when it did not exist.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Before { get; set; }

    /// <summary>The print of what is written; null when the item is removed.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Print { get; set; }
}

internal sealed class ImportJournalFile
{
    public int Version { get; set; } = 1;
    public Guid Id { get; set; }
    public DateTimeOffset At { get; set; }

    /// <summary>When the streamer was first told that this undo data goes soon.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public DateTimeOffset? Noticed { get; set; }

    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool Undo { get; set; }
    public List<ImportJournalItem> Items { get; set; } = [];
}

/// <summary>
/// The files that make an import safe. import-running.json is there only while an import or undo writes: found at the
/// start, it tells what to put back. When the import is complete it becomes import-undo.json. import-finishing.json says that
/// the streamer keeps the import, and that whatever else is still there has to go.
/// </summary>
internal sealed class ImportJournal(AppPaths paths, AppLog log)
{
    public const string RunningName = "import-running.json";
    public const string UndoName = "import-undo.json";

    public const string FinishingName = "import-finishing.json";

    private string FinishingPath => paths.File(FinishingName);
    private string RunningPath => paths.File(RunningName);
    private string UndoPath => paths.File(UndoName);

    public bool NeedsRecovery => File.Exists(RunningPath) || File.Exists(RunningPath + ".tmp");

    /// <summary>There is something to look at when Cuebot starts.</summary>
    public bool HasFiles => NeedsRecovery || IsFinishing || HasUndo;
    public bool HasUndo => File.Exists(UndoPath);
    public bool IsFinishing => File.Exists(FinishingPath);

    // Covers recovery as well as writing. A second host must not mistake a live import for a crash.
    public FileStream Acquire()
    {
        try
        {
            return new FileStream(paths.File("import-lock.tmp"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new ImportFailedException("Cannot lock this profile for import. Check that no other Cuebot is using it.", true, new IOException());
        }
    }

    public void ClearTemporary() => Try(() => File.Delete(RunningPath + ".tmp"), "clear");

    /// <summary>On the disk before the first item is written. Throws when that is not possible.</summary>
    public void Begin(ImportJournalFile file)
    {
        try
        {
            Write(RunningPath, file, overwrite: false);
        }
        finally { ClearTemporary(); }
    }

    /// <summary>From now on the undo data goes, also when Cuebot closes before all of it is gone. Throws when that cannot be written.</summary>
    public void BeginFinish(DateTimeOffset at) => Write(FinishingPath, new ImportJournalFile { At = at }, overwrite: true);

    /// <summary>When the streamer finished, or null when the mark says nothing.</summary>
    public DateTimeOffset? Finishing => Load(FinishingPath)?.At;

    /// <summary>Everything that could take an import back, also what was set aside. Throws when a file cannot be deleted.</summary>
    public void DeleteForGood()
    {
        foreach (var file in Directory.GetFiles(paths.Root))
            if (Path.GetFileName(file) is var name && (name.StartsWith(UndoName, StringComparison.Ordinal) || name.StartsWith(RunningName, StringComparison.Ordinal))) File.Delete(file);
    }

    public void EndFinish()
    {
        foreach (var file in Directory.GetFiles(paths.Root, FinishingName + "*")) File.Delete(file);
    }

    /// <summary>Notes something in the undo data. The old file stays when that fails.</summary>
    public void SaveUndoable(ImportJournalFile file) => Try(() => Write(UndoPath, file, overwrite: true), "update");
    public void DropUndo() => Try(() => File.Delete(UndoPath), "delete");

    private static void Write(string path, ImportJournalFile file, bool overwrite)
    {
        var temp = path + ".tmp";
        if (overwrite) File.Delete(temp);   // of a write that was cut off
        using (var stream = OpenTemporary(temp))
        {
            stream.Write(Encoding.UTF8.GetBytes(ImportJson.Write(file)));
            stream.Flush(flushToDisk: true);
        }
        File.Move(temp, path, overwrite);
    }

    private static FileStream OpenTemporary(string path) =>
        OperatingSystem.IsWindows()
            ? OpenTemporaryOnWindows(path)
            : new FileStream(path, new FileStreamOptions
            {
                Mode = FileMode.CreateNew,
                Access = FileAccess.Write,
                Share = FileShare.None,
                UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite,
            });

    [SupportedOSPlatform("windows")]
    private static FileStream OpenTemporaryOnWindows(string path)
    {
        // Set the ACL at creation, before any journal contents can be read.
        var security = new FileSecurity();
        security.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        using var user = WindowsIdentity.GetCurrent();
        security.AddAccessRule(new FileSystemAccessRule(user.User!, FileSystemRights.FullControl, AccessControlType.Allow));
        security.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            FileSystemRights.FullControl, AccessControlType.Allow));
        return new FileInfo(path).Create(FileMode.CreateNew, FileSystemRights.Write, FileShare.None, 4096, FileOptions.None, security);
    }

    /// <summary>Everything is written. An import can be undone from now on; an undo leaves nothing to undo.</summary>
    public void Complete(ImportJournalFile file)
    {
        Try(() =>
        {
            if (!file.Undo) File.Move(RunningPath, UndoPath, overwrite: true);
            else
            {
                File.Delete(UndoPath);
                File.Delete(RunningPath);
            }
        }, "finish");
    }

    /// <summary>Everything is as it was before: there is nothing left to put back.</summary>
    public void Drop() => Try(() => File.Delete(RunningPath), "clear");

    public ImportJournalFile? Running => Load(RunningPath);
    public ImportJournalFile? Undoable => Load(UndoPath);

    private ImportJournalFile? Load(string path)
    {
        if (!File.Exists(path)) return null;
        try
        {
            return ImportJson.Read<ImportJournalFile>(File.ReadAllText(path));
        }
        catch (JsonException)
        {
            log.Error("Import", $"{Path.GetFileName(path)} is damaged, so that import cannot be undone. It is kept as {Path.GetFileName(path)}.damaged");
            Try(() => File.Move(path, path + ".damaged", overwrite: true), "set aside");
            return null;
        }
    }

    private void Try(Action action, string what)
    {
        try
        {
            action();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            log.Warn("Import", $"Could not {what} the import's undo data ({ex.GetType().Name})");
        }
    }
}
