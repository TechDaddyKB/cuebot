using System.Diagnostics;
using Cuebot.Update;

// fakecuebot host <point> apply|rollback|resume <state>: the helper's code, killed at <point> ("-" for never).
// "host-login" also writes the real login entry, "host-any-bundle" takes any Mac bundle for a signed one.
if (args is ["host" or "host-login" or "host-any-bundle", var point, var command, var statePath])
{
    var options = new UpdaterOptions
    {
        WaitForExit = TimeSpan.FromSeconds(60),
        RenameRetry = TimeSpan.FromSeconds(2),
        RenameDelay = TimeSpan.FromMilliseconds(50),
        Healthy = TimeSpan.FromSeconds(60),
        Poll = TimeSpan.FromMilliseconds(20),
        Bundles = args[0] == "host-any-bundle" ? new AnyBundle() : new CodeSignVerifier(),
        Login = args[0] == "host-login" ? new LoginResume() : NoLoginResume.Instance,
        At = at =>
        {
            if (at != point) return;
            Process.GetCurrentProcess().Kill();   // No clean-up of any kind runs.
            Thread.Sleep(Timeout.Infinite);
        },
    };
    return Updater.Run(command, statePath, options);
}

// Otherwise a "Cuebot" whose folder says which version it is and how it behaves.
var folder = AppContext.BaseDirectory;
var version = File.ReadAllText(Path.Combine(folder, "version.txt"));
var behaviour = File.ReadAllText(Path.Combine(folder, "behaviour.txt"));
var test = File.ReadAllText(Path.Combine(folder, "test.txt"));   // the test's folder

for (var attempt = 0; ; attempt++)
{
    try
    {
        File.WriteAllText(Path.Combine(test, $"cwd-{version}.txt"), Environment.CurrentDirectory);
        File.AppendAllText(Path.Combine(test, "started.txt"), $"{version} {string.Join(' ', args)}\n");
        break;
    }
    catch (IOException) when (attempt < 100)
    {
        Thread.Sleep(20);   // The test is reading it.
    }
}
var store = new UpdateStateStore(Path.Combine(test, "data", "updates", UpdatePaths.StateFileName));
if (behaviour == "crash-silent") return 3;
if (store.TryRead(out var state) && state.State == UpdatePhase.Starting)
{
    // The updater writes down who it started, in this same file. Cuebot needs far longer to get here than that takes;
    // this program does not, and would write its own old copy over it.
    for (var i = 0; i < 1000 && (!store.TryRead(out state) || state.WaitPid != Environment.ProcessId); i++) Thread.Sleep(20);
    Thread.Sleep(100);
    if (store.TryRead(out state)) store.Write(state with { Starts = state.Starts + 1 });
}
switch (behaviour)
{
    case "crash":
        return 3;
    case "healthy":
        Thread.Sleep(100);
        if (store.TryRead(out state) && state.State == UpdatePhase.Starting)
            store.Write(state with { State = UpdatePhase.Healthy, Starts = 0, Error = null });
        return 0;
    case "closed":   // opened, and closed by the streamer before it was healthy
        if (store.TryRead(out state)) store.Write(state with { Closed = true, Starts = Math.Max(0, state.Starts - 1) });
        return 0;
    case "open":     // the window is up, but it never becomes healthy
        if (store.TryRead(out state)) store.Write(state with { UiUp = true });
        Thread.Sleep(TimeSpan.FromSeconds(20));
        return 0;
    default:   // "hang"
        Thread.Sleep(TimeSpan.FromSeconds(60));
        return 0;
}

internal sealed class AnyBundle : IBundleVerifier
{
    public string? Check(string current, string staged) => null;
}
