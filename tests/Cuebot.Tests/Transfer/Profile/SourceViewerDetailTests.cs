using System.Text.Json.Nodes;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Core.Transfer.Profile.Reports;

namespace Cuebot.Tests.Transfer.Profile;

/// <summary>Whatever the readers of viewers and quotes do not use is counted and told, and what is empty is not.</summary>
public sealed class SourceViewerDetailTests : IDisposable
{
    private const string Marker = "private-zebra", Old = "0001-01-01T00:00:00+00:00", Day = "2024-05-06T07:08:09+00:00";
    private readonly SourceFixture _f = new();

    public void Dispose() => _f.Dispose();

    public static TheoryData<string> ViewerFields => [.. SourceViewerReader.ViewerFields.Where(f => f is not ("$type" or "ID" or "Platform" or "PlatformID" or "PlatformUsername"))];
    public static TheoryData<string> AccountFields => [.. SourceViewerReader.PlatformFields.Where(f => f is not ("$type" or "Platform"))];
    public static TheoryData<string> AccountDetails => [.. SourceViewerReader.PlatformFields.Where(f => f is not ("$type" or "Platform" or "ID" or "Username"))];
    public static TheoryData<string, bool> LeftOutFields
    {
        get
        {
            var all = new TheoryData<string, bool>();
            foreach (var name in SourceViewerReader.ViewerFieldsLeftOut) all.Add(name, false);
            foreach (var name in SourceViewerReader.PlatformFieldsLeftOut) all.Add(name, true);
            return all;
        }
    }

    private static JsonObject Account(string field, JsonNode? value, string? id = "5") => new() { ["Platform"] = 7, ["ID"] = id, ["Username"] = null, [field] = value };

    /// <summary>The notes about viewers after reading one viewer with these fields.</summary>
    private async Task<(SourceProfile Profile, string Notes)> Read(JsonObject? fields = null, JsonObject? account = null)
    {
        _f.Viewers.Clear();
        _f.AddViewer("12", "ann", 0, fields);
        if (account is not null)
        {
            var json = JsonNode.Parse((string)_f.Viewers[0].Data!)!;
            json["PlatformData"]!["Kick"] = account;
            _f.Viewers[0] = _f.Viewers[0] with { Data = json.ToJsonString() };
        }
        var profile = await _f.ReadAsync();
        var report = MoveReportBuilder.Build(profile);
        foreach (var text in new[] { MoveReportText.Text(report), MoveReportText.Html(report), MoveReportText.Anonymous(report) })
            Assert.DoesNotContain(Marker, text, StringComparison.OrdinalIgnoreCase);
        return (profile, string.Join('\n', report.Notes));
    }

    [Theory]
    [MemberData(nameof(AccountDetails))]
    public async Task An_account_without_id_and_name_is_told_when_it_says_something(string field)
    {
        JsonNode?[] nothing = field switch
        {
            "Roles" => [null, new JsonArray(), new JsonArray(100)],
            "SubscriberTier" or "TotalBitsCheered" => [null, 0],
            "DisplayName" => [null, "", " "],
            _ => [null, "", Old],
        };
        foreach (var value in nothing)
        {
            using var quiet = (await Read(account: Account(field, value, id: null))).Profile;
            Assert.DoesNotContain(quiet.Report.Problems, p => p.Code == SourceProblemCode.NamelessAccount);
            Assert.Single(Assert.Single(quiet.Viewers).Accounts);
        }

        var (profile, notes) = await Read(account: Account(field, field switch
        {
            "Roles" => new JsonArray(800), "SubscriberTier" or "TotalBitsCheered" => 2, "DisplayName" => Marker, _ => Day,
        }, id: " "));

        using (profile)
        {
            var viewer = Assert.Single(profile.Viewers);
            Assert.Equal("Twitch", Assert.Single(viewer.Accounts).Platform.Name);
            Assert.Equal(0, viewer.BitsCheered);
            Assert.Contains("1 account without ID or name could not be used.", notes, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Accounts_without_id_and_name_are_counted_together()
    {
        for (var i = 0; i < 2; i++)
            _f.AddViewer("", "x", 0, new() { ["PlatformData"] = new JsonObject { ["Kick"] = Account("FollowDate", Day, null), ["Trovo"] = Account("DisplayName", Marker, null) } });
        using var profile = await _f.ReadAsync();
        var report = MoveReportBuilder.Build(profile);
        Assert.Contains("4 accounts without ID or name could not be used.", report.Notes);
        Assert.Contains("4 accounts without ID or name could not be used.", MoveReportText.Text(report), StringComparison.Ordinal);
        Assert.All(profile.Viewers, v => Assert.Empty(v.Accounts));
    }

    [Theory]
    [MemberData(nameof(LeftOutFields))]
    public async Task A_field_that_is_not_taken_over_is_told_when_it_says_something(string field, bool ofAccount)
    {
        Task<(SourceProfile, string Notes)> With(JsonNode? value) => ofAccount ? Read(account: Account(field, value)) : Read(fields: new() { [field] = value });
        foreach (var value in new JsonNode?[] { null, "", false, 0, Old, new JsonArray(), new JsonObject() })
        {
            var (quiet, nothing) = await With(value);
            using (quiet) Assert.DoesNotContain("left out", nothing, StringComparison.Ordinal);
        }
        foreach (var value in new JsonNode[] { Marker, true, 7, new JsonArray(Marker), new JsonObject { [Marker] = Marker } })
        {
            var (profile, notes) = await With(value);
            using (profile) Assert.Contains("Cuebot left out 1 detail from older records or other services.", notes, StringComparison.Ordinal);
        }
        string[] types = ofAccount ? [.. new[] { "Twitch", "YouTube", "Trovo", "Kick", "Velora", "VPZone" }.Select(p => p + "UserPlatformV2Model"), "UserPlatformV2ModelBase"] : ["UserV2Model"];
        Assert.Contains(types, t => ProfileDestinationCatalog.Default.LookupField(t, field) is { IsKnown: true, Status: DestinationStatus.LeftOut });
    }

    [Theory]
    [MemberData(nameof(ViewerFields))]
    public async Task A_viewer_field_that_cannot_be_read_is_told(string field) =>
        await Unreadable(field, async value => await Read(fields: new() { [field] = value }));

    [Theory]
    [MemberData(nameof(AccountFields))]
    public async Task An_account_field_that_cannot_be_read_is_told(string field) =>
        await Unreadable(field, async value => await Read(account: Account(field, value)));

    private static async Task Unreadable(string field, Func<JsonNode?, Task<(SourceProfile Profile, string Notes)>> read)
    {
        // An empty one says nothing.
        var (quiet, nothing) = await read(null);
        using (quiet) Assert.DoesNotContain("left out", nothing, StringComparison.Ordinal);
        // Nothing in the other bot is saved as such a list.
        var (profile, notes) = await read(new JsonArray(new JsonArray(Marker)));
        using (profile)
        {
            Assert.Contains(profile.Report.Problems, p => p.Field == field && p.Count == 1);
            Assert.Contains("left out", notes, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task Bits_of_one_account_are_not_hidden_by_another_one()
    {
        var (profile, notes) = await Read(new() { ["PlatformData"] = new JsonObject { ["Twitch"] = new JsonObject { ["ID"] = "12", ["TotalBitsCheered"] = 70 } } }, Account("TotalBitsCheered", 0));
        using (profile)
        {
            Assert.Equal(70, Assert.Single(profile.Viewers).BitsCheered);
            Assert.Contains("1 viewer with old statistics.", notes, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("Platform", 2)]
    [InlineData("PlatformID", Marker)]
    [InlineData("PlatformUsername", Marker)]
    public async Task An_account_in_the_place_of_a_waiting_viewer_is_not_known(string field, object value)
    {
        var (profile, notes) = await Read(new() { [field] = JsonValue.Create(value) });
        using (profile) Assert.Contains(profile.Report.Unknown, u => u is { Section: SourceSection.Viewers, Count: 1 });
        Assert.DoesNotContain(Marker, notes, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_waiting_viewer_tells_what_it_cannot_use()
    {
        var id = Guid.NewGuid().ToString();
        _f.Pending.Add((id, new JsonObject { ["ID"] = id, ["Platform"] = "zebra", ["PlatformID"] = "7", ["PlatformData"] = new JsonObject { ["Kick"] = Account("DisplayName", Marker) } }.ToJsonString()));
        using var profile = await _f.ReadAsync();
        Assert.Empty(Assert.Single(profile.PendingViewers).Accounts);
        Assert.Contains(profile.Report.Problems, p => p is { Code: SourceProblemCode.BadValue, Section: SourceSection.PendingViewers, Field: "Platform", Count: 1 });
        Assert.Contains(profile.Report.Unknown, u => u is { Section: SourceSection.PendingViewers, Count: 1 });
    }

    [Theory]
    [InlineData("Quote", null)]
    [InlineData("GameName", "Quotes: 1 details were damaged or unexpected and were left out.")]
    [InlineData("DateTime", "Quotes: 1 details were damaged or unexpected and were left out.")]
    [InlineData("Extra", "Quotes: 1 detail not known to Cuebot. Not taken over.")]
    public async Task Every_column_of_a_quote_is_used_or_told(string column, string? told)
    {
        _f.Quotes.Add((1, "Never again", null, null));
        _f.Quotes.Add((2, "Once more", "", ""));
        _f.Write();
        using (var connection = _f.Connect())
        {
            SourceFixture.Run(connection, "ALTER TABLE Quotes ADD COLUMN Extra TEXT");
            SourceFixture.Run(connection, "UPDATE Quotes SET Extra = '' WHERE ID = 2");
        }
        using (var quiet = await _f.Reader().ReadAsync(_f.SettingsPath))
        {
            Assert.Equal((0, 0), (quiet.Report.Problems.Count, quiet.Report.Unknown.Count));
            Assert.Equal(2, quiet.Quotes.Count);
        }

        using (var connection = _f.Connect()) SourceFixture.Run(connection, $"UPDATE Quotes SET {column} = $0 WHERE ID = 1", column == "Extra" ? Marker : new byte[] { 0xff, 0xfe });

        using var profile = await _f.Reader().ReadAsync(_f.SettingsPath);
        var report = MoveReportBuilder.Build(profile);
        if (told is null) Assert.Equal((1L, 1), (profile.Report.Sections.Single(s => s.Section == SourceSection.Quotes).Skipped, profile.Quotes.Count));
        else Assert.Contains(told, column == "Extra" ? report.Unknown : report.Notes);
        Assert.DoesNotContain(Marker, MoveReportText.Text(report), StringComparison.Ordinal);
    }
}
