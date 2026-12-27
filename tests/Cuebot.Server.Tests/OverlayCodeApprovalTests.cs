using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;

namespace Cuebot.Server.Tests;

/// <summary>Imported code nobody approved leaves the server only as text for the editor, on every route.</summary>
public sealed class OverlayCodeApprovalTests : IAsyncLifetime
{
    private const string Marker = "importedCodeMarker";
    private TestBot _bot = null!;
    private HttpClient _http = null!;
    private HttpClient _frames = null!;
    private Overlay _overlay = null!;
    private OverlayLayer _layer = null!;
    private string _origin = "";

    public async Task InitializeAsync()
    {
        _bot = new TestBot(new ServerSettings { Overlays = new OverlayServerSettings { Enabled = true, Port = 0, WidgetPort = 0 } });
        _overlay = _bot.Overlays.Create("Main", 1280, 720);
        _layer = _bot.Widgets.AddCustomWidget(_overlay.Id, "Own", new WidgetCode($"<p>{Marker}</p>", "p{}", $"{Marker}()", "{}", $$"""{"x":"{{Marker}}"}"""), null, needsApproval: true)!;
        await _bot.Manager.StartAsync();
        _bot.Manager.EnsureEditorToken();
        _origin = $"http://127.0.0.1:{_bot.Manager.Overlays.Port}";
        _http = new HttpClient { BaseAddress = new Uri(_origin) };
        _frames = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{_bot.Manager.Overlays.WidgetPort}") };
    }

    public async Task DisposeAsync()
    {
        _frames.Dispose();
        _http.Dispose();
        await _bot.DisposeAsync();
    }

    private string Auth => "editor=" + Uri.EscapeDataString(_bot.Manager.Settings.Overlays.EditorToken);
    private string Token => "token=" + Uri.EscapeDataString(_overlay.Token);
    private string Api => $"/edit/api/{_overlay.Id}/{_layer.Id}";
    private string Frame => $"/w/{_overlay.Id}/{_layer.Id}?key={Overlays.OverlayWidgetHost.FrameKey(_overlay.Token, _layer.Id)}";

    private async Task<(HttpStatusCode Status, string Text)> Post(string path, JsonObject body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json") };
        request.Headers.Add("Origin", _origin);
        using var response = await _http.SendAsync(request);
        return (response.StatusCode, await response.Content.ReadAsStringAsync());
    }

    private async Task<JsonNode> Json(string path) => JsonNode.Parse(await _http.GetStringAsync(path))!;

    private async Task<bool> Runs()
    {
        using var frame = await _frames.GetAsync(Frame);
        var text = await frame.Content.ReadAsStringAsync();
        var page = await _http.GetStringAsync($"/o/{_overlay.Id}?{Token}");
        var layers = await _http.GetStringAsync($"/o/{_overlay.Id}/layers?{Token}");
        var layer = await _http.GetStringAsync($"/o/{_overlay.Id}/l/{_layer.Id}?{Token}");
        var locked = frame.StatusCode == HttpStatusCode.NotFound;
        // Every route agrees, and none of them carries any of the code while it waits.
        Assert.Equal((locked, locked, locked), (page.Contains("needsApproval", StringComparison.Ordinal), layers.Contains("needsApproval", StringComparison.Ordinal), layer.Contains("needsApproval", StringComparison.Ordinal)));
        Assert.Equal(!locked, layer.Contains("\"src\"", StringComparison.Ordinal));
        if (locked) Assert.All(new[] { text, page, layers, layer }, t => Assert.DoesNotContain(Marker, t));
        return !locked;
    }

    private async Task ApproveAsync() =>
        Assert.Equal(HttpStatusCode.OK, (await Post($"{Api}/approve?{Auth}", new JsonObject { ["hash"] = (await Json($"{Api}?{Auth}"))["hash"]!.GetValue<string>() })).Status);

    [Fact]
    public async Task Code_that_waits_is_served_nowhere_until_the_streamer_approves_what_they_read()
    {
        Assert.True(_layer.Visible);
        Assert.False(await Runs());
        var (status, text) = await Post($"{Api}/preview?{Auth}", new JsonObject { ["html"] = Marker });
        Assert.Equal(HttpStatusCode.Conflict, status);
        Assert.DoesNotContain("/p/", text);

        // The editor gets it as text, with what the approval has to stand for.
        var code = await Json($"{Api}?{Auth}");
        Assert.True(code["needsApproval"]!.GetValue<bool>());
        Assert.Equal($"{Marker}()", code["js"]!.GetValue<string>());
        foreach (var hash in new[] { "", "0000" })
            Assert.Equal(HttpStatusCode.Conflict, (await Post($"{Api}/approve?{Auth}", new JsonObject { ["hash"] = hash })).Status);
        Assert.False(await Runs());

        await using var client = await WsClient.ConnectAsync(_bot.Manager.Overlays.Port, $"/o/{_overlay.Id}/ws?{Token}");
        await client.NextAsync(m => m["type"]?.GetValue<string>() == "hello");
        await ApproveAsync();
        Assert.Equal("reload", (await client.NextAsync(m => m["type"]?.GetValue<string>() == "command"))["command"]!.GetValue<string>());
        Assert.True(await Runs());
        var doc = JsonNode.Parse((await Post($"{Api}/preview?{Auth}", new JsonObject { ["html"] = "draft" })).Text)!;
        Assert.Contains(Marker, await _frames.GetStringAsync(doc["src"]!.GetValue<string>()));
        Assert.Null((await Json($"{Api}?{Auth}"))["needsApproval"]);
    }

    [Fact]
    public async Task An_open_review_does_not_approve_a_subsequent_save()
    {
        var reviewed = await Json($"{Api}?{Auth}");
        Assert.Equal(HttpStatusCode.OK, (await Post($"{Api}?{Auth}", new JsonObject { ["html"] = "Second version" })).Status);
        var old = new JsonObject { ["hash"] = reviewed["hash"]!.GetValue<string>() };
        Assert.Equal(HttpStatusCode.Conflict, (await Post($"{Api}/approve?{Auth}", old)).Status);
        Assert.False(await Runs());
    }

    [Fact]
    public async Task Only_the_editor_can_approve()
    {
        var hash = (await Json($"{Api}?{Auth}"))["hash"]!.GetValue<string>();
        Assert.Equal(HttpStatusCode.NotFound, (await Post($"{Api}/approve?{Token}", new JsonObject { ["hash"] = hash })).Status);
        using var foreign = new HttpRequestMessage(HttpMethod.Post, $"{Api}/approve?{Auth}") { Content = new StringContent($$"""{"hash":"{{hash}}"}""") };
        foreign.Headers.Add("Origin", "https://evil.example");
        using var refused = await _http.SendAsync(foreign);
        Assert.Equal(HttpStatusCode.Forbidden, refused.StatusCode);
        using var link = await _http.GetAsync($"{Api}/approve?{Auth}&hash={hash}");
        Assert.Equal(HttpStatusCode.NotFound, link.StatusCode);
        Assert.False(await Runs());
    }

    [Fact]
    public async Task Changed_imported_code_needs_approval_after_any_save()
    {
        var mine = new JsonObject { ["html"] = $"<i>{Marker}</i>", ["fields"] = "{}", ["data"] = "{}" };
        Assert.Equal(HttpStatusCode.OK, (await Post($"{Api}?{Auth}", mine)).Status);
        Assert.False(await Runs());
        await ApproveAsync();
        mine["html"] = $"<u>{Marker}</u>";
        Assert.Equal(HttpStatusCode.OK, (await Post($"{Api}?{Auth}", mine)).Status);
        Assert.False(await Runs());
        await ApproveAsync();
        Assert.True(await Runs());
        Assert.Contains("<u>", await _frames.GetStringAsync(Frame));

        _bot.WidgetCode.Write(_layer.ElementId!.Value, new WidgetCode(Marker, "", "", "{}", "{}"));
        Assert.False(await Runs());
    }

    [Fact]
    public async Task An_alert_box_with_code_that_waits_opens_in_the_code_editor()
    {
        _bot.Elements.Update(_layer.ElementId!.Value, e => e.Settings["builtIn"] = BuiltInWidgets.AlertBoxKind);
        Assert.Contains("/runtime/editor.js", await _http.GetStringAsync($"/edit/{_overlay.Id}/{_layer.Id}?{Auth}"));
        await ApproveAsync();
        Assert.Contains("/runtime/alerts.js", await _http.GetStringAsync($"/edit/{_overlay.Id}/{_layer.Id}?{Auth}"));
    }

    [Fact]
    public async Task The_designer_names_the_layer_and_cannot_take_the_lock_off()
    {
        var path = $"/design/api/{_overlay.Id}?{Auth}";
        var state = await Json(path);
        Assert.Equal(_layer.Id.ToString("D"), Assert.Single(state["needsApproval"]!.AsArray())!.GetValue<string>());
        Assert.DoesNotContain(Marker, state.ToJsonString());

        // The page saves without the mark, shows the layer, and adds a copy of it, as its Duplicate button does.
        var layer = state["overlay"]!["layers"]![0]!.DeepClone().AsObject();
        layer.Remove("codeNeedsApproval");
        var copy = layer.DeepClone().AsObject();
        copy["id"] = Guid.NewGuid().ToString("D");
        var (status, text) = await Post(path, new JsonObject { ["layers"] = new JsonArray(layer, copy) });
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(2, JsonNode.Parse(text)!["needsApproval"]!.AsArray().Count);
        Assert.All(_bot.Overlays.Get(_overlay.Id)!.Layers, l => Assert.True(l.CodeNeedsApproval));
        // Also when the library item lost its review: the mark of the layer it replaces still counts.
        _bot.Elements.Update(_layer.ElementId!.Value, e => e.Review = null);
        await Post(path, new JsonObject { ["layers"] = new JsonArray(layer.DeepClone()) });
        Assert.False(await Runs());
    }

    [Fact]
    public async Task Widgets_made_in_Cuebot_get_the_same_answers_as_before()
    {
        var own = _bot.Widgets.AddCustomWidget(_overlay.Id, "Mine", new WidgetCode("<p>mine</p>", "", "", "{}", "{}"))!;
        var config = JsonNode.Parse(await _http.GetStringAsync($"/o/{_overlay.Id}/layers?{Token}"))!.AsArray().Single(l => l!["id"]!.GetValue<string>() == own.Id.ToString("D"))!;
        Assert.Equal(["id", "name", "type", "x", "y", "width", "height", "opacity", "rotation", "visible", "enter", "exit", "settings"], config.AsObject().Select(p => p.Key));
        Assert.Equal(["fieldData", "widgetDuration", "src"], (await Json($"/o/{_overlay.Id}/l/{own.Id}?{Token}")).AsObject().Select(p => p.Key));
        Assert.Equal(["name", "html", "css", "js", "fields", "data", "cssOverride"], (await Json($"/edit/api/{_overlay.Id}/{own.Id}?{Auth}")).AsObject().Select(p => p.Key));
    }
}
