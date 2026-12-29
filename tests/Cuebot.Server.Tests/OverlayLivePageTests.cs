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
    public async Task A_widget_that_was_hidden_loads_again_when_it_shows()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("once.js") + WidgetNode.Runtime("overlay.js"), """
            const show = changes => socket.onmessage({ data: JSON.stringify({ type: "render", items: [], layers: changes }) });
            const frames = () => H.created.filter(e => e.tagName === "IFRAME").length;
            const credits = CUEBOT_OVERLAY.layers[0];
            loaded();
            show([]);
            const first = frames();
            show([{ ...credits, visible: false }]);
            show([{ ...credits, visible: true }]);
            return { first, again: frames() };
            """, """
            globalThis.CUEBOT_OVERLAY = { live: true, widgetPort: 2, layers: [{ id: "credits", visible: true, type: "custom", settings: {} }] };
            globalThis.location = { protocol: "http:", host: "localhost", hostname: "localhost", pathname: "/o/o" };
            globalThis.fetch = () => Promise.resolve({ ok: true, json: () => Promise.resolve({ src: "/w/credits" }) });
            globalThis.WebSocket = class { constructor() { globalThis.socket = this; } };
            document.addEventListener = (_, fn) => { globalThis.loaded = fn; };
            """);
        // A credits roll starts when its widget loads, so an action can start it again this way.
        Assert.Equal((1, 2), ((int)result["first"]!, (int)result["again"]!));
    }

    [Fact]
    public async Task The_designers_own_page_never_takes_the_sound_from_the_stream()
    {
        await using var bot = new TestBot(new ServerSettings { Overlays = new() { Enabled = true, Port = 0, WidgetPort = 0 } });
        var page = bot.Overlays.Create("Main");
        await bot.Manager.StartAsync();
        bot.Manager.EnsureEditorToken();
        using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{bot.Manager.Overlays.Port}") };
        var state = JsonNode.Parse(await http.GetStringAsync($"/design/api/{page.Id}?editor={Uri.EscapeDataString(bot.Manager.Settings.Overlays.EditorToken)}"))!;
        var preview = (string)state["overlay"]!["preview"]!;
        Assert.EndsWith("&preview=1", preview);
        Assert.Contains("\"preview\":true", await http.GetStringAsync(preview));
        Assert.Contains("\"preview\":false", await http.GetStringAsync(preview.Replace("&preview=1", "")));

        Task<WsClient> Connect(string more) => WsClient.ConnectAsync(bot.Manager.Overlays.Port, $"/o/{page.Id}/ws?token={page.Token}&live=1{more}");
        static Task<JsonObject> Audio(WsClient client, bool on) => client.NextAsync(m => (string?)m["type"] == "render" && (bool)m["audio"]! == on);
        await using var designer = await Connect("&preview=1");
        await Audio(designer, true);
        var obs = await Connect("");
        await Audio(obs, true);
        await Audio(designer, false);
        await obs.DisposeAsync();
        await Audio(designer, true);
    }

    private const string PageSetup = """
        globalThis.CUEBOT_OVERLAY = { live: true, preview: true, layers: [{ id: "title", visible: true, type: "text", settings: { text: "default" } },
          { id: "other", visible: true, type: "text", settings: { text: "other" } }] };
        globalThis.location = { protocol: "http:", host: "localhost" };
        globalThis.WebSocket = class { constructor(url) { globalThis.socket = this; globalThis.socketUrl = url; } };
        document.addEventListener = (_, fn) => { globalThis.loaded = fn; };
        """;

    [NodeFact]
    public async Task Layers_stay_on_screen_while_Cuebot_is_away_and_only_temporary_items_go()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("once.js") + WidgetNode.Runtime("overlay.js"), """
            const stage = document.getElementById("cuebot-stage");
            const show = (layers, items) => socket.onmessage({ data: JSON.stringify({ type: "render", audio: true, items, layers }) });
            const title = CUEBOT_OVERLAY.layers[0];
            const texts = () => stage.children.map(b => (b.dataset.item ? b : b.inner).children[0].textContent);
            const item = { id: "once", elapsed: 0, duration: 60, item: { kind: "Text", content: "once", enter: "none", exit: "none" } };
            loaded();
            show([{ ...title, visible: false }], [item]);
            const before = texts(), other = stage.children[0];
            socket.onclose();
            const away = texts(), same = stage.children[0] === other;
            H.advance(1000);
            show([], [item]);
            return { before, away, same, back: texts(), kept: stage.children[0] === other, url: socketUrl };
            """, PageSetup);
        Assert.Equal("[\"other\",\"once\"]", result["before"]!.ToJsonString());
        Assert.Equal("[\"other\"]", result["away"]!.ToJsonString());
        Assert.True((bool)result["same"]! && (bool)result["kept"]!);
        Assert.Equal(["default", "once", "other"], result["back"]!.AsArray().Select(t => (string)t!).Order());
        Assert.EndsWith("&live=1&preview=1", (string?)result["url"]);
    }

    [NodeFact]
    public async Task A_live_hide_plays_the_exit_animation_and_showing_again_stops_it()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("once.js") + WidgetNode.Runtime("overlay.js"), """
            const stage = document.getElementById("cuebot-stage");
            const show = layers => socket.onmessage({ data: JSON.stringify({ type: "render", audio: true, items: [], layers }) });
            const title = CUEBOT_OVERLAY.layers[0] = { ...CUEBOT_OVERLAY.layers[0], exit: { name: "fadeOut", duration: 2 } };
            const count = () => stage.children.length;
            loaded();
            show([]);
            const animation = () => stage.children.find(b => b.dataset.layer === "title")?.style.animation;
            show([{ ...title, visible: false }]);
            const leaving = [count(), animation()];
            H.advance(1000);
            show([{ ...title, visible: false }]);   // another change on the overlay does not start it again
            H.advance(1000);
            const gone = count();
            show([]);
            show([{ ...title, visible: false }]);
            H.advance(1000);
            show([]);
            H.advance(5000);
            return { leaving, gone, again: count() };
            """, PageSetup);
        Assert.Equal("[2,\"cuebot-fadeOut 2s both\"]", result["leaving"]!.ToJsonString());
        Assert.Equal((1, 2), ((int)result["gone"]!, (int)result["again"]!));
    }

    [NodeFact]
    public async Task The_saved_design_shows_when_the_page_never_reaches_Cuebot()
    {
        var result = await WidgetNode.RunAsync(WidgetNode.Runtime("once.js") + WidgetNode.Runtime("overlay.js"), """
            const stage = document.getElementById("cuebot-stage");
            loaded();
            const waiting = stage.children.length;
            socket.onclose();
            const alone = stage.children.length;
            H.advance(1000);
            const hidden = { ...CUEBOT_OVERLAY.layers[0], visible: false };
            socket.onmessage({ data: JSON.stringify({ type: "render", audio: true, items: [], layers: [hidden] }) });
            return { waiting, alone, live: stage.children.length };
            """, PageSetup);
        Assert.Equal((0, 2, 1), ((int)result["waiting"]!, (int)result["alone"]!, (int)result["live"]!));
    }

    [NodeFact]
    public async Task Once_only_loads_web_addresses_and_own_files()
    {
        var actual = await WidgetNode.RunAsync(WidgetNode.Runtime("once.js"), """
            const contents = ["HTTPS://example.invalid/a.png", "http://example.invalid/a.png", "/assets/a.png", "javascript:alert(1)", "//example.invalid/a.png"];
            return { urls: contents.map((content, i) => {
              const stage = H.element("div");
              cuebotItems(stage, [{ id: "item" + i, elapsed: 0, duration: 6, item: { kind: "Image", content,
                x: 0, y: 0, enter: "none", exit: "none", volume: 0, start: 0, seconds: 5 } }], false, () => {});
              return stage.children[0].children[0].src;
            }) };
            """, "globalThis.location = { origin: 'http://localhost' };");
        Assert.Equal(["https://example.invalid/a.png", "http://example.invalid/a.png", "/assets/a.png", "", ""],
            actual["urls"]!.AsArray().Select(u => (string?)u));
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
