using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json.Nodes;
using Cuebot.Core.Storage;
using Cuebot.Server.StreamerBot;

namespace Cuebot.Server.Tests;

/// <summary>
/// Pages whose Origin is "null" (local files, and sandboxed frames on any website) cannot use the servers unless the user
/// allows local files, and then only with the password.
/// </summary>
public sealed class LocalFileOriginTests
{
    private const string Password = "hunter2";

    private static string? S(JsonNode? node) => node?.GetValue<string>();

    private static async Task<TestBot> BotAsync(bool allowLocalFiles = false, string password = "", params string[] allowed)
    {
        var bot = new TestBot(new ServerSettings
        {
            AllowLocalFiles = allowLocalFiles,
            AllowedOrigins = [.. allowed],
            WebSocket = new StreamerBotWebSocketSettings { Enabled = true, Port = 0, Password = password },
            Http = new HttpServerSettings { Enabled = true, Port = 0 },
            SpeakerBot = new SpeakerBotSettings { WebSocketEnabled = true, WebSocketPort = 0 },
        });
        await bot.Manager.StartAsync();
        bot.AddAction("Web");
        return bot;
    }

    private static HttpClient Http(TestBot bot) => new() { BaseAddress = new Uri($"http://127.0.0.1:{bot.Manager.Http.Port}") };

    private static HttpRequestMessage DoAction(string? origin, string contentType)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/DoAction")
        {
            Content = new StringContent("""{"action":{"name":"Web"}}""", Encoding.UTF8, contentType),
        };
        if (origin is not null) request.Headers.Add("Origin", origin);
        return request;
    }

    [Theory]
    [InlineData("null", false)]
    [InlineData("file://", false)]
    [InlineData("http://absolute", false)]
    [InlineData("null", true)]   // allowed, but there is no password to ask for
    public async Task WebSocket_refuses_local_files_and_says_why_once(string origin, bool allowLocalFiles)
    {
        await using var bot = await BotAsync(allowLocalFiles);
        for (var i = 0; i < 2; i++)
            await Assert.ThrowsAnyAsync<WebSocketException>(() => WsClient.ConnectAsync(bot.Manager.WebSocket.Port, origin: origin));
        Assert.Single(bot.Log.Recent(), e => e.Message.Contains("Refused a page opened from a file"));
        Assert.Empty(bot.Runs);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("file://")]
    [InlineData("http://absolute")]
    public async Task Allowed_local_files_need_the_password_for_everything_even_with_authentication_off(string origin)
    {
        await using var bot = await BotAsync(allowLocalFiles: true, Password);
        await using var client = await WsClient.ConnectAsync(bot.Manager.WebSocket.Port, origin: origin);
        var hello = await client.NextAsync(m => S(m["request"]) == "Hello");
        var salt = S(hello["authentication"]!["salt"])!;
        var challenge = S(hello["authentication"]!["challenge"])!;

        Assert.Equal("error", S((await client.RequestAsync("DoAction", new { action = new { name = "Web" } }))["status"]));
        Assert.Equal("error", S((await client.RequestAsync("SendMessage", new { message = "x" }))["status"]));
        Assert.Equal("error", S((await client.RequestAsync("GetGlobals"))["status"]));
        Assert.Equal("error", S((await client.RequestAsync("Subscribe", new { events = new { Chat = new[] { "*" } } }))["status"]));
        Assert.Equal(0, await bot.Manager.WebSocket.BroadcastCustomAsync("secret", json: false));
        Assert.Empty(bot.Runs);
        Assert.Empty(bot.Sender.Sent);

        Assert.Equal("error", S((await client.RequestAsync("Authenticate", new { authentication = StreamerBotAuth.Compute("wrong", salt, challenge) }))["status"]));
        Assert.Equal("ok", S((await client.RequestAsync("Authenticate", new { authentication = StreamerBotAuth.Compute(Password, salt, challenge) }))["status"]));
        Assert.Equal("ok", S((await client.RequestAsync("DoAction", new { action = new { name = "Web" } }))["status"]));
        await bot.WaitForRunAsync("Web");
        Assert.Equal(1, await bot.Manager.WebSocket.BroadcastCustomAsync("hello", json: false));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("http://127.0.0.1:7474")]
    [InlineData("http://localhost:3000")]
    public async Task Apps_and_loopback_pages_connect_as_before(string? origin)
    {
        await using var bot = await BotAsync(password: Password);   // a password, but authentication off
        await using var client = await WsClient.ConnectAsync(bot.Manager.WebSocket.Port, origin: origin);
        var hello = await client.NextAsync(m => S(m["request"]) == "Hello");
        Assert.Null(hello["authentication"]);
        Assert.Equal("ok", S((await client.RequestAsync("DoAction", new { action = new { name = "Web" } }))["status"]));
        await bot.WaitForRunAsync("Web");
    }

    [Theory]
    [InlineData("")]
    [InlineData(Password)]
    public async Task Listed_websites_read_freely_but_need_the_password_to_run_actions(string password)
    {
        await using var bot = await BotAsync(false, password, "https://overlays.example");
        await using var client = await WsClient.ConnectAsync(bot.Manager.WebSocket.Port, origin: "https://overlays.example");
        var hello = await client.NextAsync(m => S(m["request"]) == "Hello");
        Assert.Equal("ok", S((await client.RequestAsync("GetActions"))["status"]));
        Assert.Equal("error", S((await client.RequestAsync("DoAction", new { action = new { name = "Web" } }))["status"]));
        Assert.Empty(bot.Runs);
        if (password.Length == 0)
        {
            Assert.Null(hello["authentication"]);
            return;
        }
        var answer = StreamerBotAuth.Compute(password, S(hello["authentication"]!["salt"])!, S(hello["authentication"]!["challenge"])!);
        await client.RequestAsync("Authenticate", new { authentication = answer });
        Assert.Equal("ok", S((await client.RequestAsync("DoAction", new { action = new { name = "Web" } }))["status"]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Speaker_bot_and_custom_servers_follow_the_setting(bool allowLocalFiles)
    {
        await using var bot = await BotAsync(allowLocalFiles);
        var custom = new CustomWebSocketServerDefinition { Port = 0 };
        bot.Manager.Settings.CustomServers.Add(custom);
        await bot.Manager.CustomServers.StartAsync(custom);
        foreach (var port in new[] { bot.Manager.SpeakerBotWebSocket!.Port, bot.Manager.CustomServers.Port(custom.Id) })
        {
            if (allowLocalFiles)
            {
                await using var client = await WsClient.ConnectAsync(port, origin: "null");
                Assert.Equal(WebSocketState.Open, client.State);
            }
            else
            {
                await Assert.ThrowsAnyAsync<WebSocketException>(() => WsClient.ConnectAsync(port, origin: "null"));
            }
            await using var app = await WsClient.ConnectAsync(port);
            Assert.Equal(WebSocketState.Open, app.State);
        }
    }

    [Theory]
    [InlineData("text/plain", false)]
    [InlineData("application/json", false)]
    [InlineData("text/plain", true)]   // the HTTP API has no password, so the setting does not open it
    [InlineData("application/json", true)]
    public async Task Http_DoAction_from_a_null_origin_is_refused(string contentType, bool allowLocalFiles)
    {
        await using var bot = await BotAsync(allowLocalFiles, Password);
        using var http = Http(bot);
        using var response = await http.SendAsync(DoAction("null", contentType));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
        Assert.Empty(bot.Runs);
    }

    [Theory]
    [InlineData("text/plain")]
    [InlineData("application/x-www-form-urlencoded")]
    [InlineData("multipart/form-data")]
    public async Task Pages_need_a_json_content_type_to_change_something_over_http_and_scripts_do_not(string contentType)
    {
        await using var bot = await BotAsync();
        using var http = Http(bot);
        using var response = await http.SendAsync(DoAction("http://localhost:8080", contentType));
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        foreach (var name in new[] { "ExecuteCodeTrigger", "ClearCredits", "ClearFirstWordsCache" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/" + name) { Content = new StringContent("{}", Encoding.UTF8, contentType) };
            request.Headers.Add("Origin", "http://localhost:8080");
            using var other = await http.SendAsync(request);
            Assert.Equal(HttpStatusCode.UnsupportedMediaType, other.StatusCode);
        }
        using var untyped = new ByteArrayContent("""{"action":{"name":"Web"}}"""u8.ToArray());
        using var page = new HttpRequestMessage(HttpMethod.Post, "/api/DoAction") { Content = untyped };
        page.Headers.Add("Origin", "http://localhost:8080");
        using var none = await http.SendAsync(page);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, none.StatusCode);
        Assert.Empty(bot.Runs);

        // No Origin: not a page (curl -d, a button box), so nothing a website could send.
        using var script = await http.SendAsync(DoAction(null, contentType));
        Assert.Equal(HttpStatusCode.NoContent, script.StatusCode);
        await bot.WaitForRunAsync("Web");

        using var json = await http.SendAsync(DoAction("http://localhost:8080", "application/json"));   // StringContent adds charset=utf-8
        Assert.Equal(HttpStatusCode.NoContent, json.StatusCode);
        await bot.WaitForRunAsync("Web");
    }

    [Fact]
    public async Task Http_preflights_and_reads_from_a_null_origin_are_refused()
    {
        await using var bot = await BotAsync(allowLocalFiles: true);
        using var http = Http(bot);
        using var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/DoAction");
        preflight.Headers.Add("Origin", "null");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "content-type");
        using var denied = await http.SendAsync(preflight);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        Assert.False(denied.Headers.Contains("Access-Control-Allow-Origin"));

        using var read = new HttpRequestMessage(HttpMethod.Get, "/api/GetGlobals");
        read.Headers.Add("Origin", "null");
        using var refused = await http.SendAsync(read);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
    }

    [Fact]
    public async Task Http_reads_for_a_rebound_name_are_refused()
    {
        await using var bot = await BotAsync();
        using var http = Http(bot);
        using var read = new HttpRequestMessage(HttpMethod.Get, "/api/GetGlobals") { Headers = { Host = "evil.example:7474" } };
        using var refused = await http.SendAsync(read);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        using var local = await http.GetAsync("/api/GetGlobals");
        Assert.Equal(HttpStatusCode.OK, local.StatusCode);
    }

    [Theory]
    [InlineData(false, HttpStatusCode.Forbidden)]
    [InlineData(true, HttpStatusCode.OK)]
    public async Task Rest_api_follows_the_setting_and_still_needs_its_token(bool allowLocalFiles, HttpStatusCode expected)
    {
        await using var host = await ApiHost.StartAsync();
        host.Bot.Manager.Settings.AllowLocalFiles = allowLocalFiles;
        using var request = new HttpRequestMessage(HttpMethod.Get, "/api/v1/status");
        request.Headers.Add("Origin", "null");
        using var response = await host.Http.SendAsync(request);
        Assert.Equal(expected, response.StatusCode);

        using var anonymous = new HttpClient();
        using var withoutToken = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{host.Port}/api/v1/status");
        withoutToken.Headers.Add("Origin", "null");
        using var denied = await anonymous.SendAsync(withoutToken);
        Assert.Equal(allowLocalFiles ? HttpStatusCode.Unauthorized : HttpStatusCode.Forbidden, denied.StatusCode);
    }

    [Fact]
    public async Task Existing_settings_load_with_the_safe_default_and_keep_their_servers_as_they_were()
    {
        var dir = Path.Combine(Path.GetTempPath(), "cuebot-local-files-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var path = Path.Combine(dir, "servers.json");
            File.WriteAllText(path, """{"version":3,"allowedOrigins":["https://a.example"],"webSocket":{"enabled":true,"port":8099},"http":{"enabled":true}}""");
            await using var bot = new TestBot();
            using var file = new JsonFile<ServerSettings>(path, bot.Log);
            var manager = new ServerManager(file, bot.Services);

            Assert.False(manager.Settings.AllowLocalFiles);
            Assert.True(manager.Settings.WebSocket.Enabled);
            Assert.Equal(8099, manager.Settings.WebSocket.Port);
            Assert.False(manager.Settings.WebSocket.AuthenticationEnabled);
            Assert.Equal("", manager.Settings.WebSocket.Password);
            Assert.Equal(["https://a.example"], manager.Settings.AllowedOrigins);
            Assert.True(manager.WebSocketIsOpen);

            Assert.False(manager.EnableWebSocket());   // already on: nothing changes
            Assert.False(manager.Settings.WebSocket.AuthenticationEnabled);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public async Task A_newly_enabled_server_gets_a_password_that_is_not_logged()
    {
        await using var bot = new TestBot();
        var settings = bot.Manager.Settings.WebSocket;
        settings.Port = 0;
        Assert.True(bot.Manager.EnableWebSocket());
        Assert.True(settings.Enabled);
        Assert.True(settings.AuthenticationEnabled);
        Assert.True(settings.EnforceAuthentication);
        Assert.Equal(24, settings.Password.Length);
        Assert.NotEqual(settings.Password, StreamerBotAuth.NewPassword());
        Assert.False(bot.Manager.WebSocketIsOpen);
        await bot.Manager.StartAsync();
        await using var client = await WsClient.ConnectAsync(bot.Manager.WebSocket.Port);
        Assert.Equal("error", S((await client.RequestAsync("GetActions"))["status"]));
        Assert.DoesNotContain(bot.Log.Recent(), e => e.Message.Contains(settings.Password));
    }

    [Fact]
    public async Task Switching_a_running_server_off_and_on_or_keeping_an_own_password_changes_nothing()
    {
        await using var bot = await BotAsync();
        var settings = bot.Manager.Settings.WebSocket;
        settings.Enabled = false;                  // unticked, not applied
        Assert.False(bot.Manager.EnableWebSocket());
        Assert.Equal("", settings.Password);
        Assert.False(settings.AuthenticationEnabled);

        await using var own = new TestBot();
        own.Manager.Settings.WebSocket.Password = "mine";   // authentication switched off on purpose
        Assert.False(own.Manager.EnableWebSocket());
        Assert.False(own.Manager.Settings.WebSocket.AuthenticationEnabled);
        Assert.False(own.Manager.RequireWebSocketPassword());
        Assert.Equal("mine", own.Manager.Settings.WebSocket.Password);
        Assert.True(own.Manager.Settings.WebSocket.AuthenticationEnabled);
    }
}
