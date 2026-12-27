namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>The codes for a viewer's ID, title and notes.</summary>
public sealed class SourceTextNotesTests : IDisposable
{
    private readonly SourceTextBench _bench = new();

    public SourceTextNotesTests()
    {
        _bench.Args["user"] = "Ana";
        _bench.Args["userName"] = "ana";
        _bench.Args["userId"] = "7";
        _bench.Args["platform"] = "twitch";
    }

    public void Dispose() => _bench.Dispose();

    [Fact]
    public async Task Only_the_title_and_id_can_appear_in_a_reply()
    {
        _bench.Notes.Set("twitch", "7", "ana", "Gardener", "likes tea");
        Assert.Equal("7 Gardener $usernotes", await _bench.Text("$userid $usertitle $usernotes"));
    }

    [Fact]
    public async Task A_viewer_without_any_gets_empty_text() =>
        Assert.Equal("[][$usernotes]", await _bench.Text("[$usertitle][$usernotes]"));

    [Fact]
    public async Task A_linked_account_cannot_publish_a_private_note()
    {
        _bench.Links.Link(new("twitch", "7", "ana"), new("kick", "8", "ana_k"));
        _bench.Notes.Set("kick", "8", "ana_k", "", "from kick");
        Assert.Equal("$usernotes", await _bench.Text("$usernotes"));
    }

    [Fact]
    public async Task What_is_in_a_note_is_never_read_as_a_code()
    {
        const string note = "$username %userName% ~secret~ $math(1+1)$";
        _bench.Notes.Set("twitch", "7", "ana", note, note);
        Assert.Equal(note + "|$usernotes", await _bench.Text("$usertitle|$usernotes"));
    }

    [Fact]
    public async Task Without_a_viewer_the_codes_stay_visible()
    {
        _bench.Args.Clear();
        const string text = "$userid $usertitle $usernotes";
        Assert.Equal(text, await _bench.Text(text));
    }
}
