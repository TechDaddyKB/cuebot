using Cuebot.Core;
using Cuebot.Core.Storage;
using Cuebot.Discord;
using Cuebot.Integrations;
using Cuebot.Integrations.HeartRate;
using Cuebot.Integrations.HeartRate.HypeRate;
using Cuebot.Integrations.HeartRate.Pulsoid;
using Cuebot.Speech;
using Cuebot.Webhooks;
using Cuebot.Webhooks.Outgoing;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.LiveTests;

/// <summary>
/// Opt-in tests of services that need an account: cloud voices, heart rate and Discord. Each voice test speaks one short
/// sentence, so it costs a few dozen characters. See docs/LIVE_TESTING.md.
/// </summary>
public sealed class AccountServicesLiveTests
{
    private const string Line = "Hello from Cuebot. This is a test.";

    [LiveServiceFact("CUEBOT_LIVE_ELEVENLABS_API_KEY")]
    public Task ElevenLabs_speaks() => Speaks("elevenlabs", s => s.ElevenLabsApiKey = Get("CUEBOT_LIVE_ELEVENLABS_API_KEY"));

    [LiveServiceFact("CUEBOT_LIVE_AZURE_SPEECH_KEY")]
    public Task Azure_speaks() => Speaks("azure", s => s.Engines.Azure = new() { Key = Get("CUEBOT_LIVE_AZURE_SPEECH_KEY"), Region = Get("CUEBOT_LIVE_AZURE_SPEECH_REGION") });

    [LiveServiceFact("CUEBOT_LIVE_GOOGLE_TTS_API_KEY")]
    public Task Google_speaks() => Speaks("google", s => s.Engines.Google.ApiKey = Get("CUEBOT_LIVE_GOOGLE_TTS_API_KEY"));

    [LiveServiceFact("CUEBOT_LIVE_POLLY_SECRET_ACCESS_KEY")]
    public Task Polly_speaks() => Speaks("polly", s =>
    {
        s.Engines.Polly.AccessKeyId = Get("CUEBOT_LIVE_POLLY_ACCESS_KEY_ID");
        s.Engines.Polly.SecretAccessKey = Get("CUEBOT_LIVE_POLLY_SECRET_ACCESS_KEY");
        if (ServicesLiveEnvironment.Get("CUEBOT_LIVE_POLLY_REGION") is { } region) s.Engines.Polly.Region = region;
    });

    [LiveServiceFact("CUEBOT_LIVE_WATSON_TTS_API_KEY")]
    public Task Watson_speaks() => Speaks("watson", s => (s.Engines.Watson.ApiKey, s.Engines.Watson.Url) = (Get("CUEBOT_LIVE_WATSON_TTS_API_KEY"), Get("CUEBOT_LIVE_WATSON_TTS_URL")));

    [LiveServiceFact("CUEBOT_LIVE_OPENAI_API_KEY")]
    public Task OpenAI_speaks() => Speaks("openai", s => s.Engines.OpenAi.ApiKey = Get("CUEBOT_LIVE_OPENAI_API_KEY"));

    [LiveServiceFact("CUEBOT_LIVE_TTSMONSTER_API_KEY")]
    public Task TTS_Monster_speaks() => Speaks("ttsmonster", s => s.Engines.TtsMonster.ApiKey = Get("CUEBOT_LIVE_TTSMONSTER_API_KEY"));

    [LiveServiceFact("CUEBOT_LIVE_UBERDUCK_API_SECRET")]
    public Task UberDuck_speaks() => Speaks("uberduck", s => (s.Engines.UberDuck.ApiKey, s.Engines.UberDuck.ApiSecret) = (Get("CUEBOT_LIVE_UBERDUCK_API_KEY"), Get("CUEBOT_LIVE_UBERDUCK_API_SECRET")));

    [LiveServiceFact("CUEBOT_LIVE_ACAPELA_PASSWORD")]
    public Task Acapela_speaks() => Speaks("acapela", s => (s.Engines.Acapela.Email, s.Engines.Acapela.Password) = (Get("CUEBOT_LIVE_ACAPELA_EMAIL"), Get("CUEBOT_LIVE_ACAPELA_PASSWORD")));

    [LiveServiceFact("CUEBOT_LIVE_CEREPROC_PASSWORD")]
    public Task CereProc_speaks() => Speaks("cereproc", s => (s.Engines.CereProc.Email, s.Engines.CereProc.Password) = (Get("CUEBOT_LIVE_CEREPROC_EMAIL"), Get("CUEBOT_LIVE_CEREPROC_PASSWORD")));

    /// <summary>Wear the heart rate monitor, or start the app's own simulation: the test waits for one reading.</summary>
    [LiveServiceFact("CUEBOT_LIVE_PULSOID_TOKEN")]
    public async Task Pulsoid_sends_a_heart_rate()
    {
        await using var services = Build("pulsoid");
        var pulsoid = services.GetRequiredService<PulsoidService>();
        pulsoid.Settings.AccessToken = Get("CUEBOT_LIVE_PULSOID_TOKEN");
        await Beats(pulsoid);
    }

    [LiveServiceFact("CUEBOT_LIVE_HYPERATE_API_KEY")]
    public async Task HypeRate_sends_a_heart_rate()
    {
        await using var services = Build("hyperate");
        var hypeRate = services.GetRequiredService<HypeRateService>();
        (hypeRate.Settings.ApiKey, hypeRate.Settings.SessionId) = (Get("CUEBOT_LIVE_HYPERATE_API_KEY"), Get("CUEBOT_LIVE_HYPERATE_DEVICE_ID"));
        await Beats(hypeRate);
    }

    /// <summary>Posts, edits and deletes one message in the webhook's channel.</summary>
    [LiveServiceFact("CUEBOT_LIVE_DISCORD_WEBHOOK_URL")]
    public async Task Discord_webhook_posts_edits_and_deletes()
    {
        await using var services = Build("discord-webhook");
        var client = services.GetRequiredService<DiscordWebhookClient>();
        var url = Get("CUEBOT_LIVE_DISCORD_WEBHOOK_URL");
        var sent = await client.PostAsync(url, DiscordWebhookClient.SimpleBody(Line, "Cuebot test", null, false), null, null);
        try
        {
            Assert.NotEmpty(sent.MessageId);
            var edited = await client.EditAsync(url, sent.MessageId, DiscordWebhookClient.SimpleBody(Line + " Edited.", null, null, false), null);
            Assert.Equal(sent.MessageId, edited.MessageId);
        }
        finally
        {
            await client.DeleteAsync(url, sent.MessageId, null);
        }
    }

    /// <summary>Connects and reads the bot's servers. Nothing is posted.</summary>
    [LiveServiceFact("CUEBOT_LIVE_DISCORD_BOT_TOKEN")]
    public async Task Discord_bot_connects_and_reads_its_servers()
    {
        await using var services = Build("discord-bot");
        var bot = services.GetRequiredService<DiscordBotService>();
        bot.Settings.BotToken = Get("CUEBOT_LIVE_DISCORD_BOT_TOKEN");
        await bot.ConnectAsync();
        await ServicesLiveTests.WaitConnectedAsync(bot, TimeSpan.FromSeconds(30));
        Assert.NotEmpty(await bot.RefreshAsync());
        await bot.DisconnectAsync();
    }

    private static async Task Speaks(string id, Action<SpeechSettings> setUp)
    {
        await using var services = Build("voices-" + id);
        setUp(services.GetRequiredService<JsonFile<SpeechSettings>>().Value);
        var engine = services.GetServices<ITtsEngine>().Single(e => e.Id == id);
        Assert.True(engine.IsAvailable, engine.UnavailableReason);
        using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
        var voices = await engine.GetVoicesAsync(limit.Token);
        var voice = voices.FirstOrDefault(v => v.Language?.StartsWith("en", StringComparison.OrdinalIgnoreCase) == true) ?? voices.First();
        var audio = await engine.SynthesizeAsync(new SynthesisRequest(Line, voice.Id), limit.Token);
        Assert.True(audio.Data.Length > 4000, $"{voice.Name} sent only {audio.Data.Length} bytes.");
        var start = audio.Data.AsSpan(0, 4);
        Assert.True(audio.Format switch
        {
            AudioFormat.Wav => start.SequenceEqual("RIFF"u8),
            AudioFormat.Ogg => start.SequenceEqual("OggS"u8),
            _ => start[..3].SequenceEqual("ID3"u8) || start[0] == 0xFF && (start[1] & 0xE0) == 0xE0,
        }, $"The audio of {voice.Name} is not {audio.Format}.");
    }

    private static async Task Beats(HeartRateConnection connection)
    {
        await connection.ConnectAsync();
        await ServicesLiveTests.WaitConnectedAsync(connection, TimeSpan.FromSeconds(30));
        await KickLiveBot.WaitUntilAsync(() => connection.Latest is { Bpm: > 0 }, TimeSpan.FromSeconds(60), "a heart rate");
        await connection.DisconnectAsync();
    }

    private static string Get(string name) => ServicesLiveEnvironment.Get(name) ?? "";

    private static World Build(string name) => new(Directory.CreateTempSubdirectory("cuebot-live-" + name).FullName);

    /// <summary>In a new folder that goes away again, so no key stays behind.</summary>
    private sealed class World(string folder) : IAsyncDisposable
    {
        private readonly ServiceProvider _services = new ServiceCollection().AddCuebotCore(new AppPaths(folder))
            .AddSpeech().AddIntegrations().AddWebhooks().AddDiscordBot().BuildServiceProvider();

        public T GetRequiredService<T>() where T : notnull => _services.GetRequiredService<T>();
        public IEnumerable<T> GetServices<T>() => _services.GetServices<T>();

        public async ValueTask DisposeAsync()
        {
            await _services.DisposeAsync();
            Directory.Delete(folder, true);
        }
    }
}
