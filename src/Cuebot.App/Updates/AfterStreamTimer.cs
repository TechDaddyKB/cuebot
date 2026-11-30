namespace Cuebot.App.Updates;

public enum AfterStreamPhase
{
    Off,

    /// <summary>Waiting for ten quiet minutes.</summary>
    Waiting,

    /// <summary>The last minute, with Cancel.</summary>
    Countdown,

    /// <summary>Install now.</summary>
    Due,
}

/// <summary>
/// "After my stream": ten minutes in a row that are known to be off air and idle, then a minute's countdown. Going live, or
/// not knowing any more, starts the ten minutes over. Driven by <see cref="Tick"/>, so tests need no waiting.
/// </summary>
public sealed class AfterStreamTimer(Func<DateTimeOffset> clock)
{
    public static readonly TimeSpan Quiet = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan CountdownLength = TimeSpan.FromSeconds(60);

    /// <summary>Longer than this between two ticks means the computer slept: what happened meanwhile is unknown.</summary>
    internal static readonly TimeSpan MaxGap = TimeSpan.FromSeconds(30);

    private bool _skipCountdown;
    private DateTimeOffset? _quietSince;
    private DateTimeOffset? _countdownEnds;
    private DateTimeOffset _lastTick;

    public AfterStreamPhase Phase { get; private set; }

    public int SecondsLeft { get; private set; }

    /// <param name="skipCountdown">The streamer turned on "Update automatically after my stream".</param>
    public void Arm(bool skipCountdown)
    {
        _skipCountdown = skipCountdown;
        _quietSince = null;
        _countdownEnds = null;
        _lastTick = clock();
        Phase = AfterStreamPhase.Waiting;
    }

    public void Cancel()
    {
        Phase = AfterStreamPhase.Off;
        _quietSince = null;
        _countdownEnds = null;
    }

    public AfterStreamPhase Tick(LiveState live, bool idle)
    {
        if (Phase is AfterStreamPhase.Off or AfterStreamPhase.Due) return Phase;
        var now = clock();
        var gap = now - _lastTick;
        _lastTick = now;
        if (live != LiveState.NotLive || gap > MaxGap || gap < TimeSpan.Zero)
        {
            _quietSince = live == LiveState.NotLive ? now : null;
            _countdownEnds = null;
            return Phase = AfterStreamPhase.Waiting;
        }
        _quietSince ??= now;
        if (now - _quietSince < Quiet) return Phase = AfterStreamPhase.Waiting;
        if (!idle && _countdownEnds is null) return Phase = AfterStreamPhase.Waiting;
        if (_skipCountdown) return Phase = AfterStreamPhase.Due;
        _countdownEnds ??= now + CountdownLength;
        if (now < _countdownEnds)
        {
            SecondsLeft = (int)Math.Ceiling((_countdownEnds.Value - now).TotalSeconds);
            return Phase = AfterStreamPhase.Countdown;
        }
        // An action that started during the countdown finishes first.
        return Phase = idle ? AfterStreamPhase.Due : AfterStreamPhase.Countdown;
    }
}
