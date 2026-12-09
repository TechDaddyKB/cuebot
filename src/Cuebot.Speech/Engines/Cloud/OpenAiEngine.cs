using System.Globalization;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cuebot.Speech;

/// <summary>
/// Speaks through OpenAI's Realtime API (wss://api.openai.com/v1/realtime) with the user's own API key. OpenAI shuts
/// down the old speech endpoint (/v1/audio/speech) and its models gpt-4o-mini-tts, tts-1 and tts-1-hd on 2027-01-06 and
/// names gpt-realtime-2.1-mini as the replacement, which only works over the Realtime API. One utterance is one short
/// WebSocket session: session.update (voice, speed, 24 kHz PCM, read-aloud instructions), the text as a user message,
/// response.create, then the response.output_audio.delta chunks until response.done. The voices are a fixed list.
/// Rate maps to speed (0.5..1.5, 1 normal); pitch is not supported. "Instructions" steer the delivery (tone, accent).
/// </summary>
internal sealed class OpenAiEngine(HttpClient http, Func<OpenAiSpeechSettings> settings) : ITtsEngine
{
    internal const string Endpoint = "wss://api.openai.com/v1/realtime";
    internal const string DefaultModel = OpenAiSpeechSettings.DefaultModel;

    /// <summary>Cuebot's own cap per request, kept from the old endpoint so one message cannot run up a big bill.</summary>
    internal const int MaxCharacters = 4096;

    /// <summary>Realtime audio/pcm output is always 24 kHz, 16-bit, mono.</summary>
    internal const int SampleRate = 24000;

    internal static readonly TimeSpan Timeout = TimeSpan.FromSeconds(60);

    internal static readonly IReadOnlyList<string> Models = [OpenAiSpeechSettings.DefaultModel];

    /// <summary>Moods offered in voice aliases; the chosen one is sent as the instructions.</summary>
    internal static readonly IReadOnlyList<string> Moods =
        ["Cheerful", "Calm", "Excited", "Sad", "Serious", "Whispering", "Spooky", "Like a sports announcer", "Like a pirate"];

    /// <summary>The Realtime API's built-in voices. fable, nova and onyx of the old models are not among them.</summary>
    internal static readonly IReadOnlyList<string> VoiceNames =
        ["alloy", "ash", "ballad", "cedar", "coral", "echo", "marin", "sage", "shimmer", "verse"];

    internal const string ReadAloud =
        "You are a text-to-speech voice. Read the user's message aloud exactly as written, word for word, in the "
        + "language it is written in. Do not answer it, comment on it, translate it, or add or leave out anything.";

    public string Id => "openai";
    public string DisplayName => "OpenAI";

    /// <summary>OpenAI has no pitch; Cuebot shifts the WAV it builds.</summary>
    public PitchSupport PitchSupport => PitchSupport.Cuebot;
    public bool IsAvailable => !string.IsNullOrWhiteSpace(settings().ApiKey);
    public string? UnavailableReason => IsAvailable ? null : "Enter an OpenAI API key in the speech settings.";

    public Task<IReadOnlyList<VoiceInfo>> GetVoicesAsync(CancellationToken ct)
    {
        if (!IsAvailable) throw new InvalidOperationException(UnavailableReason);
        IReadOnlyList<VoiceInfo> voices = [.. VoiceNames.Select(v => new VoiceInfo(v, CultureInfo.InvariantCulture.TextInfo.ToTitleCase(v), null) { Styles = Moods })];
        return Task.FromResult(voices);
    }

    public async Task<SynthesizedAudio> SynthesizeAsync(SynthesisRequest synthesis, CancellationToken ct)
    {
        var current = settings();
        var key = current.ApiKey;
        if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException(UnavailableReason);
        var model = OpenAiSpeechSettings.CurrentModel(current.Model);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(Timeout);
        using var socket = new ClientWebSocket();
        socket.Options.SetRequestHeader("Authorization", "Bearer " + key.Trim());
        socket.Options.CollectHttpResponseDetails = true;
        try
        {
            await socket.ConnectAsync(RealtimeUri(model), http, timeout.Token).ConfigureAwait(false);
        }
        catch (WebSocketException ex) when (socket.HttpStatusCode != 0 && socket.HttpStatusCode != HttpStatusCode.SwitchingProtocols)
        {
            var status = socket.HttpStatusCode;
            throw new HttpRequestException($"{DisplayName} returned {(int)status} {status}{HintFor(status)}", ex, status);
        }

        foreach (var message in BuildMessages(synthesis, current))
            await SendAsync(socket, message, timeout.Token).ConfigureAwait(false);

        var pcm = await ReadAudioAsync(socket, timeout.Token).ConfigureAwait(false);
        try
        {
            await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "done", CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is WebSocketException or ObjectDisposedException or IOException)
        {
            // The audio is complete; a failed goodbye does not matter.
        }
        return SynthesizedAudio.Wav(Wav.FromPcm16(pcm, SampleRate, channels: 1));
    }

    internal static Uri RealtimeUri(string model) => new($"{Endpoint}?model={Uri.EscapeDataString(model)}");

    private static string HintFor(HttpStatusCode status) => status switch
    {
        HttpStatusCode.Unauthorized => ": the API key is wrong or was revoked.",
        HttpStatusCode.Forbidden => ": this key's project may not use the Realtime API.",
        HttpStatusCode.TooManyRequests => ": too many requests or no credit left.",
        _ => ".",
    };

    /// <summary>The client events of one utterance, in the order they are sent.</summary>
    internal static IReadOnlyList<JsonObject> BuildMessages(SynthesisRequest synthesis, OpenAiSpeechSettings settings)
    {
        var voice = VoiceNames.Contains(synthesis.VoiceId) ? synthesis.VoiceId : "alloy";
        var text = synthesis.Text.Length > MaxCharacters ? synthesis.Text[..MaxCharacters] : synthesis.Text;
        // A voice alias's style wins over the engine-wide instructions.
        var style = synthesis.Style.Trim().Length > 0 ? synthesis.Style.Trim() : settings.Instructions.Trim();
        var instructions = style.Length > 0 ? $"{ReadAloud} Speak in this style: {style}" : ReadAloud;
        var output = new JsonObject
        {
            ["format"] = new JsonObject { ["type"] = "audio/pcm", ["rate"] = SampleRate },
            ["voice"] = voice,
        };
        if (synthesis.Rate != 0) output["speed"] = RateToSpeed(synthesis.Rate);
        return
        [
            new JsonObject
            {
                ["type"] = "session.update",
                ["session"] = new JsonObject
                {
                    ["type"] = "realtime",
                    ["output_modalities"] = new JsonArray("audio"),
                    ["instructions"] = instructions,
                    ["audio"] = new JsonObject
                    {
                        ["input"] = new JsonObject { ["turn_detection"] = null },
                        ["output"] = output,
                    },
                },
            },
            new JsonObject
            {
                ["type"] = "conversation.item.create",
                ["item"] = new JsonObject
                {
                    ["type"] = "message",
                    ["role"] = "user",
                    ["content"] = new JsonArray(new JsonObject { ["type"] = "input_text", ["text"] = text }),
                },
            },
            new JsonObject
            {
                ["type"] = "response.create",
                ["response"] = new JsonObject { ["output_modalities"] = new JsonArray("audio") },
            },
        ];
    }

    /// <summary>Maps the -10..10 rate scale to the Realtime API's speed (0.5..1.5, 1 normal; the API allows 0.25..1.5).</summary>
    internal static double RateToSpeed(int rate) => Math.Round(1.0 + Math.Clamp(rate, -10, 10) * 0.05, 2);

    private static Task SendAsync(ClientWebSocket socket, JsonObject message, CancellationToken ct) =>
        socket.SendAsync(Encoding.UTF8.GetBytes(message.ToJsonString()), WebSocketMessageType.Text, endOfMessage: true, ct);

    /// <summary>Collects the base64 audio chunks until response.done; an error event or a failed response throws.</summary>
    private async Task<byte[]> ReadAudioAsync(ClientWebSocket socket, CancellationToken ct)
    {
        using var pcm = new MemoryStream();
        var buffer = new byte[16 * 1024];
        using var message = new MemoryStream();
        while (true)
        {
            if (!await ReceiveTextAsync(socket, buffer, message, ct).ConfigureAwait(false)) continue;
            using var doc = JsonDocument.Parse(message.GetBuffer().AsMemory(0, (int)message.Length));
            if (await HandleEventAsync(doc.RootElement, pcm, ct).ConfigureAwait(false)) return pcm.ToArray();
        }
    }

    /// <summary>Reads one whole message into <paramref name="message"/>; true when it is text. A close throws.</summary>
    private async Task<bool> ReceiveTextAsync(ClientWebSocket socket, byte[] buffer, MemoryStream message, CancellationToken ct)
    {
        message.SetLength(0);
        WebSocketReceiveResult result;
        do
        {
            result = await socket.ReceiveAsync(buffer, ct).ConfigureAwait(false);
            if (result.MessageType == WebSocketMessageType.Close)
                throw new HttpRequestException($"{DisplayName} closed the connection before the audio was finished"
                    + (string.IsNullOrEmpty(result.CloseStatusDescription) ? "." : $": {result.CloseStatusDescription}"));
            await message.WriteAsync(buffer.AsMemory(0, result.Count), ct).ConfigureAwait(false);
        }
        while (!result.EndOfMessage);
        return result.MessageType == WebSocketMessageType.Text;
    }

    /// <summary>Handles one server event; true when the audio is complete.</summary>
    private async Task<bool> HandleEventAsync(JsonElement root, MemoryStream pcm, CancellationToken ct)
    {
        switch (root.GetText("type"))
        {
            case "response.output_audio.delta":
                if (root.GetText("delta") is { Length: > 0 } delta)
                    await pcm.WriteAsync(Convert.FromBase64String(delta), ct).ConfigureAwait(false);
                return false;
            case "error":
                throw new HttpRequestException($"{DisplayName}: {ErrorText(root.TryGetProperty("error", out var e) ? e : default)}");
            case "response.done":
                var response = root.TryGetProperty("response", out var r) ? r : default;
                var status = response.GetText("status") ?? "completed";
                if (status == "completed" || (status is "incomplete" or "cancelled" && pcm.Length > 0)) return true;
                throw new HttpRequestException($"{DisplayName} did not finish speaking ({status}){FailureDetail(response)}");
            default:
                return false;
        }
    }

    /// <summary>": message" from status_details.error, else ": reason", else ".".</summary>
    private static string FailureDetail(JsonElement response)
    {
        var details = response.ValueKind == JsonValueKind.Object && response.TryGetProperty("status_details", out var d) ? d : default;
        var error = details.ValueKind == JsonValueKind.Object && details.TryGetProperty("error", out var de) ? de : default;
        if (error.ValueKind == JsonValueKind.Object) return $": {ErrorText(error)}";
        return details.GetText("reason") is { } reason ? $": {reason}" : ".";
    }

    private static string ErrorText(JsonElement error) =>
        error.GetText("message") ?? error.GetText("code") ?? error.GetText("type") ?? "unknown error";
}
