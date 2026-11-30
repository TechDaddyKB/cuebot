using Cuebot.Update;

namespace Cuebot.App.Updates;

/// <summary>
/// This Cuebot's share of its program folder's lock (<see cref="ProgramLock"/>), held while it runs. Unpacking an update
/// swaps it for an exclusive lock for a moment, which fails while another Cuebot (with another data folder) runs from there.
/// </summary>
public sealed class ProgramShare : IDisposable
{
    private readonly string _target;
    private readonly object _gate = new();
    private ProgramLock? _share;

    private ProgramShare(string target, ProgramLock? share) => (_target, _share) = (target, share);

    /// <summary>The running Cuebot's; null where the program is not one that updates itself.</summary>
    public static ProgramShare? Current { get; set; }

    /// <summary>
    /// Takes the share, waiting a little for an update that is at work. False when one still is: Cuebot must not run from a
    /// folder that is being replaced.
    /// </summary>
    public static bool TryTake(string target, TimeSpan wait, out ProgramShare? share)
    {
        share = null;
        var until = DateTime.UtcNow + wait;
        while (true)
        {
            try
            {
                if (ProgramLock.Shared(target) is { } taken)
                {
                    share = new ProgramShare(target, taken);
                    return true;
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
            {
                return true;   // the folder cannot be changed (a disk image, a full disk), so nothing updates it either
            }
            if (DateTime.UtcNow >= until) return false;
            Thread.Sleep(200);
        }
    }

    /// <summary>The exclusive lock, or null when another Cuebot runs from the program. Disposing it takes the share back.</summary>
    public IDisposable? TryExclusive()
    {
        lock (_gate)
        {
            _share?.Dispose();
            ProgramLock? exclusive = null;
            try
            {
                exclusive = ProgramLock.Exclusive(_target);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { }
            if (exclusive is not null) return new Holder(this, exclusive);
            TakeBack();
            return null;
        }
    }

    private void TakeBack()
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            try
            {
                if ((_share = ProgramLock.Shared(_target)) is not null) return;
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or IOException) { return; }
            Thread.Sleep(100);   // the other one only looked
        }
    }

    public void Dispose()
    {
        lock (_gate) _share?.Dispose();
    }

    private sealed class Holder(ProgramShare owner, ProgramLock exclusive) : IDisposable
    {
        public void Dispose()
        {
            lock (owner._gate)
            {
                exclusive.Dispose();
                owner.TakeBack();
            }
        }
    }
}
