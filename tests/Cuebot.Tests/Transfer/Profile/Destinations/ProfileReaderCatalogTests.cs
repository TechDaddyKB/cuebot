using System.Globalization;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Destinations;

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
