using System.Text.RegularExpressions;
using Cuebot.Core.Transfer.Profile.Destinations;

namespace Cuebot.Tests.Transfer.Profile.Destinations;

public sealed class ProfileDestinationCatalogTests
{
    private static readonly ProfileDestinationCatalog Catalog = ProfileDestinationCatalog.Default;

    private static readonly Regex ForbiddenNamePattern = new(
        string.Join('|',
            string.Concat("mi", "x ?i", "t ?u", "p"),
            string.Concat("mi", "xi", "tu", "p"),
            string.Concat(@"\b", "mi", "u\b"),
            string.Concat("storage/", "mi", "u")),
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    [Fact]
    public void Completeness_counts_match_research_ledgers_per_area()
    {
        // Expected counts from the storage, action, event, requirement, and overlay research ledgers:
        // - setting: 299 SettingsV3Model + 31 ApplicationSettingsV2Model + 1 hotfix setting (SettingsRestoreRequestID) = 331
        // - field: 489 non-settings fields across 90 models + 11 hotfix fields (3 TwitchRewardMigrationModel + 8 RecoveryRecord) + 47 nested fields and aliases = 547
        //   plus 877 reader fields and 78 additional columns and nested fields.
        // - action: 391 action type+mode rows across all 58 action types (0..57) + 5 streaming software target rows = 396
        // - event: 231 numbered event entries
        // - overlayWidget: 24 overlay item/widget kinds (0..21, 998, 999)
        // - requirement: 9 (8 concrete requirement kinds + RequirementsSetModel container)
        // - databaseTable: 6 SQLite tables (Commands, ImportedUsers, Quotes, SettingsBackupHistory, Statistics, Users)
        // - recordType: 287 (22 command types + 18 game types + 113 stored record types + 125 reader types + 9 further records)
        Assert.Equal(331, Catalog.ByArea[DestinationArea.Setting].Count);
        Assert.Equal(1502, Catalog.ByArea[DestinationArea.Field].Count);
        Assert.Equal(396, Catalog.ByArea[DestinationArea.Action].Count);
        Assert.Equal(231, Catalog.ByArea[DestinationArea.Event].Count);
        Assert.Equal(24, Catalog.ByArea[DestinationArea.OverlayWidget].Count);
        Assert.Equal(9, Catalog.ByArea[DestinationArea.Requirement].Count);
        Assert.Equal(6, Catalog.ByArea[DestinationArea.DatabaseTable].Count);
        Assert.Equal(287, Catalog.ByArea[DestinationArea.RecordType].Count);
        Assert.Equal(2786, Catalog.All.Count);

        // Every action type number 0..57 is represented.
        for (var typeNum = 0; typeNum <= 57; typeNum++)
            Assert.NotEmpty(Catalog.LookupActionsByType(typeNum));
    }

    [Fact]
    public void Every_field_has_a_record_and_private_content_requires_review()
    {
        var oldHtml = Catalog.LookupField("OverlayItemV3ModelBase", "OldCustomHTML");
        Assert.True(oldHtml.Sensitive);
        Assert.Equal(DestinationStatus.LeftOut, oldHtml.Status);
        foreach (var field in Catalog.ByArea[DestinationArea.Field])
        {
            var model = field.Key.Split('.')[0];
            Assert.True(Catalog.Lookup(DestinationArea.RecordType, $"Record:{model}").IsKnown, model);
        }
        foreach (var key in new[] { "WebRequestActionModel.CustomHeaders", "ScriptActionModel.Script",
            "OverlayEndpointV3Model.Head", "OverlayOutputV3Model.Javascript" })
        {
            var field = Catalog.Lookup(key);
            Assert.Equal(DestinationStatus.NeedsYou, field.Status);
            Assert.True(field.Sensitive);
        }
    }

    [Fact]
    public void Every_key_is_unique_and_sorted_within_each_area()
    {
        var allKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in Catalog.All)
            Assert.True(allKeys.Add(entry.Key), $"Duplicate key '{entry.Key}'");

        foreach (var (area, entries) in Catalog.ByArea)
        {
            for (var i = 1; i < entries.Count; i++)
            {
                Assert.True(
                    StringComparer.Ordinal.Compare(entries[i - 1].Key, entries[i].Key) < 0,
                    $"Area {area} is not sorted at index {i}: '{entries[i - 1].Key}' vs '{entries[i].Key}'");
            }
        }
    }

    [Fact]
    public void Every_reason_code_has_text_and_every_text_is_used()
    {
        var used = new HashSet<string>(StringComparer.Ordinal) { ProfileDestinationCatalog.UnknownReasonCode };

        foreach (var entry in Catalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(entry.Reason), $"{entry.Key}: empty reason code");
            Assert.True(Catalog.ReasonTexts.TryGetValue(entry.Reason, out var template),
                $"{entry.Key}: reason code '{entry.Reason}' is missing from reasons.json");
            Assert.False(string.IsNullOrWhiteSpace(template), $"Empty text for reason '{entry.Reason}'");

            var expectsArg = template.Contains("{0}", StringComparison.Ordinal);
            if (expectsArg)
                Assert.False(string.IsNullOrWhiteSpace(entry.ReasonArg), $"{entry.Key}: reason '{entry.Reason}' expects a ReasonArg");
            else
                Assert.Null(entry.ReasonArg);

            var formatted = Catalog.FormatReason(entry);
            Assert.False(string.IsNullOrWhiteSpace(formatted), $"{entry.Key}: formatted reason is empty");
            Assert.DoesNotContain("{0}", formatted, StringComparison.Ordinal);
            Assert.DoesNotContain("phase", formatted, StringComparison.OrdinalIgnoreCase);
            Assert.InRange(formatted.Length, 1, 140);
            used.Add(entry.Reason);
        }

        foreach (var code in Catalog.ReasonTexts.Keys)
            Assert.True(used.Contains(code), $"Unused reason code '{code}' in reasons.json");
    }

    [Fact]
    public void Status_and_plan_stage_invariants_hold()
    {
        string[] validStages =
        [
            "done", "notPlanned", "phase1.5", "phase1.6", "phase1.7", "phase1.8", "phase1.9", "phase2.12",
            "phase3.14", "phase3.16", "phase3.17", "phase3.18", "phase3.19", "phase3.20", "phase4.22",
            "phase4.23", "phase4.24", "phase4.25", "phase4.26", "phase4.27", "phase5",
        ];

        foreach (var entry in Catalog.All)
        {
            Assert.NotEqual(DestinationStatus.Unknown, entry.Status);
            Assert.True(
                validStages.Contains(entry.PlanStage, StringComparer.Ordinal),
                $"{entry.Key}: unexpected PlanStage '{entry.PlanStage}'");

            if (entry.Status == DestinationStatus.Secret)
            {
                Assert.True(entry.Sensitive, $"{entry.Key}: secret entry must also be marked sensitive");
                Assert.Empty(entry.Targets);
            }

            if (entry.Status == DestinationStatus.Works)
            {
                Assert.NotEmpty(entry.Targets);
                Assert.Equal("done", entry.PlanStage);
            }

            if (entry.Status == DestinationStatus.Planned)
            {
                Assert.Equal("phase5", entry.PlanStage);
            }
        }
    }

    [Fact]
    public void All_secret_fields_and_tables_from_format_and_package_specs_are_marked_secret()
    {
        string[] secretSettings =
        [
            "TelemetryUserID",
            "StreamingPlatformAuthentications",
            "TwitchAuthenticationMigration",
            "StreamlabsOAuthToken",
            "StreamElementsOAuthToken",
            "DiscordOAuthToken",
            "TiltifyOAuthToken",
            "TipeeeStreamOAuthToken",
            "TreatStreamOAuthToken",
            "PatreonOAuthToken",
            "IFTTTOAuthToken",
            "StreamlootsOAuthToken",
            "RainMakerOAuthToken",
            "PixelChatOAuthToken",
            "VTubeStudioOAuthToken",
            "InfiniteAlbumOAuthToken",
            "TITSOAuthToken",
            "LumiaStreamOAuthToken",
            "PulsoidOAuthToken",
            "PallyOAuthToken",
            "TTSMonsterOAuthToken",
            "TTSMonsterAPIOAuthToken",
            "OBSStudioServerPassword",
            "DiscordCustomClientID",
            "DiscordCustomClientSecret",
            "DiscordCustomBotToken",
            "StreamfogRemoteKey",
            "SAMMIAPIPassword",
            "AmazonPollyCustomAccessKey",
            "AmazonPollyCustomSecretKey",
            "MicrosoftAzureSpeechCustomSubscriptionKey",
            "ElevenLabsAPIKey",
            "UberduckAPIKey",
            "UberduckAPISecret",
            "VelumStudioToken",
            "VelumStudioCertificateFingerprint",
            "VelumAvatarsToken",
            "VelumAvatarsCertificateFingerprint",
            "GoogleCloudTTSCustomKey",
            "ResponsiveVoiceCustomAPIKey",
        ];

        foreach (var name in secretSettings)
        {
            var entry = Catalog.LookupSetting("SettingsV3Model", name);
            Assert.Equal(DestinationStatus.Secret, entry.Status);
            Assert.True(entry.Sensitive, $"SettingsV3Model.{name} must be sensitive");
        }

        string[] oauthFields = ["clientID", "clientSecret", "refresh_token", "access_token", "expires_in", "redirectUrl", "AcquiredDateTime", "ScopeList"];
        foreach (var field in oauthFields)
        {
            var entry = Catalog.LookupField("OAuthTokenModel", field);
            Assert.Equal(DestinationStatus.Secret, entry.Status);
            Assert.True(entry.Sensitive);
        }

        foreach (var field in new[] { "UserOAuthToken", "BotOAuthToken", "Type" })
        {
            var entry = Catalog.LookupField("StreamingPlatformAuthenticationSettingsModel", field);
            Assert.Equal(DestinationStatus.Secret, entry.Status);
            Assert.True(entry.Sensitive);
        }

        foreach (var field in new[] { "NewUserToken", "NewBotToken" })
        {
            var entry = Catalog.LookupField("TwitchAuthenticationMigrationModel", field);
            Assert.Equal(DestinationStatus.Secret, entry.Status);
            Assert.True(entry.Sensitive);
        }

        foreach (var field in new[] { "UserID", "BotID", "ChannelID" })
        {
            var entry = Catalog.LookupField("StreamingPlatformAuthenticationSettingsModel", field);
            Assert.Equal(DestinationStatus.LeftOut, entry.Status);
            Assert.True(entry.Sensitive);
        }

        string[] privateFields =
        [
            "OAuthTokenModel.accessToken", "OAuthTokenModel.refreshToken", "OAuthTokenModel.expiresIn",
            "OAuthTokenModel.expiresTimeStamp", "Webhook.Id", "Webhook.Secret", "WebhookCommandModel.ID",
            "SettingsBackupHistory.SettingsJSON", "SerialDeviceModel.PortName", "53:Aitum/19 UpdateStreamServer",
            "SettingsV3Model.OBSStudioServerIP", "SettingsV3Model.OvrStreamServerIP", "SettingsV3Model.VTubeStudioIPAddress",
            "SettingsV3Model.VeadotubeManualAddress", "SettingsV3Model.WarudoWebSocketAddress",
            "SettingsV3Model.MeldStudioWebSocketAddress", "SettingsV3Model.VelumStudioWebSocketAddress",
            "SettingsV3Model.VelumAvatarsWebSocketAddress", "SettingsV3Model.DonorDriveCharityURL",
        ];
        foreach (var key in privateFields)
            Assert.Equal(DestinationStatus.Secret, Catalog.Lookup(key).Status);

        Assert.Equal(DestinationStatus.LeftOut, Catalog.LookupSetting("SettingsV3Model", "AdditionalSettings").Status);
        Assert.Equal(DestinationStatus.LeftOut, Catalog.LookupField("YouTubeUserPlatformV2Model", "MemberLevels").Status);

        var historyTable = Catalog.LookupDatabaseTable("SettingsBackupHistory");
        Assert.Equal(DestinationStatus.Secret, historyTable.Status);
        Assert.True(historyTable.Sensitive);

        var aitumStreamKey = Catalog.Lookup(DestinationArea.Action, "53:Aitum/20 UpdateStreamKey");
        Assert.Equal(DestinationStatus.Secret, aitumStreamKey.Status);
        Assert.True(aitumStreamKey.Sensitive);

        foreach (var rec in new[] { "Record:OAuthTokenModel", "Record:StreamingPlatformAuthenticationSettingsModel", "Record:TwitchAuthenticationMigrationModel" })
        {
            var entry = Catalog.Lookup(DestinationArea.RecordType, rec);
            Assert.Equal(DestinationStatus.Secret, entry.Status);
            Assert.True(entry.Sensitive);
        }
    }

    [Fact]
    public void Unknown_lookups_return_clear_unknown_status_and_reason()
    {
        var byKey = Catalog.Lookup("FutureModel.BrandNewField");
        Assert.False(byKey.IsKnown);
        Assert.Equal(DestinationStatus.Unknown, byKey.Status);
        Assert.Equal(ProfileDestinationCatalog.UnknownReasonCode, byKey.Reason);
        Assert.Equal(ProfileDestinationCatalog.UnknownPlanStage, byKey.PlanStage);
        Assert.True(byKey.Sensitive);
        Assert.DoesNotContain(byKey.Key, Catalog.FormatReason(byKey), StringComparison.Ordinal);
        Assert.Equal(Catalog.FormatReason(byKey), Catalog.FormatReason("unknown_code"));

        var byEvent = Catalog.LookupEvent(999999);
        Assert.Equal(DestinationArea.Event, byEvent.Area);
        Assert.Equal(DestinationStatus.Unknown, byEvent.Status);

        var byWidget = Catalog.LookupOverlayWidget(777);
        Assert.Equal(DestinationArea.OverlayWidget, byWidget.Area);
        Assert.Equal(DestinationStatus.Unknown, byWidget.Status);

        var byCmd = Catalog.LookupCommandType(777);
        Assert.Equal(DestinationArea.RecordType, byCmd.Area);
        Assert.Equal(DestinationStatus.Unknown, byCmd.Status);

        var byGame = Catalog.LookupGameType(777);
        Assert.Equal(DestinationArea.RecordType, byGame.Area);
        Assert.Equal(DestinationStatus.Unknown, byGame.Status);

        var byTable = Catalog.LookupDatabaseTable("NoSuchTable");
        Assert.Equal(DestinationArea.DatabaseTable, byTable.Area);
        Assert.Equal(DestinationStatus.Unknown, byTable.Status);

        var byReq = Catalog.LookupRequirement("FutureRequirementModel");
        Assert.Equal(DestinationArea.Requirement, byReq.Area);
        Assert.Equal(DestinationStatus.Unknown, byReq.Status);

        Assert.Empty(Catalog.LookupActionsByType(9999));
    }

    [Fact]
    public void Odd_keys_are_exact_and_unknown_values_never_reach_the_explanation()
    {
        var original = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("tr-TR");
            Assert.Equal("-2147483648", Catalog.LookupEvent(int.MinValue).Key);
            foreach (var key in new[] { "", " ", "Users\0", "users", "Users ", "{0}\nprivate", "Us\u0435rs" })
            {
                var entry = Catalog.LookupDatabaseTable(key);
                Assert.False(entry.IsKnown);
                Assert.True(entry.Sensitive);
                Assert.DoesNotContain("private", Catalog.FormatReason(entry), StringComparison.Ordinal);
            }
            Assert.True(Catalog.LookupDatabaseTable("Users").IsKnown);
            Assert.False(Catalog.Lookup(DestinationArea.Event, "Users").IsKnown);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }

    [Theory]
    [InlineData("1:Chat/message as bot", DestinationStatus.Differs, "done")]
    [InlineData("20:Command/1 Disable", DestinationStatus.Works, "done")]
    [InlineData("25:Twitch/4 RunAd", DestinationStatus.Differs, "done")]
    [InlineData("25:Twitch/26 WarnUser", DestinationStatus.Works, "done")]
    [InlineData("18:StreamingSoftware (OBS target)/12 SaveSourceScreenshot", DestinationStatus.NeedsYou, "done")]
    [InlineData("53:Aitum/4 GetStatus", DestinationStatus.Kept, "phase5")]
    [InlineData("UserV2Model.OnlineViewingMinutes", DestinationStatus.Differs, "done")]
    [InlineData("998:JavascriptScript", DestinationStatus.NeedsYou, "done")]
    [InlineData("54:Streamfog/0 ApplyLens", DestinationStatus.Kept, "notPlanned")]
    [InlineData("211:TwitchChannelUnfollowed", DestinationStatus.Kept, "notPlanned")]
    [InlineData("5:Overlay/stream boss damage/heal", DestinationStatus.Kept, "phase5")]
    public void Transfer_report_distinguishes_partial_support_from_future_work(string key, DestinationStatus status, string stage)
    {
        var entry = Catalog.Lookup(key);
        Assert.Equal(status, entry.Status);
        Assert.Equal(stage, entry.PlanStage);
    }

    [Fact]
    public void Subtraction_needs_enough_points_and_shared_chat_display_cannot_gate_events()
    {
        Assert.Equal("points.spend", Catalog.Lookup("2:Consumables/1 SubtractFromUser").Destination?.Id);
        var shared = Catalog.LookupSetting("SettingsV3Model", "TwitchAllowSharedChatEvents");
        Assert.Equal(DestinationStatus.LeftOut, shared.Status);
        Assert.Empty(shared.Targets);
    }

    [Fact]
    public void Typed_lookups_resolve_known_items()
    {
        var follow = Catalog.LookupEvent(210);
        Assert.True(follow.IsKnown);
        Assert.Equal(DestinationStatus.Works, follow.Status);
        Assert.Equal("twitch.follow", follow.Destination?.Id);

        var wheel = Catalog.LookupOverlayWidget(17);
        Assert.True(wheel.IsKnown);
        Assert.Equal(DestinationStatus.Differs, wheel.Status);
        Assert.Equal("done", wheel.PlanStage);

        var webhook = Catalog.LookupCommandType(10);
        Assert.Equal(DestinationStatus.NeedsYou, webhook.Status);
        Assert.True(webhook.Sensitive);

        var heist = Catalog.LookupGameType(5);
        Assert.Equal(DestinationStatus.Differs, heist.Status);
        Assert.Equal("done", heist.PlanStage);

        Assert.Equal(36, Catalog.LookupActionsByType(25).Count);
    }

    [Fact]
    public void No_forbidden_name_appears_in_any_embedded_destination_resource()
    {
        var assembly = typeof(ProfileDestinationCatalog).Assembly;
        var resources = assembly.GetManifestResourceNames()
            .Where(n => n.StartsWith("Cuebot.Core.Transfer.Profile.Destinations.", StringComparison.Ordinal))
            .ToArray();

        Assert.Equal(9, resources.Length);
        foreach (var resource in resources)
        {
            using var stream = assembly.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            var text = reader.ReadToEnd();
            var match = ForbiddenNamePattern.Match(text);
            Assert.False(match.Success, $"Forbidden text '{match.Value}' found in embedded resource '{resource}'.");
        }
    }
}
