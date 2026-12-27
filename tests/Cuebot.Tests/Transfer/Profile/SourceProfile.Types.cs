using System.Text.Json.Nodes;

namespace Cuebot.Tests.Transfer.Profile;

/// <summary>The source program writes a type label into every object, maps included. A reader must not take a
/// map's label for an entry (a currency, a header, a platform).</summary>
internal sealed partial class SourceProfile
{
    private const string Core = "System.Private.CoreLib";
    private static readonly string Text = $"System.String, {Core}", Guid = $"System.Guid, {Core}", Number = $"System.Int32, {Core}";

    // Property name of a map → key type, value type and, for maps of records or maps, the name used one level down.
    private static readonly Dictionary<string, (string Key, string Value, string? Inner)> Maps = new(StringComparer.Ordinal)
    {
        ["CommandGroups"] = (Text, Full("CommandGroupSettingsModel"), "CommandGroupSettingsModel"),
        ["Counters"] = (Text, Full("CounterModel"), "CounterModel"),
        ["Currency"] = (Guid, Full("CurrencyModel"), "CurrencyModel"),
        ["Inventory"] = (Guid, Full("InventoryModel"), "InventoryModel"),
        ["Items"] = (Guid, Full("InventoryItemModel"), "InventoryItemModel"),
        ["StreamPass"] = (Guid, Full("StreamPassModel"), "StreamPassModel"),
        ["StreamingPlatformAuthentications"] = (Full("StreamingPlatformTypeEnum"), Full("StreamingPlatformAuthenticationSettingsModel"), "StreamingPlatformAuthenticationSettingsModel"),
        ["PlatformData"] = (Full("StreamingPlatformTypeEnum"), Full("UserPlatformV2ModelBase"), "UserPlatformV2ModelBase"),
        ["LatestSpecialIdentifiersData"] = (Text, $"System.Object, {Core}", null),
        ["CurrencyAmounts"] = (Guid, Number, null),
        ["StreamPassAmounts"] = (Guid, Number, null),
        ["InventoryAmounts"] = (Guid, $"System.Object, {Core}", "ItemAmounts"),
        ["ItemAmounts"] = (Guid, Number, null),
        ["NewBadges"] = (Text, Full("ChatMessageNotificationBadge"), "ChatMessageNotificationBadge"),
        ["CustomHeaders"] = (Text, Text, null),
        ["JSONToSpecialIdentifiers"] = (Text, Text, null),
        ["RunWidgetFunctionParameters"] = (Text, $"System.Object, {Core}", null),
        ["ButtonVariables"] = (Text, Text, null),
        ["Variables"] = (Text, Text, null),
    };

    private static readonly Dictionary<string, string> Records = new(StringComparer.Ordinal)
    {
        ["Ranks"] = "RankModel", ["Items"] = "ArgumentsRequirementItemModel", ["Rewards"] = "TwitchRewardMigrationModel",
        ["SerialDevices"] = "SerialDeviceModel", ["OverlayEndpointsV3"] = "OverlayEndpointV3Model",
        ["JSONParameters"] = "WebhookJSONParameter", ["TwitchAuthenticationMigration"] = "TwitchAuthenticationMigrationModel",
        ["Original"] = "CustomChannelPointRewardModel", ["Requirements"] = "RequirementsSetModel",
        ["NewRoleBadge"] = "ChatBadgeModel", ["NewSubscriberBadge"] = "ChatBadgeModel", ["NewSpecialtyBadge"] = "ChatBadgeModel",
    };

    /// <summary>Entries of a map, without its type label.</summary>
    private static int Entries(JsonObject map) => map.Count(p => p.Key != "$type");

    private static JsonNode Typed(JsonNode node, string name, string? model = null)
    {
        if (node is JsonArray list)
        {
            foreach (var item in list)
                if (item is not null) Typed(item, name, Records.GetValueOrDefault(name));
            return node;
        }
        if (node is not JsonObject obj) return node;
        var isMap = model is null && Maps.ContainsKey(name);
        var shape = isMap ? Maps[name] : default;
        var properties = obj.ToList();
        obj.Clear();
        var label = properties.FirstOrDefault(p => p.Key == "$type").Value;
        if (label is null)
        {
            var type = isMap
                ? $"System.Collections.Generic.Dictionary`2[[{shape.Key}],[{shape.Value}]], {Core}"
                : (model ?? Records.GetValueOrDefault(name)) is { } record ? Full(record) : null;
            if (type is not null) obj["$type"] = type;
        }
        else obj["$type"] = label;
        foreach (var (key, value) in properties)
        {
            if (key == "$type") continue;
            obj[key] = value;
            if (value is null) continue;
            if (isMap) Typed(value, shape.Inner ?? "", shape.Inner is null or "ItemAmounts" ? null : shape.Inner);
            else Typed(value, key);
        }
        return node;
    }
}
