using System.IO.Pipelines;
using System.Net;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Cuebot.Speech.Tests;

public class OpenAiEngineTests
{
    /// <summary>
    /// Answers the WebSocket upgrade in memory: returns 101 with the right Sec-WebSocket-Accept and hands the client
    /// one end of a pipe pair. <paramref name="serve"/> plays OpenAI's side on the other end.
    /// </summary>
    private sealed class FakeRealtimeHandler(Func<WebSocket, Task> serve, HttpStatusCode refuse = HttpStatusCode.SwitchingProtocols)
        : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }
        public List<JsonObject> Received { get; } = [];
        public Task Served { get; private set; } = Task.CompletedTask;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            if (refuse != HttpStatusCode.SwitchingProtocols)
                return Task.FromResult(new HttpResponseMessage(refuse) { Content = new StringContent("{\"error\":{}}") });

            var key = request.Headers.GetValues("Sec-WebSocket-Key").Single();
            var accept = Convert.ToBase64String(SHA1.HashData(Encoding.ASCII.GetBytes(key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
            var toServer = new Pipe();
            var toClient = new Pipe();
            var server = WebSocket.CreateFromStream(new Duplex(toServer.Reader.AsStream(), toClient.Writer.AsStream()), isServer: true,
                subProtocol: null, keepAliveInterval: Timeout.InfiniteTimeSpan);
            Served = Task.Run(() => serve(server));
            var response = new HttpResponseMessage(HttpStatusCode.SwitchingProtocols)
            {
                Content = new DuplexContent(new Duplex(toClient.Reader.AsStream(), toServer.Writer.AsStream())),
            };
            response.Headers.Connection.Add("Upgrade");
            response.Headers.Upgrade.Add(new System.Net.Http.Headers.ProductHeaderValue("websocket"));
            response.Headers.Add("Sec-WebSocket-Accept", accept);
            return Task.FromResult(response);
        }

        /// <summary>Reads the client's events up to and including response.create.</summary>
        public async Task ReadRequestAsync(WebSocket server)
        {
            var buffer = new byte[64 * 1024];
            while (true)
            {
                var result = await server.ReceiveAsync(buffer, CancellationToken.None);
                var message = JsonNode.Parse(Encoding.UTF8.GetString(buffer, 0, result.Count))!.AsObject();
                Received.Add(message);
                if (message["type"]!.GetValue<string>() == "response.create") return;
            }
        }
    }

    private sealed class Duplex(Stream read, Stream write) : Stream
    {
        public override bool CanRead => true;
        public override bool CanWrite => true;
        public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override int Read(byte[] buffer, int offset, int count) => read.Read(buffer, offset, count);
        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => read.ReadAsync(buffer, ct);
        public override void Write(byte[] buffer, int offset, int count) => write.Write(buffer, offset, count);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default) => write.WriteAsync(buffer, ct);
        public override Task FlushAsync(CancellationToken ct) => write.FlushAsync(ct);
        public override void Flush() => write.Flush();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) { read.Dispose(); write.Dispose(); }
            base.Dispose(disposing);
        }
    }

    /// <summary>StreamContent would wrap the stream read-only; the WebSocket needs to write to it.</summary>
    private sealed class DuplexContent(Stream stream) : HttpContent
    {
        protected override Stream CreateContentReadStream(CancellationToken ct) => stream;
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromResult(stream);
        protected override Task SerializeToStreamAsync(Stream target, TransportContext? context) => throw new NotSupportedException();
        protected override bool TryComputeLength(out long length) { length = 0; return false; }
    }

    private static Task SendAsync(WebSocket server, object message) =>
        server.SendAsync(JsonSerializer.SerializeToUtf8Bytes(message), WebSocketMessageType.Text, true, CancellationToken.None);

    [Fact]
    public async Task Speaks_over_the_realtime_api_with_bearer_key_voice_speed_and_instructions()
    {
        FakeRealtimeHandler handler = null!;
        handler = new FakeRealtimeHandler(async server =>
        {
            await SendAsync(server, new { type = "session.created", session = new { id = "sess_1" } });
            await handler.ReadRequestAsync(server);
            await SendAsync(server, new { type = "response.output_audio.delta", delta = Convert.ToBase64String(new byte[] { 1, 0, 2, 0 }) });
            await SendAsync(server, new { type = "response.output_audio_transcript.delta", delta = "Hello" });
            await SendAsync(server, new { type = "response.output_audio.delta", delta = Convert.ToBase64String(new byte[] { 3, 0 }) });
            await SendAsync(server, new { type = "response.output_audio.done" });
            await SendAsync(server, new { type = "response.done", response = new { status = "completed" } });
        });
        // An old saved model id keeps working: it is mapped to the replacement.
        var settings = new OpenAiSpeechSettings { ApiKey = " sk-test ", Model = "gpt-4o-mini-tts", Instructions = "Calm" };
        var engine = new OpenAiEngine(new HttpClient(handler), () => settings);

        var audio = await engine.SynthesizeAsync(new SynthesisRequest("Hello chat", "coral") { Rate = 5 }, CancellationToken.None);
        await handler.Served;

        Assert.Equal(AudioFormat.Wav, audio.Format);
        var info = Wav.Parse(audio.Data);
        Assert.Equal(24000, info.Format.SampleRate);
        Assert.Equal(1, info.Format.Channels);
        Assert.Equal(new byte[] { 1, 0, 2, 0, 3, 0 }, audio.Data.AsSpan(info.DataOffset, info.DataLength).ToArray());

        Assert.Equal("wss://api.openai.com/v1/realtime?model=gpt-realtime-2.1-mini", handler.Request!.RequestUri!.ToString());
        Assert.Equal("Bearer sk-test", handler.Request.Headers.GetValues("Authorization").Single());
        Assert.Equal(["session.update", "conversation.item.create", "response.create"],
            handler.Received.Select(m => m["type"]!.GetValue<string>()));
        var session = handler.Received[0]["session"]!;
        Assert.Equal("realtime", session["type"]!.GetValue<string>());
        Assert.Equal("audio", session["output_modalities"]![0]!.GetValue<string>());
        Assert.EndsWith("Speak in this style: Calm", session["instructions"]!.GetValue<string>());
        var output = session["audio"]!["output"]!;
        Assert.Equal("audio/pcm", output["format"]!["type"]!.GetValue<string>());
        Assert.Equal(24000, output["format"]!["rate"]!.GetValue<int>());
        Assert.Equal("coral", output["voice"]!.GetValue<string>());
        Assert.Equal(1.25, output["speed"]!.GetValue<double>());
        var content = handler.Received[1]["item"]!["content"]![0]!;
        Assert.Equal("input_text", content["type"]!.GetValue<string>());
        Assert.Equal("Hello chat", content["text"]!.GetValue<string>());
    }

    [Fact]
    public async Task An_error_event_or_a_failed_response_throws_a_readable_message()
    {
        FakeRealtimeHandler handler = null!;
        handler = new FakeRealtimeHandler(async server =>
        {
            await handler.ReadRequestAsync(server);
            await SendAsync(server, new { type = "error", error = new { type = "invalid_request_error", message = "Model not found" } });
        });
        var settings = new OpenAiSpeechSettings { ApiKey = "sk" };
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            new OpenAiEngine(new HttpClient(handler), () => settings).SynthesizeAsync(new SynthesisRequest("hi", "marin"), CancellationToken.None));
        Assert.Equal("OpenAI: Model not found", ex.Message);

        handler = new FakeRealtimeHandler(async server =>
        {
            await handler.ReadRequestAsync(server);
            await SendAsync(server, new
            {
                type = "response.done",
                response = new { status = "failed", status_details = new { type = "failed", error = new { code = "insufficient_quota", message = "No credit left" } } },
            });
        });
        ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            new OpenAiEngine(new HttpClient(handler), () => settings).SynthesizeAsync(new SynthesisRequest("hi", "marin"), CancellationToken.None));
        Assert.Equal("OpenAI did not finish speaking (failed): No credit left", ex.Message);
    }

    [Fact]
    public async Task A_refused_key_reports_the_status()
    {
        var handler = new FakeRealtimeHandler(_ => Task.CompletedTask, refuse: HttpStatusCode.Unauthorized);
        var settings = new OpenAiSpeechSettings { ApiKey = "sk-wrong" };
        var ex = await Assert.ThrowsAsync<HttpRequestException>(() =>
            new OpenAiEngine(new HttpClient(handler), () => settings).SynthesizeAsync(new SynthesisRequest("hi", "marin"), CancellationToken.None));
        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.Contains("401", ex.Message);
    }

    [Theory]
    [InlineData("gpt-4o-mini-tts", "gpt-realtime-2.1-mini")]
    [InlineData("gpt-4o-mini-tts-2025-12-15", "gpt-realtime-2.1-mini")]
    [InlineData("tts-1", "gpt-realtime-2.1-mini")]
    [InlineData("tts-1-hd", "gpt-realtime-2.1-mini")]
    [InlineData("", "gpt-realtime-2.1-mini")]
    [InlineData(null, "gpt-realtime-2.1-mini")]
    [InlineData(" gpt-realtime-2.1-mini ", "gpt-realtime-2.1-mini")]
    [InlineData("gpt-realtime-2.1", "gpt-realtime-2.1")]
    public void Old_speech_models_map_to_the_realtime_replacement(string? saved, string expected)
    {
        Assert.Equal(expected, OpenAiSpeechSettings.CurrentModel(saved));
        Assert.Equal(new Uri($"wss://api.openai.com/v1/realtime?model={expected}"), OpenAiEngine.RealtimeUri(expected));
    }

    [Fact]
    public void Style_wins_old_voices_fall_back_and_long_text_is_cut()
    {
        var settings = new OpenAiSpeechSettings { Instructions = "Calm" };
        var styled = OpenAiEngine.BuildMessages(new SynthesisRequest("hi", "marin") { Style = "Whisper like a secret" }, settings);
        Assert.EndsWith("Speak in this style: Whisper like a secret", styled[0]["session"]!["instructions"]!.GetValue<string>());
        Assert.False(styled[0]["session"]!["audio"]!["output"]!.AsObject().ContainsKey("speed"));

        settings.Instructions = "";
        // fable, nova and onyx belonged to the old models only.
        var old = OpenAiEngine.BuildMessages(new SynthesisRequest(new string('a', 5000), "nova"), settings);
        Assert.Equal(OpenAiEngine.ReadAloud, old[0]["session"]!["instructions"]!.GetValue<string>());
        Assert.Equal("alloy", old[0]["session"]!["audio"]!["output"]!["voice"]!.GetValue<string>());
        Assert.Equal(OpenAiEngine.MaxCharacters, old[1]["item"]!["content"]![0]!["text"]!.GetValue<string>().Length);
        Assert.Equal(0.5, OpenAiEngine.RateToSpeed(-10));
        Assert.Equal(1.5, OpenAiEngine.RateToSpeed(10));
    }

    [Fact]
    public async Task Needs_a_key_and_lists_the_realtime_voices()
    {
        var settings = new OpenAiSpeechSettings();
        var engine = new OpenAiEngine(new HttpClient(), () => settings);
        Assert.False(engine.IsAvailable);
        await Assert.ThrowsAsync<InvalidOperationException>(() => engine.GetVoicesAsync(CancellationToken.None));
        settings.ApiKey = "sk";
        var voices = await engine.GetVoicesAsync(CancellationToken.None);
        Assert.Contains(voices, v => v.Id == "marin" && v.Name == "Marin" && v.Styles.Contains("Cheerful"));
        Assert.DoesNotContain(voices, v => v.Id is "fable" or "nova" or "onyx");
        Assert.Equal(10, voices.Count);
    }
}

public class OpenAiEngineLiveTests
{
    /// <summary>Speaks one short line through OpenAI (set CUEBOT_LIVE_OPENAI_TTS=1 and CUEBOT_LIVE_OPENAI_API_KEY).</summary>
    [Fact]
    public async Task Live_speaks()
    {
        var key = Environment.GetEnvironmentVariable("CUEBOT_LIVE_OPENAI_API_KEY");
        if (Environment.GetEnvironmentVariable("CUEBOT_LIVE_OPENAI_TTS") != "1" || string.IsNullOrEmpty(key)) return;
        using var http = new HttpClient();
        var settings = new OpenAiSpeechSettings { ApiKey = key, Instructions = "Cheerful" };
        var audio = await new OpenAiEngine(http, () => settings)
            .SynthesizeAsync(new SynthesisRequest("Thanks for the raid!", "marin") { Rate = 2 }, CancellationToken.None);
        var info = Wav.Parse(audio.Data);
        Assert.True(info.DataLength > 10000, $"only {info.DataLength} bytes");
    }
}
