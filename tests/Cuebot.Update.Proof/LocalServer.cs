using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Cuebot.Update.Proof;

/// <summary>
/// A tiny web server on this computer only, for files by path, with ranges. Plain sockets: HttpListener needs rights on
/// Windows that a test should not ask for.
/// </summary>
public sealed class LocalServer : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();

    public LocalServer()
    {
        _listener.Start();
        Url = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/";
        _ = Task.Run(AcceptAsync);
    }

    public string Url { get; }

    /// <summary>Path ("/github.com/...") to content, read when asked for.</summary>
    public ConcurrentDictionary<string, Func<byte[]>> Files { get; } = new(StringComparer.Ordinal);

    public ConcurrentQueue<string> Requests { get; } = [];

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                var client = await _listener.AcceptTcpClientAsync(_stop.Token);
                _ = Task.Run(() => ServeAsync(client));
            }
            catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException) { return; }
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        try
        {
            using var _ = client;
            await using var stream = client.GetStream();
            var head = new StringBuilder();
            var one = new byte[1];
            while (head.Length < 32_768 && !head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal))
            {
                if (await stream.ReadAsync(one) == 0) return;
                head.Append((char)one[0]);
            }
            var lines = head.ToString().Split("\r\n");
            var path = Uri.UnescapeDataString(lines[0].Split(' ')[1].Split('?')[0]);
            Requests.Enqueue(path);
            if (!Files.TryGetValue(path, out var read))
            {
                await stream.WriteAsync("HTTP/1.1 404 Not Found\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"u8.ToArray());
                return;
            }
            var content = read();
            var range = lines.FirstOrDefault(l => l.StartsWith("Range: bytes=", StringComparison.OrdinalIgnoreCase));
            var from = range is null ? 0 : int.Parse(range["Range: bytes=".Length..].Split('-')[0]);
            var status = range is null ? "200 OK" : $"206 Partial Content\r\nContent-Range: bytes {from}-{content.Length - 1}/{content.Length}";
            await stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: {content.Length - from}\r\nConnection: close\r\n\r\n"));
            await stream.WriteAsync(content.AsMemory(from));
        }
        catch (Exception ex) when (ex is IOException or SocketException or ObjectDisposedException) { }   // it went away
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Dispose();
    }
}
