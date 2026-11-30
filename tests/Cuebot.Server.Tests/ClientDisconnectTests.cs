using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
using Cuebot.Core.Decks;
using Cuebot.Core.Events;
using Cuebot.Core.Logging;
using Cuebot.Server.Api;
using Cuebot.Server.Hosting;
using Cuebot.Server.Http;
using Microsoft.AspNetCore.Http;

namespace Cuebot.Server.Tests;

/// <summary>Clients that go away: what they asked for is still done, and answering them ends at once.</summary>
public sealed class ClientDisconnectTests
{
    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(10);

    [Fact]
    public async Task Writing_to_a_client_that_went_away_ends_and_the_listener_goes_on()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var ended = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var listener = await KestrelListener.StartAsync(IPAddress.Loopback, 0, async context =>
        {
            if (context.Request.Path == "/ok")
            {
                await ApiServer.WriteJsonAsync(context, 200, new JsonObject { ["ok"] = true });
                return;
            }
            started.TrySetResult();
            try
            {
                // One answer, larger than the socket buffers of any system: a second one could not set its status.
                await ApiServer.WriteJsonAsync(context, 200, JsonValue.Create(new string('x', 64 * 1024 * 1024)));
                ended.TrySetResult(null);
            }
            catch (Exception ex)
            {
                ended.TrySetResult(ex);
                throw;
            }
        });

        using (var client = new TcpClient())
        {
            await client.ConnectAsync(IPAddress.Loopback, listener.Port);
            await client.GetStream().WriteAsync(Encoding.ASCII.GetBytes("GET /big HTTP/1.1\r\nHost: localhost\r\n\r\n"));
            await started.Task.WaitAsync(Soon);
            client.LingerState = new LingerOption(true, 0);
        }

        // Kestrel ends the write quietly when it hears of the closed connection before RequestAborted is cancelled.
        var error = await ended.Task.WaitAsync(Soon);
        Assert.True(error is null or OperationCanceledException, $"Ended with {error}");
        using var http = new HttpClient();
        Assert.Contains("true", await http.GetStringAsync($"http://127.0.0.1:{listener.Port}/ok"));
    }

    [Fact]
    public async Task A_press_from_a_phone_that_goes_away_still_runs()
    {
        using var log = new AppLog();
        var bus = new EventBus(log);
        var decks = new DeckService(null, bus, log);
        var deck = new DeckDefinition { Pages = [new DeckPage { Items = [new DeckItem { Name = "Hello" }] }] };
        decks.Save(deck);
        using var gone = new CancellationTokenSource();
        var pressed = 0;
        bus.Subscribe(e =>
        {
            if (e.Type != DeckEvents.ItemPressed) return;
            gone.Cancel();
            pressed++;
        });
        var context = new DefaultHttpContext { RequestAborted = gone.Token };
        context.Connection.RemoteIpAddress = IPAddress.Loopback;
        context.Request.Method = "POST";
        context.Request.Path = $"/deck/{deck.Id}/press";
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes($"{{\"item\":\"{deck.Pages[0].Items[0].Id}\"}}"));

        await new DeckRoutes(decks).HandleAsync(context, originAllowed: true);

        Assert.Equal(1, pressed);
        Assert.Equal(204, context.Response.StatusCode);
    }

    [Fact]
    public async Task Stopping_the_api_ends_open_event_streams_and_may_be_done_twice()
    {
        await using var host = await ApiHost.StartAsync();
        var api = host.Bot.Manager.Api;
        using var response = await host.Http.GetAsync("api/v1/events", HttpCompletionOption.ResponseHeadersRead);
        await using var stream = await response.Content.ReadAsStreamAsync();
        using var reader = new StreamReader(stream);
        Assert.Equal(": connected", await reader.ReadLineAsync().WaitAsync(Soon));

        await api.DisposeAsync();
        await api.DisposeAsync();

        try
        {
            while (await reader.ReadLineAsync().WaitAsync(Soon) is not null) { }
        }
        catch (IOException) { }   // ended without the last chunk
        Assert.False(api.IsRunning);
    }

    [Fact]
    public async Task A_request_that_arrives_while_the_api_stops_does_not_use_what_is_disposed()
    {
        await using var host = await ApiHost.StartAsync();
        var api = host.Bot.Manager.Api;
        await api.DisposeAsync();
        var context = new DefaultHttpContext();
        context.Request.Method = "GET";
        context.Request.Path = "/api/v1/status";
        context.Request.Headers.Authorization = "Bearer " + ApiHost.Token;

        await api.HandleAsync(context);

        Assert.Equal(200, context.Response.StatusCode);
    }
}
