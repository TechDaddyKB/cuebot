using System.Collections;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Cuebot.Core.Users.WatchTime;
using Cuebot.Core.Variables;

namespace Cuebot.Core.Storage;

/// <summary>
/// Serializes settings with their <see cref="SecretAttribute"/> properties replaced by references into the folder's
/// <see cref="SecretStore"/>, and resolves the references when reading. Settings files written before secrets were
/// split out still load; <see cref="Deserialize{T}"/> reports them so the caller saves them in the new form.
/// </summary>
public static class SecretJson
{
    public const string Prefix = "cuebot-secret:";

    private static readonly ConcurrentDictionary<Type, Member[]> Members = new();

    /// <summary>
    /// What an object's secrets are stored as. Kept with the object rather than its position: list entries move, and a
    /// secret must never reach another entry (another OBS connection, another remote Cuebot).
    /// </summary>
    private static readonly ConditionalWeakTable<object, ConcurrentDictionary<(string Path, string Name), Origin>> Origins = new();

    // Match JsonNode.Parse on read. Dictionary keys such as YouTube channel ids can differ only in case.
    private static readonly JsonSerializerOptions WriteOptions = new(Json.Options) { PropertyNameCaseInsensitive = false };

    // Only a private, normalized viewer snapshot may skip the JSON tree. A new property that
    // could contain secrets, or even a single non-scalar value, needs the usual traversal.
    private static readonly bool PlainViewers =
        MembersOf(typeof(UserVariablesDocument)).All(m => !m.IsSecret && (IsLeaf(m.Property.PropertyType) || m.Property.Name == nameof(UserVariablesDocument.Users) ||
            m.Property.PropertyType == typeof(List<OpenStake>) || m.Property.PropertyType == typeof(Dictionary<string, DateTimeOffset>))) &&
        MembersOf(typeof(OpenStake)).All(m => !m.IsSecret && IsLeaf(m.Property.PropertyType)) &&
        MembersOf(typeof(UserVariablesRecord)).All(m => !m.IsSecret && (IsLeaf(m.Property.PropertyType) || m.Property.Name == nameof(UserVariablesRecord.Variables)));

    private static readonly bool PlainMinutes =
        MembersOf(typeof(WatchTimeFile)).All(m => !m.IsSecret && (IsLeaf(m.Property.PropertyType) || m.Property.Name == nameof(WatchTimeFile.Viewers))) &&
        MembersOf(typeof(WatchTimeEntry)).All(m => !m.IsSecret && IsLeaf(m.Property.PropertyType));

    // The old JsonNode pass wrote timestamps as strings, escaping the plus in the offset.
    private sealed class Timestamp : JsonConverter<DateTimeOffset>
    {
        public override DateTimeOffset Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => reader.GetDateTimeOffset();

        public override void Write(Utf8JsonWriter writer, DateTimeOffset value, JsonSerializerOptions options)
        {
            Span<char> text = stackalloc char[40];
            value.TryFormat(text, out var length, "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFzzz", System.Globalization.CultureInfo.InvariantCulture);
            writer.WriteStringValue(text[..length]);
        }
    }

    private static readonly JsonSerializerOptions ReadOptions = new(Json.Options) { ReadCommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
    internal static readonly JsonSerializerOptions SnapshotOptions = new(WriteOptions) { Converters = { new Timestamp() } };

    internal static bool CanStream<T>(T snapshot, string path)
    {
        if (PlainViewers && snapshot is UserVariablesDocument document)
        {
            foreach (var user in document.Users)
                foreach (var value in user.Variables.Values)
                    if (value is not (null or string or long or decimal or double or bool)) return false;
        }
        else if (!PlainMinutes || snapshot is not WatchTimeFile) return false;
        if (HasStore(path)) Store(path).Update(Path.GetFileName(path), []);
        return true;
    }

    // A normal viewer file has only scalar values. Hand-edited files with references
    // still go through Resolve, including references written with JSON escapes.
    internal static T? ReadViewers<T>(string path) where T : class
    {
        if (PlainMinutes && typeof(T) == typeof(WatchTimeFile))
        {
            using var file = File.OpenRead(path);
            var minutes = JsonSerializer.Deserialize<WatchTimeFile>(file, ReadOptions);
            if (minutes?.Viewers is null || minutes.Viewers.Any(e => e is null || Reference(e.UserName) || Reference(e.Platform) || Reference(e.UserId))) return null;
            return minutes as T;
        }
        if (!PlainViewers || typeof(T) != typeof(UserVariablesDocument)) return null;
        using var stream = File.OpenRead(path);
        var document = JsonSerializer.Deserialize<UserVariablesDocument>(stream, ReadOptions);
        if (document?.Users is null) return null;
        foreach (var bet in document.OpenBets ?? [])
            if (bet is null || Reference(bet.Platform) || Reference(bet.Id) || Reference(bet.Variable)) return null;
        foreach (var user in document.Users)
        {
            if (user?.Variables is null || Reference(user.UserName) || Reference(user.Platform) || Reference(user.UserId)) return null;
            foreach (var value in user.Variables.Values)
                if (value is JsonElement element && (element.ValueKind is JsonValueKind.Object or JsonValueKind.Array ||
                    element.ValueKind == JsonValueKind.String && Reference(element.GetString()))) return null;
        }
        return document as T;

        static bool Reference(string? text) => text?.StartsWith(Prefix, StringComparison.Ordinal) == true;
    }

    public static string Serialize<T>(T value, string path)
    {
        var node = JsonSerializer.SerializeToNode(value, WriteOptions);
        var found = new List<Found>();
        Collect(value, node, "", true, found);
        if (found.Exists(f => f.Value.Length > 0) || HasStore(path))
        {
            var full = Path.GetFullPath(path);
            var origins = found.ConvertAll(f => OriginOf(f, full));
            var store = Store(path);
            var locked = store.IsLocked;
            var ids = store.Update(Path.GetFileName(path),
                found.Select((f, i) => new SecretSlot(f.Pointer, f.Value, origins[i]?.Id, f.Fixed)).ToArray());
            for (var i = 0; i < found.Count; i++)
            {
                var (parent, name) = (found[i].Parent, found[i].Name);
                // Written in the file by hand, and the store is out of reach: it stays there until it can be moved.
                if (locked && origins[i] is { Id: null }) continue;
                if (ids[i] is { } id) parent[name] = Prefix + id;
                // Out of reach, and nothing stored to refer to: kept until Cuebot closes, never written in clear.
                else if (found[i].Value.Length > 0) parent[name] = "";
                if (ids[i] is not null && !locked) Remember(found[i], full, new Origin(ids[i]));
            }
        }
        return node?.ToJsonString(Json.Options) ?? "null";
    }

    /// <summary>Reads settings, filling in secrets. <paramref name="needsSave"/> is set when a secret was still stored in the file itself.</summary>
    public static T? Deserialize<T>(string json, string path, out bool needsSave)
    {
        needsSave = false;
        var node = JsonNode.Parse(json, documentOptions: new JsonDocumentOptions { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip });
        var file = Path.GetFileName(path);
        var resolved = new Dictionary<string, string>(StringComparer.Ordinal);
        Resolve(node, "", path, file, resolved);
        var value = node.Deserialize<T>(Json.Options);
        var found = new List<Found>();
        Collect(value, node, "", true, found);
        var full = Path.GetFullPath(path);
        foreach (var f in found)
        {
            if (resolved.TryGetValue(f.Pointer, out var id)) Remember(f, full, new Origin(id, f.Value.Length == 0));
            else if (f.Value.Length == 0) continue;
            else if (IsLocked(path)) Remember(f, full, new Origin(null));
            else needsSave = true;
        }
        return value;
    }

    /// <summary>The secrets of this settings file are stored but cannot be read right now (see <see cref="SecretStore.IsLocked"/>).</summary>
    public static bool IsLocked(string path) => HasStore(path) && Store(path).IsLocked;

    /// <summary>
    /// When <paramref name="owner"/> was read, this secret was set but could not be read: its key is out of reach, or the
    /// file comes from another computer. So being empty does not mean that none was wanted.
    /// </summary>
    public static bool WasUnreadable(object owner, string property)
    {
        if (!Origins.TryGetValue(owner, out var known)) return false;
        var name = Json.Options.PropertyNamingPolicy?.ConvertName(property) ?? property;
        return known.Any(o => o.Key.Name == name && o.Value.Unreadable);
    }

    private static Origin? OriginOf(Found f, string path) =>
        Origins.TryGetValue(f.Owner, out var known) && known.TryGetValue((path, f.Name), out var origin) ? origin : null;

    private static void Remember(Found f, string path, Origin origin) => Origins.GetOrCreateValue(f.Owner)[(path, f.Name)] = origin;

    private static bool HasStore(string path) => File.Exists(Path.Combine(Folder(path), SecretStore.FileName));

    private static SecretStore Store(string path) => SecretStore.For(Folder(path));

    private static string Folder(string path) => Path.GetDirectoryName(Path.GetFullPath(path))!;

    private static void Resolve(JsonNode? node, string pointer, string path, string file, Dictionary<string, string> resolved)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (var (name, child) in obj.ToList())
                {
                    var childPointer = pointer + "/" + Escape(name);
                    if (child is JsonValue v && v.TryGetValue(out string? s) && s.StartsWith(Prefix, StringComparison.Ordinal))
                    {
                        var id = s[Prefix.Length..];
                        obj[name] = Store(path).Get(file, childPointer, id) ?? "";
                        resolved[childPointer] = id;
                    }
                    else Resolve(child, childPointer, path, file, resolved);
                }
                break;
            case JsonArray array:
                for (var i = 0; i < array.Count; i++) Resolve(array[i], pointer + "/" + i, path, file, resolved);
                break;
        }
    }

    // Walks the object and its JSON together, collecting every secret property (empty ones too) with the object it is in.
    private static void Collect(object? value, JsonNode? node, string pointer, bool isFixed, List<Found> found)
    {
        if (value is null || node is null || IsLeaf(value.GetType())) return;
        switch (node)
        {
            case JsonArray array when value is IEnumerable items and not IDictionary:
                var i = 0;
                foreach (var item in items)
                {
                    if (i >= array.Count) break;
                    Collect(item, array[i], pointer + "/" + i, false, found);
                    i++;
                }
                break;
            case JsonObject obj when value is IDictionary dictionary:
                foreach (DictionaryEntry entry in dictionary)
                {
                    var key = Convert.ToString(entry.Key, System.Globalization.CultureInfo.InvariantCulture) ?? "";
                    if (obj[key] is { } child) Collect(entry.Value, child, pointer + "/" + Escape(key), false, found);
                }
                break;
            case JsonObject obj:
                foreach (var member in MembersOf(value.GetType()))
                {
                    if (!obj.TryGetPropertyValue(member.JsonName, out var child)) continue;
                    var childPointer = pointer + "/" + Escape(member.JsonName);
                    var memberValue = member.Property.GetValue(value);
                    if (member.IsSecret) found.Add(new Found(value, obj, member.JsonName, childPointer, memberValue as string ?? "", isFixed));
                    else Collect(memberValue, child, childPointer, isFixed, found);
                }
                break;
        }
    }

    private static bool IsLeaf(Type type) =>
        type.IsPrimitive || type.IsEnum || type == typeof(string) || type == typeof(decimal) || type == typeof(DateTime)
        || type == typeof(DateTimeOffset) || type == typeof(TimeSpan) || type == typeof(Guid) || type == typeof(Uri)
        || Nullable.GetUnderlyingType(type) is not null;

    private static Member[] MembersOf(Type type) => Members.GetOrAdd(type, static t =>
        t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Where(p => p.GetIndexParameters().Length == 0 && p.GetMethod is not null
                        && p.GetCustomAttribute<JsonIgnoreAttribute>()?.Condition is not JsonIgnoreCondition.Always)
            .Select(p => new Member(p,
                p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? Json.Options.PropertyNamingPolicy?.ConvertName(p.Name) ?? p.Name,
                p.GetCustomAttribute<SecretAttribute>() is not null && p.PropertyType == typeof(string)))
            .ToArray());

    private static string Escape(string name) => name.Replace("~", "~0").Replace("/", "~1");

    /// <summary>The id a secret is stored under; null when its value is in the file itself.</summary>
    private sealed record Origin(string? Id, bool Unreadable = false);

    private sealed record Found(object Owner, JsonObject Parent, string Name, string Pointer, string Value, bool Fixed);

    private sealed record Member(PropertyInfo Property, string JsonName, bool IsSecret);
}
