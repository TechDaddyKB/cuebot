using System.Text.Json.Nodes;

namespace Cuebot.Tests.Transfer.Profile;

internal sealed partial class ProfileMaker
{
    private IEnumerable<JsonObject> Commands()
    {
        const string webhook = "deadbeef-cafe-4dad-8000-000000000010";
        Secrets.Add("Commands.Webhook.ID", webhook);
        JsonObject Command(int type, string name, string kind, int number) => new()
        {
            ["$type"] = Full(kind + "CommandModel"), ["ID"] = Id(number), ["Name"] = name,
            ["Type"] = type, ["IsEnabled"] = true, ["Actions"] = new JsonArray(),
            ["Requirements"] = new JsonObject { ["$type"] = Full("RequirementsSetModel"), ["Requirements"] = new JsonArray() },
        };

        var chat = Command(1, "Plant", "Chat", 11);
        chat["IncludeExclamation"] = true;
        chat["Triggers"] = new JsonArray("plant", "sow");
        chat["Requirements"] = JsonNode.Parse($$$"""
            {
              "$type": "RequirementsSetModel",
              "Requirements": [
                {"$type":"ArgumentsRequirementModel","Items":[{"Name":"quantity","Type":1}]},
                {"$type":"CooldownRequirementModel","Type":1,"IndividualAmount":30},
                {"$type":"CurrencyRequirementModel","CurrencyID":"{{{Id(2)}}}","RequirementType":0,"MinAmount":1},
                {"$type":"InventoryRequirementModel","InventoryID":"{{{Id(4)}}}","ItemID":"{{{Id(5)}}}","Amount":1},
                {"$type":"RankRequirementModel","RankSystemID":"{{{Id(2)}}}","RankName":"Bud","MatchType":0},
                {"$type":"RoleRequirementModel","StreamingPlatform":2,"UserRole":500,"UserRoleList":[500,600]},
                {"$type":"SettingsRequirementModel","ShowOnChatContextMenu":true},
                {"$type":"ThresholdRequirementModel","Amount":2,"TimeSpan":60}
              ]
            }
            """);
        chat["Actions"] = new JsonArray(new JsonObject
        {
            ["$type"] = "CommandActionModel", ["Type"] = 20, ["ID"] = Id(100), ["Name"] = "Run Grow", ["CommandID"] = Id(14),
        });
        yield return chat;

        if (options.ViewerCount > 0)
        {
            var personal = Command(1000, "Sprout", "UserOnlyChat", 12);
            personal["UserID"] = Id(1001);
            personal["Triggers"] = new JsonArray("sprout");
            yield return personal;
        }

        var timer = Command(3, "Water", "Timer", 13);
        timer["GroupName"] = "garden";
        timer["Platform"] = 2;
        yield return timer;
        var group = Command(4, "Grow", "ActionGroup", 14);
        group["Actions"] = Actions(webhook);
        yield return group;
        var follow = Command(2, "Welcome", "Event", 15);
        follow["EventType"] = 10;
        yield return follow;
        var hook = Command(10, "Harvest", "Webhook", 16);
        hook["ID"] = webhook;
        hook["JSONParameters"] = new JsonArray(new JsonObject
        {
            ["JSONParameterName"] = TextKey("Webhook.JSONParameterName"), ["SpecialIdentifierName"] = "crop",
        });
        yield return hook;
    }

    private JsonArray Actions(string webhook)
    {
        // Slots 15 and 16 have enum names but no concrete models.
        string?[] names =
        [
            null, "Chat", "Consumables", "ExternalProgram", "Input", "Overlay", "Sound", "Wait", "Counter",
            "GameQueue", "TextToSpeech", "WebRequest", "SpecialIdentifier", "File", "Discord", null, null,
            "Conditional", "StreamingSoftware", "Streamlabs", "Command", "Serial", "Moderation", "OvrStream",
            "IFTTT", "Twitch", "PixelChat", "VTubeStudio", "Voicemod", "YouTube", "Trovo", "PolyPop", "SAMMI",
            "InfiniteAlbum", "TITS", "MusicPlayer", "LumiaStream", "Random", "Script", "Group", "Repeat",
            "VTSPog", "MtionStudio", "MeldStudio", "Kick", "Velora", "Veadotube", "PlatformMessage", "UserLookup",
            "VPZone", "VConnect", "RahiTuber", "AltStream", "Aitum", "Streamfog", "Warudo", "RearSilver", "VelumAvatars",
        ];
        var actions = new JsonArray();
        for (int type = 1; type < names.Length; type++)
        {
            if (names[type] is not { } name) continue;
            var action = new JsonObject
            {
                ["$type"] = Full(name + "ActionModel"), ["ID"] = Id(100 + type), ["Name"] = name, ["Type"] = type, ["Enabled"] = true,
            };
            void Mark(params string[] fields)
            {
                foreach (var field in fields) action[field] = TextKey(name + "." + field);
            }
            switch (name)
            {
                case "Chat": action["ChatText"] = "Welcome 🍐 " + TextKey("Chat.ChatText"); break;
                case "Counter": action["CounterName"] = "apples"; action["Amount"] = "1"; break;
                case "ExternalProgram": Mark("FilePath", "Arguments"); break;
                case "File": Mark("FilePath", "TransferText", "SearchText"); break;
                case "Script": Mark("Script"); break;
                case "StreamingSoftware": Mark("SourceURL", "SourceTextFilePath", "ImageFilePath"); break;
                case "Sound": Mark("FilePath"); break;
                case "VConnect": Mark("MessageArguments", "ScreenshotFilePath"); break;
                case "VTSPog": Mark("AudioFilePath"); break;
                case "Warudo": Mark("Message"); break;
                case "VelumAvatars": Mark("SettingKey", "SerializedValue"); break;
                case "Overlay":
                    action["OverlayItemV3"] = new JsonObject
                    {
                        ["$type"] = Full("OverlayImageV3Model"), ["ID"] = Id(22), ["Type"] = 1, ["OverlayEndpointID"] = Id(7),
                        ["FilePath"] = "https://example.invalid/picture?key=" + TextKey("Overlay.Item.FilePath"),
                        ["HTML"] = TextKey("Overlay.Item.HTML"),
                    };
                    action["RunWidgetFunctionID"] = Id(8);
                    action["RunWidgetFunctionParameters"] = new JsonObject { ["token"] = Secret("Overlay.Parameters.token") };
                    break;
                case "Command": action["CommandID"] = webhook; break;
                case "SpecialIdentifier": Mark("ReplacementText"); break;
                case "Serial":
                    action["PortName"] = Secret("Serial.Action.PortName");
                    action["Message"] = TextKey("Serial.Action.Message");
                    break;
                case "IFTTT": Mark("EventName", "EventValue1", "EventValue2", "EventValue3"); break;
                case "Twitch": Mark("Text"); break;
                case "YouTube": Mark("Description"); break;
                case "TextToSpeech": Mark("Text"); break;
                case "Conditional":
                    action["Clauses"] = new JsonArray(new JsonObject { ["Value1"] = TextKey("Conditional.Value1"), ["Value2"] = "1" });
                    break;
                case "SAMMI":
                    Mark("GlobalVariableValue");
                    action["ButtonVariables"] = new JsonObject { ["key"] = TextKey("SAMMI.ButtonVariables.key") };
                    break;
                case "PolyPop" or "OvrStream":
                    action["Variables"] = new JsonObject { ["key"] = TextKey(name + ".Variables.key") };
                    break;
                // Mode 20 sets a stream key, mode 19 (added below) a server address.
                case "Aitum": action["ActionType"] = 20; action["Value"] = Secret("Aitum.StreamKey"); break;
                case "Discord":
                    Mark("FilePath", "EmbedURL", "EmbedThumbnailURL", "EmbedImageURL", "EmbedAuthorURL", "EmbedAuthorIconURL", "EmbedFooterIconURL");
                    break;
                case "WebRequest":
                    action["Url"] = "https://example.invalid/" + TextKey("WebRequest.Url");
                    action["CustomHeaders"] = new JsonObject
                    {
                        ["Authorization"] = "Bearer " + Secret("WebRequest.Authorization"),
                        [TextKey("WebRequest.HeaderName")] = Secret("WebRequest.HeaderValue"),
                    };
                    action["RequestBody"] = new JsonObject
                    {
                        ["Id"] = webhook, ["Secret"] = Secret("Webhook.Secret"), ["body"] = TextKey("WebRequest.RequestBody"),
                    }.ToJsonString();
                    action["JSONToSpecialIdentifiers"] = new JsonObject { ["result"] = TextKey("WebRequest.Mapping") };
                    break;
            }
            actions.Add(action);
        }
        actions.Add(new JsonObject
        {
            ["$type"] = Full("AitumActionModel"), ["ID"] = Id(200), ["Name"] = "Aitum", ["Type"] = 53, ["Enabled"] = true,
            ["ActionType"] = 19, ["Value"] = "rtmp://example.invalid/" + Secret("Aitum.StreamServer"),
        });
        if (options.Unknowns) actions.Add(new JsonObject { ["$type"] = "FutureActionModel", ["Type"] = 901, ["ID"] = Id(999) });
        return actions;
    }
}
