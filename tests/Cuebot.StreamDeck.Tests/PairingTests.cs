using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Storage;
using Cuebot.Server;
using Cuebot.Server.Api;

namespace Cuebot.StreamDeck.Tests;

/// <summary>Connecting the plugin with a click on Allow, through the real REST API listener.</summary>
public sealed class PairingTests : IAsyncLifetime
{
    private const string Token = "sd-test-token";
    private readonly Harness _h = new();
    private readonly HttpClient _http = new();
    private ServerManager _manager = null!;

    private ApiPairing Pairing => _manager.Pairing;
    private string Url => $"http://127.0.0.1:{_manager.Api.Port}/api/v1/";

    public async Task InitializeAsync()
    {
        _manager = new ServerManager(null, new ServerServices
        {
            Engine = _h.Engine, Profile = _h.Profile, Globals = _h.Globals, Bus = _h.Bus, Log = _h.Log, Registry = _h.Registry, WebSocketRoutes = [_h.Hub],
        });
        _manager.Settings.Api = new ApiServerSettings { Enabled = true, Port = 0, Token = Token };
        await _manager.StartAsync();
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _manager.DisposeAsync();
        await _h.DisposeAsync();
    }

    private async Task<(HttpStatusCode Status, JsonObject Body)> PostAsync(string path, object? body = null, Action<HttpRequestMessage>? change = null)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Url + path)
            { Content = new StringContent(JsonSerializer.Serialize(body ?? new { }), Encoding.UTF8, "application/json") };
        change?.Invoke(request);
        using var response = await _http.SendAsync(request);
        return (response.StatusCode, JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject());
    }

    private async Task<string> AskAsync()
    {
        var (status, body) = await PostAsync("pair");
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(Pairing.Pending!.Number, (string?)body["number"]);
        return (string)body["request"]!;
    }

    private async Task<JsonObject> AnswerAsync(string request) => (await PostAsync("pair/answer", new { request })).Body;

    private async Task<string> PairAsync()
    {
        var request = await AskAsync();
        Assert.True(Pairing.Answer(Pairing.Pending!.Id, allow: true));
        var token = (string)(await AnswerAsync(request))["token"]!;
        using var first = await ConnectAsync(token);   // the first connection puts it on the list
        return token;
    }

    private async Task<ClientWebSocket> ConnectAsync(string token, string route = "streamdeck")
    {
        var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Authorization", "Bearer " + token);
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await socket.ConnectAsync(new Uri($"ws://127.0.0.1:{_manager.Api.Port}/api/v1/{route}"), limit.Token);
        return socket;
    }

    [Fact]
    public async Task Allow_gives_a_token_and_only_its_hash_is_kept()
    {
        var request = await AskAsync();
        Assert.Equal("waiting", (string?)(await AnswerAsync(request))["state"]);
        Assert.Empty(Pairing.Paired);
        Assert.True(Pairing.Answer(Pairing.Pending!.Id, allow: true));
        Assert.Null(Pairing.Pending);

        var answer = await AnswerAsync(request);
        var token = (string)answer["token"]!;
        Assert.Equal("allowed", (string?)answer["state"]);
        Assert.Equal(token, (string?)(await AnswerAsync(request))["token"]);   // the first reply may have been lost
        Assert.Empty(Pairing.Paired);
        using var socket = await ConnectAsync(token);
        Assert.Equal(WebSocketState.Open, socket.State);
        Assert.Equal("expired", (string?)(await AnswerAsync(request))["state"]);
        Assert.Single(Pairing.Paired);
        Assert.DoesNotContain(token, JsonSerializer.Serialize(_manager.Settings, Json.Options));
        Assert.DoesNotContain(token, string.Join('\n', _h.Log.Recent().Select(e => e.Message)));
    }

    [Fact]
    public async Task The_token_opens_the_stream_deck_and_nothing_else()
    {
        var token = await PairAsync();
        foreach (var (method, path) in new[] { ("GET", "status"), ("GET", "actions"), ("POST", "actions/x/run"), ("GET", "streamdeck"), ("GET", "openapi.json"), ("POST", "../../mcp") })
        {
            using var request = new HttpRequestMessage(new HttpMethod(method), Url + path) { Content = method == "POST" ? new StringContent("{}", Encoding.UTF8, "application/json") : null };
            request.Headers.Authorization = new("Bearer", token);
            using var response = await _http.SendAsync(request);
            Assert.True(response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.NotFound, $"{path}: {response.StatusCode}");
            if (path != "../../mcp") Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
        await Assert.ThrowsAsync<WebSocketException>(() => ConnectAsync(token, "remote"));
    }

    [Fact]
    public async Task Remove_ends_the_connection_and_the_token()
    {
        var token = await PairAsync();
        var other = await PairAsync();
        using var socket = await ConnectAsync(token);
        using var staying = await ConnectAsync(other);
        Pairing.Remove(Pairing.Paired[0].Id);

        var buffer = new byte[4096];
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            while ((await socket.ReceiveAsync(buffer, limit.Token)).MessageType != WebSocketMessageType.Close) { }
        }
        catch (WebSocketException) { }
        Assert.False(limit.IsCancellationRequested);
        Assert.Equal(WebSocketState.Open, staying.State);
        await Assert.ThrowsAsync<WebSocketException>(() => ConnectAsync(token));
        using var again = await ConnectAsync(other);
    }

    [Fact]
    public async Task Refusing_ends_it_and_keeps_it_quiet_for_a_moment()
    {
        var request = await AskAsync();
        var second = await PostAsync("pair");
        Assert.Equal(HttpStatusCode.Conflict, second.Status);   // one at a time: nothing changes under the mouse
        Assert.Contains("click Don't allow there", second.Body.ToString().Replace("\\u0027", "'", StringComparison.Ordinal), StringComparison.Ordinal);
        var id = Pairing.Pending!.Id;
        Assert.True(Pairing.Answer(id, allow: false));
        Assert.False(Pairing.Answer(id, allow: true));
        Assert.Equal("denied", (string?)(await AnswerAsync(request))["state"]);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await PostAsync("pair")).Status);
        Assert.Empty(Pairing.Paired);
    }

    [Fact]
    public async Task Another_program_cannot_collect_the_token()
    {
        await AskAsync();
        Pairing.Answer(Pairing.Pending!.Id, allow: true);
        foreach (var guess in new[] { "", "cb_guess", Pairing.Paired.Count.ToString() })
            Assert.Equal("expired", (string?)(await AnswerAsync(guess))["state"]);
        Assert.Equal("expired", (string?)(await PostAsync("pair/answer", new[] { 1 })).Body["state"]);
        Assert.Empty(Pairing.Paired);
    }

    [Theory]
    [InlineData("Origin", "https://evil.example")]
    [InlineData("Origin", "http://localhost:3000")]
    [InlineData("Origin", "null")]
    [InlineData("Sec-Fetch-Site", "same-origin")]
    [InlineData("X-Forwarded-For", "203.0.113.5")]
    [InlineData("CF-Connecting-IP", "203.0.113.5")]
    [InlineData("X-Forwarded-Proto", "https")]
    [InlineData("True-Client-IP", "203.0.113.5")]
    [InlineData("Host", "evil.example")]
    [InlineData("Host", "cuebot.local")]
    public async Task Web_pages_cannot_ask(string header, string value)
    {
        _manager.Settings.AllowedOrigins = ["*"];
        _manager.Settings.AllowLocalFiles = true;
        foreach (var path in new[] { "pair", "pair/answer" })
            Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(path, null, r => r.Headers.TryAddWithoutValidation(header, value))).Status);
        Assert.Null(Pairing.Pending);
    }

    [Fact]
    public async Task Only_a_json_post_asks()
    {
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await PostAsync("pair", null, r => r.Content = new StringContent("{}"))).Status);
        using var get = await _http.GetAsync(Url + "pair");
        Assert.Equal(HttpStatusCode.MethodNotAllowed, get.StatusCode);
        Assert.Null(Pairing.Pending);
    }

    [Fact]
    public async Task Nobody_can_ask_while_the_api_is_off()
    {
        _manager.Settings.Api.Enabled = false;   // the listener still serves MCP
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync("pair")).Status);
    }

    [Fact]
    public async Task Another_computer_cannot_ask()
    {
        var address = Dns.GetHostAddresses(Dns.GetHostName()).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a));
        if (address is null) return;   // no network here
        _manager.Settings.AllowLan = true;
        _manager.Settings.Api.Address = "0.0.0.0";
        await _manager.RestartAsync(ServerKind.Api);
        // The request comes from the network address, and claims to be local.
        using var request = new HttpRequestMessage(HttpMethod.Post, $"http://{address}:{_manager.Api.Port}/api/v1/pair") { Content = new StringContent("{}", Encoding.UTF8, "application/json") };
        request.Headers.Host = "127.0.0.1";
        using var response = await _http.SendAsync(request);
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Null(Pairing.Pending);
    }

    [Fact]
    public void A_request_nobody_answers_goes_away()
    {
        var time = new Clock();
        var settings = new ServerSettings();
        var pairing = new ApiPairing(() => settings, () => { }, _ => { }, time);
        var changes = 0;
        pairing.Changed += () => changes++;
        var (request, secret) = pairing.Start("Test");
        time.Advance(ApiPairing.Lifetime);
        Assert.Null(pairing.Pending);
        Assert.Equal(2, changes);
        Assert.False(pairing.Answer(request.Id, allow: true));
        Assert.Equal("expired", (string?)pairing.Collect(secret)["state"]);
        Assert.Equal(429, Assert.Throws<ApiException>(() => pairing.Start("Test")).Status);
        time.Advance(ApiPairing.Quiet);
        (request, secret) = pairing.Start("Test");

        // Allowed in the last second: there is still time to collect it. Never used: nothing is left behind.
        time.Advance(ApiPairing.Lifetime - TimeSpan.FromSeconds(1));
        Assert.True(pairing.Answer(request.Id, allow: true));
        time.Advance(TimeSpan.FromSeconds(5));
        var token = (string?)pairing.Collect(secret)["token"];
        time.Advance(ApiPairing.Grace);
        Assert.Null(pairing.Connect(token));
        Assert.Empty(pairing.Paired);

        (request, secret) = pairing.Start("Test");
        pairing.Answer(request.Id, allow: true);
        Assert.NotNull(pairing.Connect((string?)pairing.Collect(secret)["token"]));
        time.Advance(ApiPairing.Lifetime);
        Assert.Single(pairing.Paired);
    }

    [Fact]
    public void Each_refusal_in_a_row_doubles_the_pause()
    {
        var time = new Clock();
        var settings = new ServerSettings();
        var pairing = new ApiPairing(() => settings, () => { }, _ => { }, time);
        void Refuse() => pairing.Answer(pairing.Start("Test").Request.Id, allow: false);
        void QuietFor(TimeSpan wait)
        {
            time.Advance(wait - TimeSpan.FromSeconds(1));
            Assert.Equal(429, Assert.Throws<ApiException>(() => pairing.Start("Test")).Status);
            time.Advance(TimeSpan.FromSeconds(1));
        }
        foreach (var seconds in new[] { 30, 60, 120, 240, 480, 900, 900 })
        {
            Refuse();
            QuietFor(TimeSpan.FromSeconds(seconds));
        }

        // A program that was allowed and connected starts again at the short pause.
        var (request, secret) = pairing.Start("Test");
        pairing.Answer(request.Id, allow: true);
        Assert.NotNull(pairing.Connect((string?)pairing.Collect(secret)["token"]));
        Refuse();
        QuietFor(ApiPairing.Quiet);
        pairing.Start("Test");
    }

    [Fact]
    public async Task A_program_without_its_hash_is_not_listed_and_the_hash_is_a_secret()
    {
        await PairAsync();
        Assert.True(Attribute.IsDefined(typeof(PairedApp).GetProperty(nameof(PairedApp.TokenHash))!, typeof(SecretAttribute)));
        _manager.Settings.Api.Paired = [.. _manager.Settings.Api.Paired.Select(p => new PairedApp { Id = p.Id, Name = p.Name })];
        Assert.Empty(Pairing.Paired);
        Assert.Null(Pairing.Connect(""));
        Assert.Null(Pairing.Connect(null));
    }

    private sealed class Clock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 28, 12, 0, 0, TimeSpan.Zero);
        private readonly List<Timer> _timers = [];

        public override DateTimeOffset GetUtcNow() => _now;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = new Timer(this, () => callback(state), _now + dueTime);
            _timers.Add(timer);
            return timer;
        }

        public void Advance(TimeSpan by)
        {
            _now += by;
            foreach (var timer in _timers.Where(t => !t.Done && t.Due <= _now).ToArray()) timer.Fire();
        }

        private sealed class Timer(Clock clock, Action run, DateTimeOffset due) : ITimer
        {
            public DateTimeOffset Due { get; private set; } = due;
            public bool Done { get; private set; }
            public void Fire() { Done = true; run(); }
            public bool Change(TimeSpan dueTime, TimeSpan period) { Due = clock._now + dueTime; return true; }
            public void Dispose() => Done = true;
            public ValueTask DisposeAsync() { Done = true; return default; }
        }
    }
}
