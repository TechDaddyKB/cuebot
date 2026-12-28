using System.Buffers;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>Where the cleaner is: the item it reads and the path inside that item.</summary>
internal readonly record struct SourcePlace(SourceId Item, string Path)
{
    public SourcePlace(SourceId item) : this(item, "") { }

    public SourcePlace In(string field) => this with { Path = Path.Length == 0 ? field : $"{Path}/{field}" };
    public SourcePlace At(int index) => this with { Path = string.Create(CultureInfo.InvariantCulture, $"{Path}/{index}") };
}

/// <summary>
/// Turns saved JSON into the cleaned model: known fields only, logins never read, likely secrets in text replaced, unknown
/// parts counted. Type labels are only looked up by short name.
/// </summary>
internal sealed class SourceCleaner(SecretScanner scanner, IReadOnlyDictionary<Guid, Guid> webhooks, SourceReadLog log, SourceProfileLimits limits)
{
    private const string TypeLabel = "$type", ListLabel = "$values";
    private const string WebhookType = "WebhookCommandModel";

    public static JsonDocumentOptions Json(SourceProfileLimits limits) =>
        new() { MaxDepth = limits.JsonDepth, AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip };

    /// <summary>The object's fields that <paramref name="type"/> knows, cleaned. The result's kind is <paramref name="kind"/>.</summary>
    public SourceFields Fields(JsonElement json, SourceType type, SourcePlace at, string? kind = null, bool countUnknown = true, IReadOnlySet<string>? except = null)
    {
        var before = log.UnreadDetails;
        var items = new List<KeyValuePair<string, SourceValue>>();
        foreach (var (name, value) in Properties(json, at))
        {
            if (name is TypeLabel or "$id") continue;
            var rule = type.Fields.GetValueOrDefault(name);
            if (SecretNames.IsNeverRead(name))
            {
                if (IsEmpty(value)) continue;
                if (rule is null)
                {
                    log.Unknown(at.Item.Section, type.Name, name);
                    continue;
                }
                log.Login(name);
                items.Add(new(name, SourceValue.Removed));
            }
            else if (rule is null)
            {
                if (countUnknown) log.Unknown(at.Item.Section, type.Name, name);
            }
            else if (except?.Contains(name) != true)
            {
                items.Add(new(name, Value(value, rule, at.In(name))));
            }
        }
        return new SourceFields(Together(items, type.Name, at), kind) { HasUnreadDetails = log.UnreadDetails != before, Record = type.Name };
    }

    /// <summary>The text of a field, cleaned; empty when it is missing or no text.</summary>
    public string TextIn(JsonElement json, string field, SourcePlace at) =>
        Property(json, field) is { ValueKind: JsonValueKind.String } value ? Text(value, field, at.In(field)).Text ?? "" : "";

    public string Text(string text, SecretTextKind kind, SourcePlace at) => scanner.Clean(text, kind, Number(at));

    public bool HasKnown(string text) => scanner.HasKnown(text);

    /// <summary>An id, with webhook ids replaced.</summary>
    public Guid? IdIn(JsonElement json, string field = "ID") =>
        Property(json, field) is { } value ? Id(value) : null;

    public Guid? Id(JsonElement value) => value.TryGetGuidLoose(out var id) ? Changed(id) : null;

    /// <summary>The id to use for this one: a new one for webhooks.</summary>
    public Guid Changed(Guid id) => webhooks.GetValueOrDefault(id, id);

    public SourceChoice? Choice(JsonElement json, string field, string list) =>
        Property(json, field) is { } value && Whole(value) is { } number ? SourceSchema.Choice(list, number) : null;

    public static bool Flag(JsonElement json, string field) => Property(json, field) is { ValueKind: JsonValueKind.True };

    /// <summary>The last property with this name, as the other bot reads it.</summary>
    public static JsonElement? Property(JsonElement json, string name) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty(name, out var value) ? value : null;

    /// <summary>The name and value of each property once; the last one counts. Names that are not valid text are left out.</summary>
    public IEnumerable<KeyValuePair<string, JsonElement>> Properties(JsonElement json, SourcePlace at)
    {
        var all = new List<KeyValuePair<string, JsonElement>>();
        foreach (var property in json.EnumerateObject())
        {
            try
            {
                all.Add(new(property.Name, property.Value));
            }
            catch (InvalidOperationException)
            {
                log.Problem(SourceProblemCode.BadText, at.Item);
            }
        }
        var last = new Dictionary<string, int>(all.Count, StringComparer.Ordinal);
        for (var i = 0; i < all.Count; i++)
            if (!last.TryAdd(all[i].Key, i))
            {
                last[all[i].Key] = i;
                log.Problem(SourceProblemCode.DuplicateField, at.Item);
            }
        return last.Count == all.Count ? all : all.Where((p, i) => last[p.Key] == i);
    }

    /// <summary>A whole command. Null when it is not an object.</summary>
    public SourceCommand? Command(JsonElement json, SourceId id, bool isWebhook = false)
    {
        if (json.ValueKind != JsonValueKind.Object) return null;
        var at = new SourcePlace(id);
        var type = Resolve(json, SourceSchema.Command, id.Section);
        if (type is null && isWebhook && Property(json, TypeLabel) is null) type = SourceSchema.Find(WebhookType);
        var steps = Property(json, "Actions");
        if (steps is { } s && !IsList(s) && !IsEmpty(s)) log.Problem(SourceProblemCode.BadValue, id, "Actions");
        return new SourceCommand
        {
            Id = id,
            OwnId = IdIn(json),
            Kind = type?.Name ?? SourceCommand.Unknown,
            Type = Choice(json, "Type", SourceSchema.CommandTypes),
            Name = TextIn(json, "Name", at),
            Enabled = Flag(json, "IsEnabled"),
            Unlocked = Flag(json, "Unlocked"),
            Embedded = Flag(json, "IsEmbedded"),
            Group = TextIn(json, "GroupName", at) is { Length: > 0 } group ? group : null,
            Triggers = [.. List(Property(json, "Triggers")).Where(t => t.ValueKind == JsonValueKind.String).Select((t, i) => Text(t, "Triggers", at.In("Triggers").At(i)).Text).OfType<string>()],
            Requirements = Requirements(Property(json, "Requirements"), at),
            Steps = steps is { } list && !IsList(list) && !IsEmpty(list) ? [UnknownStep(id.Inside("a", 0))] : Steps(steps, id, "a", 1),
            Fields = Fields(json, type ?? SourceSchema.Find(SourceSchema.Command)!, at, countUnknown: type is not null, except: CommandParts),
        };
    }

    /// <summary>The conditions in a saved set. What cannot be read becomes an unknown condition, never none.</summary>
    public IReadOnlyList<SourceRequirement> Requirements(JsonElement? set, SourcePlace at)
    {
        if (set is not { } json || IsEmpty(json)) return [];
        var list = json.ValueKind == JsonValueKind.Object ? Property(json, "Requirements") : null;
        if (json.ValueKind != JsonValueKind.Object || (list is { } l && !IsList(l) && !IsEmpty(l)))
        {
            log.Problem(SourceProblemCode.BadValue, at.Item, "Requirements");
            return [new SourceRequirement { Id = at.Item.Inside("r", 0), Kind = SourceRequirement.Unknown }];
        }
        var section = at.Item.Section;
        var unknown = json.EnumerateObject().Any(p => !p.NameEquals("Requirements") && !p.NameEquals(TypeLabel) && !p.NameEquals("$id"));
        if (unknown) log.Unknown(section, SourceSchema.Requirements, "");
        var rules = List(list).Select((r, i) =>
        {
            var id = at.Item.Inside("r", i);
            if (r.ValueKind != JsonValueKind.Object)
            {
                log.Problem(SourceProblemCode.BadValue, id, "Requirements");
                return new SourceRequirement { Id = id, Kind = SourceRequirement.Unknown };
            }
            var type = Resolve(r, SourceSchema.Requirement, section);
            return new SourceRequirement
            {
                Id = id,
                Kind = type is null || type.Name == SourceSchema.Requirement ? SourceRequirement.Unknown : type.Name,
                Fields = Fields(r, type ?? SourceSchema.Find(SourceSchema.Requirement)!, new SourcePlace(id), countUnknown: type is not null),
            };
        }).ToList();
        if (unknown) rules.Add(new SourceRequirement { Id = at.Item.Inside("r", rules.Count), Kind = SourceRequirement.Unknown });
        return rules;
    }

    /// <summary>SHA-256 of each code field as saved, with line ends as LF.</summary>
    public static IReadOnlyDictionary<string, string> Hashes(JsonElement item)
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var field in new[] { "HTML", "CSS", "Javascript" })
        {
            if (Property(item, field) is not { ValueKind: JsonValueKind.String } code || String(code) is not { } text) continue;
            hashes[field] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ReplaceLineEndings("\n"))));
        }
        return hashes;
    }

    /// <summary>The type of an object where <paramref name="declared"/> is expected; null when it is not known to belong there.</summary>
    public SourceType? Resolve(JsonElement json, string declared, SourceSection section)
    {
        if (Property(json, TypeLabel) is not { } label) return SourceSchema.Find(declared);
        var name = label.ValueKind == JsonValueKind.String ? SourceSchema.ShortName(String(label)) : null;
        if (SourceSchema.Find(name) is { } type && type.Is(declared)) return type;
        log.Unknown(section, name ?? "", null);
        return null;
    }

    public static bool IsList(JsonElement json) => json.ValueKind == JsonValueKind.Array || Property(json, ListLabel) is { ValueKind: JsonValueKind.Array };

    public static IEnumerable<JsonElement> List(JsonElement? json) => json switch
    {
        { ValueKind: JsonValueKind.Array } list => list.EnumerateArray(),
        { ValueKind: JsonValueKind.Object } map when Property(map, ListLabel) is { ValueKind: JsonValueKind.Array } list => list.EnumerateArray(),
        _ => [],
    };

    /// <summary>A whole number, also when it is saved as text; null when it is not exactly one.</summary>
    public static long? Whole(JsonElement json)
    {
        if (json.ValueKind == JsonValueKind.String)
            return String(json) is { } text && long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed) ? parsed : null;
        if (json.ValueKind != JsonValueKind.Number) return null;
        if (json.TryGetInt64(out var number)) return number;
        // Going through decimal can round a tiny fraction to zero. Accept 5.0 and 5e2 only when exact.
        return long.TryParse(json.GetRawText(), NumberStyles.Float, CultureInfo.InvariantCulture, out number) ? number : null;
    }

    /// <summary>The text, or null when its bytes or escapes are not valid.</summary>
    public static string? String(JsonElement json)
    {
        try
        {
            return json.GetString();
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    public static bool IsEmpty(JsonElement json) => json.ValueKind switch
    {
        JsonValueKind.Null or JsonValueKind.Undefined => true,
        JsonValueKind.String => json.ValueEquals(""),
        JsonValueKind.Array => json.GetArrayLength() == 0,
        JsonValueKind.Object => !json.EnumerateObject().Any(p => !p.NameEquals(TypeLabel)),
        _ => false,
    };

    private static readonly HashSet<string> CommandParts = new(StringComparer.Ordinal)
        { "ID", "Name", "Type", "IsEnabled", "Unlocked", "IsEmbedded", "GroupName", "Triggers", "Requirements", "Actions" };

    private static readonly HashSet<string> StepParts = new(StringComparer.Ordinal) { "ID", "Name", "Type", "Enabled", "Actions" };

    private IReadOnlyList<SourceStep> Steps(JsonElement? json, SourceId parent, string part, int depth) =>
        [.. List(json).Select((step, i) => Step(step, parent.Inside(part, i), depth))];

    private static SourceStep UnknownStep(SourceId id) => new() { Id = id, Kind = SourceStep.Unknown };

    private SourceStep Step(JsonElement json, SourceId id, int depth)
    {
        if (json.ValueKind != JsonValueKind.Object || depth > limits.StepDepth)
        {
            log.Problem(depth > limits.StepDepth ? SourceProblemCode.TooDeep : SourceProblemCode.BadValue, id, "Actions");
            return UnknownStep(id);
        }
        var at = new SourcePlace(id);
        var type = Resolve(json, SourceSchema.Step, id.Section);
        var known = type is not null && type.Name != SourceSchema.Step;
        var fields = Fields(json, type ?? SourceSchema.Find(SourceSchema.Step)!, at, countUnknown: known, except: StepParts);
        var kind = known ? type!.Name : SourceStep.Unknown;
        var children = Property(json, "Actions");
        if (children is { } list && !IsList(list) && !IsEmpty(list)) log.Problem(SourceProblemCode.BadValue, id, "Actions");
        return new SourceStep
        {
            Id = id,
            OwnId = IdIn(json),
            Kind = kind,
            Type = Choice(json, "Type", SourceSchema.StepTypes),
            Name = TextIn(json, "Name", at),
            Enabled = Property(json, "Enabled") is not { ValueKind: JsonValueKind.False },
            Children = children is { } saved && !IsList(saved) && !IsEmpty(saved) ? [UnknownStep(id.Inside("c", 0))] : Steps(children, id, "c", depth + 1),
            Risk = Risk(kind, fields),
            Fields = kind == "AitumActionModel" ? WithoutAitumSecrets(fields) : fields,
        };
    }

    /// <summary>One field of that step holds a stream key or a server address for some of its action types.</summary>
    private SourceFields WithoutAitumSecrets(SourceFields fields)
    {
        if (fields["Value"] is not { Kind: not SourceValueKind.None } || (fields.Choice("ActionType") is { Name: not null } type && !IsAitumSecret(type.Number))) return fields;
        log.Login("AitumActionModel.Value");
        return new SourceFields([.. fields.Select(f => f.Key == "Value" ? new(f.Key, SourceValue.Removed) : f)], fields.Kind) { HasUnreadDetails = fields.HasUnreadDetails, Record = fields.Record };
    }

    public static bool IsAitumSecret(long actionType) => actionType is 19 or 20;

    private static SourceRisk Risk(string kind, SourceFields fields) => kind switch
    {
        "ScriptActionModel" => SourceRisk.Script,
        "ExternalProgramActionModel" => SourceRisk.Program,
        "FileActionModel" => SourceRisk.File,
        "InputActionModel" => SourceRisk.Input,
        "WebRequestActionModel" => SourceRisk.WebRequest,
        "SerialActionModel" => SourceRisk.Device,
        "DiscordActionModel" when fields.Text("FilePath") is { Length: > 0 } => SourceRisk.File,
        "StreamingSoftwareActionModel" when fields.Text("SourceTextFilePath") is { Length: > 0 } || fields.Text("ImageFilePath") is { Length: > 0 } => SourceRisk.File,
        "OverlayActionModel" when HasCode(fields.Map("OverlayItemV3")) || HasCode(fields.Map("OverlayItem")) => SourceRisk.PageCode,
        _ => SourceRisk.None,
    };

    private static bool HasCode(SourceFields item) => new[] { "HTML", "CSS", "Javascript" }.Any(f => item.Text(f) is { Length: > 0 });

    private SourceValue Value(JsonElement json, SourceFieldRule rule, SourcePlace at)
    {
        if (json.ValueKind == JsonValueKind.Null) return SourceValue.None;
        if (rule.IsOpaque)
        {
            if (!IsEmpty(json)) log.LeftOut(at.Item.Section, rule.Name);
            return SourceValue.None;
        }
        if (rule.Name == "UserFallback")
        {
            // A whole viewer record: only who it is.
            if (json.ValueKind != JsonValueKind.Object) return SourceValue.None;
            log.LeftOut(at.Item.Section, rule.Name);
            return IdIn(json) is { } viewer ? SourceValue.Of(viewer.ToString("D")) : SourceValue.None;
        }
        if (IsList(json)) return SourceValue.Of([.. List(json).Select((item, i) => IsList(item) ? Bad(at, rule) : Value(item, rule with { IsMap = false }, at.At(i)))]);
        if (json.ValueKind == JsonValueKind.Object)
        {
            if (rule.IsMap) return Map(json, rule, at);
            return rule.Type is not null ? Object(json, rule.Type, at) : Bad(at, rule);
        }
        if (rule.Type is not null || rule.IsMap) return Bad(at, rule);
        if (rule.Numbers is not null) return Choice(json, rule, at);
        return json.ValueKind switch
        {
            JsonValueKind.True or JsonValueKind.False => SourceValue.Of(json.ValueKind == JsonValueKind.True),
            JsonValueKind.Number => Decimal(json, rule, at),
            JsonValueKind.String => Text(json, rule.Name, at),
            _ => SourceValue.None,
        };
    }

    private SourceValue Bad(SourcePlace at, SourceFieldRule rule)
    {
        log.Problem(SourceProblemCode.BadValue, at.Item, rule.Name);
        return SourceValue.None;
    }

    private SourceValue Decimal(JsonElement json, SourceFieldRule rule, SourcePlace at)
    {
        if (json.TryGetInt64(out var whole)) return SourceValue.Of(whole);
        if (json.TryGetDouble(out var number) && double.IsFinite(number)) return SourceValue.Of(number);
        log.Problem(SourceProblemCode.BadNumber, at.Item, rule.Name);
        return SourceValue.None;
    }

    private SourceValue Choice(JsonElement json, SourceFieldRule rule, SourcePlace at)
    {
        var choice = Whole(json) is { } number ? SourceSchema.Choice(rule.Numbers!, number)
            : json.ValueKind == JsonValueKind.String && String(json) is { } name ? SourceSchema.Named(rule.Numbers!, name) : null;
        if (choice is null) return IsEmpty(json) ? SourceValue.None : Bad(at, rule);
        if (choice.IsUncertain) log.Problem(SourceProblemCode.NumberMayHaveMoved, at.Item, rule.Name);
        return SourceValue.Of(choice);
    }

    private SourceValue Object(JsonElement json, string declared, SourcePlace at)
    {
        // Items inside this one get an id of their own from the place they are in.
        var id = at.Item with { Key = $"{at.Item.Key}/{at.Path}" };
        if (declared == SourceSchema.Requirements) return SourceValue.Of(Requirements(json, new SourcePlace(id)));
        if (SourceSchema.Find(declared)!.Is(SourceSchema.Command)) return SourceValue.Of(Command(json, id)!);
        if (declared == SourceSchema.Step) return Bad(at, new SourceFieldRule("Actions", false, null, null));   // only commands and steps hold steps
        var type = Resolve(json, declared, at.Item.Section);
        return SourceValue.Of(Fields(json, type ?? SourceSchema.Find(declared)!, at, type?.Name ?? SourceStep.Unknown, countUnknown: type is not null));
    }

    private SourceValue Map(JsonElement json, SourceFieldRule rule, SourcePlace at)
    {
        var entry = rule with { IsMap = false };
        var items = new List<KeyValuePair<string, SourceValue>>();
        foreach (var (key, value) in Properties(json, at))
        {
            if (key == TypeLabel) continue;
            // The key can be anything the streamer typed, so places use its number.
            var place = at.At(items.Count);
            var name = Guid.TryParse(key, out var id) && webhooks.TryGetValue(id, out var changed) ? changed.ToString("D") : Text(key, SecretTextKind.Plain, place);
            if (rule.Name == "CustomHeaders" && SecretScanner.LooksRandom(name))
                name = SecretScanner.Mark(log.Redaction(place.Item, place.Path, SecretReason.Header));
            SourceValue cleaned;
            if (value.ValueKind == JsonValueKind.String && rule.Type is null && rule.Numbers is null && rule.Name != "JSONToSpecialIdentifiers")
            {
                cleaned = String(value) is { } text ? SourceValue.Of(WebhookId(text) ?? scanner.CleanNamed(key, text, rule.Name == "CustomHeaders", Number(place))) : BadText(place);
            }
            else
            {
                cleaned = Value(value, entry, place);
            }
            items.Add(new(name, cleaned));
        }
        return SourceValue.Of(new SourceFields(items));
    }

    /// <summary>Fields that say what another field of the same object is.</summary>
    private List<KeyValuePair<string, SourceValue>> Together(List<KeyValuePair<string, SourceValue>> items, string type, SourcePlace at)
    {
        var (name, value) = type switch
        {
            "SpecialIdentifierActionModel" => ("SpecialIdentifierName", "ReplacementText"),
            "SAMMIActionModel" => ("GlobalVariableName", "GlobalVariableValue"),
            "VelumAvatarsActionModel" => ("SettingKey", "SerializedValue"),
            _ => ("", ""),
        };
        if (name.Length == 0) return items;
        var called = items.Find(i => i.Key == name).Value?.Text;
        var index = items.FindIndex(i => i.Key == value);
        if (index >= 0 && SecretNames.SoundsSecret(called) && items[index].Value.Text is { Length: > 0 } text && !text.StartsWith("[[redacted:", StringComparison.Ordinal))
            items[index] = new(value, SourceValue.Of(scanner.CleanNamed(called!, text, isHeader: false, Number(at.In(value)))));
        return items;
    }

    private SourceValue Text(JsonElement json, string field, SourcePlace at)
    {
        if (String(json) is not { } text) return BadText(at);
        if (field == "PreMadeType") text = SourceSchema.ShortName(text) ?? "";
        return SourceValue.Of(WebhookId(text) ?? Text(text, KindOf(field), at));
    }

    private SourceValue BadText(SourcePlace at)
    {
        log.Problem(SourceProblemCode.BadText, at.Item);
        return SourceValue.None;
    }

    /// <summary>The new id when the whole text is the id of a webhook.</summary>
    private string? WebhookId(string text) =>
        text.Length is >= 32 and <= 40 && Guid.TryParse(text, out var id) && webhooks.TryGetValue(id, out var changed) ? changed.ToString("D") : null;

    private static SecretTextKind KindOf(string field) => field switch
    {
        "HTML" or "CSS" or "Javascript" or "Head" or "Script" or "OldCustomHTML" or "SectionHTML" or "UserHTML" or "ItemTemplate" => SecretTextKind.Code,
        "Url" or "FullLink" => SecretTextKind.Address,
        _ when field.EndsWith("URL", StringComparison.Ordinal) => SecretTextKind.Address,
        _ => SecretTextKind.Plain,
    };

    private Func<SecretReason, int> Number(SourcePlace at) => reason => log.Redaction(at.Item, at.Path, reason);
}

internal static class SourceJson
{
    /// <summary>Any common form of a GUID, not only the one JSON readers take.</summary>
    public static bool TryGetGuidLoose(this JsonElement json, out Guid id)
    {
        id = default;
        return json.ValueKind == JsonValueKind.String && SourceCleaner.String(json) is { Length: <= 68 } text && Guid.TryParse(text, out id);
    }
}
