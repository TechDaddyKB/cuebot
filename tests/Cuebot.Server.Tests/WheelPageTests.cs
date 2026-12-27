using System.Net.Http.Json;
using System.Text.Json.Nodes;
using Cuebot.Core;
using Cuebot.Core.Overlays.Wheels;

namespace Cuebot.Server.Tests;

public sealed class WheelPageTests : IDisposable
{
    private readonly AppPaths _paths = new(Directory.CreateTempSubdirectory().FullName);

    [Fact]
    public async Task Test_draws_are_private_and_live_pages_rejoin_the_same_spin_with_one_sound_owner()
    {
        await using var bot = new TestBot(new ServerSettings { Overlays = new() { Enabled = true, Port = 0, WidgetPort = 0 } },
            new() { WheelPaths = _paths });
        var page = bot.Overlays.Create("Main");
        var other = bot.Overlays.Create("Without a wheel");
        var layer = bot.Widgets.AddBuiltIn(page.Id, "wheel")!;
        var wheels = bot.Services.Wheels!;
        var id = layer.ElementId!.Value;
        await bot.Manager.StartAsync();
        bot.Manager.EnsureEditorToken();
        var port = bot.Manager.Overlays.Port;
        await using (var plain = await WsClient.ConnectAsync(port, $"/o/{other.Id}/ws?token={other.Token}&live=1"))
            Assert.False((await plain.NextAsync()).ContainsKey("wheels"));
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
        http.DefaultRequestHeaders.Add("Origin", $"http://127.0.0.1:{port}");
        var route = $"/edit/api/{page.Id}/{layer.Id}/wheel?editor=";
        using var forbidden = await http.GetAsync(route + page.Token);
        Assert.Equal(System.Net.HttpStatusCode.NotFound, forbidden.StatusCode);
        var editor = route + bot.Manager.Settings.Overlays.EditorToken;
        var design = Wheel.Sample() with { Seconds = 60, Tick = true, Chime = true, Fallback = Guid.NewGuid() };
        design.Prizes[0] = design.Prizes[0] with { Name = "<em>%user%</em>" };
        foreach (var mode in new[] { "save", "test", "simulate" })
        {
            using var response = await http.PostAsJsonAsync(editor, new { mode, name = "Gifts", design });
            var answer = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonObject>();
            if (mode == "test") Assert.InRange((int)answer!["winner"]!, 0, 3);
            if (mode == "simulate") Assert.Equal(1000, answer!["wins"]!.AsArray().Sum(n => (int)n!));
            Assert.False(wheels.Status(id).Spinning);
        }
        Task<WsClient> Connect() => WsClient.ConnectAsync(port, $"/o/{page.Id}/ws?token={page.Token}&live=1");
        JsonNode View(JsonObject message) => message["wheels"]![layer.Id.ToString()]!;
        await using var first = await Connect();
        Assert.Null(View(await first.NextAsync())["spin"]);
        var ticket = wheels.SpinWheel(id, new("Twitch", "7", "Private"));
        var live = View(await first.NextAsync(m => (string?)m["type"] == "render" && View(m)["spin"] is not null));
        Assert.Equal(ticket.Id.ToString(), (string?)live["spin"]);
        Assert.True((bool)live["audio"]!);
        await using var second = await Connect();
        var hello = View(await second.NextAsync());
        Assert.Equal((int)live["winner"]!, (int)hello["winner"]!);
        Assert.InRange((double)hello["remaining"]!, 1, (double)live["remaining"]!);
        Assert.False((bool)View(await second.NextAsync(m => (string?)m["type"] == "render"))["audio"]!);
        Assert.Equal("<em>%user%</em>", (string?)hello["prizes"]![0]!["name"]);
        Assert.DoesNotContain("Private", hello.ToJsonString());
        Assert.DoesNotContain(design.Fallback.ToString()!, hello.ToJsonString());
        Assert.Empty(bot.Runs);
    }

    public void Dispose() => Directory.Delete(_paths.Root, true);
}
