using Cuebot.Core;
using Cuebot.Core.Logging;
using Cuebot.Core.Users;

namespace Cuebot.Tests.Users;

public sealed class ViewerNotesTests : IDisposable
{
    private readonly TempDir _dir = new();
    private readonly AppLog _log = new();
    private readonly AccountLinks _links;
    private ViewerNotes _notes;

    public ViewerNotesTests()
    {
        _links = new(null, _log);
        _notes = Open();
    }

    private ViewerNotes Open() => new(new AppPaths(_dir.Path), _log, _links);

    public void Dispose()
    {
        _notes.Dispose();
        _log.Dispose();
        _dir.Dispose();
    }

    [Fact]
    public void Nothing_is_written_until_a_note_is_saved()
    {
        Assert.Null(_notes.Get("twitch", "1"));
        _notes.Set("Twitch", "1", "ann", " ", "");
        _notes.Dispose();
        Assert.False(File.Exists(Path.Combine(_dir.Path, ViewerNotes.FileName)));
    }

    [Fact]
    public void A_note_survives_a_restart_and_empty_boxes_take_it_away()
    {
        _notes.Set("Twitch", "1", "ann", " Gardener ", "likes tea\nand cake");
        _notes.Dispose();
        _notes = Open();
        Assert.Equal(new ViewerNote("twitch", "1", "ann", "Gardener", "likes tea\nand cake"), _notes.Get("twitch", "1"));
        _notes.Set("twitch", "1", "ann", "", "");
        Assert.Empty(_notes.List());
    }

    [Fact]
    public void Linked_accounts_share_one_note_and_an_own_note_comes_first()
    {
        _links.Link(new("twitch", "1", "ann"), new("kick", "2", "ann_k"));
        _notes.Set("kick", "2", "ann_k", "", "one");
        _notes.Set("twitch", "1", "ann", "", "changed");
        Assert.Equal(("kick", "changed"), (_notes.List().Single().Platform, _notes.Get("twitch", "1")!.Note));
        _notes.Replace(new Dictionary<string, ViewerNote?> { [ViewerMove.Key("twitch", "1")] = new("twitch", "1", "ann", "", "own") });
        Assert.Equal(("own", "changed"), (_notes.Get("twitch", "1")!.Note, _notes.Get("kick", "2")!.Note));
    }

    [Fact]
    public void A_viewer_can_get_a_copy_a_new_name_and_be_forgotten_and_the_log_never_shows_the_note()
    {
        _notes.Set("twitch", "1", "ann", "title-text", "note-text");
        _notes.Set("twitch", "2", "bo", "", "stays");
        IViewerDataStore store = _notes;
        Assert.Contains("note-text", store.Export([new("twitch", "1", "")])!.ToJsonString(), StringComparison.Ordinal);
        Assert.Null(store.Export([new("twitch", "3", "")]));
        store.Rename("twitch", new Dictionary<string, ViewerName> { ["1"] = new("anna", "Anna") });
        Assert.NotEqual("ann", _notes.Get("twitch", "1")!.UserName);
        Assert.Equal(["1", "2"], store.Holdings("twitch").Select(h => h.UserId).Order());
        Assert.Equal(1, store.Forget(v => v.UserId == "1"));
        _notes.Dispose();
        _notes = Open();
        Assert.Equal("stays", _notes.List().Single().Note);
        Assert.DoesNotContain(_log.Recent(), e => e.ToString().Contains("note-text", StringComparison.Ordinal));
        Assert.Equal(nameof(ViewerNote), _notes.List().Single().ToString());
    }
}
