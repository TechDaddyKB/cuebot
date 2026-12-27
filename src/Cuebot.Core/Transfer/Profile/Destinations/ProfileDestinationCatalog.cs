using System.Collections.Frozen;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Cuebot.Core.Transfer.Profile.Destinations;

/// <summary>
/// Loads the embedded destination tables for profile transfer and answers where every setting, field, record type,
/// action mode, event number, requirement kind, overlay widget kind, and database table goes in Cuebot.
/// </summary>
public sealed class ProfileDestinationCatalog
{
    public const string UnknownReasonCode = "unknown_item";
    public const string UnknownPlanStage = "unknown";

    private const string ResourcePrefix = "Cuebot.Core.Transfer.Profile.Destinations.";

    private static readonly (DestinationArea Area, string FileName)[] AreaFiles =
    [
        (DestinationArea.Action, "actions.json"),
        (DestinationArea.DatabaseTable, "database-tables.json"),
        (DestinationArea.Event, "events.json"),
        (DestinationArea.Field, "fields.json"),
        (DestinationArea.OverlayWidget, "overlay-widgets.json"),
        (DestinationArea.RecordType, "record-types.json"),
        (DestinationArea.Requirement, "requirements.json"),
        (DestinationArea.Setting, "settings.json"),
    ];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false) },
    };

    private static readonly Lazy<ProfileDestinationCatalog> LazyDefault = new(LoadEmbedded);

    /// <summary>Shared catalog loaded from the embedded JSON files.</summary>
    public static ProfileDestinationCatalog Default => LazyDefault.Value;

    private readonly FrozenDictionary<string, ProfileDestinationEntry> _byKey;
    private readonly FrozenDictionary<(DestinationArea Area, string Key), ProfileDestinationEntry> _byAreaAndKey;
    private readonly FrozenDictionary<int, ProfileDestinationEntry> _eventsByNumber;
    private readonly FrozenDictionary<int, ProfileDestinationEntry> _widgetsByNumber;
    private readonly FrozenDictionary<int, ProfileDestinationEntry> _commandTypesByNumber;
    private readonly FrozenDictionary<int, ProfileDestinationEntry> _gameTypesByNumber;
    private readonly FrozenDictionary<int, IReadOnlyList<ProfileDestinationEntry>> _actionsByTypeNumber;
    private readonly FrozenDictionary<DestinationArea, IReadOnlyList<ProfileDestinationEntry>> _byArea;
    private readonly FrozenDictionary<string, string> _reasonTexts;

    internal ProfileDestinationCatalog(
        IReadOnlyList<ProfileDestinationEntry> entries,
        IReadOnlyDictionary<string, string> reasonTexts)
    {
        All = entries;
        _reasonTexts = reasonTexts.ToFrozenDictionary(StringComparer.Ordinal);
        _byKey = entries.ToFrozenDictionary(e => e.Key, StringComparer.Ordinal);
        _byAreaAndKey = entries.ToFrozenDictionary(e => (e.Area, e.Key));
        _byArea = entries
            .GroupBy(e => e.Area)
            .ToFrozenDictionary(g => g.Key, g => (IReadOnlyList<ProfileDestinationEntry>)g.ToArray());

        _eventsByNumber = IndexLeadingNumber(entries, DestinationArea.Event);
        _widgetsByNumber = IndexLeadingNumber(entries, DestinationArea.OverlayWidget);
        _commandTypesByNumber = IndexPrefixedNumber(entries, DestinationArea.RecordType, "CommandType:");
        _gameTypesByNumber = IndexPrefixedNumber(entries, DestinationArea.RecordType, "GameType:");

        _actionsByTypeNumber = entries
            .Where(e => e.Area == DestinationArea.Action && TryParseLeadingInt(e.Key, out _))
            .GroupBy(e => ParseLeadingInt(e.Key))
            .ToFrozenDictionary(g => g.Key, g => (IReadOnlyList<ProfileDestinationEntry>)g.ToArray());
    }

    /// <summary>Every entry across all areas.</summary>
    public IReadOnlyList<ProfileDestinationEntry> All { get; }

    /// <summary>Entries grouped by area.</summary>
    public IReadOnlyDictionary<DestinationArea, IReadOnlyList<ProfileDestinationEntry>> ByArea => _byArea;

    /// <summary>All plain-language reason text templates keyed by reason code.</summary>
    public IReadOnlyDictionary<string, string> ReasonTexts => _reasonTexts;

    /// <summary>Looks up an entry by its unique catalog key, returning an Unknown entry when absent.</summary>
    public ProfileDestinationEntry Lookup(string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _byKey.TryGetValue(key, out var entry)
            ? entry
            : CreateUnknown(DestinationArea.Field, key);
    }

    /// <summary>Looks up an entry within a specific area, returning an Unknown entry when absent.</summary>
    public ProfileDestinationEntry Lookup(DestinationArea area, string key)
    {
        ArgumentNullException.ThrowIfNull(key);
        return _byAreaAndKey.TryGetValue((area, key), out var entry)
            ? entry
            : CreateUnknown(area, key);
    }

    /// <summary>Looks up a profile or application setting by short model name and member name.</summary>
    public ProfileDestinationEntry LookupSetting(string modelName, string memberName) =>
        Lookup(DestinationArea.Setting, $"{modelName}.{memberName}");

    /// <summary>Looks up a non-setting model field by short model name and member name.</summary>
    public ProfileDestinationEntry LookupField(string modelName, string memberName)
    {
        // A more specific rule (such as the private webhook ID) takes priority over a base field.
        var key = $"{modelName}.{memberName}";
        if (_byAreaAndKey.TryGetValue((DestinationArea.Field, key), out var direct)) return direct;
        for (var type = SourceSchema.Find(modelName)?.Parent; type is not null; type = type.Parent)
            if (_byAreaAndKey.TryGetValue((DestinationArea.Field, $"{type.Name}.{memberName}"), out var inherited)) return inherited;
        return CreateUnknown(DestinationArea.Field, key);
    }

    /// <summary>Looks up an event by its numeric event code.</summary>
    public ProfileDestinationEntry LookupEvent(int eventNumber) =>
        _eventsByNumber.TryGetValue(eventNumber, out var entry)
            ? entry
            : CreateUnknown(DestinationArea.Event, eventNumber.ToString(CultureInfo.InvariantCulture));

    /// <summary>Looks up an overlay widget or item kind by its numeric type code.</summary>
    public ProfileDestinationEntry LookupOverlayWidget(int widgetTypeNumber) =>
        _widgetsByNumber.TryGetValue(widgetTypeNumber, out var entry)
            ? entry
            : CreateUnknown(DestinationArea.OverlayWidget, widgetTypeNumber.ToString(CultureInfo.InvariantCulture));

    /// <summary>Looks up a command record type by its numeric type code.</summary>
    public ProfileDestinationEntry LookupCommandType(int commandTypeNumber) =>
        _commandTypesByNumber.TryGetValue(commandTypeNumber, out var entry)
            ? entry
            : CreateUnknown(DestinationArea.RecordType, $"CommandType:{commandTypeNumber.ToString(CultureInfo.InvariantCulture)}");

    /// <summary>Looks up a game record type by its numeric game type code.</summary>
    public ProfileDestinationEntry LookupGameType(int gameTypeNumber) =>
        _gameTypesByNumber.TryGetValue(gameTypeNumber, out var entry)
            ? entry
            : CreateUnknown(DestinationArea.RecordType, $"GameType:{gameTypeNumber.ToString(CultureInfo.InvariantCulture)}");

    /// <summary>Looks up a SQLite database table by exact table name.</summary>
    public ProfileDestinationEntry LookupDatabaseTable(string tableName) =>
        Lookup(DestinationArea.DatabaseTable, tableName);

    /// <summary>Looks up a requirement kind by short class name.</summary>
    public ProfileDestinationEntry LookupRequirement(string requirementTypeName) =>
        Lookup(DestinationArea.Requirement, requirementTypeName);

    /// <summary>Returns all action mode entries for a numeric action type, or empty when unknown.</summary>
    public IReadOnlyList<ProfileDestinationEntry> LookupActionsByType(int actionTypeNumber) =>
        _actionsByTypeNumber.TryGetValue(actionTypeNumber, out var list) ? list : [];

    /// <summary>Formats the plain-language explanation shown to streamers for an entry.</summary>
    public string FormatReason(ProfileDestinationEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        return FormatReason(entry.Reason, entry.ReasonArg);
    }

    /// <summary>Formats a reason code and optional argument into short plain English.</summary>
    public string FormatReason(string reasonCode, string? arg = null)
    {
        ArgumentNullException.ThrowIfNull(reasonCode);
        if (!_reasonTexts.TryGetValue(reasonCode, out var template))
            return _reasonTexts[UnknownReasonCode];

        if (!template.Contains("{0}", StringComparison.Ordinal))
            return template;

        return string.Format(CultureInfo.InvariantCulture, template, arg ?? "");
    }

    private static ProfileDestinationEntry CreateUnknown(DestinationArea area, string key) => new()
    {
        Area = area,
        Key = key,
        Status = DestinationStatus.Unknown,
        Targets = [],
        Reason = UnknownReasonCode,
        PlanStage = UnknownPlanStage,
        Sensitive = true,
    };

    private static ProfileDestinationCatalog LoadEmbedded()
    {
        var assembly = typeof(ProfileDestinationCatalog).Assembly;
        var reasonsFile = ReadJson<ReasonsFile>(assembly, ResourcePrefix + "reasons.json");

        var all = new List<ProfileDestinationEntry>(1600);
        foreach (var (area, fileName) in AreaFiles)
        {
            var areaFile = ReadJson<AreaFile>(assembly, ResourcePrefix + fileName);
            if (areaFile.Area != area)
                throw new InvalidDataException($"{fileName} declares area '{areaFile.Area}' instead of '{area}'.");

            foreach (var row in areaFile.Entries)
            {
                all.Add(new ProfileDestinationEntry
                {
                    Area = area,
                    Key = row.Key,
                    Status = row.Status,
                    Targets = row.Targets ?? [],
                    Reason = row.Reason,
                    ReasonArg = row.ReasonArg,
                    PlanStage = row.PlanStage,
                    Sensitive = row.Sensitive,
                });
            }
        }

        return new ProfileDestinationCatalog(all, reasonsFile.Reasons);
    }

    private static T ReadJson<T>(System.Reflection.Assembly assembly, string resourceName)
    {
        using var stream = assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded destination resource '{resourceName}' was not found.");
        return JsonSerializer.Deserialize<T>(stream, JsonOptions)
            ?? throw new InvalidDataException($"Embedded destination resource '{resourceName}' is empty.");
    }

    private static FrozenDictionary<int, ProfileDestinationEntry> IndexLeadingNumber(
        IReadOnlyList<ProfileDestinationEntry> entries,
        DestinationArea area)
    {
        var map = new Dictionary<int, ProfileDestinationEntry>();
        foreach (var entry in entries)
        {
            if (entry.Area == area && TryParseLeadingInt(entry.Key, out var number))
                map.Add(number, entry);
        }
        return map.ToFrozenDictionary();
    }

    private static FrozenDictionary<int, ProfileDestinationEntry> IndexPrefixedNumber(
        IReadOnlyList<ProfileDestinationEntry> entries,
        DestinationArea area,
        string prefix)
    {
        var map = new Dictionary<int, ProfileDestinationEntry>();
        foreach (var entry in entries)
        {
            if (entry.Area == area && entry.Key.StartsWith(prefix, StringComparison.Ordinal))
            {
                var rest = entry.Key.AsSpan(prefix.Length);
                var colon = rest.IndexOf(':');
                var numSpan = colon >= 0 ? rest[..colon] : rest;
                if (int.TryParse(numSpan, NumberStyles.Integer, CultureInfo.InvariantCulture, out var number))
                    map.Add(number, entry);
            }
        }
        return map.ToFrozenDictionary();
    }

    private static bool TryParseLeadingInt(string key, out int value)
    {
        var colon = key.IndexOf(':');
        var span = colon >= 0 ? key.AsSpan(0, colon) : key.AsSpan();
        return int.TryParse(span, NumberStyles.Integer, CultureInfo.InvariantCulture, out value);
    }

    private static int ParseLeadingInt(string key) =>
        TryParseLeadingInt(key, out var value)
            ? value
            : throw new InvalidDataException($"Expected leading integer in key '{key}'.");

    private sealed record ReasonsFile
    {
        public required Dictionary<string, string> Reasons { get; init; }
    }

    private sealed record AreaFile
    {
        public required DestinationArea Area { get; init; }
        public required List<RawEntry> Entries { get; init; }
    }

    private sealed record RawEntry
    {
        public required string Key { get; init; }
        public required DestinationStatus Status { get; init; }
        public List<DestinationTarget>? Targets { get; init; }
        public required string Reason { get; init; }
        public string? ReasonArg { get; init; }
        [JsonPropertyName("plan")]
        public required string PlanStage { get; init; }
        public bool Sensitive { get; init; }
    }
}
