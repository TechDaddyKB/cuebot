using Cuebot.Core;
using Cuebot.Core.Chat.Emotes;
using Cuebot.Core.Chat.Pronouns;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Core.Spending;
using Microsoft.Extensions.DependencyInjection;

namespace Cuebot.Tests;

/// <summary>Lookups still waiting for an answer at shutdown end without telling the (possibly gone) UI anything.</summary>
public sealed class ShutdownLoggingTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(10);
    private readonly AppLog _log = new();
    private readonly List<string> _entries = [];
    private readonly HangingHttp _http = new();
    private readonly HttpClient _client;

    public ShutdownLoggingTests()
    {
        _client = new HttpClient(_http);
        _log.EntryAdded += e => { lock (_entries) _entries.Add(e.Message); };
    }

    [Fact]
    public void A_closed_log_keeps_entries_but_no_longer_raises_them()
    {
        _log.Info("Test", "before");
        _log.Dispose();
        _log.Info("Test", "after");

        Assert.Equal(["before"], _entries);
        Assert.Equal(["before", "after"], _log.Recent().Select(e => e.Message));
    }

    [Fact]
    public async Task An_emote_refresh_ends_quietly_when_the_service_shuts_down()
    {
        var dir = Directory.CreateTempSubdirectory("cuebot-shutdown-").FullName;
        try
        {
            var emotes = new EmoteService(new EventBus(_log), _log, new EmoteDiskCache(dir, _log), () => new EmoteSettings(),
                [new SevenTvEmoteProvider(_client), new BttvEmoteProvider(_client)]);
            var refresh = emotes.RefreshAsync();
            await _http.Asked.Task.WaitAsync(Limit);
            emotes.Dispose();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refresh.WaitAsync(Limit));
            Assert.Empty(_entries);
            Assert.Equal(1, _http.Requests);   // the next provider is not asked any more
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task A_pronoun_lookup_ends_quietly_when_the_service_shuts_down()
    {
        var pronouns = new PronounService(_client, _log);
        var lookup = pronouns.GetAsync("alice");
        await _http.Asked.Task.WaitAsync(Limit);
        pronouns.Dispose();

        Assert.Null(await lookup.WaitAsync(Limit));
        Assert.Empty(_entries);
    }

    [Fact]
    public async Task An_exchange_rate_fetch_ends_quietly_when_the_ledger_shuts_down()
    {
        var ledger = new SpendingLedger(null, null, new EventBus(_log), _log, new WebExchangeRateSource(_client));
        var changes = 0;
        ledger.StartSession();
        ledger.Changed += () => changes++;
        lock (_entries) _entries.Clear();   // "Started a new stream"
        await _http.Asked.Task.WaitAsync(Limit);
        ledger.Dispose();

        await ledger.RatesTask.WaitAsync(Limit);
        Assert.Empty(_entries);
        Assert.Equal(0, changes);
    }

    [Fact]
    public async Task The_service_container_ends_its_lookups_before_it_closes_their_http_client()
    {
        var dir = Directory.CreateTempSubdirectory("cuebot-shutdown-").FullName;
        try
        {
            var services = new ServiceCollection().AddCuebotCore(new AppPaths(dir))
                .AddSingleton(_ => new HttpClient(_http))
                .BuildServiceProvider();
            var log = services.GetRequiredService<AppLog>();
            var lookup = services.GetRequiredService<PronounService>().GetAsync("alice");
            await _http.Asked.Task.WaitAsync(Limit);
            await services.DisposeAsync();

            Assert.Null(await lookup.WaitAsync(Limit));
            Assert.DoesNotContain(log.Recent(), e => e.Source == "Pronouns");
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    public void Dispose()
    {
        _client.Dispose();
        _log.Dispose();
    }

    private sealed class HangingHttp : HttpMessageHandler
    {
        private int _requests;

        public TaskCompletionSource Asked { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int Requests => _requests;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Interlocked.Increment(ref _requests);
            Asked.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
            throw new InvalidOperationException("never answers");
        }
    }
}
