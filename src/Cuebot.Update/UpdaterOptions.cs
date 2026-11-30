namespace Cuebot.Update;

/// <summary>How long the helper waits. The defaults are the real ones; tests use shorter ones.</summary>
internal sealed record UpdaterOptions
{
    public TimeSpan WaitForExit { get; init; } = TimeSpan.FromSeconds(60);
    /// <summary>For programs that Cuebot started from its folder to end after it.</summary>
    public TimeSpan Others { get; init; } = TimeSpan.FromSeconds(15);
    /// <summary>For programs a failed version left running to end by themselves, and then to end when asked.</summary>
    public TimeSpan Leftovers { get; init; } = TimeSpan.FromSeconds(3);
    public TimeSpan RenameRetry { get; init; } = TimeSpan.FromSeconds(30);
    public TimeSpan RenameDelay { get; init; } = TimeSpan.FromMilliseconds(250);
    /// <summary>For the new version to report that it works.</summary>
    public TimeSpan Healthy { get; init; } = TimeSpan.FromMinutes(3);
    /// <summary>For a version that is being stopped to end by itself.</summary>
    public TimeSpan Stop { get; init; } = TimeSpan.FromSeconds(10);
    /// <summary>For another helper to finish.</summary>
    public TimeSpan Lock { get; init; } = TimeSpan.FromSeconds(10);
    public TimeSpan Poll { get; init; } = TimeSpan.FromMilliseconds(250);

    /// <summary>Finishing an interrupted swap at the next login; tests leave the desktop alone.</summary>
    public ILoginResume Login { get; init; } = NoLoginResume.Instance;

    /// <summary>Says something when no Cuebot can; shows nothing in tests.</summary>
    public Action<string> Tell { get; init; } = _ => { };

    public IBundleVerifier Bundles { get; init; } = new CodeSignVerifier();

    /// <summary>Waits and says how long that took; a computer that slept meanwhile makes it long.</summary>
    public Func<TimeSpan, TimeSpan> Wait { get; init; } = time =>
    {
        var start = System.Diagnostics.Stopwatch.GetTimestamp();
        Thread.Sleep(time);
        return System.Diagnostics.Stopwatch.GetElapsedTime(start);
    };

    /// <summary>
    /// Called at named points (<c>before:</c> and <c>after:</c> a rename, <c>try:</c> before each attempt,
    /// <c>started</c>), so tests can stop the helper there or make a rename fail. Null outside tests.
    /// </summary>
    public Action<string>? At { get; init; }
}
