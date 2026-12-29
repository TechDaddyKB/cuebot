using System.Text.Json;
using Cuebot.Core.Transfer.Profile;
using static Cuebot.Tests.Transfer.Profile.SourceFixture;

namespace Cuebot.Tests.Transfer.Profile;

public sealed class ProfileAccountingTests
{
    [Theory]
    [InlineData("1.0000000000000000000000000000001", null)]
    [InlineData("1e-45", null)]
    [InlineData("9223372036854775807.000000000001", null)]
    [InlineData("5.0", 5L)]
    [InlineData("53e1", 530L)]
    [InlineData("1000e-2", 10L)]
    public void Whole_amounts_must_be_exact(string number, long? expected)
    {
        using var json = JsonDocument.Parse(number);
        Assert.Equal(expected, SourceCleaner.Whole(json.RootElement));
    }

    [Fact]
    public async Task Repeated_inventory_keys_contribute_only_the_saved_amount()
    {
        using var f = new SourceFixture();
        var id = Guid.NewGuid().ToString();
        var bag = Guid.Parse(Bag).ToString("N");
        f.Viewers.Add((id, null, $$$$"""
            {"ID":"{{{{id}}}}","InventoryAmounts":{"{{{{Bag}}}}":{"{{{{Apple}}}}":5},"{{{{bag}}}}":{"{{{{Apple}}}}":2}}}
            """));
        using var p = await f.ReadAsync();
        Assert.Equal(2, Assert.Single(p.Viewers).Inventories[Guid.Parse(Bag)][Guid.Parse(Apple)]);
        Assert.Equal(2, p.Report.Sums.Single(s => s.ItemId == Guid.Parse(Apple)).Total);
        Assert.Contains(p.Report.Problems, issue => issue.Code == SourceProblemCode.DuplicateField);
    }

    [Fact]
    public async Task Extra_tables_are_counted_without_their_names_or_rows()
    {
        using var f = new SourceFixture();
        var source = ProfileMaker.Write(f.Folder, new(Unknowns: true, HistoryCount: 1));
        using var p = await f.Reader().ReadAsync(f.Folder);
        Assert.Contains(p.Report.Unknown, u => u.Type == "Database" && u.Field == "(other)" && u.Count == source.Counts["FutureData"]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cleanup_never_follows_a_link_to_the_work_root(bool linkCache)
    {
        if (OperatingSystem.IsWindows()) return;
        using var f = new SourceFixture();
        var cache = Path.GetDirectoryName(f.WorkRoot)!;
        var target = linkCache ? Path.Combine(f.Folder, SourceWorkFolder.FolderName) : f.Folder;
        var backup = Directory.CreateDirectory(Path.Combine(target, "keep")).FullName;
        var link = linkCache ? cache : f.WorkRoot;
        Directory.CreateDirectory(Path.GetDirectoryName(link)!);
        Directory.CreateSymbolicLink(link, f.Folder);
        Assert.Equal(0, f.Reader().CleanUp());
        Assert.True(Directory.Exists(backup));
        var error = await Assert.ThrowsAsync<SourceProfileException>(() => f.ReadAsync());
        Assert.Equal(SourceProfileFailure.NoWorkingCopy, error.Failure);
        Assert.Contains("link", error.Message);
    }
}
