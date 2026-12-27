using System.Text.Json;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>Reads the settings file: first for the secrets in it, then for its contents.</summary>
internal sealed class SourceSettingsReader(JsonElement root, SourceReadLog log)
{
    public const int OldestVersion = 7, NewestVersion = 8;

    private static readonly string[] Signs = ["StreamingPlatformAuthentications", "CooldownGroupAmounts", "PreMadeChatCommandSettings", "OverlayEndpointsV3", "OverlayWidgetsV3", "RedemptionStoreProducts"];

    private static readonly HashSet<string> OwnSections = new(StringComparer.Ordinal)
    {
        "Version", "ID", "Name", "Currency", "Inventory", "StreamPass", "RedemptionStoreProducts", "RedemptionStorePurchases", "Counters", "CommandGroups", "CooldownGroupAmounts",
        "OverlayEndpointsV3", "OverlayWidgetsV3", "OverlayWidgets", "HotKeys",
    };

    private readonly HashSet<SourceId> _ids = [];

    /// <summary>Tells from the content that this is a settings file of the other bot. No Streamer.bot export has these names.</summary>
    public static bool IsSettings(JsonElement json) =>
        json.ValueKind == JsonValueKind.Object && json.TryGetProperty("Version", out var version) && version.ValueKind == JsonValueKind.Number
        && json.TryGetProperty("ID", out var id) && id.ValueKind == JsonValueKind.String && Signs.Count(s => json.TryGetProperty(s, out _)) >= 3
        && !json.TryGetProperty("meta", out _) && !json.TryGetProperty("data", out _) && !json.TryGetProperty("actions", out _);

    /// <summary>The version, after refusing those that cannot be read faithfully.</summary>
    public int Version()
    {
        var version = SourceCleaner.Whole(root.GetProperty("Version")) ?? 0;
        return version switch
        {
            <= 0 => throw SourceProfileException.Damaged("The settings file of this profile"),
            < OldestVersion => throw new SourceProfileException(SourceProfileFailure.TooOld, "This profile was saved by an old version of the other bot. Open it once in a current version, make a new backup, and use that."),
            > NewestVersion => throw new SourceProfileException(SourceProfileFailure.TooNew, "This profile was saved by a newer version of the other bot than Cuebot knows. Reading it could give wrong results, so it was not read. Look for a Cuebot update."),
            _ => (int)version,
        };
    }

    /// <summary>The logins in <paramref name="json"/>, to look for them in all other text.</summary>
    public static void CollectSecrets(JsonElement json, HashSet<string> secrets, bool inside = false)
    {
        switch (json.ValueKind)
        {
            case JsonValueKind.Object:
                foreach (var property in json.EnumerateObject())
                {
                    string name;
                    try
                    {
                        name = property.Name;
                    }
                    catch (InvalidOperationException)
                    {
                        continue;
                    }
                    var credential = SecretNames.IsCredential(name);
                    if (property.Value.ValueKind == JsonValueKind.String)
                    {
                        if ((credential || (inside && (SecretNames.SoundsSecret(name) || name == "authorizationCode"))) && SourceCleaner.String(property.Value) is { Length: > 0 } secret) secrets.Add(secret);
                    }
                    else CollectSecrets(property.Value, secrets, inside || credential);
                }
                break;
            case JsonValueKind.Array:
                foreach (var item in json.EnumerateArray()) CollectSecrets(item, secrets, inside);
                break;
        }
    }

    public IReadOnlyList<SourceConnection> Connections()
    {
        var found = new List<SourceConnection>();
        if (SourceCleaner.Property(root, "StreamingPlatformAuthentications") is not { ValueKind: JsonValueKind.Object } all) return found;
        foreach (var (name, login) in Cleaner!.Properties(all, new SourcePlace(new SourceId(SourceSection.Settings, ""))))
        {
            if (SourceSchema.Named(SourceSchema.Platforms, name) is not { } platform) continue;
            var (streamer, bot) = (Has(login, "UserOAuthToken"), Has(login, "BotOAuthToken"));
            if (streamer || bot) found.Add(new SourceConnection(platform, streamer, bot));
        }
        return found;

        static bool Has(JsonElement login, string field) => SourceCleaner.Property(login, field) is { ValueKind: JsonValueKind.Object } token && !SourceCleaner.IsEmpty(token);
    }

    /// <summary>Set once the secrets are known.</summary>
    public SourceCleaner? Cleaner { get; set; }

    public string Name() => Cleaner!.TextIn(root, "Name", new SourcePlace(new SourceId(SourceSection.Settings, "")));

    /// <summary>Every setting without a list of its own in <see cref="SourceProfile"/>.</summary>
    public SourceFields Others()
    {
        log.State(SourceSection.Settings, SourceSectionState.Read);
        var fields = Cleaner!.Fields(root, SourceSchema.Find("SettingsV3Model")!, new SourcePlace(new SourceId(SourceSection.Settings, "")), except: OwnSections);
        log.Row(SourceSection.Settings, read: true);
        return fields;
    }

    public List<SourceCurrency> Currencies() => Map("Currency", SourceSection.Currencies, "CurrencyModel", (id, own, json, fields) => new SourceCurrency
    {
        Id = id, OwnId = own, Name = fields.Text("Name") ?? "", Fields = fields,
        Ranks = [.. fields.List("Ranks").Select(r => new SourceRank(r.Fields.Text("Name") ?? "", r.Fields.Integer("Amount")))],
    });

    public List<SourceInventory> Inventories() => Map("Inventory", SourceSection.Inventories, "InventoryModel", (id, own, json, fields) => new SourceInventory
    {
        Id = id, OwnId = own, Name = fields.Text("Name") ?? "", Fields = fields,
        Items = [.. fields.Map("Items").Select(i => (Own: i.Value.Fields.Id("ID") ?? (Guid.TryParse(i.Key, out var key) ? key : Guid.Empty), i.Value.Fields)).Where(i => i.Own != Guid.Empty)
            .Select(i => new SourceInventoryItem { Id = id with { Key = $"{id.Key}/{i.Own:D}" }, OwnId = i.Own, Name = i.Fields.Text("Name") ?? "", Fields = i.Fields })],
    });

    public List<SourceStreamPass> StreamPasses() => Map("StreamPass", SourceSection.StreamPasses, "StreamPassModel",
        (id, own, json, fields) => new SourceStreamPass { Id = id, OwnId = own, Name = fields.Text("Name") ?? "", Fields = fields });

    public List<SourceStoreProduct> StoreProducts() => Map("RedemptionStoreProducts", SourceSection.StoreProducts, "RedemptionStoreProductModel", (id, own, json, fields) => new SourceStoreProduct
    {
        Id = id, OwnId = own, Name = fields.Text("Name") ?? "", Fields = fields, Requirements = fields["Requirements"]?.Requirements ?? [],
    });

    public List<SourceStorePurchase> StorePurchases() => List("RedemptionStorePurchases", SourceSection.StorePurchases, "RedemptionStorePurchaseModel", j => Cleaner!.IdIn(j),
        (id, json, fields) => new SourceStorePurchase { Id = id, Fields = fields });

    public List<SourceOverlayPage> OverlayPages() => List("OverlayEndpointsV3", SourceSection.OverlayPages, "OverlayEndpointV3Model", j => Cleaner!.IdIn(j),
        (id, json, fields) => new SourceOverlayPage { Id = id, OwnId = Cleaner!.IdIn(json) ?? Guid.Empty, Name = fields.Text("Name") ?? "", Fields = fields });

    public List<SourceWidget> Widgets() => List("OverlayWidgetsV3", SourceSection.Widgets, "OverlayWidgetV3Model", ItemId, (id, json, fields) => Widget(id, json, fields, "Type", SourceSection.Widgets));

    public List<SourceWidget> OldWidgets() => List("OverlayWidgets", SourceSection.OldWidgets, "OverlayWidgetModel", ItemId, (id, json, fields) => Widget(id, json, fields, "ItemType", SourceSection.OldWidgets));

    public List<SourceHotKey> HotKeys() => Named("HotKeys", SourceSection.HotKeys, "HotKeyConfiguration", (id, name, json, fields) => new SourceHotKey { Id = id, Fields = fields });

    public List<SourceCounter> Counters() => Named("Counters", SourceSection.Counters, "CounterModel", (id, name, json, fields) => new SourceCounter
    {
        Id = id, Name = fields.Text("Name") is { Length: > 0 } own ? own : name, Amount = fields["Amount"]?.Number, SaveToFile = fields.Flag("SaveToFile"), ResetOnStart = fields.Flag("ResetOnLoad"), Fields = fields,
    });

    public List<SourceCommandGroup> CommandGroups() => Named("CommandGroups", SourceSection.CommandGroups, "CommandGroupSettingsModel", (id, name, json, fields) => new SourceCommandGroup
    {
        Id = id, Name = fields.Text("Name") is { Length: > 0 } own ? own : name, TimerInterval = fields.Integer("TimerInterval"), Fields = fields,
    });

    public List<SourceCooldownGroup> CooldownGroups()
    {
        var found = new List<SourceCooldownGroup>();
        const SourceSection section = SourceSection.CooldownGroups;
        foreach (var (key, value) in Entries("CooldownGroupAmounts", section))
        {
            var id = NameId(section, key);
            var seconds = SourceCleaner.Whole(value);
            log.Row(section, seconds is not null);
            if (seconds is null) log.Problem(SourceProblemCode.BadNumber, id);
            else found.Add(new SourceCooldownGroup { Id = id, Name = id.Key, Seconds = seconds.Value });
        }
        return found;
    }

    private Guid? ItemId(JsonElement widget) => SourceCleaner.Property(widget, "Item") is { } item ? Cleaner!.IdIn(item) : null;

    private SourceWidget Widget(SourceId id, JsonElement json, SourceFields fields, string typeField, SourceSection section)
    {
        var item = fields.Map("Item");
        return new SourceWidget
        {
            Id = id,
            OwnId = ItemId(json),
            Name = fields.Text("Name") ?? "",
            Enabled = fields.Flag("IsEnabled"),
            RefreshSeconds = fields.Integer("RefreshTime"),
            PageId = item.PageId("OverlayEndpointID"),
            Kind = item.Kind is { } kind && kind != (section == SourceSection.Widgets ? "OverlayItemV3ModelBase" : "OverlayItemModelBase") ? kind : SourceWidget.Unknown,
            Type = item.Choice(typeField),
            CodeHashes = SourceCleaner.Property(json, "Item") is { } saved ? SourceCleaner.Hashes(saved) : new Dictionary<string, string>(),
            Fields = fields,
        };
    }

    /// <summary>A map from ids to records.</summary>
    private List<T> Map<T>(string field, SourceSection section, string type, Func<SourceId, Guid, JsonElement, SourceFields, T> make)
    {
        var found = new List<T>();
        foreach (var (key, json) in Entries(field, section))
        {
            var saved = Guid.TryParse(key, out var k) ? k : Guid.Empty;
            var own = Cleaner!.IdIn(json) is { } inner && inner != Guid.Empty ? inner : saved;
            if (Record(section, own == Guid.Empty ? null : own.ToString("D"), json, type) is not { } row) continue;
            if (own != saved) log.Problem(SourceProblemCode.IdMismatch, row.Id);
            found.Add(make(row.Id, own, json, row.Fields));
        }
        return found;
    }

    /// <summary>A map from names to records.</summary>
    private List<T> Named<T>(string field, SourceSection section, string type, Func<SourceId, string, JsonElement, SourceFields, T> make)
    {
        var found = new List<T>();
        foreach (var (key, json) in Entries(field, section))
            if (Record(section, NameId(section, key).Key, json, type) is { } row) found.Add(make(row.Id, row.Id.Key, json, row.Fields));
        return found;
    }

    private List<T> List<T>(string field, SourceSection section, string type, Func<JsonElement, Guid?> idOf, Func<SourceId, JsonElement, SourceFields, T> make)
    {
        var found = new List<T>();
        if (!Start(field, section, out var list)) return found;
        var index = 0;
        foreach (var json in SourceCleaner.List(list))
        {
            var key = idOf(json) is { } id ? id.ToString("D") : new SourceId(section, "").Inside("", index).Key;
            index++;
            if (Record(section, key, json, type) is { } row) found.Add(make(row.Id, json, row.Fields));
        }
        return found;
    }

    private (SourceId Id, SourceFields Fields)? Record(SourceSection section, string? key, JsonElement json, string type)
    {
        var id = new SourceId(section, key ?? "");
        var read = key is not null && json.ValueKind == JsonValueKind.Object;
        log.Row(section, read);
        if (!read)
        {
            log.Problem(json.ValueKind != JsonValueKind.Object ? SourceProblemCode.Unreadable : SourceProblemCode.NoId, id);
            return null;
        }
        if (!_ids.Add(id))
        {
            log.Problem(SourceProblemCode.DuplicateId, id);
            for (var copy = 2; !_ids.Add(id); copy++) id = new SourceId(section, key!).Inside("copy", copy);
        }
        return (id, Cleaner!.Fields(json, SourceSchema.Find(type)!, new SourcePlace(id)));
    }

    private SourceId NameId(SourceSection section, string name) => new(section, Cleaner!.Text(name, SecretTextKind.Plain, new SourcePlace(new SourceId(section, ""))));

    private IEnumerable<KeyValuePair<string, JsonElement>> Entries(string field, SourceSection section)
    {
        if (!Start(field, section, out var map)) return [];
        if (map.ValueKind == JsonValueKind.Object) return Cleaner!.Properties(map, new SourcePlace(new SourceId(section, ""))).Where(p => p.Key != "$type");
        log.Problem(SourceProblemCode.BadValue, new SourceId(section, ""), field);
        return [];
    }

    private bool Start(string field, SourceSection section, out JsonElement value)
    {
        value = SourceCleaner.Property(root, field) ?? default;
        var there = value.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);
        log.State(section, there ? SourceSectionState.Read : SourceSectionState.NotPresent);
        return there;
    }
}
