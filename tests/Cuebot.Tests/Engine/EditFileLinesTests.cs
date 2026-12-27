using System.Text;
using Cuebot.Core.BuiltIn;

namespace Cuebot.Tests.Engine;

public sealed class EditFileLinesTests : IDisposable
{
    private readonly EngineHarness _engine = new(extra: new EditFileLinesSubAction(new Random(1)));
    private readonly EngineTempDir _dir = new();
    private string File_ => Path.Combine(_dir.Path, "list.txt");

    public void Dispose()
    {
        _engine.Dispose();
        _dir.Dispose();
    }

    private Task<bool> Edit(params (string, string)[] parameters) => _engine.Run(_engine.Add("edit",
        EngineHarness.Step(EditFileLinesSubAction.Id, [("path", File_), .. parameters])));

    [Fact]
    public async Task Adds_inserts_replaces_and_removes_keeping_line_endings_and_mark()
    {
        File.WriteAllText(File_, "a\r\nb", new UTF8Encoding(true));

        Assert.True(await Edit(("content", "c\nd")));
        Assert.True(await Edit(("action", EditFileLinesSubAction.Insert), ("lineNumber", "1"), ("content", "first")));
        Assert.True(await Edit(("action", EditFileLinesSubAction.Replace), ("where", EditFileLinesSubAction.Equal), ("find", "B"), ("content", "bee")));
        Assert.True(await Edit(("action", EditFileLinesSubAction.Remove), ("lineNumber", "2")));

        var bytes = File.ReadAllBytes(File_);
        Assert.Equal(Encoding.UTF8.GetPreamble(), bytes[..3]);
        Assert.Equal("first\r\nbee\r\nc d\r\n", Encoding.UTF8.GetString(bytes[3..]));
        Assert.Single(Directory.GetFiles(_dir.Path));   // no temporary file left behind
    }

    [Fact]
    public async Task Removes_the_first_or_every_matching_line()
    {
        File.WriteAllText(File_, "ann\nbob\nANNA\n");
        Assert.True(await Edit(("action", EditFileLinesSubAction.Remove), ("where", EditFileLinesSubAction.Containing), ("find", "ann")));
        Assert.Equal("bob\nANNA\n", File.ReadAllText(File_));
        File.WriteAllText(File_, "ann\nbob\nANNA\n");
        Assert.True(await Edit(("action", EditFileLinesSubAction.Remove), ("where", EditFileLinesSubAction.Containing), ("find", "ann"), ("every", "true")));
        Assert.Equal("bob\n", File.ReadAllText(File_));
    }

    [Theory]
    [InlineData("one\r\ntwo\nthree\r\n", "one\r\nchanged\nthree\r\n")]
    [InlineData("one\rtwo\rthree", "one\rchanged\rthree")]
    public async Task Replacing_a_line_keeps_each_original_line_ending(string original, string expected)
    {
        var encoding = new UTF8Encoding(true);
        File.WriteAllText(File_, original, encoding);

        Assert.True(await Edit(("action", EditFileLinesSubAction.Replace), ("lineNumber", "2"), ("content", "changed")));

        Assert.Equal(encoding.GetPreamble().Concat(encoding.GetBytes(expected)), File.ReadAllBytes(File_));
    }

    [Fact]
    public async Task Refuses_bad_requests_and_leaves_the_file_alone()
    {
        File.WriteAllText(File_, "a\n");
        Assert.False(await Edit(("action", EditFileLinesSubAction.Insert), ("lineNumber", "5"), ("content", "x")));
        Assert.False(await Edit(("action", EditFileLinesSubAction.Remove), ("where", EditFileLinesSubAction.Containing), ("find", "")));
        Assert.True(await Edit(("action", EditFileLinesSubAction.Remove), ("lineNumber", "9")));
        Assert.Equal("a\n", File.ReadAllText(File_));

        File.WriteAllBytes(File_, [0xC3, 0x28]);
        Assert.False(await Edit(("content", "x")));
        Assert.Equal(new byte[] { 0xC3, 0x28 }, File.ReadAllBytes(File_));

        File.WriteAllBytes(File_, new byte[EditFileLinesSubAction.MaxBytes + 1]);
        Assert.False(await Edit(("content", "x")));
    }

    [Fact]
    public async Task A_missing_file_is_made_by_adding_but_not_by_removing()
    {
        Assert.True(await Edit(("action", EditFileLinesSubAction.Remove)));
        Assert.False(File.Exists(File_));
        Assert.True(await Edit(("content", "x")));
        Assert.Equal("x" + Environment.NewLine, File.ReadAllText(File_));
    }

    [Fact]
    public async Task Runs_at_the_same_time_lose_no_lines()
    {
        var action = _engine.Add("add", EngineHarness.Step(EditFileLinesSubAction.Id, ("path", File_), ("content", "x")));
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Task.Run(() => _engine.Run(action))));
        Assert.Equal(20, File.ReadAllLines(File_).Length);
    }

    [Fact]
    public async Task Simultaneous_edits_through_a_directory_alias_lose_no_lines()
    {
        var target = Directory.CreateDirectory(Path.Combine(_dir.Path, "target")).FullName;
        var alias = Path.Combine(_dir.Path, "alias");
        if (OperatingSystem.IsWindows())
        {
            using var junction = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",
                $"/d /c mklink /j \"{alias}\" \"{target}\"") { CreateNoWindow = true })!;
            await junction.WaitForExitAsync();
            Assert.Equal(0, junction.ExitCode);
        }
        else
        {
            Directory.CreateSymbolicLink(alias, target);
        }

        try
        {
            var first = Path.Combine(target, "nested", "list.txt");
            var second = Path.Combine(alias, "nested", "list.txt");
            Directory.CreateDirectory(Path.GetDirectoryName(first)!);
            File.WriteAllText(first, new string('a', 100_000) + "\n");
            var actions = new[] { first, second }.Select((path, i) => _engine.Add($"edit {i}",
                EngineHarness.Step(EditFileLinesSubAction.Id, ("path", path), ("content", "new")))).ToArray();
            var results = await Task.WhenAll(Enumerable.Range(0, 20).Select(i => Task.Run(() => _engine.Run(actions[i % actions.Length]))));
            Assert.All(results, Assert.True);
            Assert.Equal(21, File.ReadAllLines(first).Length);
        }
        finally
        {
            Directory.Delete(alias);
        }
    }

    [Fact]
    public async Task A_viewer_cannot_supply_the_path_and_read_only_files_stay_untouched()
    {
        File.WriteAllText(File_, "original");
        var action = _engine.Add("edit", EngineHarness.Step(EditFileLinesSubAction.Id, ("path", "%message%"), ("content", "new")));
        Assert.False(await _engine.Run(action, new Dictionary<string, object?>() { ["message"] = File_ }));
        File.SetAttributes(File_, FileAttributes.ReadOnly);
        try { Assert.False(await Edit(("content", "new"))); }
        finally { File.SetAttributes(File_, FileAttributes.Normal); }
        Assert.Equal("original", File.ReadAllText(File_));
    }

    [Fact]
    public async Task Parallel_edits_keep_utf16_and_an_unterminated_last_line()
    {
        var encoding = new UnicodeEncoding(true, true);
        File.WriteAllText(File_, "one\ntwo", encoding);
        var results = await Task.WhenAll(Enumerable.Range(1, 2).Select(i => Edit(("action", EditFileLinesSubAction.Replace),
            ("lineNumber", i.ToString(System.Globalization.CultureInfo.InvariantCulture)), ("content", "é"))));
        Assert.All(results, Assert.True);
        Assert.Equal(encoding.GetPreamble().Concat(encoding.GetBytes("é\né")), File.ReadAllBytes(File_));
    }

    [Fact]
    public async Task A_locked_file_is_unchanged_and_a_link_still_points_to_the_edited_file()
    {
        File.WriteAllText(File_, "start\n");
        using (File.Open(File_, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            Assert.False(await Edit(("content", "locked")));
        Assert.Equal("start\n", File.ReadAllText(File_));
        if (OperatingSystem.IsWindows()) return; // Creating links can require a privilege.
        var target = File_ + ".target";
        File.Move(File_, target);
        File.CreateSymbolicLink(File_, target);
        Assert.True(await Edit(("content", "end")));
        Assert.Equal(target, new FileInfo(File_).LinkTarget);
        Assert.Equal("start\nend\n", File.ReadAllText(target));
    }
}
