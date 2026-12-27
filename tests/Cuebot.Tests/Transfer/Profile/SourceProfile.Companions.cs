using System.Runtime.InteropServices;
using Microsoft.Data.Sqlite;
using Microsoft.Win32.SafeHandles;

namespace Cuebot.Tests.Transfer.Profile;

/// <summary>Copies the database while SQLite still has its side files, as a running or crashed program leaves them.</summary>
internal sealed partial class SourceProfile
{
    private string[] CompanionSuffixes =>
        options.Companions ? ["-wal", "-shm"] : options.HotJournal ? ["-journal"] : [];

    private void LeaveCompanions(SqliteConnection db)
    {
        if (CompanionSuffixes.Length == 0) return;
        void Run(string sql)
        {
            using var cmd = db.CreateCommand();
            cmd.CommandText = sql;
            cmd.ExecuteNonQuery();
        }

        List<(string Path, byte[] Bytes)> Copy() =>
            CompanionSuffixes.Prepend("").Select(suffix => (DatabasePath + suffix, ReadShared(DatabasePath + suffix))).ToList();

        List<(string Path, byte[] Bytes)> files;
        if (options.Companions)
        {
            // Committed, but never checkpointed: these rows exist only in the log.
            Run("PRAGMA journal_mode=WAL; PRAGMA wal_autocheckpoint=0;");
            Run("INSERT INTO Statistics(ID,TypeID,PlatformID) VALUES ('only-in-the-log',0,2)");
            Counts["Statistics"]++;
            if (!options.MissingQuotes)
            {
                Run("INSERT INTO Quotes VALUES (12,'Only in the log','Garden',NULL)");
                Counts["Quotes"]++;
            }
            files = Copy();
        }
        else
        {
            // Never committed: a tiny cache forces the changes into the main file before the copy.
            Run("PRAGMA cache_size=1; PRAGMA cache_spill=1;");
            using var tx = db.BeginTransaction();
            Run("UPDATE Commands SET Data='uncommitted'; CREATE TABLE Scratch(Value BLOB); INSERT INTO Scratch VALUES (zeroblob(262144))");
            files = Copy();
            tx.Rollback();
        }
        db.Close();   // closing tidies the side files away, so put the copied state back
        foreach (var (path, bytes) in files) File.WriteAllBytes(path, bytes);
    }

    /// <summary>Reads a file SQLite has open (Windows needs the sharing to be said).</summary>
    private static byte[] ReadShared(string path)
    {
        using var handle = OperatingSystem.IsMacOS() ? OpenMacSnapshot(path)
            : File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var file = new FileStream(handle, FileAccess.Read);
        var bytes = new byte[file.Length];
        file.ReadExactly(bytes);
        return bytes;
    }

    private static SafeFileHandle OpenMacSnapshot(string path)
    {
        // SQLite holds an exclusive lock during cache spill. Open read-only without FileStream's share lock.
        const int closeOnExec = 0x01000000;
        var handle = Open(path, closeOnExec);
        if (handle.IsInvalid)
            throw new IOException($"Could not open the SQLite fixture '{path}' (errno {Marshal.GetLastPInvokeError()}).");
        return handle;
    }

    [DllImport("libSystem.B.dylib", EntryPoint = "open", SetLastError = true)]
    private static extern SafeFileHandle Open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
}
