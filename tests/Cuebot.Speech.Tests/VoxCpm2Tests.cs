using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Threading.Channels;
using Cuebot.Core.Logging;
using Cuebot.Speech.Tests.Fakes;

namespace Cuebot.Speech.Tests;

/// <summary>VoxCPM2 without its 5 GB: a pretend host behind the same pipes. The real one is in <see cref="VoxCpm2LiveTests"/>.</summary>
public sealed class VoxCpm2Tests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("cuebot voxcpm é ").FullName; // a space and an accent on purpose
    private readonly AppLog _log = new();
    private readonly VoxCpm2Settings _settings = new();
    private readonly List<FakeHost> _hosts = [];
    private readonly VoxCpm2Runtime _runtime;
    private readonly VoxCpm2Voices _voices;
    private readonly VoxCpm2Engine _engine;

    /// <summary>What the pretend host answers; it gets the request and a token that ends when the line is cancelled.</summary>
    private Func<JsonObject, CancellationToken, Task<JsonObject>> _answer = (request, _) => Task.FromResult(Reply(request));

    public VoxCpm2Tests()
    {
        _runtime = new VoxCpm2Runtime(Path.Combine(_dir, "voxcpm"), new HttpClient(), _log, () => _settings, VoxCpm2Pins.Current, () =>
        {
            var host = new FakeHost((r, ct) => _answer(r, ct));
            _hosts.Add(host);
            return host;
        });
        _voices = new VoxCpm2Voices(Path.Combine(_dir, "voxcpm-voices"), _log);
        _engine = new VoxCpm2Engine(_runtime, _voices, _log);
    }

    public void Dispose()
    {
        _runtime.DisposeAsync().AsTask().GetAwaiter().GetResult();
        _log.Dispose();
        Directory.Delete(_dir, recursive: true);
    }

    private static readonly byte[] Sound = Wav.FromPcm16(new byte[9600], 48000, 1);

    private static JsonObject Reply(JsonObject request) => request["op"]!.GetValue<string>() switch
    {
        "load" => new JsonObject { ["ok"] = true, ["device"] = "cuda:0" },
        "speak" => new JsonObject { ["ok"] = true, ["device"] = "cuda:0", ["wav"] = Convert.ToBase64String(Sound) },
        "reference" => Import(request),
        _ => new JsonObject { ["ok"] = false, ["code"] = "error", ["error"] = "?" },
    };

    private static JsonObject Import(JsonObject request)
    {
        File.Copy(request["source"]!.GetValue<string>(), request["target"]!.GetValue<string>());
        return new JsonObject { ["ok"] = true, ["seconds"] = 5 };
    }

    private static JsonObject Failure(string code, string error) => new() { ["ok"] = false, ["code"] = code, ["error"] = error };

    /// <summary>The files an installation leaves, without the programs in them.</summary>
    private void PretendInstalled()
    {
        var pins = VoxCpm2Pins.Current;
        var python = OperatingSystem.IsWindows() ? Path.Combine("env", "Scripts", "python.exe") : Path.Combine("env", "bin", "python");
        var program = Path.Combine(_runtime.Directory, "r-12345678", python);
        Directory.CreateDirectory(Path.GetDirectoryName(program)!);
        File.WriteAllText(program, "");
        Directory.CreateDirectory(Path.Combine(_runtime.Directory, "model-" + pins.ModelRevision[..8]));
        File.WriteAllText(Path.Combine(_runtime.Directory, "installed.json"), new JsonObject
        {
            ["runtime"] = "linux-x64-cuda", ["stamp"] = "12345678", ["modelRevision"] = pins.ModelRevision,
            ["devices"] = new JsonArray(new JsonObject { ["id"] = "cuda:0", ["name"] = "Card" }, new JsonObject { ["id"] = "cpu", ["name"] = "Processor" }),
        }.ToJsonString());
    }

    private string Recording(string name)
    {
        var path = Path.Combine(_dir, name);
        File.WriteAllBytes(path, Sound);
        return path;
    }

    private async Task<VoxCpm2Voice> VoiceAsync(string name = "My voice", params string[] files)
    {
        PretendInstalled();
        return await _engine.AddFromRecordingsAsync(name, files.Length == 0 ? [Recording("take 1.wav")] : files);
    }

    private Task<SynthesizedAudio> SpeakAsync(string text, string voice = "my-my-voice", string style = "", CancellationToken ct = default) =>
        _engine.SynthesizeAsync(new SynthesisRequest(text, voice) { Style = style }, ct);

    private JsonObject LastSpoken() => _hosts.SelectMany(h => h.Requests).Last(r => r["op"]!.GetValue<string>() == "speak");

    [Fact]
    public async Task Nothing_starts_before_it_is_installed_and_the_reason_is_shown()
    {
        Assert.False(_engine.IsAvailable);
        if (VoxCpm2Pins.RuntimesForThisComputer().Count > 0) Assert.Contains("Not installed", _engine.UnavailableReason);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _runtime.LoadAsync());
        _engine.Start();
        Assert.Empty(_hosts);
        Assert.False(Directory.Exists(_runtime.Directory));
    }

    [Fact]
    public async Task A_line_goes_out_with_the_style_the_voice_and_the_device()
    {
        var voice = await VoiceAsync("My voice", Recording("take 1.wav"), Recording("hype.wav"));
        Assert.Equal(["neutral", "hype"], voice.Recordings);
        Assert.True(_engine.IsAvailable);
        Assert.Equal(VoxCpm2Styles.All, Assert.Single(await _engine.GetVoicesAsync(default)).Styles);
        _settings.Device = "cuda:1";

        var audio = await SpeakAsync("Thanks for the raid!", style: "HYPE");
        Assert.Equal(Sound, audio.Data);
        var sent = LastSpoken();
        Assert.Equal("Thanks for the raid!", sent["text"]!.GetValue<string>());
        Assert.Equal("very excited, energetic sports announcer", sent["instruction"]!.GetValue<string>());
        Assert.Equal(Path.Combine(voice.Folder, "hype.wav"), sent["reference"]!.GetValue<string>());
        Assert.Equal("cuda:1", sent["device"]!.GetValue<string>());
        Assert.Equal("cuda:0", _runtime.LoadedDevice);

        // The style asked for, then the voice's own, then neutral. Without a recording of its own it uses the neutral one.
        await SpeakAsync("Hi", style: "nonsense");
        Assert.Equal("calm conversational tone", LastSpoken()["instruction"]!.GetValue<string>());
        _voices.SetDefaultStyle(voice, "whisper");
        await SpeakAsync("Hi");
        Assert.Equal("whisper very softly", LastSpoken()["instruction"]!.GetValue<string>());
        Assert.Equal(Path.Combine(voice.Folder, "neutral.wav"), LastSpoken()["reference"]!.GetValue<string>());
        Assert.Single(_hosts); // one process for everything
    }

    [Theory]
    [InlineData("(scream like a monster) hello", "scream like a monster, hello")]
    [InlineData("((a)(b)) hi (lol) there", "a, b, hi, lol, there")]
    [InlineData("（用机器人的声音）hello", "用机器人的声音, hello")]
    [InlineData("1,000 bits, thanks!", "1,000 bits, thanks!")]
    [InlineData("()", "")]
    public void Viewers_cannot_give_the_model_instructions(string text, string spoken) => Assert.Equal(spoken, VoxCpm2Styles.PlainText(text));

    [Fact]
    public async Task Rate_makes_the_sound_shorter_or_longer()
    {
        await VoiceAsync();
        double Seconds(SynthesizedAudio audio) => Wav.Parse(audio.Data).DataLength / 96000.0;
        var normal = Seconds(await SpeakAsync("Hi"));
        var fast = Seconds(await _engine.SynthesizeAsync(new SynthesisRequest("Hi", "my-my-voice") { Rate = 10 }, default));
        var slow = Seconds(await _engine.SynthesizeAsync(new SynthesisRequest("Hi", "my-my-voice") { Rate = -10 }, default));
        Assert.InRange(fast / normal, 0.4, 0.75);
        Assert.InRange(slow / normal, 1.7, 2.4);
    }

    [Fact]
    public async Task Skipped_lines_stop_in_the_host_and_never_sound_later()
    {
        await VoiceAsync();
        _answer = async (request, cancelled) =>
        {
            if (request["text"]?.GetValue<string>() is not { } text || !text.StartsWith("skip", StringComparison.Ordinal)) return Reply(request);
            await Task.Delay(Timeout.Infinite, cancelled).ContinueWith(_ => { }, TaskScheduler.Default);
            return Failure("cancelled", "skipped");
        };
        for (var i = 0; i < 5; i++)
        {
            using var skip = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => SpeakAsync($"skip {i}", ct: skip.Token));
        }
        Assert.Equal(Sound, (await SpeakAsync("next")).Data);
        Assert.Equal("next", LastSpoken()["text"]!.GetValue<string>());
        Assert.Single(_hosts); // the model stayed loaded
    }

    [Fact]
    public async Task A_crash_or_running_out_of_memory_ends_the_host_and_the_next_line_starts_a_new_one()
    {
        await VoiceAsync();
        _answer = (r, _) => r["op"]!.GetValue<string>() == "speak" ? throw new IOException("crash") : Task.FromResult(Reply(r));
        var crash = await Assert.ThrowsAsync<InvalidOperationException>(() => SpeakAsync("Hi"));
        Assert.Contains("stopped working", crash.Message);
        Assert.Null(_runtime.LoadedDevice);

        _answer = (r, _) => Task.FromResult(r["op"]!.GetValue<string>() == "speak" ? Failure("memory", "There is not enough free memory for the voice.") : Reply(r));
        var memory = await Assert.ThrowsAsync<VoxCpm2Exception>(() => SpeakAsync("Hi"));
        Assert.Equal("memory", memory.Code);
        Assert.Null(_runtime.LoadedDevice);

        _answer = (r, _) => Task.FromResult(Reply(r));
        Assert.Equal(Sound, (await SpeakAsync("Hi")).Data);
        Assert.Equal(3, _hosts.Count);
        Assert.All(_hosts.Take(2), h => Assert.True(h.Stopped));
    }

    [Fact]
    public async Task A_stuck_host_is_ended_and_an_idle_one_gives_its_memory_back()
    {
        var hosts = new List<FakeHost>();
        var stuck = true;
        await using var worker = new VoxCpm2Worker(() =>
        {
            var host = new FakeHost(async (r, _) =>
            {
                if (stuck) await Task.Delay(Timeout.Infinite, CancellationToken.None);
                return Reply(r);
            });
            hosts.Add(host);
            return host;
        }) { IdleTime = () => TimeSpan.FromMilliseconds(50), CancelTimeout = TimeSpan.FromMilliseconds(50) };
        JsonObject Load() => new() { ["op"] = "load" };

        await Assert.ThrowsAsync<TimeoutException>(() => worker.SendAsync([(Load(), TimeSpan.FromMilliseconds(50))], default));
        Assert.True(hosts[0].Stopped);
        using (var skip = new CancellationTokenSource(TimeSpan.FromMilliseconds(30)))
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => worker.SendAsync([(Load(), TimeSpan.FromMinutes(1))], skip.Token));
        Assert.True(hosts[1].Stopped); // it did not listen to the cancel

        stuck = false;
        await worker.SendAsync([(Load(), TimeSpan.FromMinutes(1))], default);
        for (var i = 0; i < 1000 && worker.LoadedDevice is not null; i++) await Task.Delay(10);
        Assert.Null(worker.LoadedDevice);
        Assert.True(hosts[2].Stopped);
    }

    [Fact]
    public async Task Voices_keep_their_id_and_are_copies_and_bad_ones_leave_nothing_behind()
    {
        var recording = Recording("take 1.wav");
        var voice = await VoiceAsync("Ann-Marie!", recording);
        Assert.Equal("my-ann-marie", voice.Id);
        File.Delete(recording);
        Assert.True(File.Exists(voice.ReferenceFor("neutral")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _engine.AddFromRecordingsAsync("ann-marie!", [Recording("b.wav")]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _engine.AddFromRecordingsAsync(" ", [Recording("b.wav")]));

        _answer = (_, _) => Task.FromResult(Failure("reference", "This recording is silent."));
        var ex = await Assert.ThrowsAsync<VoxCpm2Exception>(() => _engine.AddFromRecordingsAsync("Silent", [Recording("b.wav")]));
        Assert.Equal("This recording is silent.", ex.Message);
        Assert.Equal([voice.Folder], Directory.GetDirectories(_voices.Directory));

        // A name with no letters Cuebot can use in a folder still works, twice.
        _answer = (r, _) => Task.FromResult(Reply(r));
        Assert.Equal("my-voice", (await _engine.AddFromRecordingsAsync("声", [Recording("b.wav")])).Id);
        Assert.Equal("my-voice-2", (await _engine.AddFromRecordingsAsync("音", [Recording("b.wav")])).Id);
        _voices.Delete(voice);
        Assert.Null(_voices.Find("my-ann-marie"));
    }

    [Fact]
    public async Task A_voice_is_made_from_a_description()
    {
        PretendInstalled();
        await Assert.ThrowsAsync<InvalidOperationException>(() => _engine.AddFromDescriptionAsync("Old man", "( )"));
        var voice = await _engine.AddFromDescriptionAsync("Old man", "A cheerful (very)\nold man");
        var sent = LastSpoken();
        Assert.Equal("A cheerful, very, old man", sent["instruction"]!.GetValue<string>());
        Assert.Null(sent["reference"]);
        Assert.Equal(Sound, File.ReadAllBytes(voice.ReferenceFor("neutral")));
    }

    private const string Adapter = """
        {"base_model": "/home/someone/secret/model", "lora_config": {"enable_lm": true, "enable_dit": true, "enable_proj": false, "r": 32, "alpha": 32,
         "dropout": 0.1, "target_modules_lm": ["q_proj"], "target_modules_dit": ["v_proj"], "target_proj_modules": ["enc_to_lm_proj"]}}
        """;

    [Fact]
    public async Task An_adapter_is_checked_before_it_replaces_the_old_one_and_loses_its_makers_paths()
    {
        var voice = await VoiceAsync();
        var picked = Directory.CreateDirectory(Path.Combine(_dir, "training run")).FullName;
        var (config, weights) = (Path.Combine(picked, "lora_config.json"), Path.Combine(picked, "lora_weights.safetensors"));
        File.WriteAllText(config, Adapter);
        await Assert.ThrowsAsync<InvalidOperationException>(() => _engine.AttachAdapterAsync(voice, [config])); // half of it
        File.WriteAllText(weights, "first");
        await _engine.AttachAdapterAsync(voice, [config]); // the other file is next to it
        voice = _voices.Find(voice.Id)!;
        Assert.DoesNotContain("someone", File.ReadAllText(Path.Combine(voice.Adapter!, "lora_config.json")));

        await SpeakAsync("Hi");
        Assert.Equal(voice.Adapter, LastSpoken()["adapter"]!.GetValue<string>());
        var first = LastSpoken()["adapter_key"]!.GetValue<string>();

        _answer = (r, _) => Task.FromResult(r["adapter"] is null ? Reply(r) : Failure("adapter", "The adapter does not fit."));
        File.WriteAllText(weights, "second!");
        await Assert.ThrowsAsync<VoxCpm2Exception>(() => _engine.AttachAdapterAsync(voice, [config, weights]));
        Assert.Equal("first", File.ReadAllText(Path.Combine(voice.Adapter!, "lora_weights.safetensors")));
        Assert.Empty(Directory.GetDirectories(voice.Folder, ".*"));

        _answer = (r, _) => Task.FromResult(Reply(r));
        await _engine.AttachAdapterAsync(voice, [config, weights]);
        await SpeakAsync("Hi");
        Assert.NotEqual(first, LastSpoken()["adapter_key"]!.GetValue<string>()); // the host must load the new one
        _voices.RemoveAdapter(_voices.Find(voice.Id)!);
        await SpeakAsync("Hi");
        Assert.Null(LastSpoken()["adapter"]);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{}")]
    [InlineData("""{"lora_config": {"enable_lm": true, "enable_dit": true, "r": 100000, "alpha": 1, "target_modules_lm": [], "target_modules_dit": []}}""")]
    [InlineData("""{"lora_config": {"enable_lm": true, "enable_dit": true, "r": 8, "alpha": 1, "target_modules_lm": ["../../x"], "target_modules_dit": []}}""")]
    [InlineData("""{"lora_config": {"enable_lm": "yes", "enable_dit": true, "r": 8, "alpha": 1, "target_modules_lm": [], "target_modules_dit": []}}""")]
    public void Other_files_are_not_adapters(string json) => Assert.Throws<InvalidOperationException>(() => VoxCpm2Voices.CleanAdapterConfig(json));

    [Fact]
    public async Task When_it_fails_a_voice_on_this_computer_steps_in_once_and_never_a_cloud()
    {
        await VoiceAsync();
        _answer = (_, _) => Task.FromResult(Failure("memory", "full"));
        var local = new FakeTtsEngine("local") { IsLocal = true };
        var cloud = new FakeTtsEngine("cloud");
        await using var h = await SpeechHarness.StartAsync(local, cloud, _engine);
        h.Settings.Aliases.Clear();
        h.Settings.Aliases.Add(new VoiceAlias { Name = "Me", EngineId = "voxcpm2", VoiceId = "my-my-voice" });
        h.Settings.Aliases.Add(new VoiceAlias { Name = "Cloud", EngineId = "cloud", VoiceId = "c" });
        h.Settings.Aliases.Add(new VoiceAlias
        {
            Name = "Mix", Voices = [new AliasVoice { EngineId = "voxcpm2", VoiceId = "my-my-voice" }, new AliasVoice { EngineId = "cloud", VoiceId = "c" }, new AliasVoice { EngineId = "local", VoiceId = "l" }],
        });
        Task<SpeechResult> Speak() => h.Service.SpeakAsync("Hi", new SpeakOptions { Alias = "Me" }, wait: true);

        foreach (var none in new[] { "", "Cloud", "Me", "gone" })
        {
            h.Settings.Engines.VoxCpm2.FallbackAlias = none;
            await Assert.ThrowsAsync<VoxCpm2Exception>(Speak);
        }
        h.Settings.Engines.VoxCpm2.FallbackAlias = "Mix";
        Assert.Equal("local", (await Speak()).EngineId);
        Assert.Equal("Hi", Assert.Single(local.History).Text);

        local.Failure = new InvalidOperationException("local is broken too");
        await Assert.ThrowsAsync<InvalidOperationException>(Speak); // once, not round and round
        Assert.Empty(cloud.History);
        await Assert.ThrowsAsync<VoxCpm2Exception>(() => h.Service.TestVoiceAsync(h.Settings.Aliases[0], "Hi")); // a test tells the truth
    }

    [Fact]
    public async Task Speak_can_ask_for_a_style_and_viewers_get_no_random_voxcpm2_voice()
    {
        await VoiceAsync();
        await using var h = await SpeechHarness.StartAsync(new FakeTtsEngine("local", voices: "l"), _engine);
        h.Settings.Aliases.Add(new VoiceAlias { Name = "Me", EngineId = "voxcpm2", VoiceId = "my-my-voice", Style = "deadpan" });
        await h.Service.SpeakAsync("Hi", new SpeakOptions { Alias = "Me" }, wait: true);
        Assert.Equal("flat, dry deadpan delivery", LastSpoken()["instruction"]!.GetValue<string>());
        await h.Service.SpeakAsync("Hi", new SpeakOptions { Alias = "Me", Style = "laugh" }, wait: true);
        Assert.Equal("laughing, amused delivery", LastSpoken()["instruction"]!.GetValue<string>());

        var resolver = new VoiceResolver([_engine], new Random(1));
        Assert.Null(await resolver.ResolveRandomAsync(null, null, default));
    }

    [Fact]
    public async Task Downloads_that_break_off_go_on_where_they_stopped()
    {
        var data = RandomNumberGenerator.GetBytes(300_000);
        var asked = new List<long>();
        using var http = new HttpClient(new Breaking(data, asked));
        var path = Path.Combine(_dir, "big file");
        await CheckedDownload.GetAsync(http, "https://example.test/f", path, Convert.ToHexStringLower(SHA256.HashData(data)), data.Length, null, default);
        Assert.Equal(data, File.ReadAllBytes(path));
        Assert.Equal([0, 100_000, 200_000], asked);
    }

    private sealed class Breaking(byte[] data, List<long> asked) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var from = (int)(request.Headers.Range?.Ranges.Single().From ?? 0);
            asked.Add(from);
            var response = new HttpResponseMessage(from == 0 ? HttpStatusCode.OK : HttpStatusCode.PartialContent)
            {
                Content = new StreamContent(new Part(data.AsSpan(from, Math.Min(100_000, data.Length - from)).ToArray(), from + 100_000 < data.Length)),
            };
            return Task.FromResult(response);
        }

        private sealed class Part(byte[] part, bool breaks) : MemoryStream(part)
        {
            public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) =>
                await base.ReadAsync(buffer, ct) is var read && read == 0 && breaks ? throw new IOException("connection reset") : read;
        }
    }

    [Fact]
    public void Every_file_is_pinned_and_every_kind_of_computer_has_what_it_needs()
    {
        var pins = VoxCpm2Pins.Current;
        Assert.StartsWith(pins.Python + ".", Cuebot.Scripting.PinnedPython.Version);
        Assert.Equal(["linux-x64-cpu", "linux-x64-cuda", "osx-arm64", "win-x64-cpu", "win-x64-cuda"], pins.Runtimes.Keys.Order());
        Assert.All(pins.Model, f => Assert.Contains("/resolve/" + pins.ModelRevision + "/", f.Url));
        foreach (var (runtime, files) in pins.Runtimes)
        {
            foreach (var package in new[] { "voxcpm-", "torch-", "torchaudio-", "transformers-", "soundfile-", "librosa-" })
                Assert.Single(files, f => f.FileName.StartsWith(package, StringComparison.Ordinal));
            Assert.Equal(runtime.EndsWith("-cuda", StringComparison.Ordinal), files.Any(f => f.FileName.Contains("+cu128", StringComparison.Ordinal)));
            Assert.Equal(files.Count, files.Select(f => f.FileName).Distinct().Count());
        }
        Assert.All(pins.Model.Concat(pins.Runtimes.Values.SelectMany(f => f)), f =>
        {
            Assert.StartsWith("https://", f.Url);
            Assert.Equal(64, f.Sha256.Length);
            Assert.True(f.Size > 0);
        });
        Assert.Equal(5, pins.Runtimes.Keys.Select(pins.StampOf).Distinct().Count());
    }

    /// <summary>The host side of the pipes: answers each request on its own and hears "cancel" while it is busy, as the real one does.</summary>
    private sealed class FakeHost : IVoxCpm2Process
    {
        private readonly Func<JsonObject, CancellationToken, Task<JsonObject>> _answer;
        private readonly Channel<string?> _output = Channel.CreateUnbounded<string?>();
        private readonly ConcurrentDictionary<int, CancellationTokenSource> _running = new();

        public FakeHost(Func<JsonObject, CancellationToken, Task<JsonObject>> answer)
        {
            _answer = answer;
            Input = new Pipe(this);
            Output = new Lines(_output.Reader);
        }

        public ConcurrentQueue<JsonObject> Requests { get; } = new();
        public TextWriter Input { get; }
        public TextReader Output { get; }
        public bool IsRunning => !Stopped;
        public bool Stopped { get; private set; }
        public string LastError => "";

        public void Stop()
        {
            Stopped = true;
            _output.Writer.TryWrite(null);
        }

        public void Dispose()
        {
        }

        private void Take(string line)
        {
            var request = JsonNode.Parse(line)!.AsObject();
            var id = request["id"]!.GetValue<int>();
            if (request["op"]!.GetValue<string>() == "cancel")
            {
                if (_running.TryGetValue(id, out var running)) running.Cancel();
                return;
            }
            Requests.Enqueue(request);
            var cancel = _running[id] = new CancellationTokenSource();
            _ = Task.Run(async () =>
            {
                try
                {
                    var reply = await _answer(request, cancel.Token);
                    reply["id"] = id;
                    _output.Writer.TryWrite(reply.ToJsonString());
                }
                catch (IOException)
                {
                    _output.Writer.TryWrite(null); // the process died
                }
            });
        }

        private sealed class Pipe(FakeHost host) : StringWriter
        {
            public override Task WriteLineAsync(string? value)
            {
                host.Take(value!);
                return Task.CompletedTask;
            }
        }

        private sealed class Lines(ChannelReader<string?> lines) : TextReader
        {
            public override async Task<string?> ReadLineAsync() => await lines.ReadAsync();
        }
    }
}
