using System.Text;
using System.Text.Json;

namespace Cuebot.Core.Transfer.Profile;

/// <summary>Reads viewer rows one by one, cleans them and writes them to the private copy.</summary>
internal sealed class SourceViewerReader(SourceCleaner cleaner, SourceReadLog log, SourceSums sums, SourceProfileLimits limits, string profileId)
{
    /// <summary>What is not taken over: it is fetched again from the platforms, or belongs to other services.</summary>
    private static readonly HashSet<string> LeftOutFields = ["PatreonUserID", "AlejoPronounID", "AlejoAltPronounID"];
    private static readonly HashSet<string> LeftOutAccountFields =
        ["AvatarLink", "SubscriberBadgeLink", "RoleBadgeLink", "SpecialtyBadgeLink", "NewBadges", "NewSubscriberBadge", "NewRoleBadge", "NewSpecialtyBadge", "Badges", "BadgeInfo", "Color", "YouTubeURL", "MemberLevels", "ModeratorID", "BanID", "ChannelSlug", "VPZPlusActive", "VPZPlusSince", "CustomRoles"];

    private static readonly HashSet<string> Fields = new(StringComparer.Ordinal)
    {
        "ID", "LastActivity", "LastUpdated", "OnlineViewingMinutes", "CurrencyAmounts", "InventoryAmounts", "StreamPassAmounts", "CustomTitle", "IsSpecialtyExcluded",
        "EntranceCommandID", "CustomCommandIDs", "ModerationStrikes", "Notes", "TotalStreamsWatched", "TotalAmountDonated", "TotalSubsGifted", "TotalSubsReceived",
        "TotalChatMessageSent", "TotalTimesTagged", "TotalCommandsRun", "TotalMonthsSubbed", "PlatformData", "Platform", "PlatformID", "PlatformUsername", "$type",
    };

    private static readonly HashSet<string> AccountFields = new(StringComparer.Ordinal)
        { "Platform", "ID", "Username", "DisplayName", "Roles", "AccountDate", "FollowDate", "SubscribeDate", "SubscriberTier", "TotalBitsCheered", "$type" };

    internal static IEnumerable<string> ViewerFields => Fields;
    internal static IEnumerable<string> PlatformFields => AccountFields;
    internal static IEnumerable<string> ViewerFieldsLeftOut => LeftOutFields;
    internal static IEnumerable<string> PlatformFieldsLeftOut => LeftOutAccountFields;

    private static readonly string[] LookupPlatforms = ["Twitch", "YouTube", "Trovo"];

    private readonly HashSet<Guid> _ids = [];
    private readonly Dictionary<UInt128, Guid> _accounts = [];
    private readonly Dictionary<UInt128, (SourceChoice Platform, List<SourceId> Viewers)> _shared = [];

    public SourceViewers Read(SourceDatabase database, SourceSection section, string file, Action<long> progress, CancellationToken cancel)
    {
        var pending = section == SourceSection.PendingViewers;
        var table = pending ? "ImportedUsers" : "Users";
        var written = 0;
        _ids.Clear();
        _accounts.Clear();
        _shared.Clear();
        SourceViewerFile.WriteTo(SourceFiles.CreateNew(file), writer =>
        {
            if (database.Columns(table) is not { } columns || !columns.Contains("ID") || !columns.Contains("Data"))
            {
                log.State(section, pending ? SourceSectionState.NotPresent : SourceSectionState.Missing);
                return;
            }
            log.State(section, SourceSectionState.Read);
            var lookups = pending ? [] : LookupPlatforms.Where(p => columns.Contains(p + "ID")).ToArray();
            var rows = 0L;
            foreach (var row in database.Rows(table, ["ID", "Data", .. lookups.Select(p => p + "ID")], limits.RowBytes, cancel))
            {
                if (++rows > limits.Viewers) throw SourceProfileException.TooLarge("The list of viewers");
                var viewer = Read(row, section, lookups);
                log.Row(section, viewer is not null);
                if (viewer is not null)
                {
                    SourceViewerFile.Write(writer, viewer);
                    written++;
                }
                progress(rows);
            }
        });
        return new SourceViewers(file, section, written, [.. _shared.Values.Select(s => new SourceSharedAccount(s.Platform, s.Viewers))]);
    }

    private SourceViewer? Read(SourceRow row, SourceSection section, string[] lookups)
    {
        var saved = Guid.TryParse(row.Text(0), out var rowId) ? rowId : Guid.Empty;
        var at = SourceId.Of(section, saved);
        if (row.IsTooLarge(1))
        {
            log.Problem(SourceProblemCode.TooLarge, at);
            return null;
        }
        try
        {
            if (row.Bytes(1) is { } bytes)
            {
                using var json = JsonDocument.Parse(bytes, SourceCleaner.Json(limits));
                if (json.RootElement.ValueKind == JsonValueKind.Object) return Read(json.RootElement, saved, section, row, lookups);
            }
        }
        catch (JsonException) { }
        log.Problem(SourceProblemCode.Unreadable, at);
        return null;
    }

    private SourceViewer? Read(JsonElement json, Guid saved, SourceSection section, SourceRow row, string[] lookups)
    {
        var own = SourceCleaner.Property(json, "ID") is { } value && value.TryGetGuidLoose(out var id) && id != Guid.Empty ? id : saved;
        if (own == Guid.Empty)
        {
            log.Problem(SourceProblemCode.NoId, new SourceId(section, ""));
            return null;
        }
        var item = SourceId.Of(section, own);
        if (saved != own) log.Problem(SourceProblemCode.IdMismatch, item);
        for (var copy = 2; !_ids.Add(own) && !Unique(item, copy, out item); copy++) { }
        var place = new SourcePlace(item);
        var pending = section == SourceSection.PendingViewers;

        foreach (var property in json.EnumerateObject())
        {
            var name = Name(property);
            // An account is saved in one way for viewers and in another for those the other bot was still waiting for.
            var elsewhere = pending ? name == "PlatformData" : name is "Platform" or "PlatformID" or "PlatformUsername";
            if (Fields.Contains(name) && !(elsewhere && Says(property.Value))) continue;
            if (!LeftOutFields.Contains(name)) log.Unknown(section, "Viewer", name);
            else if (Says(property.Value)) log.LeftOut(section, name);
        }

        long bits = 0;
        List<SourceAccount> accounts = pending ? PendingAccount(json, item) : Accounts(json, item, ref bits);
        if (accounts.Count == 0) log.Problem(SourceProblemCode.NoAccount, item);
        foreach (var account in accounts) Share(account, item, own);
        for (var i = 0; i < lookups.Length; i++)
            if (accounts.Find(a => a.Platform.Name == lookups[i])?.PlatformId != Filled(row.Text(i + 2))) log.Problem(SourceProblemCode.LookupMismatch, item, lookups[i] + "ID");

        var minutes = Number(json, "OnlineViewingMinutes", item);
        sums.AddMinutes(minutes, pending);
        var inventories = new Dictionary<Guid, IReadOnlyDictionary<Guid, long>>();
        if (Object(json, "InventoryAmounts", item) is { } all)
        {
            foreach (var property in all.EnumerateObject())
            {
                if (property.NameEquals("$type")) continue;
                if (Key(property, item, "InventoryAmounts") is not { } inventory) continue;
                if (inventories.ContainsKey(inventory)) log.Problem(SourceProblemCode.DuplicateField, item, "InventoryAmounts");
                inventories[inventory] = Amounts(property.Value, item, "InventoryAmounts", SourceSection.Inventories, pending);
            }
        }
        foreach (var (inventory, items) in inventories)
            foreach (var (key, itemAmount) in items)
                if (!sums.Add(SourceSection.Inventories, inventory, key, itemAmount, pending)) log.Problem(SourceProblemCode.UnknownCurrency, item, "InventoryAmounts");
        return new SourceViewer
        {
            Id = item,
            OwnId = own,
            Accounts = accounts,
            MinutesWatched = minutes,
            Currencies = Amounts(SourceCleaner.Property(json, "CurrencyAmounts"), item, "CurrencyAmounts", SourceSection.Currencies, pending),
            Inventories = inventories,
            StreamPasses = Amounts(SourceCleaner.Property(json, "StreamPassAmounts"), item, "StreamPassAmounts", SourceSection.StreamPasses, pending),
            CustomTitle = OwnText(json, "CustomTitle", place),
            Notes = OwnText(json, "Notes", place),
            IsSpecialtyExcluded = Flag(json, "IsSpecialtyExcluded", item),
            EntranceCommandId = Command(json, "EntranceCommandID", item),
            CustomCommandIds = Entries(json, "CustomCommandIDs", item, cleaner.Id),
            LastActivity = Date(json, "LastActivity", item),
            LastUpdated = Date(json, "LastUpdated", item),
            ModerationStrikes = Number(json, "ModerationStrikes", item, out var hasCount),
            HasStrikeCount = hasCount,
            StreamsWatched = Number(json, "TotalStreamsWatched", item),
            AmountDonated = Money(json, "TotalAmountDonated", item),
            SubsGifted = Number(json, "TotalSubsGifted", item),
            SubsReceived = Number(json, "TotalSubsReceived", item),
            MessagesSent = Number(json, "TotalChatMessageSent", item),
            TimesTagged = Number(json, "TotalTimesTagged", item),
            CommandsRun = Number(json, "TotalCommandsRun", item),
            MonthsSubscribed = Number(json, "TotalMonthsSubbed", item),
            BitsCheered = bits,
        };
    }

    /// <summary>A second row with the same id gets a key of its own.</summary>
    private bool Unique(SourceId item, int copy, out SourceId own)
    {
        if (copy == 2) log.Problem(SourceProblemCode.DuplicateId, item);
        var root = item.Key.Split('/')[0];
        own = new SourceId(item.Section, root).Inside("copy", copy);
        return _ids.Add(SourceProfileIds.Derive(profileId, own.Key));
    }

    private List<SourceAccount> Accounts(JsonElement json, SourceId item, ref long bits)
    {
        var accounts = new List<SourceAccount>();
        if (Object(json, "PlatformData", item) is not { } all) return accounts;
        foreach (var property in all.EnumerateObject())
        {
            if (property.NameEquals("$type") || property.Value.ValueKind == JsonValueKind.Null) continue;
            var platform = Platform(property);
            if (platform is null || property.Value.ValueKind != JsonValueKind.Object)
            {
                log.Problem(SourceProblemCode.BadValue, item, "PlatformData");
                continue;
            }
            var a = property.Value;
            foreach (var field in a.EnumerateObject())
            {
                var fieldName = Name(field);
                if (AccountFields.Contains(fieldName)) continue;
                if (!LeftOutAccountFields.Contains(fieldName)) log.Unknown(item.Section, "ViewerAccount", fieldName);
                else if (Says(field.Value)) log.LeftOut(item.Section, fieldName);
            }
            var cheered = Number(a, "TotalBitsCheered", item);
            var account = new SourceAccount
            {
                Platform = platform,
                PlatformId = PlatformText(a, "ID", item),
                Username = PlatformText(a, "Username", item),
                DisplayName = PlatformText(a, "DisplayName", item),
                Roles = [.. Entries(a, "Roles", item, SourceCleaner.Whole).Select(r => SourceSchema.Choice(SourceSchema.Roles, r))],
                AccountDate = Date(a, "AccountDate", item),
                FollowDate = Date(a, "FollowDate", item),
                SubscribeDate = Date(a, "SubscribeDate", item),
                SubscriberTier = Number(a, "SubscriberTier", item),
            };
            if (account.PlatformId is null && account.Username is null)
            {
                // An empty record says nothing. Any other could belong to somebody else, so nobody gets it.
                if (cheered != 0 || HasDetails(account)) log.Problem(SourceProblemCode.NamelessAccount, item);
                continue;
            }
            if (cheered != 0) bits = cheered;
            accounts.Add(account);
        }
        return accounts;
    }

    private static bool HasDetails(SourceAccount account) => account.DisplayName is not null || account.SubscriberTier != 0 || account.Roles.Any(r => r.Number != 100)
        || (account.AccountDate ?? account.FollowDate ?? account.SubscribeDate) is not null;

    private List<SourceAccount> PendingAccount(JsonElement json, SourceId item)
    {
        var (id, name) = (PlatformText(json, "PlatformID", item), PlatformText(json, "PlatformUsername", item));
        var platform = cleaner.Choice(json, "Platform", SourceSchema.Platforms);
        if (platform is null) Expect(false, json, "Platform", item);
        return platform is not null && (id ?? name) is not null ? [new SourceAccount { Platform = platform, PlatformId = id, Username = name }] : [];
    }

    private void Share(SourceAccount account, SourceId item, Guid own)
    {
        if (account.PlatformId is null) return;
        var key = Hash(account.Platform.Number, account.PlatformId);
        if (_accounts.TryAdd(key, own)) return;
        if (!_shared.TryGetValue(key, out var shared)) _shared.Add(key, shared = (account.Platform, [SourceId.Of(item.Section, _accounts[key])]));
        shared.Viewers.Add(item);
        log.Problem(SourceProblemCode.DuplicateAccount, item, account.Platform.Name);
    }

    private static UInt128 Hash(long platform, string id)
    {
        Span<byte> hash = stackalloc byte[32];
        System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{platform}:{id}")), hash);
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt128LittleEndian(hash);
    }

    private Dictionary<Guid, long> Amounts(JsonElement? json, SourceId item, string field, SourceSection section, bool pending)
    {
        var amounts = new Dictionary<Guid, long>();
        if (json is not { } map || map.ValueKind == JsonValueKind.Null) return amounts;
        if (map.ValueKind != JsonValueKind.Object)
        {
            log.Problem(SourceProblemCode.BadValue, item, field);
            return amounts;
        }
        foreach (var property in map.EnumerateObject())
        {
            if (property.NameEquals("$type") || Key(property, item, field) is not { } id) continue;
            if (amounts.Remove(id)) log.Problem(SourceProblemCode.DuplicateField, item, field);
            if (SourceCleaner.Whole(property.Value) is not { } amount) log.Problem(SourceProblemCode.BadNumber, item, field);
            else amounts[id] = amount;   // the last of two counts
        }
        if (section != SourceSection.Inventories)
            foreach (var (id, amount) in amounts)
                if (!sums.Add(section, id, null, amount, pending)) log.Problem(SourceProblemCode.UnknownCurrency, item, field);
        return amounts;
    }

    private Guid? Key(JsonProperty property, SourceId item, string field)
    {
        if (Guid.TryParse(Name(property), out var id)) return id;
        log.Problem(SourceProblemCode.BadValue, item, field);
        return null;
    }

    /// <summary>Not empty, off, zero or the date that stands for none.</summary>
    private static bool Says(JsonElement json) => json.ValueKind switch
    {
        JsonValueKind.False => false,
        JsonValueKind.Number => SourceCleaner.Whole(json) != 0,
        JsonValueKind.String => SourceCleaner.String(json) is not { } text || !(string.IsNullOrWhiteSpace(text) || text.StartsWith("0001-", StringComparison.Ordinal)),
        _ => !SourceCleaner.IsEmpty(json),
    };

    /// <summary>Tells that a field holds another kind of value than <paramref name="isExpected"/>, unless it is empty.</summary>
    private void Expect(bool isExpected, JsonElement json, string field, SourceId item)
    {
        if (!isExpected && SourceCleaner.Property(json, field) is { } value && !SourceCleaner.IsEmpty(value)) log.Problem(SourceProblemCode.BadValue, item, field);
    }

    private JsonElement? Object(JsonElement json, string field, SourceId item)
    {
        var value = SourceCleaner.Property(json, field);
        var isObject = value is { ValueKind: JsonValueKind.Object };
        Expect(isObject, json, field, item);
        return isObject ? value : null;
    }

    private bool Flag(JsonElement json, string field, SourceId item)
    {
        Expect(SourceCleaner.Property(json, field) is { ValueKind: JsonValueKind.True or JsonValueKind.False }, json, field, item);
        return SourceCleaner.Flag(json, field);
    }

    private Guid? Command(JsonElement json, string field, SourceId item)
    {
        var id = cleaner.IdIn(json, field);
        Expect(id is not null, json, field, item);
        return id == Guid.Empty ? null : id;
    }

    /// <summary>The entries of a list that can be read.</summary>
    private List<T> Entries<T>(JsonElement json, string field, SourceId item, Func<JsonElement, T?> read) where T : struct
    {
        var entries = new List<T>();
        var saved = SourceCleaner.Property(json, field);
        Expect(saved is { } list && SourceCleaner.IsList(list), json, field, item);
        foreach (var entry in SourceCleaner.List(saved))
        {
            if (read(entry) is { } known) entries.Add(known);
            else log.Problem(SourceProblemCode.BadValue, item, field);
        }
        return entries;
    }

    private string? OwnText(JsonElement json, string field, SourcePlace place)
    {
        Expect(SourceCleaner.Property(json, field) is { ValueKind: JsonValueKind.String }, json, field, place.Item);
        return Filled(cleaner.TextIn(json, field, place));
    }

    private double Money(JsonElement json, string field, SourceId item)
    {
        if (SourceCleaner.Property(json, field) is not { ValueKind: not JsonValueKind.Null } value) return 0;
        if (value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var amount) && double.IsFinite(amount)) return amount;
        log.Problem(SourceProblemCode.BadNumber, item, field);
        return 0;
    }

    private long Number(JsonElement json, string field, SourceId item) => Number(json, field, item, out _);

    private long Number(JsonElement json, string field, SourceId item, out bool present)
    {
        present = false;
        if (SourceCleaner.Property(json, field) is not { ValueKind: not JsonValueKind.Null } value) return 0;
        if (SourceCleaner.Whole(value) is { } number)
        {
            present = true;
            return number;
        }
        log.Problem(SourceProblemCode.BadNumber, item, field);
        return 0;
    }

    private DateTimeOffset? Date(JsonElement json, string field, SourceId item)
    {
        if (SourceCleaner.Property(json, field) is not { } value || SourceCleaner.IsEmpty(value)) return null;
        var text = value.ValueKind == JsonValueKind.String ? SourceCleaner.String(value) : null;
        var date = SourceDates.Read(text);
        if (date is null && text?.StartsWith("0001-", StringComparison.Ordinal) != true) log.Problem(SourceProblemCode.BadDate, item, field);
        return date;
    }

    /// <summary>An id or name given by a platform. It is public and says who the viewer is, so it is kept as it is unless a login of the profile is in it.</summary>
    private string? PlatformText(JsonElement json, string field, SourceId item)
    {
        if (SourceCleaner.Property(json, field) is not { ValueKind: not JsonValueKind.Null } value) return null;
        var text = value.ValueKind switch { JsonValueKind.String => SourceCleaner.String(value), JsonValueKind.Number => value.GetRawText(), _ => null };
        if (text is null) log.Problem(SourceProblemCode.BadText, item, field);
        else if (cleaner.HasKnown(text)) return cleaner.Text(text, SecretTextKind.Plain, new SourcePlace(item).In(field));
        return Filled(text);
    }

    private static SourceChoice? Platform(JsonProperty property)
    {
        var name = Name(property);
        return SourceSchema.Named(SourceSchema.Platforms, name) ?? (long.TryParse(name, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number) ? SourceSchema.Choice(SourceSchema.Platforms, number) : null);
    }

    private static string Name(JsonProperty property)
    {
        try
        {
            return property.Name;
        }
        catch (InvalidOperationException)
        {
            return "";
        }
    }

    private static string? Filled(string? text) => string.IsNullOrWhiteSpace(text) ? null : text;
}
