using System.Globalization;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.ViewerQueues;
using Cuebot.Tests.Transfer.Profile.Import;

namespace Cuebot.Tests.Transfer.Profile.Destinations;

public sealed class ProfileReaderCatalogTests
{
    private static readonly ProfileDestinationCatalog Catalog = ProfileDestinationCatalog.Default;

    [Fact]
    public void Each_field_the_reader_can_emit_has_a_destination()
    {
        foreach (var type in SourceSchema.Records)
        {
            foreach (var field in type.Fields.Keys)
            {
                var row = type.Name == "SettingsV3Model" ? Catalog.LookupSetting(type.Name, field) : Catalog.LookupField(type.Name, field);
                Assert.True(row.IsKnown, row.Key);
            }
            if (type.Is(SourceSchema.Requirement) && type.Name != SourceSchema.Requirement)
                Assert.True(Catalog.LookupRequirement(type.Name).IsKnown, type.Name);
        }

        // Viewers and quotes have dedicated streaming readers outside the general field table.
        foreach (var field in SourceViewerReader.ViewerFields.Where(f => f != "$type"))
            Assert.True(Catalog.LookupField("UserV2Model", field).IsKnown || Catalog.LookupField("UserImportModel", field).IsKnown, field);
        foreach (var field in SourceViewerReader.PlatformFields.Where(f => f != "$type"))
            Assert.True(Catalog.LookupField("UserPlatformV2ModelBase", field).IsKnown || Catalog.LookupField("TwitchUserPlatformV2Model", field).IsKnown, field);
        foreach (var field in new[] { "ID", "Quote", "GameName", "DateTime" })
            Assert.True(Catalog.LookupField("UserQuoteModel", field).IsKnown, field);
    }

    [Fact]
    public void Each_numbered_event_action_and_mode_has_a_destination()
    {
        foreach (var choice in SourceSchema.Choices(SourceSchema.CommandTypes))
            Assert.True(Catalog.LookupCommandType(checked((int)choice.Number)).IsKnown, choice.ToString());
        foreach (var choice in SourceSchema.Choices("GameCommandTypeEnum"))
            Assert.True(Catalog.LookupGameType(checked((int)choice.Number)).IsKnown, choice.ToString());
        foreach (var choice in SourceSchema.Choices("OverlayItemV3Type"))
            Assert.True(Catalog.LookupOverlayWidget(checked((int)choice.Number)).IsKnown, choice.ToString());
        foreach (var choice in SourceSchema.Choices(SourceSchema.EventTypes))
            Assert.True(Catalog.LookupEvent(checked((int)choice.Number)).IsKnown, choice.ToString());
        foreach (var choice in SourceSchema.Choices(SourceSchema.StepTypes))
        {
            var rows = Catalog.LookupActionsByType(checked((int)choice.Number));
            Assert.NotEmpty(rows);
            if (choice.Number is 0 or 15 or 16) continue;
            var type = SourceSchema.Find(choice.Name + "ActionModel");
            Assert.NotNull(type);
            var mode = choice.Number switch { 10 => "ProviderType", 11 => "ResponseType", _ => "ActionType" };
            if (type.Fields.GetValueOrDefault(mode)?.Numbers is not { } list) continue;
            foreach (var value in SourceSchema.Choices(list))
            {
                var prefix = "/" + value.Number.ToString(CultureInfo.InvariantCulture) + " ";
                Assert.Contains(rows, row => row.Key.Contains(prefix, StringComparison.Ordinal));
            }
        }
    }

    [Fact]
    public void Every_moving_field_has_a_reader_and_only_end_credits_are_still_planned()
    {
        Assert.Equal(["5:Overlay/end credits add line", "5:Overlay/end credits play"],
            Catalog.All.Where(r => r.Status == DestinationStatus.Planned).Select(r => r.Key).Order(StringComparer.Ordinal));
        foreach (var row in Catalog.All.Where(r => r.Area is DestinationArea.Field or DestinationArea.Setting
            && r.Status is DestinationStatus.Works or DestinationStatus.Differs or DestinationStatus.NeedsYou or DestinationStatus.Kept))
        {
            var parts = row.Key.Split('.');
            var field = parts[1];
            var read = parts[0] switch
            {
                "UserV2Model" or "UserImportModel" => SourceViewerReader.ViewerFields.Contains(field),
                "UserPlatformV2ModelBase" or "TwitchUserPlatformV2Model" => SourceViewerReader.PlatformFields.Contains(field),
                "UserQuoteModel" => Catalog.LookupField("Quotes", field).IsKnown,
                _ => Catalog.LookupDatabaseTable(parts[0]).IsKnown || SourceSchema.Find(parts[0])?.Fields.GetValueOrDefault(field) is { IsOpaque: false },
            };
            Assert.True(read, row.Key);
        }
    }

    [Fact]
    public async Task Working_fields_must_have_an_observable_effect_and_working_steps_a_translator()
    {
        await using var w = new ImportWorld();
        var translators = w.Host.Get<IEnumerable<ISourceStepTranslator>>().SelectMany(t => t.Kinds).ToHashSet();
        foreach (var row in Catalog.ByArea[DestinationArea.Action].Where(r => r.Status == DestinationStatus.Works))
        {
            var number = int.Parse(row.Key.Split(':')[0], CultureInfo.InvariantCulture);
            var kind = SourceSchema.Choice(SourceSchema.StepTypes, number).Name + "ActionModel";
            Assert.True(translators.Contains(kind), row.Key);
        }

        var source = w.Source;
        source.Json["GameQueueSubPriority"] = true;
        source.Json["GameQueueUserJoinedCommandID"] = source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Joined" }, [ImportWorld.Say("hello")]);
        source.Json["GameQueueUserSelectedCommandID"] = source.AddCommand("CustomCommandModel", 0, new() { ["Name"] = "Picked" }, [ImportWorld.Say("go")]);
        source.Json["Counters"]!["wins"]!["ResetOnLoad"] = true;
        await w.ImportAsync();
        var observed = new Dictionary<string, bool>
        {
            ["SettingsV3Model.GameQueueSubPriority"] = w.Host.Get<ViewerQueue>().Settings.SubscribersFirst,
            ["SettingsV3Model.GameQueueUserJoinedCommandID"] = w.Host.Action("Joined").Triggers.Any(t => t.Type == ViewerQueueEvents.Joined),
            ["SettingsV3Model.GameQueueUserSelectedCommandID"] = w.Host.Action("Picked").Triggers.Any(t => t.Type == ViewerQueueEvents.Taken),
            ["CounterModel.ResetOnLoad"] = w.Host.Globals.GetCounterOptions("wins").ResetOnStart,
        };
        foreach (var row in Catalog.All.Where(r => r.Area is DestinationArea.Field or DestinationArea.Setting && r.Status == DestinationStatus.Works))
            Assert.True(observed.GetValueOrDefault(row.Key), row.Key);
    }

    [Fact]
    public async Task Every_secret_row_is_excluded_or_replaced()
    {
        using var f = new SourceFixture();
        var source = ProfileMaker.Write(f.Folder, new(HistoryCount: 1));
        using var p = await f.Reader().ReadAsync(source.BackupPath);
        ProfileIntegrationTests.CheckPrivacy(f, p, source.Secrets, source.PrivateMarkers);
        foreach (var row in Catalog.All.Where(r => r.Status == DestinationStatus.Secret))
        {
            var parts = row.Key.Split('.');
            switch (row.Area)
            {
                case DestinationArea.Setting:
                    Assert.True(SecretNames.IsNeverRead(parts[1]), row.Key);
                    Assert.Equal(SourceValueKind.Removed, p.Settings[parts[1]]?.Kind);
                    break;
                case DestinationArea.Action:
                    var mode = long.Parse(row.Key.Split('/')[1].Split(' ')[0], CultureInfo.InvariantCulture);
                    var step = p.Commands.SelectMany(c => c.AllSteps()).Single(s => s.Kind == "AitumActionModel" && s.Fields.Integer("ActionType") == mode);
                    Assert.Equal(SourceValueKind.Removed, step.Fields["Value"]?.Kind);
                    break;
                case DestinationArea.Field when row.Key == "WebhookCommandModel.ID":
                    Assert.NotEqual(Guid.Parse(source.Secrets["Commands.Webhook.ID"]), p.Commands.Single(c => c.IsWebhook).OwnId);
                    break;
                case DestinationArea.Field when parts[1] == "PortName":
                    Assert.True(SecretNames.IsNeverRead(parts[1]));
                    break;
                case DestinationArea.Field:
                    Assert.Equal(DestinationStatus.Secret, Catalog.Lookup("Record:" + parts[0]).Status);
                    break;
                case DestinationArea.RecordType:
                    Assert.Null(SourceSchema.Find(row.Key.Split(':')[1]));
                    break;
                case DestinationArea.DatabaseTable:
                    Assert.Equal("SettingsBackupHistory", row.Key);
                    break;
                default:
                    Assert.Fail(row.Key);
                    break;
            }
        }
    }
}
