using System.Diagnostics;

namespace Cuebot.Update.Tests;

/// <summary>A temporary folder with fake versions of Cuebot, a data folder and a state file.</summary>
internal sealed class Sandbox : IDisposable
{
    private static readonly string Exe = OperatingSystem.IsWindows() ? ".exe" : "";

    public Sandbox(UpdateKind kind = UpdateKind.Folder)
    {
        Kind = kind;
        Root = Path.Combine(Path.GetTempPath(), "cbu-" + Guid.NewGuid().ToString("N")[..12]);
        Directory.CreateDirectory(Path.Combine(Root, "apps"));
        Directory.CreateDirectory(Path.Combine(Root, "data", "updates"));
        Target = Path.Combine(Root, "apps", kind switch { UpdateKind.MacApp => "Cuebot.app", UpdateKind.AppImage => "Cuebot.AppImage", _ => "Cuebot" });
        Store = new UpdateStateStore(Path.Combine(Root, "data", "updates", UpdatePaths.StateFileName));
    }

    public string Root { get; }
    public UpdateKind Kind { get; }
    public string Target { get; }
    public string Staged => UpdatePaths.StagedFor(Target, Kind);
    public string Previous => UpdatePaths.PreviousFor(Target, Kind);
    public string Failed => UpdatePaths.FailedFor(Target, Kind, "1.1.0");
    public UpdateStateStore Store { get; }
    public UpdateState State => Store.Read() ?? throw new InvalidOperationException("no state");

    public string Program => Kind switch
    {
        UpdateKind.AppImage => Target,
        UpdateKind.MacApp => Path.Combine(Target, "Contents", "MacOS", "fakecuebot" + Exe),
        _ => Path.Combine(Target, "fakecuebot" + Exe),
    };

    public static UpdaterOptions Options => new()
    {
        WaitForExit = TimeSpan.FromSeconds(20),
        // Windows holds on to a program's folder for a moment after it ended.
        RenameRetry = TimeSpan.FromSeconds(OperatingSystem.IsWindows() ? 3 : 0.4),
        Leftovers = TimeSpan.FromSeconds(0.5),
        Others = TimeSpan.FromSeconds(5),
        RenameDelay = TimeSpan.FromMilliseconds(40),
        Healthy = TimeSpan.FromSeconds(60),   // Generous: a loaded runner starts processes slowly.
        Stop = TimeSpan.FromSeconds(5),
        Lock = TimeSpan.FromMilliseconds(200),
        Poll = TimeSpan.FromMilliseconds(20),
    };

    /// <summary>Puts a fake version at a path (for an AppImage: a script that runs one).</summary>
    public void Version(string path, string version, string behaviour)
    {
        if (Kind == UpdateKind.AppImage)
        {
            var body = Path.Combine(Root, "mount-" + version);
            Fill(body, version, behaviour);
            File.WriteAllText(path, $"#!/bin/sh\n# {version}\nexec '{body}/fakecuebot' \"$@\"\n");
            return;   // Not executable: the helper does that.
        }
        Fill(Kind == UpdateKind.MacApp ? Path.Combine(path, "Contents", "MacOS") : path, version, behaviour);
    }

    private void Fill(string folder, string version, string behaviour)
    {
        Directory.CreateDirectory(folder);
        foreach (var file in Directory.EnumerateFiles(AppContext.BaseDirectory))
        {
            var name = Path.GetFileName(file);
            if (name.StartsWith("fakecuebot", StringComparison.Ordinal) || name.StartsWith("cuebot-update", StringComparison.Ordinal) ||
                name.StartsWith("Cuebot.Update.Core", StringComparison.Ordinal))
                File.Copy(file, Path.Combine(folder, name));
        }
        File.WriteAllText(Path.Combine(folder, "version.txt"), version);
        File.WriteAllText(Path.Combine(folder, "behaviour.txt"), behaviour == "before-main" ? "healthy" : behaviour);
        File.WriteAllText(Path.Combine(folder, "test.txt"), Root);
        File.WriteAllLines(Path.Combine(folder, UpdatePaths.FileListName), Directory.EnumerateFiles(folder).Select(f => Path.GetFileName(f)!).ToArray());
        if (behaviour == "before-main") File.Delete(Path.Combine(folder, "fakecuebot.dll"));   // The apphost fails without it.
    }

    /// <summary>1.0.0 installed, 1.1.0 staged.</summary>
    public UpdateState Stage(string behaviour, Func<UpdateState, UpdateState>? change = null)
    {
        Version(Target, "1.0.0", "healthy");
        if (Kind == UpdateKind.AppImage && !OperatingSystem.IsWindows()) File.SetUnixFileMode(Target, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        Version(Staged, "1.1.0", behaviour);
        var state = new UpdateState
        {
            State = UpdatePhase.Staged,
            Kind = Kind,
            From = "1.0.0",
            To = "1.1.0",
            Target = Target,
            Staged = Staged,
            Previous = Previous,
            Failed = Failed,
            Launch = new UpdateLaunch { File = Program, Args = ["--kept", "a b"] },
            Backup = "cuebot-before-update-v1.1.0.zip",
        };
        state = change?.Invoke(state) ?? state;
        Store.Write(state);
        return state;
    }

    public int Run(string command, UpdaterOptions? options = null) => Updater.Run(command, Store.Path, options ?? Options);

    /// <summary>A program that runs from the folder until it is ended.</summary>
    public Process Hang(string folder, string? workingDirectory = null)
    {
        var info = new ProcessStartInfo(Path.Combine(folder, "fakecuebot" + Exe)) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = workingDirectory ?? Root };
        foreach (var arg in new[] { "host", "-", "apply", Path.Combine(Root, "stays", UpdatePaths.StateFileName) }) info.ArgumentList.Add(arg);
        Directory.CreateDirectory(Path.Combine(Root, "stays", "other"));
        using var self = Process.GetCurrentProcess();
        // A state of its own, which waits for this test's process.
        new UpdateStateStore(Path.Combine(Root, "stays", UpdatePaths.StateFileName)).Write(new UpdateState
        {
            State = UpdatePhase.Staged, Kind = UpdateKind.Folder, From = "1.0.0", To = "1.1.0", Target = Path.Combine(Root, "stays", "other", "Cuebot"),
            Staged = UpdatePaths.StagedFor(Path.Combine(Root, "stays", "other", "Cuebot"), UpdateKind.Folder), Previous = UpdatePaths.PreviousFor(Path.Combine(Root, "stays", "other", "Cuebot"), UpdateKind.Folder),
            Failed = UpdatePaths.FailedFor(Path.Combine(Root, "stays", "other", "Cuebot"), UpdateKind.Folder, "1.1.0"), Launch = new UpdateLaunch { File = Path.Combine(Root, "stays", "other", "Cuebot", "x") },
            WaitPid = self.Id, WaitPidStart = UpdateProcess.StartTimeOf(self),
        });
        File.Delete(Path.Combine(Root, "stays", UpdatePaths.LogFileName));
        var process = Process.Start(info)!;
        // Until it is that program, not just a copy of this one, and has begun its work.
        for (var i = 0; i < 1500 && !File.Exists(Path.Combine(Root, "stays", UpdatePaths.LogFileName)) && !process.HasExited; i++) Thread.Sleep(20);
        Assert.False(process.HasExited);
        return process;
    }

    /// <summary>Runs the helper's code in its own process, killed at a point.</summary>
    public int RunProcess(string command, string killAt = "-")
    {
        using var process = StartHost(command, killAt);
        Assert.True(process.WaitForExit(120_000), "the helper did not end");
        return process.ExitCode;
    }

    public Process StartHost(string command, string killAt = "-")
    {
        var info = new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory, "fakecuebot" + Exe)) { UseShellExecute = false, CreateNoWindow = true };
        foreach (var arg in new[] { "host", killAt, command, Store.Path }) info.ArgumentList.Add(arg);
        return Process.Start(info)!;
    }

    public string VersionAt(string path)
    {
        if (!UpdatePaths.Exists(path)) return "none";
        return Kind switch
        {
            UpdateKind.AppImage => File.ReadAllLines(path)[1].TrimStart('#', ' '),
            UpdateKind.MacApp => File.ReadAllText(Path.Combine(path, "Contents", "MacOS", "version.txt")),
            _ => File.ReadAllText(Path.Combine(path, "version.txt")),
        };
    }

    /// <summary>What was started, in order, once there are at least <paramref name="count"/> starts.</summary>
    public string[] Started(int count)
    {
        var path = Path.Combine(Root, "started.txt");
        for (var i = 0; ; i++)
        {
            try
            {
                var lines = File.Exists(path) ? File.ReadAllLines(path) : [];
                if (lines.Length >= count || i > 1500) return lines;
            }
            catch (IOException)
            {
                // Being written.
            }
            Thread.Sleep(20);
        }
    }

    public string[] Siblings => [.. Directory.EnumerateFileSystemEntries(Path.Combine(Root, "apps")).Select(p => Path.GetFileName(p)!).Where(n => !n.EndsWith(".update-lock", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

    public void Dispose()
    {
        for (var i = 0; i < 50; i++)
        {
            try
            {
                Directory.Delete(Root, recursive: true);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Thread.Sleep(100);   // Windows: a fake app is still ending.
            }
        }
    }
}
