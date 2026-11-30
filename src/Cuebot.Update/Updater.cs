using System.ComponentModel;

namespace Cuebot.Update;

/// <summary>
/// Swaps the program by renaming, watches the new version start, and puts the old one back when it does not.
/// Every rename is written to the state file before (<c>step</c>) and after (<c>step-done</c>); its destination never
/// exists beforehand, so what is on disk tells whether an interrupted one happened.
/// </summary>
internal sealed class Updater
{
    // Forward, in order.
    private const string Park = "park";             // previous -> previous.old
    private const string Away = "away";             // target -> previous
    private const string In = "in";                 // staged -> target
    // Undoing it.
    private const string UndoAway = "undo-away";    // previous -> target
    private const string UndoPark = "undo-park";    // previous.old -> previous
    // Rolling back, in order.
    private const string BackOut = "back-out";      // target -> failed
    private const string BackIn = "back-in";        // previous -> target
    private const string BackPark = "back-park";    // previous.old -> previous
    // Undoing that.
    private const string UndoBack = "undo-back";    // failed -> target

    private const string Done = "-done";

    private readonly UpdateStateStore _store;
    private readonly UpdaterOptions _options;
    private readonly UpdateLog _log;
    private UpdateState _state;
    private ProgramLock? _lock;
    private string _command = "";
    private string? _unfinished;   // why a rollback of a version that failed could not be done now

    private string _parked => UpdatePaths.ParkedFor(_state);

    private Updater(UpdateStateStore store, UpdateState state, UpdaterOptions options, UpdateLog log)
    {
        _store = store;
        _state = state;
        _options = options;
        _log = log;
    }

    public static int Run(string command, string statePath, UpdaterOptions options)
    {
        string? message = null;
        var code = Run(command, statePath, options, ref message);
        if (message is not null) options.Tell(message);   // last: the streamer may take long to read it, and nothing is held any more
        return code;
    }

    private static int Run(string command, string statePath, UpdaterOptions options, ref string? message)
    {
        statePath = Path.GetFullPath(statePath);
        if (Path.GetFileName(statePath) != UpdatePaths.StateFileName || !File.Exists(statePath)) return ExitCode.Refused;
        using var log = UpdateLog.Open(Path.Combine(Path.GetDirectoryName(statePath)!, UpdatePaths.LogFileName), options.Lock);
        if (log is null) return ExitCode.Busy;
        try
        {
            log.Write($"{command} (helper process {Environment.ProcessId})");
            var store = new UpdateStateStore(statePath);
            if (!store.TryRead(out var state))
            {
                log.Write("The state file cannot be read.");
                return ExitCode.Refused;
            }
            var refused = UpdatePaths.Check(state, statePath);
            if (refused is null && Environment.ProcessPath is { } self &&
                new[] { state.Target, state.Staged, state.Previous, state.Failed }.Any(moving => UpdatePaths.IsInside(self, moving)))
                refused = "The helper must not run from a folder it renames.";
            if (refused is not null)
            {
                log.Write("Refused: " + refused);
                return ExitCode.Refused;
            }
            var updater = new Updater(store, state, options, log);
            try
            {
                var code = updater.Run(command);
                message = updater.Message();
                log.Write($"Finished with code {code}");
                return code;
            }
            catch (Exception ex) when (IsExpected(ex) && updater._state.State == UpdatePhase.Swapping)
            {
                updater._unfinished = ex.Message;
                message = updater.Message();
                throw;
            }
            finally
            {
                updater._lock?.Dispose();
                // Whatever happened, never run twice at a login; except what only a restart can finish, once for each.
                if (updater._unfinished is null) options.Login.Remove(statePath);
                else options.Login.Register(statePath, log.Write);
            }
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            log.Write("Stopped: " + ex.Message);
            return ExitCode.Incomplete;
        }
    }

    private string? Message() => _unfinished is null ? null :
        $"Cuebot {_state.To} did not start properly, and Cuebot {_state.From} could not be put back yet ({_unfinished.TrimEnd('.')}).\n\n" +
        $"Restart your computer: Cuebot is then put back when you sign in. If Cuebot does not open after that, open it from {_state.Previous}.";

    private int Run(string command)
    {
        _command = command;
        _options.Login.Remove(_store.Path);   // one shot: even a helper that dies now is not started by the next login
        switch (command)
        {
            case "apply" when _state.State != UpdatePhase.Staged:
                _log.Write($"Nothing to apply: the state is {_state.State}.");
                return ExitCode.Refused;
            case "rollback" when _state.State == UpdatePhase.RolledBack:
                return ExitCode.Done;   // A watching helper was faster.
            case "rollback" when _state.State is not (UpdatePhase.Swapped or UpdatePhase.Starting or UpdatePhase.Healthy):
                _log.Write($"Nothing to roll back: the state is {_state.State}.");
                return ExitCode.Refused;
        }
        if (_state.State is UpdatePhase.Failed or UpdatePhase.RolledBack || command != "rollback" && _state.State == UpdatePhase.Healthy)
            return ExitCode.Done;

        // After an interrupted start this is the new version itself, which must not be started a second time.
        if (command == "resume" && _state.State == UpdatePhase.Starting && UpdateProcess.IsRunning(_state.WaitPid, _state.WaitPidStart))
            return Watch(RunningApp.Attach(_state.WaitPid, _state.WaitPidStart), Math.Max(0, _state.Starts - 1));   // It has counted this start.

        if (!WaitForExit())
        {
            _log.Write("Cuebot did not close.");
            if (_state.State == UpdatePhase.Staged) Save(s => { s.State = UpdatePhase.Failed; s.Error = "Cuebot did not close, so the update was not installed."; });
            else if (command == "rollback") Save(s => s.Error = "Cuebot did not close, so the older version was not put back.");
            return ExitCode.NotApplied;
        }

        if (!TakeLock())
        {
            const string reason = "Another Cuebot runs from the same program folder.";
            _log.Write(reason);
            if (_state.State == UpdatePhase.Staged) return NotApplied(reason + " Close it and try again.");
            Save(s => s.Error = reason);
            return ExitCode.NotApplied;
        }
        // Not when a version that failed is put back, or when a swap is half done: then going on is what helps.
        if (_state.State == UpdatePhase.Staged || command == "rollback" && _state.State == UpdatePhase.Healthy)
        {
            if (WaitForOthers() is { } others)
                return _state.State == UpdatePhase.Staged ? NotApplied(others) : NotRolledBack(UpdatePhase.Healthy, others);
        }
        // A login after a power cut finishes what follows. Not for a resume, so it can never repeat itself.
        if (command != "resume") _options.Login.Register(_store.Path, _log.Write);

        if (command == "rollback") return RollBack(_state.State == UpdatePhase.Healthy ? null : $"Cuebot {_state.To} did not start properly.");
        switch (_state.State)
        {
            case UpdatePhase.Staged:
                return Apply();
            case UpdatePhase.Swapping:
                var (step, done) = _state.Step is { } s && s.EndsWith(Done, StringComparison.Ordinal) ? (s[..^Done.Length], true) : (_state.Step, false);
                _log.Write($"Continuing at {_state.Step ?? "the first rename"}");
                return step switch
                {
                    null => Apply(),
                    Park or Away or In => Swap(step, done),
                    UndoAway or UndoPark => UndoSwap(_state.Error ?? "The update was interrupted."),
                    BackOut or BackIn or BackPark => MoveBack(step, done, UpdatePhase.Starting),
                    UndoBack => UndoMoveBack(UpdatePhase.Starting, _state.Error ?? "The rollback was interrupted."),
                    _ => Refuse($"Unknown step {step}."),
                };
            default:
                return StartNew();
        }
    }

    private int Refuse(string message)
    {
        _log.Write(message);
        return ExitCode.Refused;
    }

    private bool TakeLock()
    {
        if (_lock is not null) return true;
        var until = DateTime.UtcNow + _options.RenameRetry;
        while (true)
        {
            try
            {
                if ((_lock = ProgramLock.Exclusive(_state.Target)) is not null) return true;
            }
            catch (UnauthorizedAccessException)
            {
                return true;   // The folder cannot be changed at all: the checks that follow say so.
            }
            catch (IOException) { }   // a full disk: no proof that nobody runs from it
            if (DateTime.UtcNow >= until) return false;
            Thread.Sleep(_options.Poll);
        }
    }

    /// <summary>Before anything is started from the program: it takes its own share.</summary>
    private void ReleaseLock()
    {
        _lock?.Dispose();
        _lock = null;
    }

    private bool WaitForExit()
    {
        var until = DateTime.UtcNow + _options.WaitForExit;
        while (UpdateProcess.IsRunning(_state.WaitPid, _state.WaitPidStart))
        {
            if (DateTime.UtcNow >= until) return false;
            Thread.Sleep(_options.Poll);
        }
        return true;
    }

    /// <summary>Why the program folder must not be moved now, or null: an ffmpeg, a Cuebot an AI app uses (--mcp-stdio).</summary>
    private string? WaitForOthers()
    {
        if (_state.Kind == UpdateKind.AppImage) return null;   // its programs run from a mount of the old file, which stays
        var until = DateTime.UtcNow + _options.Others;
        while (true)
        {
            var others = RunningPrograms.In(_state.Target);
            if (others.Count == 0) return null;
            if (DateTime.UtcNow >= until)
            {
                foreach (var other in others) _log.Write($"Process {other.Pid} runs from the program folder: {other.File}");
                var (first, program) = (others[0].Pid, others[0].File);
                var hint = Path.GetFileName(program) == Path.GetFileName(_state.Launch.File) ? " It may belong to an AI app that uses Cuebot's tools." : "";
                return $"{Path.GetFileName(program)} (process {first}) still runs from Cuebot's program folder.{hint} Close it and try again.";
            }
            Thread.Sleep(_options.Poll);
        }
    }

    // ---- the swap ----

    private int Apply()
    {
        string? problem;
        try
        {
            problem = Preflight();
            if (problem is null && _state.Kind == UpdateKind.AppImage && !OperatingSystem.IsWindows())
                File.SetUnixFileMode(_state.Staged, File.GetUnixFileMode(_state.Staged) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
            // Left over from an update that could not clean up.
            if (problem is null) FreeParkedPath();
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            problem = ex.Message;
        }
        return problem is null ? Swap(null, false) : NotApplied(problem);
    }

    /// <summary>A leftover that cannot be deleted (something holds it open) must not block every later update.</summary>
    private void FreeParkedPath()
    {
        var name = UpdatePaths.DefaultParkedFor(_state);
        for (var n = 1; n < 100; n++)
        {
            var path = n == 1 ? name : UpdatePaths.Numbered(name, _state.Kind, n);
            if (UpdatePaths.IsLink(path)) continue;
            try
            {
                Delete(path, retry: false);
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                _log.Write("Left behind: " + ex.Message);
                continue;
            }
            if (path != _parked) Save(s => s.Parked = n == 1 ? null : path);
            return;
        }
        throw new IOException($"{name} cannot be freed.");
    }

    private string? Preflight()
    {
        var file = _state.Kind == UpdateKind.AppImage;
        foreach (var path in new[] { _state.Target, _state.Staged })
            if (file ? !File.Exists(path) : !Directory.Exists(path)) return $"{path} does not exist.";
        if (!file)
        {
            var program = Path.Combine(_state.Staged, Path.GetRelativePath(_state.Target, _state.Launch.File));
            if (!File.Exists(program)) return $"The new version has no {Path.GetFileName(program)}.";
        }
        if (_state.Kind == UpdateKind.MacApp && _options.Bundles.Check(_state.Target, _state.Staged) is { } problem) return problem;

        var probe = Path.Combine(Path.GetDirectoryName(_state.Target)!, $".cuebot-update-{Guid.NewGuid():N}");
        try
        {
            Directory.CreateDirectory(probe);
            Directory.Delete(probe);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"The folder {Path.GetDirectoryName(_state.Target)} cannot be changed: {ex.Message}";
        }
        return null;
    }

    /// <param name="from">The step an interrupted helper was at, or null at the beginning.</param>
    private int Swap(string? from, bool done)
    {
        try
        {
            if (from is null ? UpdatePaths.Exists(_state.Previous) : from == Park && !done) Rename(Park, _state.Previous, _parked);
            if (from is null or Park || from == Away && !done) Rename(Away, _state.Target, _state.Previous);
            if (from is null or Park or Away || from == In && !done)
            {
                if (UpdatePaths.Exists(_state.Staged)) Save(s => s.Placed = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
                Rename(In, _state.Staged, _state.Target);
            }
            Save(s => { s.State = UpdatePhase.Swapped; s.Step = null; s.Starts = 0; s.Error = null; });
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            return UndoSwap(ex.Message);
        }
        return StartNew();
    }

    private int UndoSwap(string reason)
    {
        _log.Write("Undoing the swap: " + reason);
        // Both renames done and only the journal failed: the new version goes back where it was first.
        if (UpdatePaths.Exists(_state.Target) && UpdatePaths.Exists(_state.Previous) && !UpdatePaths.Exists(_state.Staged) && _state.Step is In or In + Done)
            Move(_state.Target, _state.Staged, "undo-in");
        if (!UpdatePaths.Exists(_state.Target) && UpdatePaths.Exists(_state.Previous))
            Rename(UndoAway, _state.Previous, _state.Target, error: reason, strict: false);
        if (UpdatePaths.Exists(_parked) && !UpdatePaths.Exists(_state.Previous))
            Rename(UndoPark, _parked, _state.Previous, error: reason, strict: false);
        return NotApplied(reason);
    }

    private int NotApplied(string reason)
    {
        _log.Write("Not applied: " + reason);
        TrySave(s => { s.State = UpdatePhase.Failed; s.Step = null; s.Error = reason; });
        Start("the old version");
        return ExitCode.NotApplied;
    }

    // ---- starting and watching ----

    private int StartNew()
    {
        while (true)
        {
            if (_state.Starts >= UpdateState.MaxStarts) return RollBack(_state.Error ?? $"Cuebot {_state.To} did not start properly.");
            Save(s => { s.State = UpdatePhase.Starting; s.Step = null; s.WaitPid = 0; s.WaitPidStart = 0; s.UiUp = false; s.Closed = false; });
            ReleaseLock();
            _options.Login.Remove(_store.Path);   // Nothing is left half way: from here on Cuebot's own start decides.
            RunningApp app;
            try
            {
                app = RunningApp.Launch(_state, "--after-update", _state.From);
            }
            catch (Exception ex) when (IsExpected(ex))
            {
                CountFailure($"Cuebot {_state.To} could not be started: {ex.Message}", _state.Starts);
                continue;
            }
            return Watch(app, _state.Starts);
        }
    }

    private int Watch(RunningApp app, int startsBefore)
    {
        using (app)
        {
            // Read and written back at once: the new version counts its start in the same file a moment later.
            if (_state.WaitPid != app.Pid) Save(s => { s.WaitPid = app.Pid; s.WaitPidStart = app.Start; });
            _log.Write($"Cuebot {_state.To} runs as process {app.Pid}");
            _options.At?.Invoke("started");
            // Counted in polls, not by the clock: time the computer sleeps, or a changed clock, is not time Cuebot had.
            var watched = TimeSpan.Zero;
            var failure = "";
            while (failure.Length == 0)
            {
                if (IsHealthy()) return Healthy();
                if (app.HasExited) failure = $"Cuebot {_state.To} ended before it was ready.";
                else if (watched >= _options.Healthy)
                {
                    if (Current().UiUp) return LeaveRunning();
                    failure = $"Cuebot {_state.To} was not ready in time.";
                }
                else
                {
                    var slept = _options.Wait(_options.Poll);
                    var most = _options.Poll * 4 + TimeSpan.FromSeconds(1);
                    watched += slept < most ? slept : most;
                }
            }
            if (IsHealthy()) return Healthy();   // Written just before it ended.
            if (app.HasExited && Current().Closed)
            {
                _log.Write($"Cuebot {_state.To} was closed before it was ready; its next start decides.");
                return ExitCode.Done;
            }
            _log.Write(failure);
            if (!app.HasExited && Current().UiUp) return LeaveRunning();   // It came up just now.
            app.Stop(_options.Stop, _options.Poll);
            if (IsHealthy()) return Healthy();
            CountFailure(failure, startsBefore);
        }
        return StartNew();
    }

    /// <summary>It works for the streamer, perhaps on a live stream: never ended from here. The state stays <c>starting</c>.</summary>
    private int LeaveRunning()
    {
        _log.Write($"Cuebot {_state.To} is open but not healthy yet; left running, its next start decides.");
        return ExitCode.Done;
    }

    private UpdateState Current() => _store.TryRead(out var state) ? state : _state;

    private bool IsHealthy()
    {
        if (!_store.TryRead(out var state) || state.State != UpdatePhase.Healthy) return false;
        _state = state;
        return true;
    }

    /// <summary>Cuebot counts its own starts; one that crashed too early to do so is counted here.</summary>
    private void CountFailure(string reason, int startsBefore) =>
        Save(s => { s.Starts = Math.Max(s.Starts, startsBefore + 1); s.Error = reason; });

    private int Healthy()
    {
        _log.Write($"Cuebot {_state.To} is healthy");
        try
        {
            Delete(_parked);
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            _log.Write("Left behind: " + ex.Message);   // The next update deletes it.
        }
        return ExitCode.Done;
    }

    // ---- going back ----

    /// <param name="reason">Null when the streamer asked for it.</param>
    private int RollBack(string? reason)
    {
        var before = _state.State;
        if (!TakeLock()) return NotRolledBack(before, "another Cuebot runs from the same program folder.");
        if (reason is not null)
        {
            if (_command != "resume") _options.Login.Register(_store.Path, _log.Write);
            EndLeftovers();
        }
        _log.Write("Going back to " + _state.From + (reason is null ? "" : ": " + reason));
        if (!(_state.Kind == UpdateKind.AppImage ? File.Exists(_state.Previous) : Directory.Exists(_state.Previous)))
        {
            // Failed, or Cuebot would ask for this rollback again at every start.
            Save(s => { s.State = UpdatePhase.Failed; s.Error = $"The previous version is missing: {_state.Previous}"; });
            Start("the current version");
            return ExitCode.NotApplied;
        }
        try
        {
            var failed = FreeFailedPath();
            Save(s => { s.Failed = failed; s.Error = reason; });
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            return NotRolledBack(before, ex.Message);
        }
        return MoveBack(null, false, before);
    }

    /// <summary>
    /// Programs a version that failed left running (an ffmpeg, the Cuebot of an AI app) can hold its folder, and the streamer
    /// would be left without a Cuebot. They are ended when they are this user's, one of the failed version's own files, and
    /// started since it was put in place. Not what somebody put into the folder, and nothing when going back by choice.
    /// </summary>
    private void EndLeftovers()
    {
        if (_state.Kind == UpdateKind.AppImage || _state.Placed <= 0) return;
        var own = OwnFiles();
        // Linux computes a process's start from the time since boot, which is not exact.
        var since = _state.Placed - (OperatingSystem.IsLinux() ? 2000 : 0);
        List<RunningProgram> Leftovers() => [.. RunningPrograms.In(_state.Target).Where(p => p.IsMine && p.Start >= since && own(p.File))];
        var until = DateTime.UtcNow + _options.Leftovers;
        while (Leftovers() is { Count: > 0 } left)
        {
            if (DateTime.UtcNow >= until)
            {
                foreach (var program in left)
                {
                    _log.Write($"Ending process {program.Pid}, left running by Cuebot {_state.To}: {program.File}");
                    RunningPrograms.End(program, _options.Leftovers);
                }
                return;
            }
            Thread.Sleep(_options.Poll);
        }
    }

    /// <summary>Whether a file in the target is part of the release: all of a bundle, what its list names in a folder.</summary>
    private Func<string, bool> OwnFiles()
    {
        if (_state.Kind == UpdateKind.MacApp) return _ => true;
        try
        {
            var folder = UpdatePaths.Real(Path.GetDirectoryName(_state.Launch.File)!);
            var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
            var files = File.ReadLines(Path.Combine(folder, UpdatePaths.FileListName)).Where(l => !string.IsNullOrWhiteSpace(l))
                .Select(l => Path.GetFullPath(Path.Combine(folder, l.Trim()))).ToHashSet(comparer);
            return files.Contains;
        }
        catch (Exception ex) when (IsExpected(ex) || ex is ArgumentException)
        {
            return _ => false;
        }
    }

    /// <summary>A leftover of an earlier failure of the same version makes way, or gets a neighbour.</summary>
    private string FreeFailedPath()
    {
        try
        {
            Delete(_state.Failed, retry: false);
            return _state.Failed;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            for (var n = 2; n < 100; n++)
            {
                var path = UpdatePaths.Numbered(UpdatePaths.FailedFor(_state.Target, _state.Kind, _state.To), _state.Kind, n);
                if (!UpdatePaths.Exists(path) && UpdatePaths.Check(_state with { Failed = path }, _store.Path) is null) return path;
            }
            throw;
        }
    }

    private int MoveBack(string? from, bool done, UpdatePhase before)
    {
        try
        {
            if (from is null || from == BackOut && !done) Rename(BackOut, _state.Target, _state.Failed);
            if (from is null or BackOut || from == BackIn && !done) Rename(BackIn, _state.Previous, _state.Target, strict: false);
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            return UndoMoveBack(before, ex.Message);
        }
        try
        {
            if (UpdatePaths.Exists(_parked) && !UpdatePaths.Exists(_state.Previous)) Rename(BackPark, _parked, _state.Previous, strict: false);
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            _log.Write("Left behind: " + ex.Message);
        }
        TrySave(s =>
        {
            s.State = UpdatePhase.RolledBack;
            s.Step = null;
            s.Request = string.IsNullOrEmpty(s.Backup) ? null : UpdateState.RestoreBackup;
        });
        return Start("the old version", "--rolled-back-from", _state.To) ? ExitCode.RolledBack : ExitCode.Incomplete;
    }

    private int UndoMoveBack(UpdatePhase before, string reason)
    {
        if (!UpdatePaths.Exists(_state.Target) && UpdatePaths.Exists(_state.Failed))
            Rename(UndoBack, _state.Failed, _state.Target, error: reason, strict: false);
        return NotRolledBack(before, reason);
    }

    /// <summary>The new version stays; the state stays such that Cuebot's next start tries again.</summary>
    private int NotRolledBack(UpdatePhase before, string reason)
    {
        _log.Write("Not rolled back: " + reason);
        TrySave(s => { s.State = before; s.Step = null; s.Error = "The older version could not be put back: " + reason; });
        // A version the streamer wanted to leave still works; one that failed twice would only fail again.
        if (before == UpdatePhase.Healthy) Start("the current version");
        else _unfinished = reason;
        return ExitCode.Incomplete;
    }

    private bool Start(string what, params string[] extra)
    {
        ReleaseLock();
        try
        {
            RunningApp.Launch(_state, extra).Dispose();
            return true;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            _log.Write($"Could not start {what}: {ex.Message}");
            return false;
        }
    }

    // ---- renames and the journal ----

    private void Rename(string step, string from, string to, string? error = null, bool strict = true)
    {
        Action<UpdateState> before = s => { s.State = UpdatePhase.Swapping; s.Step = step; if (error is not null) s.Error = error; };
        if (strict) Save(before);
        else TrySave(before);   // Going back must not fail because the disk is full.
        _options.At?.Invoke("before:" + step);
        if (!UpdatePaths.Exists(from) && UpdatePaths.Exists(to)) _log.Write($"{step}: already done");
        else Move(from, to, step);
        _options.At?.Invoke("after:" + step);
        if (strict) Save(s => s.Step = step + Done);
        else TrySave(s => s.Step = step + Done);
    }

    private void Move(string from, string to, string step)
    {
        _log.Write($"{step}: {from} -> {to}");
        Retry(() =>
        {
            _options.At?.Invoke("try:" + step);
            if (UpdatePaths.IsLink(from)) throw new IOException($"{from} is a link.");
            if (UpdatePaths.Exists(to)) throw new IOException($"{to} exists already.");
            if (!OperatingSystem.IsWindows()) UnixFiles.RenameNoCopy(from, to);
            else if (Directory.Exists(from)) Directory.Move(from, to);
            else File.Move(from, to);
        });
        UnixFiles.SyncFolder(Path.GetDirectoryName(to)!);
    }

    /// <summary>Deletes a leftover version. Links inside it are removed, not followed.</summary>
    private void Delete(string path, bool retry = true)
    {
        if (!UpdatePaths.Exists(path)) return;
        _log.Write("Deleting " + path);
        Action delete = () =>
        {
            if (UpdatePaths.IsLink(path)) throw new IOException($"{path} is a link.");
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
            else File.Delete(path);
        };
        if (retry) Retry(delete);
        else delete();
    }

    /// <summary>Virus scanners and Explorer windows hold folders open for a while.</summary>
    private void Retry(Action action)
    {
        var until = DateTime.UtcNow + _options.RenameRetry;
        while (true)
        {
            try
            {
                action();
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                if (DateTime.UtcNow >= until) throw;
                Thread.Sleep(_options.RenameDelay);
            }
        }
    }

    /// <summary>Changes the newest state on disk, so fields Cuebot wrote meanwhile survive.</summary>
    private void Save(Action<UpdateState> change)
    {
        if (_store.TryRead(out var current)) _state = current with { Target = _state.Target, Staged = _state.Staged, Previous = _state.Previous, Failed = _state.Failed, Launch = _state.Launch, Kind = _state.Kind, From = _state.From, To = _state.To };
        change(_state);
        _store.Write(_state);
    }

    private void TrySave(Action<UpdateState> change)
    {
        try
        {
            Save(change);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _log.Write("The state could not be saved: " + ex.Message);
        }
    }

    private static bool IsExpected(Exception ex) => ex is IOException or UnauthorizedAccessException or Win32Exception or InvalidOperationException;
}
