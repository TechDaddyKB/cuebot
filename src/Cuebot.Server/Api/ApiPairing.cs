using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Cuebot.Core.Storage;

namespace Cuebot.Server.Api;

/// <summary>A program that may connect without the API token, because the streamer allowed it (servers.json, api.paired).</summary>
public sealed class PairedApp
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = "";
    public DateTimeOffset PairedAt { get; set; }

    /// <summary>
    /// SHA-256 of its token (32 random bytes). The token itself is only ever with the program. Kept with the secrets, which
    /// are in no backup: restoring one does not bring a removed program back.
    /// </summary>
    [Secret]
    public string TokenHash { get; set; } = "";
}

/// <summary>A program on this computer asks to connect. The number is shown by the program too.</summary>
public sealed record PairingRequest(Guid Id, string Name, string Number, DateTimeOffset Expires);

/// <summary>
/// Connecting the Stream Deck plugin without copying a token: the plugin asks (<c>POST /api/v1/pair</c>), the streamer
/// clicks Allow in Cuebot's window, and the plugin collects a token of its own (<c>POST /api/v1/pair/answer</c>). That
/// token opens the WebSocket routes that accept pairing and nothing else of the API. Only the window calls
/// <see cref="Answer"/>: nothing in the REST API, MCP, the mod portal or the phone app may.
/// </summary>
public sealed class ApiPairing(Func<ServerSettings> settings, Action save, Action<string> log, TimeProvider? time = null)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    /// <summary>
    /// After "Don't allow", or a request nobody answered, no new one for this long, twice as long after each further one: a
    /// program cannot keep asking.
    /// </summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan MaxQuiet = TimeSpan.FromMinutes(15);

    /// <summary>After the streamer's answer the program has this long to collect it and connect.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromSeconds(30);

    public const int MaxPaired = 20;

    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private readonly Dictionary<Guid, CancellationTokenSource> _connected = [];
    private Waiting? _waiting;
    private DateTimeOffset _quietUntil = DateTimeOffset.MinValue;
    private int _refused;   // in a row

    private sealed class Waiting(PairingRequest request, byte[] secretHash) : IDisposable
    {
        public PairingRequest Request { get; } = request;
        public byte[] SecretHash { get; } = secretHash;
        public bool? Allowed { get; set; }
        /// <summary>Made when the answer is collected. The program counts as connected only once it uses it.</summary>
        public string? Token { get; set; }
        public ITimer? Timer { get; set; }
        public void Dispose() => Timer?.Dispose();
    }

    /// <summary>Raised from any thread when a request comes, is answered or runs out, and when the list of programs changes.</summary>
    public event Action? Changed;

    /// <summary>The request waiting for the streamer, or null.</summary>
    public PairingRequest? Pending
    {
        get { lock (_gate) return _waiting is { Allowed: null } w ? w.Request : null; }
    }

    /// <summary>Without its hash (a restored backup, secrets that cannot be read) an entry lets nobody in and is not shown.</summary>
    public IReadOnlyList<PairedApp> Paired => [.. settings().Api.Paired.Where(p => p.TokenHash.Length > 0)];

    /// <summary>A new request. Its secret goes to the program that asked, which collects the answer with it.</summary>
    internal (PairingRequest Request, string Secret) Start(string name)
    {
        var secret = ApiToken.Generate();
        PairingRequest request;
        lock (_gate)
        {
            var now = _time.GetUtcNow();
            if (_waiting is { Allowed: false } refused)   // its program never asked for the answer
            {
                refused.Dispose();
                _waiting = null;
            }
            if (_waiting is not null) throw new ApiException(409, "Cuebot is already asking about another program. If you did not start that one, click Don't allow there, then try again.");
            if (now < _quietUntil) throw new ApiException(429, $"Try again in {Math.Ceiling((_quietUntil - now).TotalSeconds)} seconds.");
            if (Paired.Count >= MaxPaired) throw new ApiException(409, "Too many programs are connected. Remove one on Cuebot's Stream Deck page.");
            request = new PairingRequest(Guid.NewGuid(), name, RandomNumberGenerator.GetInt32(0, 10_000).ToString("0000", CultureInfo.InvariantCulture), now + Lifetime);
            var waiting = new Waiting(request, Hash(secret));
            waiting.Timer = _time.CreateTimer(_ => Expire(waiting), null, Lifetime, Timeout.InfiniteTimeSpan);
            _waiting = waiting;
        }
        log($"{name} asks to connect");
        Changed?.Invoke();
        return (request, secret);
    }

    /// <summary>The streamer's answer, from Cuebot's own window. False when the request is gone.</summary>
    public bool Answer(Guid request, bool allow)
    {
        string name;
        lock (_gate)
        {
            if (_waiting is not { Allowed: null } waiting || waiting.Request.Id != request) return false;
            waiting.Allowed = allow;
            name = waiting.Request.Name;
            waiting.Timer?.Change(Grace, Timeout.InfiniteTimeSpan);   // an answer in the last second still gets through
            if (!allow) BeQuiet();
        }
        log(allow ? $"{name}: allowed to connect" : $"{name}: not allowed to connect");
        Changed?.Invoke();
        return true;
    }

    /// <summary>
    /// What the program gets when it asks for its answer: "waiting", "denied", "expired", or "allowed" with its token.
    /// Asking again gives the same token until it is used: the first reply may have been lost on the way.
    /// </summary>
    internal JsonObject Collect(string? secret)
    {
        lock (_gate)
        {
            if (_waiting is not { } waiting || string.IsNullOrEmpty(secret)
                || !CryptographicOperations.FixedTimeEquals(waiting.SecretHash, Hash(secret))) return State("expired");
            if (waiting.Allowed is null) return State("waiting");
            if (waiting.Allowed == false)
            {
                _waiting = null;
                waiting.Dispose();
                return State("denied");
            }
            var answer = State("allowed");
            answer["token"] = waiting.Token ??= ApiToken.Generate();
            return answer;
        }

        static JsonObject State(string state) => new() { ["state"] = state };
    }

    /// <summary>
    /// For a connection with a paired program's token: a token that ends when the program is removed. Null when the token
    /// is not one. The first use of a new token puts the program on the list.
    /// </summary>
    internal CancellationToken? Connect(string? token)
    {
        if (string.IsNullOrEmpty(token)) return null;
        var hash = Hash(token);
        var added = false;
        CancellationTokenSource? source;
        lock (_gate)
        {
            Guid? found = null;
            foreach (var app in Paired)
                if (Matches(app.TokenHash, hash)) found = app.Id;
            if (found is null && _waiting is { Allowed: true, Token: { } fresh } waiting && CryptographicOperations.FixedTimeEquals(Hash(fresh), hash))
            {
                _waiting = null;
                waiting.Dispose();
                var app = new PairedApp { Name = waiting.Request.Name, PairedAt = _time.GetUtcNow(), TokenHash = Convert.ToHexString(hash) };
                // A new list each time: the settings may be written while this runs.
                settings().Api.Paired = [.. settings().Api.Paired, app];
                _refused = 0;
                save();
                found = app.Id;
                added = true;
            }
            if (found is not { } id) return null;
            if (!_connected.TryGetValue(id, out source)) _connected[id] = source = new CancellationTokenSource();
        }
        if (added) Changed?.Invoke();
        return source.Token;
    }

    /// <summary>Takes the permission back and ends the program's connections.</summary>
    public void Remove(Guid id)
    {
        CancellationTokenSource? source;
        string? name;
        lock (_gate)
        {
            name = Paired.FirstOrDefault(p => p.Id == id)?.Name;
            if (name is null) return;
            settings().Api.Paired = [.. settings().Api.Paired.Where(p => p.Id != id)];
            _connected.Remove(id, out source);
            save();
        }
        // Not disposed: a connection that is just closing may still look at its token.
        source?.Cancel();
        log($"{name}: may no longer connect");
        Changed?.Invoke();
    }

    private void BeQuiet()
    {
        var wait = Quiet * Math.Pow(2, Math.Min(_refused++, 10));
        _quietUntil = _time.GetUtcNow() + (wait < MaxQuiet ? wait : MaxQuiet);
    }

    private void Expire(Waiting waiting)
    {
        lock (_gate)
        {
            if (_waiting != waiting) return;
            _waiting = null;
            waiting.Dispose();
            if (waiting.Allowed is null) BeQuiet();
        }
        Changed?.Invoke();
    }

    private static byte[] Hash(string token) => SHA256.HashData(Encoding.UTF8.GetBytes(token));

    private static bool Matches(string saved, byte[] hash)
    {
        try { return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(saved), hash); }
        catch (FormatException) { return false; }   // servers.json was edited by hand
    }
}
