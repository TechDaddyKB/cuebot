using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Events;
using Cuebot.Core.Overlays.Widgets;
using Cuebot.Core.Overlays.Wheels;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;

namespace Cuebot.Server.Overlays;

/// <summary>
/// The web widget editor on the overlay server's main port, opened with the editor token (not an overlay link):
/// <list type="bullet">
/// <item><c>GET /edit/{overlayId}/{layerId}</c>: the editor page (settings form from FIELDS, code panes, CSS override,
/// preview and per-platform Emulate); for Cuebot's alert box the alert designer instead, unless <c>?code=1</c>.</item>
/// <item><c>GET|POST /edit/api/{overlayId}/{layerId}</c>: the widget's code, or saving it (which reloads its overlays).</item>
/// <item><c>POST .../approve</c> <c>{hash}</c>: the streamer read imported code and lets exactly that code run.</item>
/// <item><c>POST .../preview</c>: a draft document for the preview, served briefly from the widget port at <c>/p/{id}</c>;
/// refused while the layer's code waits for approval.</item>
/// <item><c>POST .../request</c>: the preview's SE_API requests.</item>
/// <item><c>POST /edit/api/emulate</c>: sample events for one platform, converted like real ones but sent nowhere.</item>
/// <item><c>POST /edit/api/assets?name=...</c>: uploads a file for image, video and sound fields.</item>
/// </list>
/// Every POST must come from the editor's own page (same origin).
/// </summary>
internal sealed class OverlayEditor(Func<ServerSettings> settings, ServerServices services)
{
    public const int MaxCodeBytes = WidgetCode.MaxBytes + 1024 * 1024;
    private static readonly TimeSpan DraftLifetime = TimeSpan.FromMinutes(10);
    private const int MaxDrafts = 50;

    private readonly ConcurrentDictionary<string, (string Html, string ReferrerPolicy, DateTimeOffset Expires)> _drafts = new();

    /// <summary>A draft preview document by id, or null when unknown or expired.</summary>
    public (string Html, string ReferrerPolicy)? Draft(string id) =>
        _drafts.TryGetValue(id, out var draft) && draft.Expires > DateTimeOffset.UtcNow ? (draft.Html, draft.ReferrerPolicy) : null;

    public async Task<bool> TryHandleAsync(HttpContext context, string[] segments)
    {
        if (segments is not ["edit", ..]) return false;
        var request = context.Request;
        var response = context.Response;
        if (!Authorized(settings(), request))
        {
            response.StatusCode = StatusCodes.Status404NotFound;
            return true;
        }
        var isPost = HttpMethods.IsPost(request.Method);
        if (isPost && !SameOrigin(request))
        {
            response.StatusCode = StatusCodes.Status403Forbidden;
            return true;
        }
        if (!isPost && !HttpMethods.IsGet(request.Method))
        {
            response.StatusCode = StatusCodes.Status405MethodNotAllowed;
            return true;
        }

        switch (segments)
        {
            // Only widget layers have code to edit; text, image, video and slideshow layers are changed in the designer.
            case ["edit", var o, var l] when !isPost && Find(o, l) is (var overlay, { ElementId: not null } layer):
                await WritePageAsync(context, overlay, layer).ConfigureAwait(false);
                return true;
            case ["edit", "api", "emulate"] when isPost:
                await JsonAsync(context, Emulate(await ReadJsonAsync(context).ConfigureAwait(false))).ConfigureAwait(false);
                return true;
            case ["edit", "api", "assets"] when isPost:
                await UploadAsync(context).ConfigureAwait(false);
                return true;
            case ["edit", "api", var o, var l, "wheel"] when Find(o, l) is (_, { ElementId: { } element })
                && BuiltInWidgets.KindOf(services.Elements?.Get(element)) == "wheel" && services.Wheels is { } wheels:
                await WheelAsync(context, wheels, element, isPost).ConfigureAwait(false);
                return true;
            case ["edit", "api", var o, var l] when Find(o, l) is (var overlay, var layer):
                if (isPost) await SaveAsync(context, layer).ConfigureAwait(false);
                else await JsonAsync(context, CodeJson(layer)).ConfigureAwait(false);
                return true;
            case ["edit", "api", var o, var l, "approve"] when isPost && Find(o, l) is (_, var layer):
                await ApproveAsync(context, layer).ConfigureAwait(false);
                return true;
            case ["edit", "api", var o, var l, "preview"] when isPost && Find(o, l) is (_, var layer):
                await PreviewAsync(context, layer).ConfigureAwait(false);
                return true;
            case ["edit", "api", var o, var l, "request"] when isPost && Find(o, l) is (_, var layer):
                await AnswerAsync(context, layer).ConfigureAwait(false);
                return true;
        }
        response.StatusCode = StatusCodes.Status404NotFound;
        return true;
    }

    /// <summary>Whether the request carries the editor token (<c>?editor=...</c>), compared in constant time.</summary>
    internal static bool Authorized(ServerSettings settings, HttpRequest request)
    {
        var expected = settings.Overlays.EditorToken;
        var candidate = request.Query["editor"].ToString();
        if (expected.Length == 0 || candidate.Length == 0) return false;
        return CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(expected)),
            SHA256.HashData(Encoding.UTF8.GetBytes(candidate)));
    }

    internal static bool SameOrigin(HttpRequest request) =>
        string.Equals(request.Headers.Origin.ToString(), $"{request.Scheme}://{request.Host.Value}", StringComparison.OrdinalIgnoreCase);

    private (Overlay Overlay, OverlayLayer Layer)? Find(string overlayId, string layerId)
    {
        if (!Guid.TryParse(overlayId, out var o) || !Guid.TryParse(layerId, out var l)) return null;
        if (services.Overlays?.Get(o) is not { } overlay || overlay.Layers.FirstOrDefault(x => x.Id == l) is not { } layer) return null;
        return (overlay, layer);
    }

    private async Task WritePageAsync(HttpContext context, Overlay overlay, OverlayLayer layer)
    {
        var config = new JsonObject
        {
            ["overlayId"] = overlay.Id.ToString("D"),
            ["layerId"] = layer.Id.ToString("D"),
            ["name"] = layer.Name,
            ["overlayName"] = overlay.Name,
            ["width"] = layer.Width,
            ["height"] = layer.Height,
            ["editor"] = settings().Overlays.EditorToken,
            ["widgetPort"] = WidgetPort(),
            ["emulate"] = JsonSerializer.SerializeToNode(OverlayEmulator.Kinds),
            ["voices"] = new JsonArray([.. (services.Speaker?.Aliases ?? []).Select(a => (JsonNode)a)]),
        };
        // The alert designer has no place to read code, so code that waits for approval opens in the code editor.
        var alertBox = BuiltInWidgets.IsAlertBox(layer.ElementId is { } id ? services.Elements?.Get(id) : null)
                       && services.Widgets?.MayRun(layer) != false && context.Request.Query["code"] != "1";
        var wheel = layer.ElementId is { } key && BuiltInWidgets.KindOf(services.Elements?.Get(key)) == "wheel" && services.Widgets?.MayRun(layer) != false;
        var page = OverlayServer.Resource(wheel ? "wheel.html" : alertBox ? "alerts.html" : "editor.html")
            .Replace("/*CUEBOT_EDITOR*/{}", OverlayServer.ScriptJson(config), StringComparison.Ordinal)
            .Replace("{{title}}", WebUtility.HtmlEncode(layer.Name), StringComparison.Ordinal);
        context.Response.ContentType = "text/html; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.WriteAsync(page, context.RequestAborted).ConfigureAwait(false);
    }

    private async Task WheelAsync(HttpContext context, WheelService wheels, Guid id, bool post)
    {
        try
        {
            if (post)
            {
                var body = await ReadJsonAsync(context).ConfigureAwait(false);
                var mode = body?["mode"]?.GetValue<string>();
                if (mode == "reset") wheels.ResetOdds(id);
                else if (mode == "cancel") wheels.CancelPending(id);
                else if (mode is "give" or "done")
                {
                    if (!Guid.TryParse(body?["spin"]?.GetValue<string>(), out var spin)) throw new JsonException();
                    if (mode == "give") wheels.GiveAgain(id, spin);
                    else wheels.TickOff(id, spin);
                }
                else
                {
                    var design = body?["design"]?.Deserialize<Wheel>(JsonSerializerOptions.Web) ?? throw new JsonException();
                    design.Validate();
                    if (mode == "test")
                    {
                        // An isolated draw. No event, timer, viewer, charge or change to the live wheel.
                        var winner = design.TestSpin();
                        await JsonAsync(context, new JsonObject { ["winner"] = winner }).ConfigureAwait(false);
                        return;
                    }
                    if (mode == "simulate")
                    {
                        await JsonAsync(context, new JsonObject { ["wins"] = JsonSerializer.SerializeToNode(design.Simulate()) }).ConfigureAwait(false);
                        return;
                    }
                    if (mode != "save") throw new JsonException();
                    var name = body!["name"]?.GetValue<string>()?.Trim() ?? "";
                    var rename = services.Elements?.Get(id)?.Name != name;
                    wheels.Save(id, name, design);
                    if (rename) services.Widgets?.Rename(id, name);
                }
            }
            var status = wheels.Status(id);
            var response = JsonSerializer.SerializeToNode(status, JsonSerializerOptions.Web)!.AsObject();
            response["checks"] = JsonSerializer.SerializeToNode(status.Checks.Select(c =>
                new { spin = c.Result.Id, c.Result.Prize, viewer = c.Result.Actor.UserName, c.At, action = c.Action is not null }), JsonSerializerOptions.Web);
            if (!context.Request.Query.ContainsKey("status"))
                response["actions"] = JsonSerializer.SerializeToNode(services.Engine.Actions.Select(a =>
                    new { a.Id, a.Name, ready = a.Enabled && services.Engine.WhyBlocked(a) is null }), JsonSerializerOptions.Web);
            await JsonAsync(context, response).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or IOException)
        {
            var reason = ex is InvalidOperationException ? ex.Message : "Check the settings and try again.";
            await JsonAsync(context, new JsonObject { ["error"] = reason }, StatusCodes.Status400BadRequest).ConfigureAwait(false);
        }
    }

    /// <summary>Set by the server once the widget port is bound.</summary>
    public Func<int> WidgetPort { get; set; } = () => 0;

    private JsonObject CodeJson(OverlayLayer layer)
    {
        var read = services.Widgets?.Review.Read(layer) ?? new ReviewedCode(WidgetCode.Empty, "", false);
        var code = read.Code;
        var json = new JsonObject
        {
            ["name"] = layer.Name,
            ["html"] = code.Html,
            ["css"] = code.Css,
            ["js"] = code.Js,
            // Older imports may have comments or trailing commas; the editor reads these with JSON.parse.
            ["fields"] = read.NeedsApproval ? code.Fields : WidgetCode.Strict(code.Fields),
            ["data"] = read.NeedsApproval ? code.Data : WidgetCode.Strict(code.Data),
            ["cssOverride"] = code.CssOverride,
        };
        if (read.Hash.Length > 0) json["reviewedWidget"] = true;
        if (read.NeedsApproval)
        {
            json["needsApproval"] = true;
            json["hash"] = read.Hash;
        }
        return json;
    }

    private async Task ApproveAsync(HttpContext context, OverlayLayer layer)
    {
        var json = await ReadJsonAsync(context).ConfigureAwait(false);
        var hash = json?["hash"] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : "";
        if (services.Widgets?.Review.Approve(layer, hash) == true)
        {
            services.Log.Info("Overlays", $"The code of '{layer.Name}' was approved");
            await JsonAsync(context, new JsonObject { ["approved"] = true }).ConfigureAwait(false);
            return;
        }
        await JsonAsync(context, new JsonObject { ["error"] = "The code is not the code you read any more. Load this page again and read it." }, StatusCodes.Status409Conflict)
            .ConfigureAwait(false);
    }

    private static WidgetCode ReadCode(JsonObject? json)
    {
        string Get(string key) => json?[key] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : "";
        return WidgetImport.FromPanes(Get("html"), Get("css"), Get("js"), Get("fields"), Get("data")) with { CssOverride = Get("cssOverride") };
    }

    private async Task SaveAsync(HttpContext context, OverlayLayer layer)
    {
        WidgetCode code;
        try
        {
            code = ReadCode(await ReadJsonAsync(context).ConfigureAwait(false));
        }
        catch (InvalidDataException ex)
        {
            await JsonAsync(context, new JsonObject { ["error"] = ex.Message }, StatusCodes.Status400BadRequest).ConfigureAwait(false);
            return;
        }
        if (layer.ElementId is null || services.Widgets is not { } widgets)
        {
            await JsonAsync(context, new JsonObject { ["error"] = "This layer has no widget code" }, StatusCodes.Status400BadRequest).ConfigureAwait(false);
            return;
        }
        widgets.Review.SaveOwn(layer, code);
        await JsonAsync(context, new JsonObject { ["saved"] = true, ["needsApproval"] = !widgets.MayRun(layer) }).ConfigureAwait(false);
    }

    private async Task PreviewAsync(HttpContext context, OverlayLayer layer)
    {
        var draft = await ReadJsonAsync(context).ConfigureAwait(false);
        var read = services.Widgets?.Review.Read(layer);
        if (read is null || read.NeedsApproval)
        {
            await JsonAsync(context, new JsonObject { ["error"] = "Read and approve the code first", ["needsApproval"] = true }, StatusCodes.Status409Conflict).ConfigureAwait(false);
            return;
        }
        // Only ordinary widgets preview unsaved drafts. Imported widgets preview exactly the approved snapshot.
        await JsonAsync(context, Preview(read.Hash.Length > 0 ? read.Code : ReadCode(draft), layer)).ConfigureAwait(false);
    }

    /// <summary>
    /// <c>{src, fieldData, widgetDuration, session, recents}</c> for a draft (with the real stream totals and recent
    /// alerts, so labels, goals and lists preview with them); the draft id is the only key to it.
    /// </summary>
    private JsonObject Preview(WidgetCode code, OverlayLayer layer)
    {
        var now = DateTimeOffset.UtcNow;
        foreach (var (key, draft) in _drafts)
            if (draft.Expires <= now) _drafts.TryRemove(key, out _);
        while (_drafts.Count >= MaxDrafts && _drafts.Keys.FirstOrDefault() is { } oldest) _drafts.TryRemove(oldest, out _);

        var id = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var element = layer.ElementId is { } elementId ? services.Elements?.Get(elementId) : null;
        var policy = OverlayWidgetHost.ReferrerPolicy(element);
        _drafts[id] = (OverlayWidgetHost.Document(code, policy), policy, now + DraftLifetime);
        var json = OverlayWidgetHost.Settings(code, BuiltInWidgets.IsAlertBox(element));
        json["src"] = "/p/" + id;
        json["session"] = services.SessionData?.Snapshot() ?? new JsonObject();
        json["recents"] = services.SessionData?.Recents() ?? new JsonArray();
        json["polls"] = services.Polls?.Snapshot() ?? new JsonArray();
        json["giveaway"] = services.Giveaways?.Snapshot();
        json["media"] = services.Media?.Snapshot();
        json["queue"] = services.ViewerQueue?.Snapshot();
        json["currency"] = OverlayServer.Currency(services.Spending?.Settings.Currency);
        // As overlay pages get it in their hello: muted and paused alerts are muted and paused in the preview too.
        json["alerts"] = services.AlertQueue?.Snapshot() ?? new JsonObject { ["paused"] = false, ["muted"] = false };
        return json;
    }

    private JsonObject Emulate(JsonObject? json)
    {
        var platform = json?["platform"]?.GetValue<string>() ?? "";
        var kind = json?["kind"]?.GetValue<string>() ?? "";
        var messages = new JsonArray();
        if (OverlayEmulator.Create(platform, kind) is { } e && services.OverlayBridge is { } bridge)
        {
            foreach (var (listener, data) in bridge.Convert(e))
                messages.Add(new JsonObject { ["listener"] = listener, ["event"] = data?.DeepClone() });
        }
        return new JsonObject { ["messages"] = messages };
    }

    private async Task AnswerAsync(HttpContext context, OverlayLayer layer)
    {
        var json = await ReadJsonAsync(context).ConfigureAwait(false);
        try
        {
            var result = await OverlayWidgetHost.AnswerAsync(json?["request"]?.GetValue<string>() ?? "", json?["data"] as JsonObject, layer, services)
                .ConfigureAwait(false);
            await JsonAsync(context, new JsonObject { ["result"] = result }).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or FormatException)
        {
            await JsonAsync(context, new JsonObject { ["error"] = ex.Message }).ConfigureAwait(false);
        }
    }

    private async Task UploadAsync(HttpContext context)
    {
        if (services.OverlayAssets is not { } assets)
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            return;
        }
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = AssetStore.MaxBytes;
        try
        {
            var name = await assets.AddAsync(context.Request.Body, context.Request.Query["name"].ToString(), context.RequestAborted).ConfigureAwait(false);
            await JsonAsync(context, new JsonObject { ["url"] = "/assets/" + name }).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException)
        {
            await JsonAsync(context, new JsonObject { ["error"] = ex.Message }, StatusCodes.Status400BadRequest).ConfigureAwait(false);
        }
    }

    internal static async Task<JsonObject?> ReadJsonAsync(HttpContext context)
    {
        if (context.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit) limit.MaxRequestBodySize = MaxCodeBytes;
        try
        {
            return await JsonNode.ParseAsync(context.Request.Body, cancellationToken: context.RequestAborted).ConfigureAwait(false) as JsonObject;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    internal static async Task JsonAsync(HttpContext context, JsonObject json, int status = StatusCodes.Status200OK)
    {
        context.Response.StatusCode = status;
        context.Response.ContentType = "application/json; charset=utf-8";
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.WriteAsync(json.ToJsonString(), context.RequestAborted).ConfigureAwait(false);
    }
}
