using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cuebot.Core.Storage;

namespace Cuebot.Tests.Golden;

/// <summary>
/// Compares a value with a JSON file under TestData, exactly. Line endings never matter. To write the files again after an
/// intended change, run the tests with <c>CUEBOT_UPDATE_GOLDEN=1</c> and read the diff before committing it.
/// </summary>
internal static partial class GoldenFile
{
    public const string UpdateVariable = "CUEBOT_UPDATE_GOLDEN";
    private const int Width = 160;
    private const int Context = 4;

    private static readonly JsonSerializerOptions Options = new(Json.Options) { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static readonly JsonSerializerOptions Line = new(Options) { WriteIndented = false };

    public static string Folder(string name) => Path.Combine(AppContext.BaseDirectory, "TestData", name);

    public static string ReadInput(string folder, string file) => File.ReadAllText(Path.Combine(Folder(folder), file));

    /// <param name="value">Any value; written with Cuebot's own JSON settings.</param>
    /// <param name="input">
    /// The import that produced it. Ids that appear in it are kept; every other id was made up during the import and becomes
    /// &lt;id-1&gt;, &lt;id-2&gt;... in order of appearance.
    /// </param>
    public static void Check<T>(T value, string folder, string file, string input = "", bool compactRows = false)
    {
        var actual = Format(value, input, compactRows);

        var path = Path.Combine(Folder(folder), file);
        if (Environment.GetEnvironmentVariable(UpdateVariable) == "1")
        {
            var source = Path.Combine(SourceRoot(), "TestData", folder);
            Directory.CreateDirectory(source);
            File.WriteAllText(Path.Combine(source, file), actual);
            return;
        }
        Assert.True(File.Exists(path), $"{file} is missing. Run the tests with {UpdateVariable}=1 to write it.");
        var expected = File.ReadAllText(path).ReplaceLineEndings("\n");
        if (expected != actual) Assert.Fail(Diff(file, expected, actual));
    }

    public static string Format<T>(T value, string input = "", bool compactRows = false)
    {
        var node = JsonSerializer.SerializeToNode(value, Options);
        var ids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var text = new StringBuilder();
        Write(text, Normalize(node, input, ids), 0, compactRows);
        return text.Append('\n').ToString();
    }

    private static string SourceRoot([CallerFilePath] string here = "") => Path.GetDirectoryName(Path.GetDirectoryName(here))!;

    /// <summary>Sorts object keys and normalizes line endings and generated ids. Arrays retain their order.</summary>
    private static JsonNode? Normalize(JsonNode? node, string input, Dictionary<string, string> ids)
    {
        switch (node)
        {
            case JsonObject o:
                var copy = new JsonObject();
                foreach (var (key, value) in o.OrderBy(pair => pair.Key, StringComparer.Ordinal))
                    copy[key] = Normalize(value, input, ids);
                return copy;
            case JsonArray a:
                return new JsonArray([.. a.Select(item => Normalize(item, input, ids))]);
            case JsonValue v when v.GetValueKind() == JsonValueKind.String:
                var text = v.GetValue<string>().Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
                return Guids().Replace(text, m =>
                {
                    if (input.Contains(m.Value, StringComparison.OrdinalIgnoreCase) || m.Value == Guid.Empty.ToString()) return m.Value;
                    if (!ids.TryGetValue(m.Value, out var token)) ids[m.Value] = token = $"<id-{(ids.Count + 1).ToString(CultureInfo.InvariantCulture)}>";
                    return token;
                });
            default:
                return node?.DeepClone();
        }
    }

    /// <summary>Indented JSON that keeps short things on one line, so a change reads as a few lines.</summary>
    private static void Write(StringBuilder text, JsonNode? node, int indent, bool compactRows)
    {
        var compact = node?.ToJsonString(Line) ?? "null";
        if (indent * 2 + compact.Length <= Width || node is not (JsonObject or JsonArray))
        {
            text.Append(compact);
            return;
        }
        var isObject = node is JsonObject;
        var entries = node is JsonObject o
            ? o.Select(p => (Name: JsonSerializer.Serialize(p.Key, Line) + ":", p.Value)).ToList()
            : ((JsonArray)node).Select(v => (Name: "", Value: v)).ToList();
        text.Append(isObject ? '{' : '[');
        var column = Width; // the first entry starts a line
        for (var i = 0; i < entries.Count; i++)
        {
            var (name, value) = entries[i];
            var comma = i < entries.Count - 1 ? "," : "";
            var simple = value is not (JsonObject or JsonArray);
            var piece = name + (value?.ToJsonString(Line) ?? "null") + comma;
            // Plain values of an object share lines.
            if (isObject && simple && column + piece.Length + 1 <= Width)
            {
                text.Append(' ').Append(piece);
                column += piece.Length + 1;
                continue;
            }
            text.Append('\n').Append(' ', (indent + 1) * 2).Append(name);
            if (compactRows && !isObject) text.Append(value?.ToJsonString(Line) ?? "null");
            else Write(text, value, indent + 1, compactRows);
            text.Append(comma);
            column = isObject && simple ? (indent + 1) * 2 + piece.Length : Width;
        }
        text.Append('\n').Append(' ', indent * 2).Append(isObject ? '}' : ']');
    }

    private static string Diff(string file, string expected, string actual)
    {
        var want = expected.Split('\n');
        var got = actual.Split('\n');
        var first = 0;
        while (first < want.Length && first < got.Length && want[first] == got[first]) first++;
        var message = new StringBuilder($"{file} differs from what the code produces now, first at line {first + 1}.\n")
            .Append($"If the change is intended, run the tests with {UpdateVariable}=1 and review the diff.\n")
            .Append($"({want.Length} lines expected, {got.Length} produced)\n");
        for (var i = Math.Max(0, first - Context); i < first; i++) message.Append("   ").Append(want[i]).Append('\n');
        foreach (var line in want.Skip(first).Take(Context * 2)) message.Append(" - ").Append(line).Append('\n');
        foreach (var line in got.Skip(first).Take(Context * 2)) message.Append(" + ").Append(line).Append('\n');
        return message.ToString();
    }

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex Guids();
}
