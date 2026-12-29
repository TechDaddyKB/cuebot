namespace Cuebot.Core.Users.WatchTime;

/// <summary>
/// Time for counting minutes that setting the computer's clock cannot turn into minutes nobody watched. It follows the
/// steady clock, which a clock change does not touch but which may stand still while the computer sleeps; a wall clock
/// that ran ahead of it therefore means sleep (or a clock put forward, which looks the same).
/// </summary>
internal sealed class WatchTimeClock(TimeProvider time)
{
    private static readonly TimeSpan Drift = TimeSpan.FromMinutes(1);

    private long _steady;
    private DateTimeOffset _wall;
    private bool _started;

    /// <summary>Time since the first step, sleep included.</summary>
    public TimeSpan Now { get; private set; }

    /// <summary>The time since the last call.</summary>
    public TimeSpan Step()
    {
        var steady = time.GetTimestamp();
        var wall = time.GetUtcNow();
        var step = TimeSpan.Zero;
        if (_started)
        {
            step = time.GetElapsedTime(_steady, steady);
            // Age the chat list across sleep, but never pay for a change to the wall clock.
            Now += wall - _wall > step + Drift ? wall - _wall : step;
        }
        (_steady, _wall, _started) = (steady, wall, true);
        return step;
    }
}
