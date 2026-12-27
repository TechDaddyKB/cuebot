using Cuebot.Core.Chat;
using Cuebot.Core.Transfer;
using Cuebot.Core.Transfer.Profile.Import;
using Cuebot.Core.Users;
using Cuebot.Core.Variables;
using Cuebot.Tests.Commands;

namespace Cuebot.Tests.Transfer.Profile.Import;

/// <summary>Nobody earns and nothing runs while an import or its undo writes.</summary>
public sealed class ImportHoldTests : IAsyncDisposable
{
    private readonly ViewerWorld _w = new();
    private ImportHost H => _w.Host;

    public ValueTask DisposeAsync() => _w.DisposeAsync();

    /// <summary>A chat message that gives a point, as chatting can, at every step of what runs now.</summary>
    private (Func<int> Seen, List<string> Steps) ChatMeanwhile()
    {
        var seen = 0;
        H.Bus.Subscribe(e =>
        {
            if (e.Type != ChatHub.MessageEvent) return;
            seen++;
            _w.Earn("twitch", "1", 1);
        });
        var steps = new List<string>();
        void Step(string step)
        {
            steps.Add(step);
            H.Bus.Publish(Chat.Message("hi"));
            Assert.Equal(0, seen);
        }
        H.Import.Transaction.Written = Step;
        _w.Viewers.Written = Step;
        return (() => seen, steps);
    }

    [Fact]
    public async Task Points_for_chatting_during_an_import_are_added_after_it()
    {
        _w.Add("Twitch:1", 100);
        var (seen, steps) = ChatMeanwhile();
        await _w.ImportAsync();
        Assert.True(steps.Count > 5);
        Assert.Equal((steps.Count, 100 + steps.Count), (seen(), _w.Own("twitch", "1")));
        Assert.False(H.Bus.IsHeld);
    }

    [Fact]
    public async Task The_same_is_true_for_an_undo_and_for_an_import_that_fails()
    {
        _w.Add("Twitch:1", 100);
        await _w.ImportAsync();
        var seen = 0;
        using (H.Bus.Subscribe(_ => seen++))
        {
            H.Import.Transaction.Written = _ =>
            {
                H.Bus.Publish(Chat.Message("hi"));
                Assert.Equal(0, seen);
            };
            await H.Import.UndoAsync();
            Assert.True(seen > 0);
        }
        H.Import.Transaction.Written = null;
        _w.Viewers.Written = _ => throw new IOException("full");
        await Assert.ThrowsAsync<ImportFailedException>(() => _w.ImportAsync());
        Assert.False(H.Bus.IsHeld);
    }

    [Fact]
    public async Task A_game_that_opens_during_the_backup_stops_the_import_with_a_clear_sentence()
    {
        _w.Add("Twitch:1", 100);
        H.Import.Backup = () =>
        {
            Bet();
            return "backup.zip";
        };
        var error = await Assert.ThrowsAsync<ImportFailedException>(() => _w.ImportAsync());
        Assert.Equal("A chat game has open bets. Wait until it ends or cancel it, then try again. Nothing was changed.", error.Message);
        Assert.True(error.RolledBack);
        Assert.DoesNotContain(H.Points.Currencies, c => c.Imported is not null);
        Assert.False(H.Bus.IsHeld);
    }

    [Fact]
    public async Task An_undo_refuses_too_while_a_game_holds_points()
    {
        _w.Add("Twitch:1", 100);
        await _w.ImportAsync();
        Bet();
        var error = await Assert.ThrowsAsync<ImportFailedException>(() => H.Import.UndoAsync());
        Assert.Contains("open bets", error.Message, StringComparison.Ordinal);
        Assert.Equal(100, _w.Own("twitch", "1"));
    }

    private void Bet() => _w.Variables.WithBetLock(() => _w.Variables.CommitBets([new(Guid.NewGuid(), "twitch", "9", "points", 30)], [("twitch", "9", null, "points", 70)]));
}
