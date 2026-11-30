using System.ComponentModel;
using System.Diagnostics;

namespace Cuebot.Update;

/// <summary>A Cuebot the helper started, or found running after it was interrupted.</summary>
internal sealed class RunningApp : IDisposable
{
    private readonly Process? _child;

    private RunningApp(Process? child, int pid, long start) => (_child, Pid, Start) = (child, pid, start);

    public int Pid { get; }
    public long Start { get; }

    public static RunningApp Attach(int pid, long start) => new(null, pid, start);

    public static RunningApp Launch(UpdateState state, params string[] extra)
    {
        var info = new ProcessStartInfo(state.Launch.File)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            // Not inside the target: on Windows that would keep the folder from being renamed.
            WorkingDirectory = Path.GetDirectoryName(state.Target),
        };
        foreach (var arg in KeptArgs(state.Launch.Args).Concat(extra)) info.ArgumentList.Add(arg);
        if (state.Kind == UpdateKind.AppImage) ForgetOldMount(info);
        var process = Process.Start(info) ?? throw new Win32Exception("The program did not start.");
        return new RunningApp(process, process.Id, UpdateProcess.StartTimeOf(process));
    }

    public bool HasExited => _child is not null ? _child.HasExited : !UpdateProcess.IsRunning(Pid, Start);

    /// <summary>Asks it to close, then ends it. Only that process: programs it started for the streamer keep running.</summary>
    public void Stop(TimeSpan grace, TimeSpan poll)
    {
        if (HasExited) return;
        try
        {
            using var process = Process.GetProcessById(Pid);
            if (OperatingSystem.IsWindows()) process.CloseMainWindow();
            else UnixFiles.Terminate(Pid);
            var until = DateTime.UtcNow + grace;
            while (!HasExited && DateTime.UtcNow < until) Thread.Sleep(poll);
            if (HasExited) return;
            process.Kill();
            process.WaitForExit((int)grace.TotalMilliseconds);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // Already gone, or not ours to stop: the renames that follow show which.
        }
    }

    public void Dispose() => _child?.Dispose();

    /// <summary>The arguments without those an earlier update added.</summary>
    internal static IEnumerable<string> KeptArgs(IReadOnlyList<string> args)
    {
        for (var i = 0; i < args.Count; i++)
        {
            if (args[i] is "--after-update" or "--rolled-back-from") i++;
            else yield return args[i];
        }
    }

    /// <summary>The helper inherited the old AppImage's variables; its mount is gone.</summary>
    private static void ForgetOldMount(ProcessStartInfo info)
    {
        info.Environment.TryGetValue("APPDIR", out var mount);
        foreach (var name in new[] { "APPDIR", "APPIMAGE", "ARGV0", "OWD" }) info.Environment.Remove(name);
        if (string.IsNullOrEmpty(mount) || !info.Environment.TryGetValue("LD_LIBRARY_PATH", out var libraries) || libraries is null) return;
        var kept = string.Join(':', libraries.Split(':').Where(l => l.Length > 0 && l != mount && !UpdatePaths.IsInside(l, mount)));
        if (kept.Length == 0) info.Environment.Remove("LD_LIBRARY_PATH");
        else info.Environment["LD_LIBRARY_PATH"] = kept;
    }
}
