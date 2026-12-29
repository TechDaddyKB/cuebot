using System.Text.Json.Nodes;

namespace Cuebot.Tests.Transfer.Profile;

internal sealed partial class ProfileMaker
{
    private JsonObject Settings(string prefix = "")
    {
        string Mark(string field) => Secret(prefix + field);
        JsonObject Token(string path) => new()
        {
            ["$type"] = Full("OAuthTokenModel"),
            ["clientID"] = Mark(path + ".clientID"),
            ["clientSecret"] = Mark(path + ".clientSecret"),
            ["access_token"] = Mark(path + ".access_token"),
            ["refresh_token"] = Mark(path + ".refresh_token"),
            ["redirectUrl"] = "https://example.invalid/" + Mark(path + ".redirectUrl"),
            ["ScopeList"] = Mark(path + ".ScopeList"),
            ["expires_in"] = 3600,
            ["AcquiredDateTime"] = "2024-01-01T00:00:00+00:00",
        };

        var auth = new JsonObject();
        foreach (var (name, type) in new[] { ("Twitch", 2), ("YouTube", 3), ("Trovo", 4), ("Kick", 7),
                     ("Velora", 8), ("VPZone", 9), ("Joystick", 10), ("AltStream", 11), ("Razo", 12) })
        {
            auth[name] = new JsonObject
            {
                ["$type"] = "StreamingPlatformAuthenticationSettingsModel", ["Type"] = type,
                ["UserID"] = TextKey(prefix + name + ".UserID"), ["BotID"] = TextKey(prefix + name + ".BotID"),
                ["ChannelID"] = TextKey(prefix + name + ".ChannelID"),
                ["UserOAuthToken"] = Token(name + ".UserOAuthToken"),
                ["BotOAuthToken"] = Token(name + ".BotOAuthToken"),
            };
        }

        var root = new JsonObject
        {
            ["$type"] = Full("SettingsV3Model"), ["ID"] = Id(1), ["Version"] = options.Version, ["Name"] = "Orchard",
            ["StreamingPlatformAuthentications"] = auth,
            ["TwitchAuthenticationMigration"] = new JsonObject
            {
                ["UserID"] = Mark("Migration.UserID"),
                ["Rewards"] = new JsonArray(new JsonObject
                {
                    ["Original"] = new JsonObject { ["prompt"] = Mark("Migration.Original.prompt") },
                    ["ReplacementPrompt"] = Mark("Migration.ReplacementPrompt"),
                }),
                ["NewUserToken"] = Token("Migration.NewUserToken"), ["NewBotToken"] = Token("Migration.NewBotToken"),
            },
            ["SerialDevices"] = new JsonArray(new JsonObject { ["PortName"] = Mark("Serial.PortName"), ["BaudRate"] = 9600 }),
            ["CommandGroups"] = new JsonObject { ["garden"] = new JsonObject { ["Name"] = "garden", ["TimerInterval"] = 5 } },
            ["TimerCommandsInterval"] = 10, ["TimerCommandsMinimumMessages"] = 3,
            ["HideSpecificUserMessages"] = options.ViewerCount > 0 ? new JsonArray(ViewerName(1)) : new JsonArray(),
            ["LatestSpecialIdentifiersData"] = new JsonObject { ["season"] = "spring", ["harvest"] = 12, ["callback"] = Mark("LatestSpecialIdentifiersData.callback") },
            ["Counters"] = new JsonObject
            {
                ["apples"] = new JsonObject { ["Name"] = "apples", ["Amount"] = 12.5, ["ResetOnLoad"] = true },
                ["pears"] = new JsonObject { ["Name"] = "pears", ["Amount"] = -3 },
            },
            ["Currency"] = new JsonObject
            {
                [Id(2)] = new JsonObject
                {
                    ["ID"] = Id(2), ["Name"] = "Seeds", ["IsPrimary"] = true, ["SpecialIdentifier"] = "seeds",
                    ["Ranks"] = new JsonArray(new JsonObject { ["Name"] = "Bud", ["Amount"] = 1 },
                        new JsonObject { ["Name"] = "Bloom", ["Amount"] = 20 }),
                },
                [Id(3)] = new JsonObject { ["ID"] = Id(3), ["Name"] = "Leaves", ["SpecialIdentifier"] = "leaves" },
            },
            ["Inventory"] = new JsonObject
            {
                [Id(4)] = new JsonObject
                {
                    ["ID"] = Id(4), ["Name"] = "Tools", ["ShopCurrencyID"] = Id(2),
                    ["Items"] = new JsonObject { [Id(5)] = new JsonObject { ["ID"] = Id(5), ["Name"] = "Spade" } },
                },
            },
            ["StreamPass"] = new JsonObject
            {
                [Id(6)] = new JsonObject { ["ID"] = Id(6), ["Name"] = "Spring", ["MaxLevel"] = 10, ["PointsForLevelUp"] = 25 },
            },
            ["OverlayEndpointsV3"] = new JsonArray(new JsonObject
            {
                ["ID"] = Id(7), ["Name"] = "Glasshouse", ["Head"] = "<!-- " + TextKey(prefix + "Endpoint.Head") + " -->",
                ["HTML"] = TextKey(prefix + "Endpoint.HTML"), ["CSS"] = "/* " + TextKey(prefix + "Endpoint.CSS") + " */",
                ["Javascript"] = "// " + TextKey(prefix + "Endpoint.Javascript"),
            }),
            ["OverlayWidgetsV3"] = new JsonArray(Widget(8, "HTML", 4), Widget(9, "Chat", 12),
                Widget(20, "Image", 1, "FilePath"), Widget(21, "Video", 2, "FilePath")),
        };

        JsonObject Widget(int id, string name, int type, string? address = null)
        {
            var item = new JsonObject
            {
                ["$type"] = Full("Overlay" + name + "V3Model"), ["Type"] = type,
                ["ID"] = Id(id), ["OverlayEndpointID"] = Id(7),
                ["HTML"] = "<p>Edited " + TextKey(prefix + name + ".HTML") + "</p>",
                ["CSS"] = "p { color: green } /* " + TextKey(prefix + name + ".CSS") + " */",
                ["Javascript"] = "// " + TextKey(prefix + name + ".Javascript"),
                ["OldCustomHTML"] = TextKey(prefix + name + ".OldCustomHTML"),
            };
            if (address is not null) item[address] = "https://example.invalid/media?key=" + Mark(name + "." + address);
            return new() { ["$type"] = "OverlayWidgetV3Model", ["Name"] = name, ["IsEnabled"] = true, ["Item"] = item };
        }

        foreach (var service in new[]
        {
            "Streamlabs", "StreamElements", "Discord", "Tiltify", "TipeeeStream", "TreatStream", "Patreon",
            "IFTTT", "Streamloots", "RainMaker", "PixelChat", "VTubeStudio", "InfiniteAlbum", "TITS",
            "LumiaStream", "Pulsoid", "Pally", "TTSMonster", "TTSMonsterAPI",
        })
        {
            var field = service + "OAuthToken";
            root[field] = Token(field);
        }
        // Older login records used other member names; they are just as private.
        foreach (var field in new[] { "authorizationCode", "accessToken", "refreshToken" })
            root["StreamlabsOAuthToken"]![field] = Mark("StreamlabsOAuthToken." + field);
        foreach (var field in new[]
        {
            "DiscordServer", "TiltifyCampaignV5", "DonorDriveParticipantID", "JustGivingPageShortName",
        }) root[field] = TextKey(prefix + field);
        foreach (var field in new[]
        {
            "TelemetryUserID", "OBSStudioServerPassword", "DiscordCustomClientID", "DiscordCustomClientSecret",
            "DiscordCustomBotToken", "StreamfogRemoteKey", "SAMMIAPIPassword", "AmazonPollyCustomAccessKey",
            "AmazonPollyCustomSecretKey", "MicrosoftAzureSpeechCustomSubscriptionKey", "ElevenLabsAPIKey",
            "UberduckAPIKey", "UberduckAPISecret", "VelumStudioToken", "VelumStudioCertificateFingerprint",
            "VelumAvatarsToken", "VelumAvatarsCertificateFingerprint", "GoogleCloudTTSCustomKey", "ResponsiveVoiceCustomAPIKey",
            "OBSStudioServerIP", "OvrStreamServerIP", "VTubeStudioIPAddress", "VeadotubeManualAddress",
            "WarudoWebSocketAddress", "MeldStudioWebSocketAddress", "VelumStudioWebSocketAddress",
            "VelumAvatarsWebSocketAddress", "DonorDriveCharityURL",
        }) root[field] = Mark(field);

        if (options.Unknowns) root["FutureSetting"] = Mark("FutureSetting");
        Typed(root, "");
        return root;
    }
}
