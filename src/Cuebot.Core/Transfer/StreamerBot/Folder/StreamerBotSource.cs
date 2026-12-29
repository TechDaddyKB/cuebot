using System.Globalization;
using System.IO.Compression;
using System.Text.Json.Nodes;
using LiteDB;

namespace Cuebot.Core.Transfer.StreamerBot.Folder;

/// <summary>The folder or zip cannot be read. The message is for the user and names no viewer.</summary>
public sealed class StreamerBotFolderException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>One record of a Streamer.bot database. Field names ignore case; a missing or wrong-typed field reads as empty.</summary>
public sealed class SbRow
{
    private readonly Dictionary<string, object?> _values = new(StringComparer.OrdinalIgnoreCase);

    internal SbRow(BsonDocument document)
    {
        foreach (var (key, value) in document) _values[key] = Plain(value);
    }

    /// <summary>For tests and for parts that build rows themselves.</summary>
    public SbRow(IEnumerable<KeyValuePair<string, object?>> values)
    {
        foreach (var (key, value) in values) _values[key] = value;
    }

    /// <summary>A string, long, double, decimal, bool, <see cref="DateTimeOffset"/>, list, dictionary or null.</summary>
    public object? this[string field] => _values.GetValueOrDefault(field);

    public string Text(string field) => this[field] is { } value ? System.Convert.ToString(value, CultureInfo.InvariantCulture) ?? "" : "";

    public long Number(string field) => this[field] switch
    {
        long l => l,
        double d when double.IsFinite(d) && Math.Abs(d) < long.MaxValue => (long)Math.Round(d),
        decimal m when Math.Abs(m) < long.MaxValue => (long)Math.Round(m),
        string s when long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out var l) => l,
        _ => 0,
    };

    public bool Flag(string field) => this[field] is true;
    public DateTimeOffset? Time(string field) => this[field] as DateTimeOffset?;

    // Documents stay data: no type named in the file is ever created from it.
    private static object? Plain(BsonValue value) => value.Type switch
    {
        BsonType.Int32 or BsonType.Int64 => value.AsInt64,
        BsonType.Double => value.AsDouble,
        BsonType.Decimal => value.AsDecimal,
        BsonType.String => value.AsString,
        BsonType.Boolean => value.AsBoolean,
        BsonType.Guid => value.AsGuid.ToString("D"),
        BsonType.ObjectId => value.AsObjectId.ToString(),
        BsonType.DateTime => new DateTimeOffset(value.AsDateTime.ToUniversalTime()),
        BsonType.Array => value.AsArray.Select(Plain).ToList(),
        BsonType.Document => value.AsDocument.ToDictionary(k => k.Key, k => Plain(k.Value), StringComparer.OrdinalIgnoreCase),
        _ => null,
    };
}

/// <summary>
/// What a Streamer.bot folder (or one of its backup zips) holds, read once into memory. Only the files in <see cref="Files"/>
/// are opened: never the sign-ins (auth.db), the browser data, logs or programs. The databases are read from private copies,
/// so nothing in the folder changes. No part of it is ever run.
/// </summary>
public sealed class StreamerBotSource : IDisposable
{
    public const string Actions = "actions.json", Commands = "commands.json", Settings = "settings.json", Obs = "obs.json", Rewards = "twitch_rewards.json",
        Users = "users.dat", Quotes = "quotes.dat", Hotkeys = "hotkeys.json", Midi = "midi.json", MeldStudio = "meld_studio.json";

    public const string GlobalsDb = "globals.db", CommandsDb = "commands.db", TwitchDb = "twitch_data.db", YouTubeDb = "youtube_data.db", KickDb = "kick_data.db", TrovoDb = "trovo_data.db";

    /// <summary>Everything that is read. A name that is not here is never opened.</summary>
    public static readonly IReadOnlyList<string> Files =
        [Actions, Commands, Settings, Obs, Rewards, Users, Quotes, Hotkeys, Midi, MeldStudio, GlobalsDb, CommandsDb, TwitchDb, YouTubeDb, KickDb, TrovoDb];

    private const long MostBytes = 1L << 30;   // for one file: a damaged or hostile archive must not fill the disk
    private const string Broken = "Cuebot cannot read \"{0}\" of this Streamer.bot folder. Close Streamer.bot and try again, or choose one of the zips in its \"backup\" folder.";

    private readonly Dictionary<string, JsonObject> _json = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string Db, string Table), IReadOnlyList<SbRow>> _tables = [];

    /// <summary>
    /// The Streamer.bot folder itself (the parent of "data"). For a zip of the whole folder: a private copy of the user's own files in
    /// it, which is gone after <see cref="Dispose"/>. Null for a backup zip, which has no such files.
    /// </summary>
    public string? Root { get; private init; }

    /// <summary>Read from a zip, so nothing may go on using files below <see cref="Root"/>.</summary>
    public bool IsZip { get; private init; }

    private DirectoryInfo? _unpacked;

    /// <summary>When the data was last saved, as far as the files tell.</summary>
    public DateTimeOffset? SavedAt { get; private set; }

    /// <summary>A JSON file, or null when the folder has none.</summary>
    public JsonObject? Json(string file) => _json.GetValueOrDefault(file);

    /// <summary>The records of a table in the order of their "_id"; empty when there are none.</summary>
    public IReadOnlyList<SbRow> Table(string database, string table) => _tables.GetValueOrDefault((database, table)) ?? [];

    /// <summary>The filled tables of a database, so a part can say what it leaves out.</summary>
    public IEnumerable<string> Tables(string database) => _tables.Where(t => t.Key.Db == database && t.Value.Count > 0).Select(t => t.Key.Table);

    /// <summary>For tests: a source out of made-up data.</summary>
    internal static StreamerBotSource Of(IReadOnlyDictionary<string, JsonObject> json, IReadOnlyDictionary<(string Db, string Table), IReadOnlyList<SbRow>>? tables = null, string? root = null)
    {
        var source = new StreamerBotSource { Root = root };
        foreach (var (name, value) in json) source._json[name] = value;
        foreach (var (key, rows) in tables ?? new Dictionary<(string, string), IReadOnlyList<SbRow>>()) source._tables[key] = rows;
        return source;
    }

    /// <summary>
    /// Reads the Streamer.bot folder, its "data" folder, Streamer.bot.exe in it, a backup zip, or a zip of the whole folder.
    /// Slow: not on the UI thread.
    /// </summary>
    /// <exception cref="StreamerBotFolderException">It is not such a folder or zip, or a file in it cannot be read.</exception>
    public static StreamerBotSource Open(string path, CancellationToken cancel = default)
    {
        var temp = Directory.CreateTempSubdirectory("cuebot-sb-");   // only this user can open it
        DirectoryInfo? own = null;
        try
        {
            string? root = null;
            var isZip = File.Exists(path) && Path.GetExtension(path).Equals(".zip", StringComparison.OrdinalIgnoreCase);
            if (isZip) root = Unpack(path, temp.FullName, own = Directory.CreateTempSubdirectory("cuebot-sb-"), cancel);
            else root = CopyFolder(File.Exists(path) ? Path.GetDirectoryName(Path.GetFullPath(path))! : path, temp.FullName, cancel);
            var source = new StreamerBotSource { Root = root, IsZip = isZip };
            source.Load(temp.FullName, cancel);
            if (source.Json(Actions) is null && source.Json(Settings) is null)
                throw new StreamerBotFolderException("This is not a Streamer.bot folder: it has no \"data\" folder with Streamer.bot's files. Choose the folder that has Streamer.bot.exe in it.");
            if (root is not null) (source._unpacked, own) = (own, null);
            return source;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            throw new StreamerBotFolderException("Cuebot cannot read this. Close Streamer.bot and try again. (" + ex.GetType().Name + ")", ex);
        }
        finally
        {
            Delete(temp);
            Delete(own);
        }
    }

    public void Dispose()
    {
        Delete(_unpacked);
        _unpacked = null;
    }

    private static void Delete(DirectoryInfo? temp)
    {
        try { if (temp is { } folder && Directory.Exists(folder.FullName)) folder.Delete(recursive: true); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { /* the system clears its temp folder */ }
    }

    // LiteDB keeps changes that are not in the file yet next to it: "globals-log.db".
    private static string LogOf(string database) => Path.GetFileNameWithoutExtension(database) + "-log.db";

    private static IEnumerable<string> Wanted => Files.Concat(Files.Where(IsDatabase).Select(LogOf));
    private static bool IsDatabase(string file) => file.EndsWith(".db", StringComparison.Ordinal);

    private static string CopyFolder(string folder, string temp, CancellationToken cancel)
    {
        var data = Path.Combine(folder, "data");
        if (!Directory.Exists(data)) data = folder;
        foreach (var name in Wanted)
        {
            cancel.ThrowIfCancellationRequested();
            var file = Path.Combine(data, name);
            if (!File.Exists(file)) continue;
            using var from = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var to = File.Create(Path.Combine(temp, name));
            Copy(from, to, cancel);
        }
        return Path.GetFileName(Path.TrimEndingDirectorySeparator(data)).Equals("data", StringComparison.OrdinalIgnoreCase) ? Path.GetDirectoryName(Path.GetFullPath(data))! : Path.GetFullPath(folder);
    }

    private static string? Unpack(string path, string temp, DirectoryInfo own, CancellationToken cancel)
    {
        using var zip = ZipFile.OpenRead(path);
        // Streamer.bot's backups have the files at the top; a zip of the folder has them in "…/data/". Names never become paths.
        var folders = zip.Entries.Where(e => e.Name is Actions or Settings).Select(e => e.FullName[..^e.Name.Length].Replace('\\', '/'))
            .Where(f => f.Length == 0 || f.EndsWith("data/", StringComparison.OrdinalIgnoreCase)).Distinct().OrderBy(f => f.Length).ToList();
        if (folders.Count == 0) return null;
        foreach (var name in Wanted)
        {
            var entry = zip.Entries.FirstOrDefault(e => e.FullName.Replace('\\', '/').Equals(folders[0] + name, StringComparison.OrdinalIgnoreCase));
            if (entry is null) continue;
            using var from = entry.Open();
            using var to = File.Create(Path.Combine(temp, name));
            Copy(from, to, cancel);
        }
        return folders[0].Length == 0 ? null : UnpackOwn(zip, folders[0][..^"data/".Length], own.FullName, cancel);
    }

    // The user's own files next to "data" (web pages, sounds, pictures), by the same rules as for a folder. Null when they are too many.
    private static string? UnpackOwn(ZipArchive zip, string prefix, string temp, CancellationToken cancel)
    {
        var name = prefix.TrimEnd('/').Split('/')[^1];
        var root = Path.Combine(temp, IsPlainName(name) ? name : "Streamer.bot");
        Directory.CreateDirectory(root);
        var files = 0;
        long bytes = 0;
        foreach (var entry in zip.Entries)
        {
            cancel.ThrowIfCancellationRequested();
            var full = entry.FullName.Replace('\\', '/');
            if (full.EndsWith('/') || !full.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) continue;
            var parts = full[prefix.Length..].Split('/');
            if (!parts.All(IsPlainName) || !StreamerBotFiles.MayUnpack(parts)) continue;
            if (++files > StreamerBotFiles.MostFiles || (bytes += entry.Length) > StreamerBotFiles.MostBytes) return null;
            var target = Path.Combine([root, .. parts]);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (File.Exists(target)) continue;
            using (var from = entry.Open())
            using (var to = File.Create(target)) Copy(from, to, cancel, entry.Length);
            File.SetLastWriteTimeUtc(target, entry.LastWriteTime.UtcDateTime);   // a second import compares it
        }
        return root;
    }

    // Names come out of the zip, so none may lead somewhere else.
    private static bool IsPlainName(string name) => name.Length > 0 && !name.EndsWith('.') && !name.EndsWith(' ') && name.IndexOfAny(['/', '\\', ':', '\0', '*', '?', '"', '<', '>', '|']) < 0;

    private static void Copy(Stream from, Stream to, CancellationToken cancel, long most = MostBytes)
    {
        var buffer = new byte[1 << 17];
        for (long total = 0, read; (read = from.Read(buffer)) > 0;)
        {
            cancel.ThrowIfCancellationRequested();
            if ((total += read) > most) throw new StreamerBotFolderException("A file in it is damaged, or too big for Cuebot to read (more than 1 GB).");
            to.Write(buffer, 0, (int)read);
        }
    }

    private void Load(string folder, CancellationToken cancel)
    {
        foreach (var name in Files)
        {
            cancel.ThrowIfCancellationRequested();
            var file = Path.Combine(folder, name);
            if (!File.Exists(file)) continue;
            try
            {
                if (IsDatabase(name)) ReadDatabase(name, file, cancel);
                else if (JsonNode.Parse(File.ReadAllText(file), null, TransferCodec.DocumentOptions) is JsonObject json)
                {
                    _json[name] = json;
                    if (DateTimeOffset.TryParse(SbJson.Str(json, "t"), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var saved) && (SavedAt is null || saved > SavedAt)) SavedAt = saved;
                }
            }
            catch (Exception ex) when (ex is LiteException or System.Text.Json.JsonException or IOException or InvalidCastException or FormatException or ArgumentException or IndexOutOfRangeException)
            {
                throw new StreamerBotFolderException(string.Format(CultureInfo.InvariantCulture, Broken, name), ex);
            }
        }
    }

    private void ReadDatabase(string name, string file, CancellationToken cancel)
    {
        using var db = new LiteDatabase(new ConnectionString { Filename = file, Connection = ConnectionType.Direct });
        foreach (var table in db.GetCollectionNames().ToList())
        {
            var rows = new List<SbRow>();
            foreach (var document in db.GetCollection(table).FindAll())
            {
                cancel.ThrowIfCancellationRequested();
                rows.Add(new SbRow(document));
            }
            _tables[(name, table)] = rows;
        }
    }
}
