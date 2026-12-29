using System.Collections.Concurrent;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Cuebot.Core.Overlays;
using Cuebot.Core.Overlays.Widgets;

namespace Cuebot.Server.Overlays;

/// <summary>
/// The server side of StreamElements-compatible widgets: each layer's widget document (panes with field placeholders
/// filled in, plus jQuery and Cuebot's <c>se-widget.js</c> shim) and the answers to the <c>SE_API</c> requests widgets make
/// through their overlay page (<c>store_get</c>, <c>store_set</c>, <c>counter_get</c>, <c>sanitize</c>, <c>cheer_filter</c>,
/// and Cuebot's own <c>cuebot_tts</c> for its alert box).
/// </summary>
internal static partial class OverlayWidgetHost
{
    /// <summary>jQuery, which StreamElements preloads for widgets; Cuebot ships it (unmodified 3.7.1), so widgets work offline.</summary>
    public const string JQueryUrl = "/runtime/jquery-3.7.1.min.js";

    private const string DurationKey = "duration";

    /// <summary>
    /// The page config entry for one layer (position, size and look; the document is fetched separately). A layer whose
    /// code waits for approval says so, and the page leaves it empty.
    /// </summary>
    public static JsonObject LayerConfig(OverlayLayer layer, WidgetLibrary? widgets)
    {
        var config = LayerConfig(layer);
        if (widgets?.MayRun(layer) == false) config["needsApproval"] = true;
        return config;
    }

    private static JsonObject LayerConfig(OverlayLayer layer) => new()
    {
        ["id"] = layer.Id.ToString("D"),
        ["name"] = layer.Name,
        ["type"] = layer.Type,
        ["x"] = layer.X,
        ["y"] = layer.Y,
        ["width"] = layer.Width,
        ["height"] = layer.Height,
        ["opacity"] = layer.Opacity,
        ["rotation"] = layer.Rotation,
        ["visible"] = layer.Visible,
        ["enter"] = new JsonObject { ["name"] = layer.Enter.Name, [DurationKey] = layer.Enter.Duration },
        ["exit"] = new JsonObject { ["name"] = layer.Exit.Name, [DurationKey] = layer.Exit.Duration },
        // Static layers are drawn by the page from these; widget layers get their settings from the widget itself.
        ["settings"] = OverlayLayerTypes.Static.Contains(layer.Type) ? layer.Settings?.DeepClone() : null,
    };

    /// <summary>
    /// <c>{fieldData, widgetDuration}</c>: the widget's settings and its queue hold in seconds. Cuebot's alert box
    /// (<paramref name="alertBox"/>) releases the queue itself when an alert ends, so its hold is at least its longest
    /// "Show for" plus the exit animation: a long alert is not cut short by the next one.
    /// </summary>
    public static JsonObject Settings(WidgetCode code, bool alertBox = false)
    {
        var fieldData = code.FieldData();
        var hold = WidgetCode.WidgetDuration(fieldData);
        if (alertBox) hold = Math.Max(hold, LongestAlert(fieldData["alerts"]) + AlertSlackSeconds);
        return new JsonObject { ["fieldData"] = fieldData, ["widgetDuration"] = hold };
    }

    /// <summary>Time beyond "Show for" that an alert box alert needs: the enter and exit animations, with room to spare.</summary>
    internal const double AlertSlackSeconds = 5;

    /// <summary>The longest "Show for" (seconds) of the alert box's designs and their variations; 0 when there are none.</summary>
    internal static double LongestAlert(JsonNode? alerts)
    {
        if (alerts is JsonValue text && text.TryGetValue<string>(out var json)) alerts = WidgetCode.ParseObject(json);
        double longest = 0;
        if (alerts?["types"] is not JsonObject types) return longest;
        foreach (var (_, type) in types)
        {
            longest = Math.Max(longest, Seconds(type?["design"]?[DurationKey]));
            if (type?["variations"] is JsonArray variations)
                foreach (var variation in variations) longest = Math.Max(longest, Seconds(variation?["design"]?[DurationKey]));
        }
        return longest;

        static double Seconds(JsonNode? node) =>
            node is JsonValue v && double.TryParse(v.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) && d > 0 ? d : 0;
    }

    /// <summary>
    /// The key that opens one layer's widget document on the widget port: HMAC-SHA256 of the layer id with the overlay's
    /// token, so it cannot be turned back into the token and opens nothing else. Changes when the overlay gets a new link.
    /// </summary>
    public static string FrameKey(string overlayToken, Guid layerId)
    {
        var mac = System.Security.Cryptography.HMACSHA256.HashData(System.Text.Encoding.UTF8.GetBytes(overlayToken),
            System.Text.Encoding.UTF8.GetBytes(layerId.ToString("D")));
        return Convert.ToBase64String(mac, 0, 24).Replace('+', '-').Replace('/', '_');
    }

    private const string NoReferrer = "no-referrer";

    /// <summary>
    /// The referrer policy of a layer's widget document. YouTube's player rules ask the page around the player to say who it
    /// is, so the media request player sends its origin (only that: never the path or the key). Every other widget sends nothing.
    /// </summary>
    public static string ReferrerPolicy(OverlayElement? element) =>
        BuiltInWidgets.KindOf(element) == "media" ? "strict-origin-when-cross-origin" : NoReferrer;

    /// <summary>
    /// The widget document: panes with field placeholders filled in, after jQuery and Cuebot's SE_API shim. Streamlabs
    /// code (<see cref="StreamlabsWidget"/>) also gets <c>sl-widget.js</c>; a Streamlabs alert box's HTML and JS are
    /// handed to it to run once per alert with that alert's tokens. Callers ask <see cref="LayerCodeReview"/> first.
    /// </summary>
    public static string Document(WidgetCode code, string referrerPolicy = NoReferrer)
    {
        var fieldData = code.FieldData();
        var streamlabs = StreamlabsWidget.IsStreamlabs(fieldData);
        var alertBox = streamlabs && fieldData[StreamlabsWidget.TypeField]?.ToString() == "alertbox";
        var html = WidgetFields.Substitute(code.Html, fieldData);
        var js = WidgetFields.Substitute(code.Js, fieldData);
        var runtime = streamlabs ? "<script src=\"/runtime/sl-widget.js\"></script>" : "";
        // JSON strings escape <, > and &, so the code cannot close the script it is carried in.
        var body = alertBox
            ? $"<script>window.__slAlertHtml = {JsonSerializer.Serialize(html)}; window.__slAlertJs = {JsonSerializer.Serialize(js)};</script>"
            : $"{html}\n<script>\n{js}\n</script>";
        return $"""
            <!doctype html>
            <html>
            <head>
            <meta charset="utf-8">
            <meta name="referrer" content="{referrerPolicy}">
            <script src="{JQueryUrl}"></script>
            <script src="/runtime/se-widget.js"></script>
            {runtime}
            <style>
            html, body {"{"} margin: 0; padding: 0; width: 100%; height: 100%; background: transparent; overflow: hidden; {"}"}
            </style>
            <style>
            {WidgetFields.Substitute(code.Css, fieldData)}
            </style>
            <style id="cuebot-override">
            {WidgetFields.Substitute(code.CssOverride, fieldData)}
            </style>
            </head>
            <body>
            {body}
            </body>
            </html>
            """;
    }

    /// <summary>The alert box asks Cuebot's speech to read an alert (<c>{text, alias}</c>).</summary>
    public const string TtsRequest = "cuebot_tts";

    /// <summary>
    /// The media request player reports <c>{action: "ended", id}</c> when a video finishes (or is cut short), and
    /// <c>{action: "failed", id}</c> when YouTube will not play it (refunded).
    /// </summary>
    public const string MediaRequest = "cuebot_media";

    /// <summary>
    /// The media player's "ended": the next request starts. Only Cuebot's media request player may send it (any other
    /// widget gets an error), and only for the video playing, so several players (OBS and a browser) move on once.
    /// </summary>
    private static JsonNode? Media(JsonObject? data, OverlayLayer? layer, ServerServices services)
    {
        if (BuiltInWidgets.KindOf(layer?.ElementId is { } id ? services.Elements?.Get(id) : null) != "media")
            throw new ArgumentException("Only Cuebot's media request player can do that");
        var action = data?["action"] is JsonValue a && a.TryGetValue<string>(out var s) ? s : "";
        var itemId = data?["id"] is JsonValue v && v.TryGetValue<string>(out var i) ? i : "";
        return action switch
        {
            "ended" => new JsonObject { ["moved"] = services.Media?.Ended(itemId) ?? false },
            "failed" => new JsonObject { ["moved"] = services.Media?.Failed(itemId) ?? false },
            _ => throw new ArgumentException($"Unknown media action '{action}'"),
        };
    }

    /// <summary>How long an alert id is remembered as spoken.</summary>
    internal static readonly TimeSpan SpokenMemory = TimeSpan.FromMinutes(2);

    private static readonly ConcurrentDictionary<string, DateTimeOffset> Spoken = new(StringComparer.Ordinal);

    /// <summary>True for an empty id, or one not spoken in the last <see cref="SpokenMemory"/> (which it now is).</summary>
    private static bool FirstTimeSpoken(string id)
    {
        if (id.Length == 0) return true;
        var now = DateTimeOffset.UtcNow;
        foreach (var (key, at) in Spoken)
            if (now - at > SpokenMemory) Spoken.TryRemove(key, out _);
        return Spoken.TryAdd(id, now);
    }

    /// <summary>Longest alert text spoken; the rest is cut.</summary>
    public const int MaxTtsLength = 500;

    /// <summary>
    /// Answers one widget request from <paramref name="layer"/>; returns the result, or throws
    /// <see cref="ArgumentException"/> for an unknown or malformed request (the page passes the message back to the
    /// widget as a rejected promise).
    /// </summary>
    public static async Task<JsonNode?> AnswerAsync(string request, JsonObject? data, OverlayLayer? layer, ServerServices services)
    {
        if (request == TtsRequest) return await SpeakAsync(data, layer, services).ConfigureAwait(false);
        if (request == MediaRequest) return Media(data, layer, services);
        if (request == "counter_get") return await CounterAsync(data, services).ConfigureAwait(false);
        return Answer(request, data, services);
    }

    /// <summary>
    /// SE_API.counters.get (<c>{id, count}</c>, plus <c>{counter, value}</c>): a numeric Cuebot global of that name (Cuebot's own counters) wins; otherwise, with a
    /// StreamElements JWT set, the real StreamElements chatbot counter; else 0.
    /// </summary>
    private static async Task<JsonNode?> CounterAsync(JsonObject? data, ServerServices services)
    {
        var name = data?["name"]?.GetValue<string>() ?? data?["counter"]?.GetValue<string>() ?? "";
        var value = services.Globals.GetValue(name);
        double number;
        if (value is long or int or decimal or double) number = Convert.ToDouble(value, CultureInfo.InvariantCulture);
        else if (services.StreamElementsOverlays is { } se && await se.GetBotCounterAsync(name, CancellationToken.None).ConfigureAwait(false) is { } fromSe)
            number = fromSe;
        else number = 0;
        // StreamElements documents {id, count}; widgets written earlier read {counter, value}. Both are sent.
        return new JsonObject { ["counter"] = name, ["value"] = number, ["id"] = name, ["count"] = number };
    }

    /// <summary>
    /// Speaks an alert with Cuebot's speech (bad word, link and length filters on). Only Cuebot's alert box may: a
    /// bought widget gets no voice through Cuebot. <c>{queued}</c> says whether speech took it (false when speech is
    /// off or the text is empty). An alert's <c>id</c> is spoken once: every overlay page (OBS, a browser, a second
    /// scene) with an alert box asks for the same alert, and the later ones get <c>{queued: false, duplicate: true}</c>.
    /// Requests without an id (the designer's Test button) always speak.
    /// </summary>
    private static async Task<JsonNode?> SpeakAsync(JsonObject? data, OverlayLayer? layer, ServerServices services)
    {
        if (!BuiltInWidgets.IsAlertBox(layer?.ElementId is { } id ? services.Elements?.Get(id) : null))
            throw new ArgumentException("Only Cuebot's alert box can use Cuebot's speech");
        string Text(string key) => data?[key] is JsonValue v && v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>().Trim() : "";
        var text = Text("text");
        if (text.Length > MaxTtsLength) text = text[..MaxTtsLength];
        if (text.Length == 0 || services.Speaker is not { } speaker) return new JsonObject { ["queued"] = false };
        if (!FirstTimeSpoken(Text("id"))) return new JsonObject { ["queued"] = false, ["duplicate"] = true };
        var result = await speaker.SpeakAsync(text, Text("alias"), badWordFilter: true, wait: false, silent: false, CancellationToken.None)
            .ConfigureAwait(false);
        return new JsonObject { ["queued"] = result.Success };
    }

    private static JsonNode? Answer(string request, JsonObject? data, ServerServices services)
    {
        switch (request)
        {
            case "store_get":
                return services.WidgetStore?.Get(Key(data));
            case "store_set":
                if (services.WidgetStore?.Set(Key(data), data?["value"]) != true) throw new ArgumentException("The value could not be stored");
                return null;
            case "sanitize":
                // No word filter is applied yet; the message comes back as it is.
                return new JsonObject { ["skip"] = false, ["result"] = new JsonObject { ["message"] = data?["message"]?.DeepClone() ?? "" } };
            case "cheer_filter":
                return CheerFilter(data?["message"]?.GetValue<string>() ?? "");
            default:
                throw new ArgumentException($"Unknown widget request '{request}'");
        }
    }

    private static string Key(JsonObject? data) =>
        data?["key"] is JsonValue key && key.GetValueKind() == JsonValueKind.String ? key.GetValue<string>() : throw new ArgumentException("A key is needed");

    /// <summary>The message without Twitch cheermotes ("Cheer100", "Kappa50", ...), spaces tidied.</summary>
    public static string CheerFilter(string message) =>
        Spaces().Replace(Cheermote().Replace(message, ""), " ").Trim();

    [GeneratedRegex(@"(?i)\b(cheer|biblethump|cheerwhal|corgo|uni|showlove|party|seemsgood|pride|kappa|frankerz|heyguys|dansgame|elegiggle|trihard|kreygasm|4head|swiftrage|notlikethis|failfish|vohiyo|pjsalt|mrdestructoid|bday|ripcheer|shamrock|streamlabs|doodlecheer|bitboss|anon)\d+\b")]
    private static partial Regex Cheermote();

    [GeneratedRegex(@"\s{2,}")]
    private static partial Regex Spaces();
}
