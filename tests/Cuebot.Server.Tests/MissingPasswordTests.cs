using System.Text.Json.Nodes;
using Cuebot.Core.Logging;
using Cuebot.Core.Storage;
using Cuebot.Server.StreamerBot;

namespace Cuebot.Server.Tests;

/// <summary>
/// A WebSocket server that asks for a password it does not have (it cannot be read right now, or the settings came from
/// another computer) refuses what needs it. It never answers everyone.
/// </summary>
public sealed class MissingPasswordTests : IDisposable
{
    private const string Password = "hunter2-hunter2";
    private static readonly Locked Protector = new();
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "cuebot-nopassword-" + Guid.NewGuid().ToString("N"));

    private sealed class Locked : ISecretKeyProtector
    {
        public bool IsLocked;
        private byte[]? _key;
        public string Name => "test";
        public byte[]? Load(string folder) => IsLocked ? throw new SecretKeyUnavailableException("locked") : _key;
        public void Save(string folder, byte[] key) => _key = key;
    }

    static MissingPasswordTests()
    {
        var before = SecretStore.ProtectorFor;
        SecretStore.ProtectorFor = folder => folder.Contains("cuebot-nopassword-", StringComparison.Ordinal) ? Protector : before(folder);
    }

    public MissingPasswordTests()
    {
        Directory.CreateDirectory(_dir);
        Protector.IsLocked = false;
        using var log = new AppLog();
        using var file = new JsonFile<ServerSettings>(FilePath, log);
        file.Value.Version = ServerSettings.CurrentVersion;
        file.Value.WebSocket = new StreamerBotWebSocketSettings { Enabled = true, Port = 0, AuthenticationEnabled = true, Password = Password };
        file.SaveNow();
        SecretStore.ResetCache(_dir);
    }

    public void Dispose()
    {
        SecretStore.ResetCache(_dir);
        Directory.Delete(_dir, recursive: true);
    }

    private string FilePath => Path.Combine(_dir, "servers.json");

    private static string? S(JsonNode? node) => node?.GetValue<string>();

    private static async Task RefusesAsync(ServerManager manager, bool enforced)
    {
        await using var client = await WsClient.ConnectAsync(manager.WebSocket.Port);
        var hello = await client.NextAsync(m => S(m["request"]) == "Hello");
        Assert.NotNull(hello["authentication"]);
        Assert.Equal("error", S((await client.RequestAsync("DoAction", new { action = new { name = "Web" } }))["status"]));
        Assert.Equal("error", S((await client.RequestAsync("SendMessage", new { platform = "twitch", message = "x" }))["status"]));
        // "" is not the password of a server that has none.
        var answer = StreamerBotAuth.Compute("", S(hello["authentication"]!["salt"])!, S(hello["authentication"]!["challenge"])!);
        Assert.Equal("error", S((await client.RequestAsync("Authenticate", new { authentication = answer }))["status"]));
        Assert.Equal("error", S((await client.RequestAsync("DoAction", new { action = new { name = "Web" } }))["status"]));
        Assert.Equal(enforced ? "error" : "ok", S((await client.RequestAsync("GetActions"))["status"]));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task An_empty_password_with_authentication_on_refuses_instead_of_letting_everyone_in(bool enforce)
    {
        await using var bot = new TestBot();
        bot.AddAction("Web");
        var settings = new StreamerBotWebSocketSettings { Enabled = true, Port = 0, AuthenticationEnabled = true, EnforceAuthentication = enforce };
        await using var server = new StreamerBotWebSocketServer(settings, bot.Manager.Requests);
        await server.StartAsync(System.Net.IPAddress.Loopback);
        await using var client = await WsClient.ConnectAsync(server.Port);
        await client.NextAsync(m => S(m["request"]) == "Hello");
        Assert.Equal("error", S((await client.RequestAsync("DoAction", new { action = new { name = "Web" } }))["status"]));
        Assert.Equal(enforce ? "error" : "ok", S((await client.RequestAsync("GetActions"))["status"]));
        Assert.Empty(bot.Runs);
        Assert.Equal(enforce ? 0 : 1, await server.BroadcastCustomAsync("hello", json: false));   // events, too
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_password_that_cannot_be_read_right_now_is_kept_and_nobody_gets_in(bool enforce)
    {
        Protector.IsLocked = true;
        await using var bot = new TestBot();
        bot.AddAction("Web");
        using (var file = new JsonFile<ServerSettings>(FilePath, bot.Log))
        {
            file.Value.WebSocket.EnforceAuthentication = enforce;
            await using var manager = new ServerManager(file, bot.Services);
            await manager.StartAsync();
            Assert.True(manager.WebSocketPasswordLocked);
            Assert.False(manager.WebSocketPasswordReplaced);
            Assert.False(manager.WebSocketIsOpen);
            await RefusesAsync(manager, enforce);
            Assert.Empty(bot.Runs);
            Assert.Contains(bot.Log.Recent(), e => e.Level == LogLevel.Warning && e.Message.Contains("password cannot be read right now", StringComparison.Ordinal));
            Assert.False(manager.RequireWebSocketPassword());
            Assert.Equal("", manager.Settings.WebSocket.Password);   // none that stands in for the real one
            file.SaveNow();
        }
        Protector.IsLocked = false;
        SecretStore.ResetCache(_dir);
        using var again = new JsonFile<ServerSettings>(FilePath, bot.Log);
        Assert.Equal(Password, again.Value.WebSocket.Password);
    }

    [Fact]
    public async Task A_password_typed_while_locked_works_until_Cuebot_closes()
    {
        Protector.IsLocked = true;
        await using var bot = new TestBot();
        using var file = new JsonFile<ServerSettings>(FilePath, bot.Log);
        await using var manager = new ServerManager(file, bot.Services);
        await manager.StartAsync();
        manager.Settings.WebSocket.Password = "typed";
        Assert.False(manager.WebSocketPasswordLocked);
        await using var client = await WsClient.ConnectAsync(manager.WebSocket.Port);
        var hello = await client.NextAsync(m => S(m["request"]) == "Hello");
        var answer = StreamerBotAuth.Compute("typed", S(hello["authentication"]!["salt"])!, S(hello["authentication"]!["challenge"])!);
        Assert.Equal("ok", S((await client.RequestAsync("Authenticate", new { authentication = answer }))["status"]));
    }

    [Fact]
    public async Task A_password_that_is_gone_is_replaced_stored_and_told_but_never_logged()
    {
        File.Delete(Path.Combine(_dir, SecretStore.FileName));   // the settings came from another computer
        await using var bot = new TestBot();
        bot.AddAction("Web");
        string made;
        using (var file = new JsonFile<ServerSettings>(FilePath, bot.Log))
        {
            Assert.Equal("", file.Value.WebSocket.Password);
            await using var manager = new ServerManager(file, bot.Services);
            await manager.StartAsync();
            made = manager.Settings.WebSocket.Password;
            Assert.Equal(24, made.Length);
            Assert.True(manager.WebSocketPasswordReplaced);
            Assert.False(manager.WebSocketPasswordLocked);
            await RefusesAsync(manager, enforced: true);
            Assert.Contains(bot.Log.Recent(), e => e.Level == LogLevel.Warning && e.Message.Contains("a new one was made", StringComparison.Ordinal));
            Assert.DoesNotContain(bot.Log.Recent(), e => e.Message.Contains(made, StringComparison.Ordinal));
        }
        SecretStore.ResetCache(_dir);
        using var again = new JsonFile<ServerSettings>(FilePath, bot.Log);
        Assert.Equal(made, again.Value.WebSocket.Password);
        Assert.DoesNotContain(made, File.ReadAllText(FilePath), StringComparison.Ordinal);
        Assert.True(again.Value.WebSocket.AuthenticationEnabled);
    }

    [Fact]
    public async Task Switching_the_server_on_while_locked_leaves_nobody_in()
    {
        using (var log = new AppLog())
        using (var file = new JsonFile<ServerSettings>(FilePath, log))
        {
            file.Value.WebSocket.Enabled = false;
            file.Value.WebSocket.AuthenticationEnabled = false;
            file.Value.WebSocket.Password = "";
            file.Value.Api.Token = "cb_something_stored";
            file.SaveNow();
        }
        SecretStore.ResetCache(_dir);
        Protector.IsLocked = true;
        await using var bot = new TestBot();
        using var locked = new JsonFile<ServerSettings>(FilePath, bot.Log);
        await using var manager = new ServerManager(locked, bot.Services);
        Assert.False(manager.EnableWebSocket());
        Assert.True(manager.Settings.WebSocket.AuthenticationEnabled);
        Assert.False(manager.WebSocketIsOpen);
        Assert.Equal("", manager.Settings.WebSocket.Password);
    }
}
