using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cuebot.Core;
using Cuebot.Core.Storage;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Import;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>One saved field of the list in TestData/source-details.txt.</summary>
/// <param name="Kind">What the other bot saves in it: text, number, flag, choice, id, list, record, records and so on.</param>
/// <param name="Default">What it holds when the streamer changes nothing; "" for empty, off or zero.</param>
/// <param name="Decision">What becomes of it: "moved" when some of it reaches Cuebot, "told" when the report says that it does not, "internal" when no streamer ever chose it.</param>
/// <param name="Why">Why some values of it change nothing that Cuebot has or says; "" when there are none.</param>
internal sealed record SourceDetailRow(string Type, string Field, string Kind, string Default, string Decision, string Why)
{
    public static IReadOnlyDictionary<string, SourceDetailRow> All { get; } =
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, "TestData", "source-details.txt")).Where(l => l.Length > 0 && l[0] != '#').Select(Read).ToDictionary(r => $"{r.Type}.{r.Field}");

    private static SourceDetailRow Read(string line)
    {
        var words = line.Split(' ', 4, StringSplitOptions.RemoveEmptyEntries);
        var (key, kind) = (words[0].Split('.'), words[1].Split('=', 2));
        return new(key[0], key[1], kind[0], kind.Length > 1 ? kind[1] : "", words.Length > 2 ? words[2] : "", words.Length > 3 ? words[3] : "");
    }

    /// <summary>The row of a field, also when it belongs to a parent of the type.</summary>
    public static SourceDetailRow Of(SourceType type, string field)
    {
        for (var at = type; at is not null; at = at.Parent)
            if (All.TryGetValue($"{at.Name}.{field}", out var row)) return row;
        throw new KeyNotFoundException($"{type.Name}.{field} has no line in TestData/source-details.txt.");
    }
}

/// <summary>The same item without and with one more detail, to see what the detail does.</summary>
/// <param name="Labels">What the detail, and each detail it is a part of, is called in "Not brought over".</param>
internal sealed record SourceDetailCase(string Name, string Row, IReadOnlyList<string> Labels, JsonObject Before, JsonObject After);

internal static partial class SourceDetailBench
{
    /// <summary>Every field of <paramref name="item"/> with something that is not its default, one at a time, also in the objects inside it.</summary>
    /// <param name="ids">What an id may point at, by the end of the field's name.</param>
    public static IEnumerable<SourceDetailCase> Vary(string type, JsonObject item, IReadOnlyDictionary<string, string> ids, Func<string, bool>? skip = null, string at = "")
    {
        var known = SourceSchema.Find(type) ?? throw new KeyNotFoundException(type);
        foreach (var rule in known.Fields.Values.OrderBy(f => f.Name, StringComparer.Ordinal))
        {
            if (rule.Name is "Type" or "Name" && at.Length == 0 || SourceDetails.IsInternal(known.Name, rule.Name) || rule.IsOpaque || skip?.Invoke(rule.Name) == true) continue;
            var row = SourceDetailRow.Of(known, rule.Name);
            var (key, name) = ($"{row.Type}.{row.Field}", at + rule.Name);
            if (row.Kind is "record" or "records" && SourceSchema.Find(rule.Type) is { } inner && !inner.Is(SourceSchema.Command) && inner.Name is not (SourceSchema.Step or SourceSchema.Requirements))
            {
                var was = item[rule.Name];
                // Keep a real map entry and its siblings. A blank replacement can disable the entire item
                // before any of the nested details are exercised.
                var map = rule.IsMap ? was as JsonObject : null;
                var mapKey = map?.FirstOrDefault(e => e.Key != "$type").Key ?? (inner.Name.Contains("Label", StringComparison.Ordinal) ? "Counter" : "100");
                var one = ((was as JsonArray)?.FirstOrDefault() as JsonObject ?? (rule.IsMap ? map?[mapKey] as JsonObject : was as JsonObject))?.DeepClone().AsObject() ?? (inner.Name is "DurationSpan" or "ResetTracker" ? new() { ["Amount"] = 5 } : []);
                JsonObject With(JsonObject value) => Set(item, rule.Name, rule.IsMap ? Set(map ?? [], mapKey, value)
                    : row.Kind == "records" ? new JsonArray([value.DeepClone(), .. was is JsonArray list ? list.Skip(1).Select(i => i?.DeepClone()) : []]) : value.DeepClone());
                foreach (var c in Vary(one["$type"]?.ToString() is { } label ? SourceSchema.ShortName(label)! : inner.Name, one, ids, null, name + "."))
                    yield return c with { Labels = [.. c.Labels, SourceDetails.Label(type, rule.Name)], Before = With(c.Before), After = With(c.After) };
                continue;
            }
            foreach (var value in Values(row, rule, item[rule.Name], ids))
                yield return new($"{name}={(value is JsonValue ? value.ToJsonString() : row.Kind)}", key, [SourceDetails.Label(type, rule.Name)], item, Set(item, rule.Name, value));
        }
    }

    private static JsonObject Set(JsonObject item, string name, JsonNode? value)
    {
        var copy = item.DeepClone().AsObject();
        copy[name] = value?.DeepClone();
        return copy;
    }

    /// <summary>Values that are neither the default nor what is there now.</summary>
    private static IEnumerable<JsonNode> Values(SourceDetailRow row, SourceFieldRule rule, JsonNode? now, IReadOnlyDictionary<string, string> ids)
    {
        JsonNode[] all = row.Kind switch
        {
            "text" when rule.Name is "DefaultAudioOutput" or "OutputDevice" => ["Test speakers"],
            // Something that is there: what is missing keeps the item off, whatever it was.
            "text" when rule.Name == "FilePath" => [ids["FilePath"], "Zebra.wav", "https://example.invalid/b.png"],
            "text" when row.Type == "CooldownRequirementModel" => ["Apart", "Gone"],
            "text" when rule.Name == "RankName" => ["zebra", "Gone"],
            "text" when rule.Name == "ProbabilityExpression" => ["$userstars", "$randomnumber50"],
            "number" when rule.Name == "SubscriberTier" => [2, 3, 7],
            "text" when rule.Name == "UserFallback" => [new JsonObject { ["ID"] = ids["UserID"] }],
            "text" when row.Type == "OverlayLabelDisplayV3Model" && rule.Name == "Format" => ["Latest: {Username}"],
            "text" when rule.Name.Contains("Color", StringComparison.Ordinal) => ["#12AB34"],
            // Not the same words for each: what stands in the place of a key is taken out everywhere.
            "text" => [Number(1000 + (rule.Name.Sum(c => c) * 7 + rule.Name.Length) % 9000), "Zebra" + rule.Name.Length + rule.Name[..1] + rule.Name[^3..]],
            "number" => [7, 0],
            "flag" => [true, false],
            "choice" => [.. SourceSchema.Choices(rule.Numbers!).Select(c => c.Number).Order().Take(4).Select(n => (JsonNode)n)],
            "choices" => [.. SourceSchema.Choices(rule.Numbers!).Select(c => c.Number).Where(n => n != 0).Order().Take(3).Select(n => new JsonArray(n))],
            "id" => [ids.FirstOrDefault(i => rule.Name.EndsWith(i.Key, StringComparison.Ordinal)).Value ?? "e0000000-0000-4000-8000-0000000000ee"],
            "date" => ["2031-02-03T04:05:06+00:00"],
            "dates" => [new JsonObject { ["zebra"] = "2031-02-03T04:05:06+00:00" }],
            "numbers" => [new JsonObject { ["zebra"] = 7 }],
            "tiers" => [new JsonObject { ["1"] = 77 }],
            "ids" => [new JsonObject { ["7"] = ids["CommandID"] }],
            // Only a header that never holds a key is kept with its value.
            "texts" when rule.Name == "CustomHeaders" => [new JsonObject { ["Accept"] = "text/zebra" }, new JsonObject { ["zebra"] = "stripes" }],
            "texts" => [new JsonObject { ["zebra"] = "stripes" }],
            "list" when rule.Name == "ContentClassificationLabelIDs" => [new JsonArray("Gambling"), new JsonArray("zebra")],
            "list" => [new JsonArray("zebra", "lion")],
            _ when rule.Type == SourceSchema.Step => [new JsonArray(ImportWorld.Say("zebra"))],
            _ when rule.Type == SourceSchema.Requirements => [new JsonObject { ["Requirements"] = new JsonArray(ImportWorld.Rule("CooldownRequirementModel", new() { ["Type"] = 0, ["IndividualAmount"] = 7 })) }],
            _ => [Hook("zebra")],
        };
        return all.Where(v => !Same(v, now) && !(IsDefault(row, v) && (now is null || IsDefault(row, now))));
    }

    public static JsonObject Hook(string text) => new()
        { ["$type"] = "CustomCommandModel", ["Type"] = 0, ["Name"] = "Hook", ["IsEnabled"] = true, ["Actions"] = new JsonArray(ImportWorld.Say(text)) };

    private static bool Same(JsonNode a, JsonNode? b) => string.Equals(a.ToString(), b?.ToString(), StringComparison.Ordinal);

    private static bool IsDefault(SourceDetailRow row, JsonNode value) =>
        string.Equals(value.ToString(), row.Default.Length > 0 ? row.Default : row.Kind switch { "flag" => "false", "number" or "choice" => "0", _ => "" }, StringComparison.OrdinalIgnoreCase);

    /// <summary>An item of Cuebot without what differs between two copies of the same thing.</summary>
    public static string Show(object? item, string name, IReadOnlyDictionary<Guid, string> known)
    {
        var text = JsonSerializer.Serialize(item, Json.Options).Replace(name, "?", StringComparison.OrdinalIgnoreCase);
        return Ids().Replace(Taken().Replace(text, "[[redacted]]"), m => known.GetValueOrDefault(Guid.Parse(m.Value), "#"));
    }

    public static int CountTaken(object? item) => Taken().Count(JsonSerializer.Serialize(item, Json.Options));

    [GeneratedRegex("[0-9a-f]{8}-?[0-9a-f]{4}-?[0-9a-f]{4}-?[0-9a-f]{4}-?[0-9a-f]{12}")]
    private static partial Regex Ids();

    [GeneratedRegex(@"\[\[redacted:\d+\]\]")]
    private static partial Regex Taken();

    /// <summary>Everything the import and the report say about an item.</summary>
    public static HashSet<string> Told(ProfileImportItem item, string name) =>
        [.. item.Reasons.Select(r => r.Text).Concat(item.Placeholders).Concat(item.KeptOff).Concat(item.Notes).Append(item.Why).Select(t => t.Replace(name, "?", StringComparison.Ordinal))];

    /// <summary>The names in all "Not brought over" of an item.</summary>
    public static IEnumerable<string> Left(IEnumerable<string> told)
    {
        const string start = "Not brought over: ";
        return told.Where(t => t.Contains(start, StringComparison.Ordinal)).SelectMany(t => t[(t.IndexOf(start, StringComparison.Ordinal) + start.Length)..].TrimEnd('.').Split(", "));
    }

    public static string Number(int number) => number.ToString(CultureInfo.InvariantCulture);
}
