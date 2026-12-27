using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Transfer.Profile.Reports;
using Cuebot.Core.Variables;
using Cuebot.Tests.Commands;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;
using static Cuebot.Tests.Transfer.Profile.Import.ImportWorld;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Counters with decimals, counters that start over, and counters in a text file.</summary>
public sealed class ImportCounterTests : IAsyncLifetime
{
    private readonly ImportWorld _w = new();
    private readonly TempDir _files = new();

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        await _w.DisposeAsync();
        _files.Dispose();
    }

    private ImportHost H => _w.Host;
    private ProfileImportOptions Options => new() { CounterFolder = _files.Path };
    private string FileOf(string name) => Path.Combine(_files.Path, name + ".txt");

    private void Counter(string name, double amount, bool file = false, bool reset = false) => _w.Source.Json["Counters"] = new JsonObject
    {
        [name] = new JsonObject { ["Name"] = name, ["Amount"] = amount, ["SaveToFile"] = file, ["ResetOnLoad"] = reset },
    };

    private async Task<ProfileImportItem> ImportAsync(ProfileImportOptions? options = null) =>
        (await _w.ImportAsync(options ?? Options)).Plan.Items.Single(i => i.Group == MoveGroup.Counters);

    [Fact]
    public async Task A_text_file_waits_for_the_streamers_permission()
    {
        Counter("deaths", 3, file: true);

        var item = await ImportAsync();

        Assert.Equal(FileOf("deaths"), H.Globals.GetCounterOptions("deaths").TextFile);
        Assert.True(H.Globals.CounterFileNeedsApproval("deaths"));
        H.Globals.Flush();
        Assert.False(File.Exists(FileOf("deaths")));
        // The import and the report say the same thing about it.
        var told = Assert.Single(item.Reasons, r => r.Where == "Text file").Text;
        Assert.Contains("Variables page", told);
        Assert.Equal([told], item.Notes);
        Assert.Equal(MoveOutcome.NeedsYou, item.Outcome);

        H.Globals.SetCounterOptions("deaths", H.Globals.GetCounterOptions("deaths"));
        H.Globals.Flush();
        Assert.Equal("3", File.ReadAllText(FileOf("deaths")));

        // Allowing the file is no change to the counter.
        Assert.Equal(ProfileImportStatus.Unchanged, (await ImportAsync()).Status);
        Assert.False(H.Globals.CounterFileNeedsApproval("deaths"));
    }

    [Fact]
    public async Task Without_a_safe_place_there_is_no_text_file()
    {
        Counter("deaths", 3, file: true);

        var item = await ImportAsync(new() { CounterFolder = H.Folder });

        Assert.Null(H.Globals.GetCounterOptions("deaths").TextFile);
        Assert.Equal(3L, H.Globals.GetValue("deaths"));
        Assert.Contains(item.Notes, n => n.Contains("no safe place"));
    }

    [Fact]
    public async Task A_newer_backup_can_add_the_text_file_and_undo_takes_it_back()
    {
        Counter("deaths", 3);
        await ImportAsync();
        Counter("deaths", 3, file: true);

        Assert.Equal(ProfileImportStatus.Changed, (await ImportAsync()).Status);
        Assert.Equal(FileOf("deaths"), H.Globals.GetCounterOptions("deaths").TextFile);

        await H.Import.UndoAsync();
        Assert.True(H.Globals.GetCounterOptions("deaths").IsDefault);
        Assert.Equal(3L, H.Globals.GetValue("deaths"));
    }

    [Fact]
    public async Task Undo_removes_the_counter_with_its_extras()
    {
        Counter("deaths", 2.5, file: true, reset: true);
        await ImportAsync();

        await H.Import.UndoAsync();

        Assert.False(H.Globals.Contains("deaths"));
        Assert.True(H.Globals.GetCounterOptions("deaths").IsDefault);
    }

    [Fact]
    public async Task A_counter_that_started_over_keeps_doing_so()
    {
        Counter("today", 9, reset: true);
        await ImportAsync();
        H.Globals.SetValue("today", 5L, persist: true);
        H.Save();

        await _w.RestartAsync();

        Assert.Equal(0L, H.Globals.GetValue("today"));
        Assert.Equal(ProfileImportStatus.Unchanged, (await ImportAsync()).Status);
    }

    [Theory]
    [InlineData(0.1, "0.2", 0, "0.3")]
    [InlineData(0, "0.0000000000001", 0, "0.0000000000001")]
    [InlineData(2.5, "0.5", 0, "3")]
    [InlineData(2.5, "0.25", 0, "2.75")]
    [InlineData(4, "0.5", 0, "4.5")]
    [InlineData(4, "1.5", 2, "1.5")]
    public async Task Decimals_count_like_before(double start, string amount, int mode, string expected)
    {
        Counter("deaths", start);
        _w.AddChat("Test", "test", new JsonArray(Step("CounterActionModel", 8, new() { ["CounterName"] = "deaths", ["ActionType"] = mode, ["Amount"] = amount })));
        await _w.ImportAsync(Options);
        H.Edit(p => p.Actions.ForEach(a =>
        {
            a.Enabled = true;
            StepApproval.Approve(a, StepApproval.Pending(a).Select(s => s.Hash));
        }));

        await H.Get<ActionEngine>().RunAsync(H.Action("Test"), Chat.Message("!test").Args);

        Assert.Equal(expected, VariableResolver.Format(H.Globals.GetValue("deaths")));
        Assert.True(H.Globals.GetCounterOptions("deaths").Decimals);
    }

    [Fact]
    public async Task Extras_left_over_from_another_counter_are_not_taken_over()
    {
        H.Globals.SetCounterOptions("deaths", new CounterOptions(TextFile: FileOf("mine")));
        Counter("deaths", 3, reset: true);

        await ImportAsync();

        Assert.Equal(0L, H.Globals.GetValue("deaths2"));
        Assert.Equal(FileOf("mine"), H.Globals.GetCounterOptions("deaths").TextFile);
        Assert.False(H.Globals.Contains("deaths"));
    }

    [Fact]
    public async Task A_matching_file_permission_without_a_value_still_belongs_to_the_streamer()
    {
        H.Globals.SetCounterOptions("wins", new CounterOptions(TextFile: FileOf("wins")));
        H.Globals.Flush();
        File.WriteAllText(FileOf("wins"), "mine");
        Counter("wins", 2, file: true);
        await ImportAsync();
        H.Globals.Flush();
        Assert.Equal("mine", File.ReadAllText(FileOf("wins")));
        Assert.True(H.Globals.CounterFileNeedsApproval("wins2"));
        await H.Import.UndoAsync();
        Assert.Equal(FileOf("wins"), H.Globals.GetCounterOptions("wins").TextFile);
        Assert.Equal("mine", File.ReadAllText(FileOf("wins")));
    }

    [Fact]
    public async Task A_number_too_large_to_import_is_flagged_in_the_report()
    {
        Counter("wins", 1e25);
        var line = MoveReportBuilder.Build(await _w.ReadAsync()).Items.Single(i => i.Group == MoveGroup.Counters);
        Assert.Contains(line.Reasons, r => r.Text.Contains("too large"));
        await ImportAsync();
        Assert.False(H.Globals.Contains("wins"));
    }

    [Fact]
    public async Task A_fraction_keeps_its_significant_digits_across_import_and_restart()
    {
        Counter("wins", 123456789012345.5);
        await ImportAsync();
        H.Save();
        await _w.RestartAsync();
        Assert.Equal("123456789012345.5", H.Globals.Get("wins"));
        Assert.Equal(ProfileImportStatus.Unchanged, (await ImportAsync()).Status);
    }

    [Fact]
    public async Task A_network_folder_is_not_proposed_or_probed()
    {
        Counter("wins", 5, file: true);
        await ImportAsync(new() { CounterFolder = "//example.invalid/counters" });
        Assert.Null(H.Globals.GetCounterOptions("wins").TextFile);
    }

    [Fact]
    public async Task The_proposed_file_does_not_replace_an_existing_file()
    {
        File.WriteAllText(FileOf("wins"), "streamer");
        Counter("wins", 5, file: true);
        await ImportAsync();
        Assert.NotEqual(FileOf("wins"), H.Globals.GetCounterOptions("wins").TextFile);
        await H.Import.UndoAsync();
        Assert.Equal("streamer", File.ReadAllText(FileOf("wins")));
    }

    [Fact]
    public async Task A_permission_left_after_restoring_an_older_profile_does_not_approve_a_new_import()
    {
        Directory.CreateDirectory(H.Folder);
        File.WriteAllText(Path.Combine(H.Folder, GlobalVariables.CounterApprovalsFileName),
            new JsonObject { ["wins"] = FileOf("wins") }.ToJsonString());
        await _w.RestartAsync();
        Counter("wins", 5, file: true);
        await ImportAsync();
        H.Globals.Flush();
        Assert.False(File.Exists(FileOf("wins")));
        Assert.True(H.Globals.CounterFileNeedsApproval("wins"));
    }

    [Fact]
    public async Task A_counter_with_an_existing_name_is_renamed_for_reading_and_writing()
    {
        H.Globals.SetValue("wins", 12L, persist: true);
        Counter("wins", 0.1 + 0.2);
        _w.AddChat("Count", "count", [Step("CounterActionModel", 8, new() { ["CounterName"] = "wins", ["ActionType"] = 0, ["Amount"] = "0.2" }),
            Step("SpecialIdentifierActionModel", 12, new() { ["SpecialIdentifierName"] = "output", ["ReplacementText"] = "$wins", ["MakeGloballyUsable"] = true })]);
        await ImportAsync();
        Assert.Equal("0.3", H.Globals.Get("wins2"));
        Assert.Equal(ProfileImportStatus.Unchanged, (await ImportAsync()).Status);
        var action = H.Action("Count");
        action.Enabled = true;
        StepApproval.Approve(action, StepApproval.Pending(action).Select(s => s.Hash));
        Assert.True(await H.Get<ActionEngine>().RunAsync(action, Chat.Message("!count").Args));
        Assert.Equal("0.5", H.Globals.Get("output"));
        Assert.Equal(12L, H.Globals.GetValue("wins"));
    }

    [Fact]
    public async Task A_second_profile_cannot_reuse_the_first_profiles_output()
    {
        Counter("wins", 3, file: true);
        await ImportAsync();
        H.Globals.SetCounterOptions("wins", H.Globals.GetCounterOptions("wins"));
        H.Globals.Flush();

        var other = _w.Open("other");
        Counter("wins", 9, file: true);
        await other.ImportAsync(await _w.ReadAsync(), Options);
        Assert.Null(other.Globals.GetCounterOptions("wins").TextFile);
        other.Globals.Flush();
        Assert.Equal("3", File.ReadAllText(FileOf("wins")));
        await H.Import.UndoAsync();
        Assert.Equal("3", File.ReadAllText(FileOf("wins")));
    }

    [Fact]
    public async Task A_folder_link_is_not_a_counter_destination()
    {
        if (OperatingSystem.IsWindows()) return; // Creating a link can need special rights.
        var link = Path.Combine(_files.Path, "link");
        Directory.CreateSymbolicLink(link, H.Folder);
        Counter("wins", 3, file: true);
        await ImportAsync(new() { CounterFolder = link });
        Assert.Null(H.Globals.GetCounterOptions("wins").TextFile);
        Assert.False(File.Exists(Path.Combine(H.Folder, "wins.txt")));
    }
}
