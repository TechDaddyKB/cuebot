using System.Globalization;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.BuiltIn;
using Cuebot.Core.Transfer.Profile;
using Cuebot.Core.Transfer.Profile.Destinations;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>All rows of the table in one source profile, planned and brought over once.</summary>
public sealed class ServiceStepWorld : IAsyncLifetime
{
    private static readonly string[] Kinds =
    [
        "Twitch", "YouTube", "Kick", "Trovo", "Discord", "MusicPlayer", "Aitum", "Warudo", "RahiTuber", "VTSPog", "PixelChat", "OvrStream", "InfiniteAlbum",
        "Velora", "VPZone", "VConnect", "AltStream", "Streamfog", "RearSilver", "VelumAvatars",
    ];

    private readonly ImportWorld _w = new();
    private Dictionary<string, ProfileImportItem> _items = [];

    public static IEnumerable<ServiceStepRow> All => ServiceStepTable.Rows.Concat(NotDone);

    /// <summary>One row for each mode of these steps the list says Cuebot cannot do. They must become a note.</summary>
    public static IReadOnlyList<ServiceStepRow> NotDone { get; } =
    [
        .. from entry in ProfileDestinationCatalog.Default.ByArea[DestinationArea.Action]
           let parts = entry.Key.Split(':', '/')
           where Kinds.Contains(parts[1]) && entry.Status is (DestinationStatus.Kept or DestinationStatus.Planned or DestinationStatus.Secret) && char.IsAsciiDigit(parts[2][0])
           select new ServiceStepRow($"{parts[1]}, not done: {parts[2]}", parts[1], int.Parse(parts[0], CultureInfo.InvariantCulture),
               $"'ActionType':{parts[2].Split(' ')[0]},'Plugin':0,'Value':'x'", "note"),
    ];

    public async Task InitializeAsync()
    {
        _w.Source.Json["DefaultStreamingSoftware"] = 1;
        foreach (var row in All) _w.AddChat(row.Name, "c" + _w.Source.Commands.Count.ToString(CultureInfo.InvariantCulture), new JsonArray(row.Step()));
        var plan = _w.Host.Import.Planner.Plan(await _w.ReadAsync());
        _items = plan.Items.Where(i => i.Group == MoveGroup.ChatCommands).ToDictionary(i => i.Name);
        await _w.Host.Import.ApplyAsync(plan);
    }

    public Task DisposeAsync() => _w.DisposeAsync().AsTask();

    internal ProfileImportItem Item(string name) => _items[name];
    internal SubActionDefinition Step(string name) => _w.Host.Action(name).SubActions.Single();
}

/// <summary>Steps for streaming programs, platforms, services and the overlay.</summary>
public sealed class ServiceStepTests(ServiceStepWorld world) : IClassFixture<ServiceStepWorld>
{
    public static TheoryData<string> Names => [.. ServiceStepWorld.All.Select(r => r.Name)];

    [Theory]
    [MemberData(nameof(Names))]
    public void A_step_becomes_the_same_in_Cuebot_and_the_report_tells_the_same_as_the_import(string name)
    {
        var row = ServiceStepWorld.All.Single(r => r.Name == name);
        var item = world.Item(name);
        Assert.Equal(row.Expected, ServiceStepTable.Show(world.Step(name)));

        var isNote = row.Expected == "note";
        Assert.Equal(isNote, item.Placeholders.Count > 0);
        string[] import = [.. item.Notes, .. item.KeptOff, .. item.Placeholders];
        var report = item.Reasons.Where(r => r.Where.Length > 0 && r.Outcome > MoveOutcome.Ready).Select(r => r.Text).ToList();
        foreach (var words in row.Told)
        {
            Assert.Contains(import, t => t.Contains(words, StringComparison.Ordinal));
            Assert.Contains(report, t => t.Contains(words, StringComparison.Ordinal));
        }
        // Nothing the import says about a difference may be missing in the table or the report.
        var told = item.Notes.Concat(item.KeptOff).Where(t => !t.StartsWith("Reward \"", StringComparison.Ordinal)).ToList();
        if (!isNote) Assert.Equal(row.Told.Length, told.Count);
        Assert.All(told.Concat(item.Placeholders), t => Assert.Contains(report, r => t.EndsWith(r, StringComparison.Ordinal)));
        if (StepApproval.Risky([world.Step(name)]).Any()) Assert.True(item.Outcome >= MoveOutcome.NeedsYou, "It has to be approved, and the report does not say so.");
        if (isNote) Assert.True(item.Outcome >= MoveOutcome.NeedsYou, item.Outcome.ToString());
        else Assert.True(item.Outcome <= MoveOutcome.NeedsYou, item.Outcome.ToString());
    }

    [Theory]
    [InlineData("Twitch 3", "twitch.removeVip", "user", "")]
    [InlineData("Twitch 35", "twitch.updateRedemption", "status", "Cancel")]
    public void A_viewer_or_redemption_id_only_reaches_its_own_platform(string name, string type, string key, string value)
    {
        var guard = world.Step(name);
        Assert.Equal("core.switch", guard.Type);
        Assert.Empty(guard.Branches["Default"]);
        var step = Assert.Single(guard.Branches["Twitch"]);
        Assert.Equal((type, value), (step.Type, step.Parameters[key]));
    }

    [Fact]
    public void A_pinned_message_is_the_one_that_was_just_sent()
    {
        var steps = world.Step("Twitch 29").Branches["Steps"];
        var pin = Assert.Single(steps[1].Branches[IfSubAction.True]);
        Assert.Equal("twitch.pinMessage", pin.Type);
        Assert.Equal("%" + steps[0].Parameters["messageIdVariable"] + "%", pin.Parameters["messageId"]);
        Assert.Equal("1200", pin.Parameters["duration"]);
    }

    [Fact]
    public void Every_mode_of_the_list_has_a_row()
    {
        var rows = ServiceStepWorld.All.Select(r => r.Kind + "/" + (JsonNode.Parse("{" + r.Fields.Replace('\'', '"') + "}")!["ActionType"]?.ToString() ?? "")).ToHashSet();
        Assert.True(ServiceStepWorld.NotDone.Count > 60);
        var kinds = ServiceStepWorld.All.Select(r => r.Kind).ToHashSet();
        Assert.All(ProfileDestinationCatalog.Default.ByArea[DestinationArea.Action].Where(e => e.Status is DestinationStatus.Works or DestinationStatus.Differs or DestinationStatus.NeedsYou), entry =>
        {
            var parts = entry.Key.Split(':', '/');
            var kind = parts[1].Replace(" (OBS target)", "", StringComparison.Ordinal);
            if (kinds.Contains(kind) && char.IsAsciiDigit(parts[2][0])) Assert.Contains($"{kind}/{parts[2].Split(' ')[0]}", rows);
        });
    }
}
