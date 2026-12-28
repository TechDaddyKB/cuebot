using System.Text;
using Microsoft.Data.Sqlite;
using SQLitePCL;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>
/// Reads the working copy of the source's database. Only plain tables and columns are read, by fixed names; views,
/// triggers and anything else a hostile file could bring along are not used.
/// </summary>
internal sealed class SourceDatabase : IDisposable
{
    private const string What = "The database of this profile";
    private static readonly byte[] JournalMagic = [0xd9, 0xd5, 0x05, 0xf9, 0x20, 0xa1, 0x63, 0xd7];

    private readonly SqliteConnection _connection;
    private readonly Encoding? _wide;

    private SourceDatabase(SqliteConnection connection, bool journalApplied)
    {
        _connection = connection;
        JournalApplied = journalApplied;
        _wide = Scalar("PRAGMA encoding") switch { "UTF-16le" => Encoding.Unicode, "UTF-16be" => Encoding.BigEndianUnicode, _ => null };
    }

    public bool JournalApplied { get; }

    /// <summary>
    /// Opens the copy for reading only. When there are unfinished changes next to it, the copy is opened for writing once
    /// before, so that the database engine completes or undoes them.
    /// </summary>
    public static SourceDatabase Open(string path) => Guard(() =>
    {
        var journal = new FileInfo(path + "-journal");
        var log = new FileInfo(path + "-wal");
        var pending = (journal.Exists && journal.Length > 0) || (log.Exists && log.Length > 0);
        if (journal.Exists && NamesOtherFile(journal)) throw SourceProfileException.Damaged(What);
        if (pending || UsesLog(path))
        {
            using var once = Connect(path, SqliteOpenMode.ReadWrite);
            using var command = once.CreateCommand();
            command.CommandText = "PRAGMA journal_mode=DELETE; SELECT COUNT(*) FROM sqlite_schema";
            command.ExecuteScalar();
        }
        var connection = Connect(path, SqliteOpenMode.ReadOnly);
        try
        {
            return new SourceDatabase(connection, pending);
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    });

    /// <summary>The usable columns of a table; null when there is no such plain table.</summary>
    public HashSet<string>? Columns(string table) => Guard(() =>
    {
        using (var find = _connection.CreateCommand())
        {
            find.CommandText = "SELECT sql FROM sqlite_schema WHERE type = 'table' AND name = $name COLLATE NOCASE";
            find.Parameters.AddWithValue("$name", table);
            if (find.ExecuteScalar() is not string sql || sql.AsSpan().TrimStart().StartsWith("CREATE VIRTUAL", StringComparison.OrdinalIgnoreCase)) return null;
        }
        using var command = _connection.CreateCommand();
        command.CommandText = $"PRAGMA table_xinfo(\"{table}\")";
        using var reader = command.ExecuteReader();
        var columns = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        while (reader.Read())
            if (reader.GetInt64(6) == 0) columns.Add(reader.GetString(1));   // not hidden and not calculated
        return columns;
    });

    // Count schema entries only. Never open extra tables or select a history row.
    public long UnknownTables() => Guard(() =>
    {
        using var command = _connection.CreateCommand();
        command.CommandText = """
            SELECT COUNT(*) FROM sqlite_schema WHERE type = 'table' AND name NOT GLOB 'sqlite_*'
            AND name COLLATE NOCASE NOT IN ('Commands','Users','ImportedUsers','Quotes','Statistics','SettingsBackupHistory')
            """;
        return (long)command.ExecuteScalar()!;
    });

    /// <summary>How many fields of these columns hold something.</summary>
    public long Filled(string table, IReadOnlyCollection<string> columns) => Guard(() =>
    {
        if (columns.Count == 0) return 0;
        using var command = _connection.CreateCommand();
        command.CommandText = $"SELECT {string.Join(", ", columns.Select(c => $"COUNT(NULLIF(\"{c.Replace("\"", "\"\"", StringComparison.Ordinal)}\", ''))"))} FROM \"{table}\"";
        using var reader = command.ExecuteReader();
        return reader.Read() ? Enumerable.Range(0, reader.FieldCount).Sum(reader.GetInt64) : 0;
    });

    public long Count(string table) => Guard(() =>
    {
        using var command = _connection.CreateCommand();
        command.CommandText = $"SELECT COUNT(*) FROM \"{table}\"";
        return (long)command.ExecuteScalar()!;
    });

    /// <summary>
    /// Every row of a table, in stored order. A text larger than <paramref name="most"/> bytes is not loaded; it reads as
    /// <see cref="SourceRow.IsTooLarge"/>. The row is only valid until the next one.
    /// </summary>
    public IEnumerable<SourceRow> Rows(string table, IReadOnlyList<string> columns, int most, CancellationToken cancel)
    {
        using var command = _connection.CreateCommand();
        var fields = columns.SelectMany((c, i) => new[] { $"CASE WHEN octet_length(\"{c}\") <= {most} THEN \"{c}\" END", $"octet_length(\"{c}\") > {most}" });
        command.CommandText = $"SELECT {string.Join(", ", fields)} FROM \"{table}\"";
        using var reader = Guard(command.ExecuteReader);
        var row = new SourceRow(reader, _wide);
        while (Guard(reader.Read))
        {
            cancel.ThrowIfCancellationRequested();
            yield return row;
        }
    }

    public void Dispose() => _connection.Dispose();

    /// <summary>The engine's own messages can have contents of the file in them, so they are not passed on.</summary>
    public static T Guard<T>(Func<T> read)
    {
        try
        {
            return read();
        }
        catch (Exception ex) when (ex is SqliteException or IOException or InvalidCastException or UnauthorizedAccessException)
        {
            throw SourceProfileException.Damaged(What);
        }
    }

    private static SqliteConnection Connect(string path, SqliteOpenMode mode)
    {
        if (OperatingSystem.IsWindows())
        {
            path = Path.GetFullPath(path);
            // SQLite also needs room for journal suffixes when it opens the working copy.
            if (path.Length >= 248 && !path.StartsWith(@"\\?\", StringComparison.Ordinal) && !path.StartsWith(@"\\.\", StringComparison.Ordinal))
                path = path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;
        }
        var connection = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Mode = mode, Pooling = false, DefaultTimeout = 5 }.ToString());
        try
        {
            connection.Open();
            raw.sqlite3_limit(connection.Handle!, raw.SQLITE_LIMIT_ATTACHED, 0);
            using var command = connection.CreateCommand();
            command.CommandText = "PRAGMA trusted_schema=OFF; PRAGMA cell_size_check=ON; PRAGMA mmap_size=0; PRAGMA temp_store=MEMORY;"
                + (mode == SqliteOpenMode.ReadOnly ? " PRAGMA query_only=ON;" : "");
            command.ExecuteNonQuery();
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    private string? Scalar(string sql)
    {
        using var command = _connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar() as string;
    }

    /// <summary>The journal belongs to a change over several databases. Undoing it could touch a file it names, so it is refused.</summary>
    private static bool NamesOtherFile(FileInfo journal)
    {
        if (journal.Length < 512) return false;
        using var file = journal.OpenRead();
        file.Seek(-JournalMagic.Length, SeekOrigin.End);
        var end = new byte[JournalMagic.Length];
        file.ReadExactly(end);
        return end.AsSpan().SequenceEqual(JournalMagic);
    }

    /// <summary>The database is set to keep changes in a separate log.</summary>
    private static bool UsesLog(string path)
    {
        using var file = File.OpenRead(path);
        var head = new byte[20];
        if (file.ReadAtLeast(head, head.Length, throwOnEndOfStream: false) < head.Length || !head.AsSpan().StartsWith("SQLite format 3\0"u8)) throw SourceProfileException.Damaged(What);
        return head[18] == 2 || head[19] == 2;
    }
}

/// <summary>One row of <see cref="SourceDatabase.Rows"/>; columns by their place in the list asked for.</summary>
internal sealed class SourceRow(SqliteDataReader reader, Encoding? wide)
{
    private static readonly UTF8Encoding Strict = new(false, throwOnInvalidBytes: true);

    public bool IsTooLarge(int column) => !reader.IsDBNull((column * 2) + 1) && reader.GetInt64((column * 2) + 1) != 0;

    /// <summary>The text as UTF-8; null when empty or not text.</summary>
    public byte[]? Bytes(int column) => SourceDatabase.Guard(() =>
    {
        if (reader.IsDBNull(column * 2)) return null;
        // For text the engine hands out the bytes in the database's own encoding; blobs are taken as UTF-8.
        var bytes = reader.GetFieldValue<byte[]>(column * 2);
        return wide is not null && reader.GetDataTypeName(column * 2) != "BLOB" ? Encoding.UTF8.GetBytes(wide.GetString(bytes)) : bytes;
    });

    /// <summary>A text, or null when there is none or it is not valid text.</summary>
    public string? Text(int column)
    {
        try
        {
            return Bytes(column) is { } bytes ? Strict.GetString(bytes) : null;
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    public bool IsEmpty(int column) => reader.IsDBNull(column * 2);

    public long? Integer(int column) => SourceDatabase.Guard<long?>(() => reader.IsDBNull(column * 2) ? null
        : reader.GetFieldType(column * 2) == typeof(long) ? reader.GetInt64(column * 2)
        : long.TryParse(reader.GetValue(column * 2) as string, System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out var number) ? number : null);
}
