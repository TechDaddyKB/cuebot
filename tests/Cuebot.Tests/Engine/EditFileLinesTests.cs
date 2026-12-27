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
}
