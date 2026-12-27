using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Actions;
using Cuebot.Core.Overlays;

namespace Cuebot.Server.Tests;

public sealed class OverlayLivePageTests
{
    [Fact]
    public async Task Two_sources_and_a_late_joiner_share_state_with_one_audio_owner()
    {
        await using var bot = new TestBot(new ServerSettings { Overlays = new() { Enabled = true, Port = 0, WidgetPort = 0 } });
        var page = bot.Overlays.Create("Main");
        var title = OverlayLayerTypes.NewStatic("text", page);
        bot.Overlays.Update(page.Id, o => o.Layers.Add(title));
        await bot.Manager.StartAsync();
        var server = bot.Manager.Overlays;
        Task<WsClient> Connect() => WsClient.ConnectAsync(server.Port, $"/o/{page.Id}/ws?token={page.Token}&live=1");
        static Task<JsonObject> Render(WsClient client, Func<JsonObject, bool> match) =>
            client.NextAsync(m => (string?)m["type"] == "render" && match(m));
        var first = await Connect();
        Assert.Equal("hello", (string?)(await first.NextAsync())["type"]);
        await Render(first, m => (bool)m["audio"]!);
        await using var second = await Connect();
        await Render(second, m => !(bool)m["audio"]!);
        var live = bot.OverlayLive;
        live.Change(new ParameterValues(new Dictionary<string, string>
        {
            ["layer"] = OverlayLive.Target(page.Id, title.Id, title.Name), ["mode"] = "Hide",
        }), bot.OverlayAssets);
        var show = new ShowOnceStep(live, bot.Overlays, bot.OverlayAssets);
        var before = bot.SessionData.Recents().ToJsonString();
        var (id, finished) = live.Show(ParameterValues.From(show.Parameters, new Dictionary<string, string>
        {
            ["overlay"] = page.Id.ToString(), ["kind"] = "Sound", ["media"] = "https://example.invalid/a.wav", ["seconds"] = "0",
        }), bot.OverlayAssets);
        await using var late = await Connect();
        foreach (var client in new[] { first, second, late })
        {
            var state = await Render(client, m => m["items"]!.AsArray().Count == 1);
            Assert.False((bool)state["layers"]![0]!["visible"]!);
            Assert.Equal(id.ToString(), (string?)state["items"]![0]!["id"]);
            Assert.DoesNotContain(page.Token, state.ToJsonString());
        }
        await first.SendRawAsync(JsonSerializer.Serialize(new { type = "mediaLength", id, seconds = 50 }));
        await Render(second, m => (double?)m["items"]!.AsArray().FirstOrDefault()?["duration"] == 50);
        await first.DisposeAsync();
        await Render(second, m => (bool)m["audio"]!);
        live.Stop(page.Id, id);
        await Render(late, m => m["items"]!.AsArray().Count == 0);
        Assert.Equal("Stopped", await finished);
        Assert.Equal(before, bot.SessionData.Recents().ToJsonString());
    }

    [NodeFact]
    public async Task A_hidden_layer_is_never_mounted_on_reload_and_later_changes_are_plain_text()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("once.js") + WidgetNode.Runtime("overlay.js"), """
            const stage = document.getElementById("cuebot-stage");
            const show = changes => socket.onmessage({ data: JSON.stringify({ type: "render", items: [], layers: changes }) });
            const title = CUEBOT_OVERLAY.layers[0];
            show([{ ...title, visible: false }]);
            loaded();
            const hidden = stage.children.length;
            show([{ ...title, settings: { text: "<b>%user%</b>" } }]);
            const text = stage.children[0].inner.children[0].textContent;
            show([]);
            const reset = stage.children[0].inner.children[0].textContent;
            show([{ ...title, visible: false }]);
            return { hidden, text, reset, end: stage.children.length };
            """, """
            globalThis.CUEBOT_OVERLAY = { live: true, layers: [{ id: "title", visible: true, type: "text", settings: { text: "default" } }] };
            globalThis.location = { protocol: "http:", host: "localhost" };
            globalThis.WebSocket = class { constructor() { globalThis.socket = this; } };
            document.addEventListener = (_, fn) => { globalThis.loaded = fn; };
            """);
        Assert.Equal(0, (int)result["hidden"]!);
        Assert.Equal("<b>%user%</b>", (string?)result["text"]);
        Assert.Equal("default", (string?)result["reset"]);
        Assert.Equal(0, (int)result["end"]!);
    }

    [NodeFact]
    public async Task Once_draws_plain_text_seeks_late_media_and_cleans_up()
    {
        var actual = await WidgetNode.RunAsync(WidgetNode.Runtime("once.js"), """
            const stage = H.element("div"), reports = [];
            const state = (kind, content) => ({ id: kind, elapsed: 2, duration: 6, item: {
              kind, content, percent: true, x: 50, y: 25, width: 320, height: 200, enter: "fadeIn",
              exit: "fadeOut", volume: 40, start: 1, seconds: 0 } });
            const items = [state("Text", "<img onerror=bad>%user%"), state("Image", "/assets/a.png"),
              state("Video", "https://example.invalid/v"), state("Sound", "/assets/a.wav"),
              state("YouTube", "abcdefghijk")];
            cuebotItems(stage, items, false, m => reports.push(m));
            const [text, image, video, sound, youtube] = stage.children.map(b => b.children[0]);
            video.duration = 8;
            video.dispatch("loadedmetadata");
            const muted = sound.muted;
            cuebotItems(stage, items, true, m => reports.push(m));
            const count = stage.children.length;
            H.advance(3000);
            const exit = stage.children[0].style.animation;
            H.advance(1000);
            return { count, label: text.textContent, left: text.parentNode.style.left, url: image.src,
              seek: video.currentTime, volume: video.volume, muted, audible: !sound.muted, src: youtube.src,
              exit, reports, remaining: stage.children.length };
            """, "globalThis.location = { origin: 'http://localhost' };");
        Assert.Equal(5, (int)actual["count"]!);
        Assert.Equal("<img onerror=bad>%user%", (string?)actual["label"]);
        Assert.Equal("50%", (string?)actual["left"]);
        Assert.Equal("/assets/a.png", (string?)actual["url"]);
        Assert.Equal(3, (double)actual["seek"]!);
        Assert.Equal(.4, (double)actual["volume"]!);
        Assert.True((bool)actual["muted"]! && (bool)actual["audible"]!);
        Assert.StartsWith("https://www.youtube.com/embed/abcdefghijk?", (string?)actual["src"]);
        Assert.StartsWith("cuebot-fadeOut", (string?)actual["exit"]);
        Assert.Equal(8, (int)Assert.Single(actual["reports"]!.AsArray())!["seconds"]!);
        Assert.Equal(0, (int)actual["remaining"]!);
    }
}
