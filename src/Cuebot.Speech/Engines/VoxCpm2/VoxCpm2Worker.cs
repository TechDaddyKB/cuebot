using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cuebot.Speech;

/// <summary>What the VoxCPM2 host could not do. <see cref="Code"/> is the host's: "memory", "device", "adapter", "reference"...</summary>
public sealed class VoxCpm2Exception(string code, string message) : InvalidOperationException(message)
{
    public string Code { get; } = code;
}

/// <summary>The running host as the worker sees it: two pipes and a way to end it (tests put a fake one here).</summary>
internal interface IVoxCpm2Process : IDisposable
{
    TextWriter Input { get; }
    TextReader Output { get; }
    bool IsRunning { get; }

    /// <summary>The last thing it complained about, for messages; empty when nothing.</summary>
    string LastError { get; }

    void Stop();
}

internal sealed class VoxCpm2Process : IVoxCpm2Process
{
    private readonly Process _process;
    private readonly Queue<string> _errors = new();

    public VoxCpm2Process(ProcessStartInfo info)
    {
        _process = Process.Start(info) ?? throw new InvalidOperationException("Could not start VoxCPM2.");
        _process.ErrorDataReceived += (_, e) =>
        {
            if (string.IsNullOrWhiteSpace(e.Data)) return;
            lock (_errors)
            {
                _errors.Enqueue(e.Data.Trim());
                while (_errors.Count > 20) _errors.Dequeue();
            }
        };
        _process.BeginErrorReadLine();
    }

    public TextWriter Input => _process.StandardInput;
    public TextReader Output => _process.StandardOutput;
    public bool IsRunning => !_process.HasExited;

    public string LastError
    {
        get
        {
            lock (_errors) return _errors.LastOrDefault() ?? "";
        }
    }

    public void Stop()
    {
        try
        {
            if (_process.HasExited) return;
            _process.Kill(entireProcessTree: true);
            _process.WaitForExit(5000); // Windows keeps its files locked, and the graphics memory taken, until it is really gone
        }
        catch (InvalidOperationException)
        {
            // Already gone.
        }
    }

    public void Dispose() => _process.Dispose();
}

/// <summary>
/// Talks to the VoxCPM2 host (cuebot_voxcpm_host.py): starts it when needed, sends one request at a time and ends it when it
/// is stuck, out of memory or has had nothing to do for a while. A line that is given up on is cancelled in the host too,
/// and its sound can never reach a later line.
/// </summary>
internal sealed class VoxCpm2Worker(Func<IVoxCpm2Process> start) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _state = new();
    private IVoxCpm2Process? _process;
    private CancellationTokenSource? _idle;
    private int _nextId;
    private bool _disposed;

    /// <summary>How long an idle host keeps its memory; null keeps it until <see cref="StopAsync"/>.</summary>
    public Func<TimeSpan?> IdleTime { get; init; } = () => TimeSpan.FromMinutes(10);

    /// <summary>How long a skipped line gets to stop before the host is ended.</summary>
    internal TimeSpan CancelTimeout { get; init; } = TimeSpan.FromSeconds(20);

    /// <summary>The device the model is loaded on ("cuda:0"); null while nothing is loaded.</summary>
    public string? LoadedDevice { get; private set; }

    /// <summary>Raised (on a background thread) when the model was loaded or its memory freed.</summary>
    public event Action? Changed;

    /// <summary>Sends <paramref name="requests"/> in order, nothing in between, and returns the last reply.</summary>
    public async Task<JsonObject> SendAsync(IReadOnlyList<(JsonObject Request, TimeSpan Timeout)> requests, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_idle is { } idle) await idle.CancelAsync().ConfigureAwait(false);
            JsonObject? reply = null;
            foreach (var (request, timeout) in requests) reply = await SendLockedAsync(request, timeout, ct).ConfigureAwait(false);
            return reply!;
        }
        finally
        {
            if (!_disposed) StartIdleTimer();
            _gate.Release();
        }
    }

    /// <summary>Ends the host after the line it is making, which frees its memory.</summary>
    public async Task StopAsync()
    {
        await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
        try
        {
            EndHost();
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<JsonObject> SendLockedAsync(JsonObject request, TimeSpan timeout, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var process = _process;
        if (process is not { IsRunning: true })
        {
            EndHost();
            _process = process = start();
        }
        var id = ++_nextId;
        request["id"] = id;
        var answer = AskAsync(process, request, id);
        try
        {
            await answer.WaitAsync(timeout, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            await GiveUpAsync(process, answer, id).ConfigureAwait(false);
            throw;
        }
        catch (TimeoutException)
        {
            EndHost();
            _ = answer.ContinueWith(t => t.Exception, TaskScheduler.Default);
            throw new TimeoutException("VoxCPM2 took too long and was stopped. It starts again with the next line.");
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidDataException)
        {
            var why = process.LastError;
            EndHost();
            throw new InvalidOperationException($"VoxCPM2 stopped working{(why.Length > 0 ? $": {why}" : "")}. It starts again with the next line.", ex);
        }
        var reply = await answer.ConfigureAwait(false);
        if (reply["ok"]?.GetValue<bool>() == true)
        {
            if (reply["device"]?.GetValue<string>() is { } device && device != LoadedDevice)
            {
                LoadedDevice = device;
                Changed?.Invoke();
            }
            return reply;
        }
        var code = reply["code"]?.GetValue<string>() ?? "error";
        if (code == "memory") EndHost(); // the only sure way to give all of it back
        throw new VoxCpm2Exception(code, reply["error"]?.GetValue<string>() ?? "VoxCPM2 could not do this.");
    }

    /// <summary>Tells the host to drop the line and reads its reply away. A host that does not stop in time is ended.</summary>
    private async Task GiveUpAsync(IVoxCpm2Process process, Task<JsonObject> answer, int id)
    {
        try
        {
            await WriteAsync(process, new JsonObject { ["op"] = "cancel", ["id"] = id }).ConfigureAwait(false);
            await answer.WaitAsync(CancelTimeout, CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidDataException or TimeoutException or InvalidOperationException)
        {
            EndHost();
            _ = answer.ContinueWith(t => t.Exception, TaskScheduler.Default);
        }
    }

    private static async Task WriteAsync(IVoxCpm2Process process, JsonObject message)
    {
        await process.Input.WriteLineAsync(message.ToJsonString()).ConfigureAwait(false);
        await process.Input.FlushAsync().ConfigureAwait(false);
    }

    private static async Task<JsonObject> AskAsync(IVoxCpm2Process process, JsonObject request, int id)
    {
        await WriteAsync(process, request).ConfigureAwait(false);
        var line = await process.Output.ReadLineAsync().ConfigureAwait(false) ?? throw new IOException("VoxCPM2 closed.");
        try
        {
            if (JsonNode.Parse(line) is JsonObject reply && reply["id"] is JsonValue value && value.TryGetValue<int>(out var answered) && answered == id)
                return reply;
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException("VoxCPM2 sent something unreadable.", ex);
        }
        throw new InvalidDataException("VoxCPM2 answered another request.");
    }

    private void StartIdleTimer()
    {
        lock (_state)
        {
            _idle?.Dispose();
            _idle = null;
            if (_process is null || IdleTime() is not { } time) return;
            var idle = _idle = new CancellationTokenSource();
            var token = idle.Token;
            _ = Task.Delay(time, token).ContinueWith(async _ =>
            {
                // Nothing may start between the look at the token and the stop: a request takes the gate first.
                await _gate.WaitAsync(CancellationToken.None).ConfigureAwait(false);
                try
                {
                    if (!token.IsCancellationRequested) EndHost();
                }
                finally
                {
                    _gate.Release();
                }
            }, token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);
        }
    }

    private void EndHost()
    {
        if (_process is { } process)
        {
            _process = null;
            process.Stop();
            process.Dispose();
        }
        if (LoadedDevice is null) return;
        LoadedDevice = null;
        Changed?.Invoke();
    }

    public async ValueTask DisposeAsync()
    {
        _disposed = true;
        if (_idle is { } idle) await idle.CancelAsync().ConfigureAwait(false);
        // Cuebot is closing: do not wait for a long line.
        if (!await _gate.WaitAsync(TimeSpan.FromSeconds(1), CancellationToken.None).ConfigureAwait(false))
        {
            _process?.Stop();
            return;
        }
        try
        {
            EndHost();
        }
        finally
        {
            _gate.Release();
        }
    }
}
