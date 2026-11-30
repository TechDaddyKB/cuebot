namespace Cuebot.App.ViewModels;

/// <summary>Waits until a slider rests, so a drag sends its last value and not every one on the way.</summary>
internal sealed class Debounce(TimeSpan rest)
{
    private CancellationTokenSource? _pending;

    /// <summary>True once nothing newer came for the whole wait; false as soon as a newer call replaces this one.</summary>
    public async Task<bool> RestsAsync()
    {
        var mine = new CancellationTokenSource();
        var ct = mine.Token;
        // Whoever takes a source out of _pending owns it: no one else can still cancel it, so it is safe to dispose.
        if (Interlocked.Exchange(ref _pending, mine) is { } older)
        {
            older.Cancel();
            older.Dispose();
        }
        try
        {
            await Task.Delay(rest, ct);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        if (Interlocked.CompareExchange(ref _pending, null, mine) != mine) return false;
        mine.Dispose();
        return true;
    }
}
