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
        var design = Wheel.Sample() with { Seconds = 60, Tick = true, Chime = true, Refund = true, Fallback = Guid.NewGuid() };
        design.Prizes[0] = design.Prizes[0] with { Name = "<em>%user%</em>" };
        foreach (var mode in new[] { "save", "test", "simulate" })
        {
            using var response = await http.PostAsJsonAsync(editor, new { mode, name = "Gifts", design });
            var answer = await response.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonObject>();
            if (mode == "test") Assert.InRange((int)answer!["winner"]!, 0, 3);
            if (mode == "simulate") Assert.Equal(1000, answer!["wins"]!.AsArray().Sum(n => (int)n!));
            Assert.False(wheels.Status(id).Spinning);
            Assert.True(wheels.Status(id).Design.Refund);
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

    [Fact]
    public async Task A_wheel_that_cannot_be_read_does_not_keep_the_overlay_off_the_stream()
    {
        await using var bot = new TestBot(new ServerSettings { Overlays = new() { Enabled = true, Port = 0, WidgetPort = 0 } },
            new() { WheelPaths = _paths });
        var page = bot.Overlays.Create("Main");
        var good = bot.Widgets.AddBuiltIn(page.Id, "wheel")!;
        foreach (var broken in new[] { "{\"prizes\":7}", "{\"prizes\":[]}" })
            bot.Elements.Update(bot.Widgets.AddBuiltIn(page.Id, "wheel")!.ElementId!.Value, e => e.Settings["wheel"] = JsonNode.Parse(broken));
        await bot.Manager.StartAsync();
        await using var client = await WsClient.ConnectAsync(bot.Manager.Overlays.Port, $"/o/{page.Id}/ws?token={page.Token}&live=1");
        Assert.Equal([good.Id.ToString()], (await client.NextAsync())["wheels"]!.AsObject().Select(w => w.Key));
        Assert.Single((await client.NextAsync(m => (string?)m["type"] == "render"))["wheels"]!.AsObject());
    }

    [Fact]
    public async Task The_editor_names_an_unsure_prize_and_ticks_it_off_and_pages_cannot_settle_a_spin()
    {
        await using var bot = new TestBot(new ServerSettings { Overlays = new() { Enabled = true, Port = 0, WidgetPort = 0 } },
            new() { WheelPaths = _paths });
        var page = bot.Overlays.Create("Main");
        var layer = bot.Widgets.AddBuiltIn(page.Id, "wheel")!;
        var wheels = bot.Services.Wheels!;
        var id = layer.ElementId!.Value;
        wheels.Save(id, "Gifts", Wheel.Sample() with { Seconds = 1, Fallback = Guid.NewGuid() });
        await bot.Manager.StartAsync();
        bot.Manager.EnsureEditorToken();
        var port = bot.Manager.Overlays.Port;
        await using var client = await WsClient.ConnectAsync(port, $"/o/{page.Id}/ws?token={page.Token}&live=1");
        var ticket = wheels.SpinWheel(id, new("Twitch", "7", "<b>%user%</b>"));
        foreach (var type in new[] { "landed", "wheel-landed", "cuebot-wheel" })
            await client.SendRawAsync(new JsonObject { ["type"] = type, ["spin"] = ticket.Id.ToString(), ["winner"] = 2, ["layer"] = layer.Id.ToString() }.ToJsonString());
        Assert.False(ticket.Completion.IsCompleted);
        var prize = (await ticket.Completion.WaitAsync(TimeSpan.FromSeconds(5)))!.Prize;
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{port}") };
        http.DefaultRequestHeaders.Add("Origin", $"http://127.0.0.1:{port}");
        var url = $"/edit/api/{page.Id}/{layer.Id}/wheel?editor={bot.Manager.Settings.Overlays.EditorToken}";
        JsonArray checks;
        do checks = (await http.GetFromJsonAsync<JsonObject>(url))!["checks"]!.AsArray();
        while (checks.Count == 0 && ticket.Completion.IsCompleted);
        Assert.Equal((prize, "<b>%user%</b>", ticket.Id.ToString()), ((string?)checks[0]!["prize"], (string?)checks[0]!["viewer"], (string?)checks[0]!["spin"]));
        using var refused = await http.PostAsJsonAsync(url, new { mode = "give", spin = ticket.Id });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, refused.StatusCode);
        using var done = await http.PostAsJsonAsync(url, new { mode = "done", spin = ticket.Id });
        Assert.Empty((await done.EnsureSuccessStatusCode().Content.ReadFromJsonAsync<JsonObject>())!["checks"]!.AsArray());
    }

    public void Dispose() => Directory.Delete(_paths.Root, true);
}
